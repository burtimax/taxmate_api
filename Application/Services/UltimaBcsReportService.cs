using Application.Abstractions;
using Application.Common;
using Application.Tax;
using Domain.Reports;
using Domain.Reports.UltimaBcs;
using Domain.Tax;
using Shared.Contracts;

namespace Application.Services;

public sealed class UltimaBcsReportService
{
    private readonly IUltimaBcsReportParser _parser;
    private readonly UltimaBcsTaxCalculator _calculator;
    private readonly IFxRateService _fx;
    private readonly IReportSessionStore _sessions;
    private readonly IExplanationExcelExporter _excel;
    private readonly IDeclarationDeExporter _declaration;
    private readonly IClientStore _clients;
    private readonly ITaxReportStore _reports;
    private readonly IOpenPositionStore _openLots;

    public UltimaBcsReportService(
        IUltimaBcsReportParser parser,
        UltimaBcsTaxCalculator calculator,
        IFxRateService fx,
        IReportSessionStore sessions,
        IExplanationExcelExporter excel,
        IDeclarationDeExporter declaration,
        IClientStore clients,
        ITaxReportStore reports,
        IOpenPositionStore openLots)
    {
        _parser = parser;
        _calculator = calculator;
        _fx = fx;
        _sessions = sessions;
        _excel = excel;
        _declaration = declaration;
        _clients = clients;
        _reports = reports;
        _openLots = openLots;
    }

    public async Task<Result<ParseOutcome>> ParseAsync(
        Stream pdfStream,
        string? fileName,
        bool overwriteExisting = false,
        CancellationToken ct = default)
    {
        try
        {
            if (!_parser.CanParse(pdfStream))
                return Result.Failure<ParseOutcome>("Файл не похож на отчёт Ultima/BCS");

            pdfStream.Position = 0;
            var document = _parser.Parse(pdfStream, fileName);
            var taxYear = ResolveTaxYear(document);
            var periodFrom = DateParsing.ParseRu(document.PeriodFrom) ?? new DateOnly(taxYear, 1, 1);
            var periodTo = DateParsing.ParseRu(document.PeriodTo) ?? new DateOnly(taxYear, 12, 31);

            var agreementKey = ExtractAgreementKey(document.Agreement);
            var client = await _clients.FindOrCreateAsync(document.Client, agreementKey, ct: ct);

            var existing = await _reports.FindActiveAsync(client.Id, taxYear, ReportTypeIds.UltimaBcs, ct);
            if (existing is not null && !overwriteExisting)
            {
                return Result.Success(new ParseOutcome
                {
                    Conflict = new TaxReportConflict
                    {
                        ExistingReportId = existing.Id,
                        Existing = existing
                    }
                });
            }

            if (existing is not null && overwriteExisting)
            {
                var oldSnap = await _reports.GetAsync(existing.Id, ct);
                var oldConsumptions = oldSnap?.Calculation?.PriorLotConsumptions
                    .GroupBy(x => x.LotId)
                    .ToDictionary(g => g.Key, g => g.Sum(x => x.QuantityConsumed));
                if (oldConsumptions is { Count: > 0 })
                    await _openLots.RestoreConsumptionsAsync(oldConsumptions, ct);
            }

            var sellIsins = document.SecurityTransfers
                .Where(x => string.Equals(x.OperationType, "Sell", StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Isin)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var priorRecords = await _openLots.GetOpenLotsAsync(client.Id, sellIsins, ct);
            var priorLots = priorRecords
                .Where(x => x.OriginTaxYear < taxYear)
                .Select(ToPriorLot)
                .ToList();

            var calculation = await _calculator.CalculateAsync(document, _fx, null, priorLots, ct);

            var session = new ReportSession
            {
                SessionId = Guid.NewGuid().ToString("N"),
                ReportTypeId = ReportTypeIds.UltimaBcs,
                FileName = fileName,
                Document = document,
                Calculation = calculation,
                ManualExpenses = []
            };
            _sessions.Save(session);

            var (saved, conflict) = await _reports.SaveAsync(new TaxReportSaveRequest
            {
                ClientId = client.Id,
                TaxYear = taxYear,
                PeriodFrom = new DateOnly(taxYear, 1, 1),
                PeriodTo = new DateOnly(taxYear, 12, 31),
                ReportType = ReportTypeIds.UltimaBcs,
                SourceFileName = fileName,
                BrokerName = document.BrokerName,
                Agreement = document.Agreement,
                SessionId = session.SessionId,
                Status = "Draft",
                Document = document,
                Calculation = calculation,
                ManualExpenses = [],
                OverwriteExisting = overwriteExisting
            }, ct);

            if (conflict is not null)
                return Result.Success(new ParseOutcome { Conflict = conflict });

            if (saved is not null)
            {
                await PersistOpenLotsAsync(client.Id, saved.Summary.Id, taxYear, calculation, ct);
                session.ReportId = saved.Summary.Id;
                session.ClientId = client.Id;
                _sessions.Save(session);
            }

            return Result.Success(new ParseOutcome
            {
                Session = session,
                Client = client,
                Report = saved?.Summary,
                PeriodFrom = periodFrom,
                PeriodTo = periodTo
            });
        }
        catch (Exception ex)
        {
            return Result.Failure<ParseOutcome>($"Ошибка парсинга: {ex.Message}");
        }
    }

    public async Task<Result<ReportSession>> LoadReportAsync(Guid reportId, CancellationToken ct = default)
    {
        var snapshot = await _reports.GetAsync(reportId, ct);
        if (snapshot?.Document is null || snapshot.Calculation is null)
            return Result.Failure<ReportSession>("Отчёт не найден");

        var session = new ReportSession
        {
            SessionId = snapshot.Summary.SessionId ?? Guid.NewGuid().ToString("N"),
            ReportTypeId = snapshot.Summary.ReportType,
            FileName = snapshot.Summary.SourceFileName,
            Document = snapshot.Document,
            Calculation = snapshot.Calculation,
            ManualExpenses = snapshot.ManualExpenses,
            ReportId = snapshot.Summary.Id,
            ClientId = snapshot.Summary.ClientId
        };
        _sessions.Save(session);

        if (string.IsNullOrWhiteSpace(snapshot.Summary.SessionId) || snapshot.Summary.SessionId != session.SessionId)
            await _reports.UpdateSnapshotAsync(reportId, snapshot.Calculation, snapshot.ManualExpenses, session.SessionId, ct: ct);

        return Result.Success(session);
    }

    public async Task<Result<ReportSession>> RecalculateAsync(
        string sessionId,
        IReadOnlyList<ManualExpenseOverride> manualExpenses,
        CancellationToken ct = default)
    {
        var session = _sessions.Get(sessionId);
        if (session is null)
            return Result.Failure<ReportSession>("Сессия не найдена или истекла. Загрузите отчёт заново.");

        if (session.Calculation.PriorLotConsumptions.Count > 0)
        {
            var prev = session.Calculation.PriorLotConsumptions
                .GroupBy(x => x.LotId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.QuantityConsumed));
            await _openLots.RestoreConsumptionsAsync(prev, ct);
        }

        var priorLots = await LoadPriorLotsForSessionAsync(session, ct);
        session.ManualExpenses = manualExpenses.ToList();
        session.Calculation = await _calculator.CalculateAsync(session.Document, _fx, session.ManualExpenses, priorLots, ct);
        _sessions.Save(session);

        if (session.ReportId is Guid reportId)
        {
            await _reports.UpdateSnapshotAsync(reportId, session.Calculation, session.ManualExpenses, session.SessionId, ct: ct);
            if (session.ClientId is Guid clientId)
                await PersistOpenLotsAsync(clientId, reportId, session.Calculation.TaxYear, session.Calculation, ct);
        }

        return Result.Success(session);
    }

    public async Task<Result<DeclarationExportResult>> ExportExcelAsync(
        string sessionId,
        IReadOnlyList<ManualExpenseOverride>? manualExpenses,
        string? inn,
        CancellationToken ct = default)
    {
        var sessionResult = await EnsureSessionReadyAsync(sessionId, manualExpenses, ct);
        if (!sessionResult.IsSuccess || sessionResult.Value is null)
            return Result.Failure<DeclarationExportResult>(sessionResult.Error ?? "Сессия не найдена");

        var session = sessionResult.Value;
        var bytes = _excel.Export(session.Calculation, inn);
        if (session.ReportId is Guid reportId)
            await _reports.UpdateSnapshotAsync(reportId, session.Calculation, session.ManualExpenses, session.SessionId, "Exported", ct);

        return Result.Success(new DeclarationExportResult
        {
            Content = bytes,
            FileName = ExportFileNaming.ExcelFileName(
                session.Calculation.Agreement,
                session.FileName,
                session.Calculation.TaxYear),
            ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        });
    }

    public async Task<Result<DeclarationExportResult>> ExportDeclarationAsync(
        string sessionId,
        IReadOnlyList<ManualExpenseOverride>? manualExpenses,
        DeclarationExportOptions options,
        CancellationToken ct = default)
    {
        var sessionResult = await EnsureSessionReadyAsync(sessionId, manualExpenses, ct);
        if (!sessionResult.IsSuccess || sessionResult.Value is null)
            return Result.Failure<DeclarationExportResult>(sessionResult.Error ?? "Сессия не найдена");

        var session = sessionResult.Value;
        options.SourceFileName ??= session.FileName;
        options.Agreement ??= session.Calculation.Agreement;
        var exported = _declaration.Export(session.Calculation, options);
        if (session.ReportId is Guid reportId)
            await _reports.UpdateSnapshotAsync(reportId, session.Calculation, session.ManualExpenses, session.SessionId, "Exported", ct);
        return Result.Success(exported);
    }

    public async Task<Result<DeclarationExportResult>> ExportExcelByReportAsync(
        Guid reportId,
        string? inn,
        CancellationToken ct = default)
    {
        var loaded = await LoadReportAsync(reportId, ct);
        if (!loaded.IsSuccess || loaded.Value is null)
            return Result.Failure<DeclarationExportResult>(loaded.Error ?? "Отчёт не найден");
        return await ExportExcelAsync(loaded.Value.SessionId, loaded.Value.ManualExpenses, inn, ct);
    }

    private async Task<Result<ReportSession>> EnsureSessionReadyAsync(
        string sessionId,
        IReadOnlyList<ManualExpenseOverride>? manualExpenses,
        CancellationToken ct)
    {
        var session = _sessions.Get(sessionId);
        if (session is null)
            return Result.Failure<ReportSession>("Сессия не найдена или истекла. Загрузите отчёт заново.");

        if (manualExpenses is { Count: > 0 })
        {
            var recalc = await RecalculateAsync(sessionId, manualExpenses, ct);
            if (!recalc.IsSuccess || recalc.Value is null)
                return Result.Failure<ReportSession>(recalc.Error ?? "Ошибка пересчёта");
            return Result.Success(recalc.Value);
        }

        return Result.Success(session);
    }

    private async Task PersistOpenLotsAsync(
        Guid clientId,
        Guid reportId,
        int taxYear,
        TaxCalculationResult calculation,
        CancellationToken ct)
    {
        var writes = calculation.OpenPositions.Select(x => new OpenPositionLotWrite
        {
            InstrumentKey = x.InstrumentKey,
            Ticker = x.Ticker,
            AssetKind = x.AssetKind,
            QuantityRemaining = x.QuantityRemaining,
            QuantityOriginal = x.QuantityOriginal,
            PurchaseDate = x.PurchaseDate,
            Currency = x.Currency,
            PurchaseCostFx = x.PurchaseCostFx,
            CommissionFx = x.CommissionFx,
            TaxCodeHint = x.TaxCodeHint,
            Venue = x.Venue
        }).ToList();

        var consumed = calculation.PriorLotConsumptions
            .GroupBy(x => x.LotId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.QuantityConsumed));

        await _openLots.ReplaceClientOpenLotsFromReportAsync(clientId, reportId, taxYear, writes, consumed, ct);
    }

    private async Task<List<PriorSecurityLot>> LoadPriorLotsForSessionAsync(ReportSession session, CancellationToken ct)
    {
        if (session.ClientId is not Guid clientId)
            return [];

        var sellIsins = session.Document.SecurityTransfers
            .Where(x => string.Equals(x.OperationType, "Sell", StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Isin)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var taxYear = session.Calculation.TaxYear;
        var records = await _openLots.GetOpenLotsAsync(clientId, sellIsins, ct);
        return records
            .Where(x => x.OriginTaxYear < taxYear)
            .Select(ToPriorLot)
            .ToList();
    }

    private static PriorSecurityLot ToPriorLot(OpenPositionLotRecord r) => new()
    {
        LotId = r.Id,
        InstrumentKey = r.InstrumentKey,
        PurchaseDate = r.PurchaseDate,
        Currency = r.Currency,
        RemainingQty = r.QuantityRemaining,
        UnitCostFx = r.QuantityOriginal > 0 ? r.PurchaseCostFx / r.QuantityOriginal : 0,
        CommissionFxPerUnit = r.QuantityOriginal > 0 ? r.CommissionFx / r.QuantityOriginal : 0
    };

    private static int ResolveTaxYear(UltimaBcsReportDocument document)
    {
        var to = DateParsing.ParseRu(document.PeriodTo);
        if (to is not null) return to.Value.Year;
        var from = DateParsing.ParseRu(document.PeriodFrom);
        return from?.Year ?? DateTime.UtcNow.Year;
    }

    private static string? ExtractAgreementKey(string? agreement)
    {
        if (string.IsNullOrWhiteSpace(agreement)) return null;
        return agreement.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
    }
}

public sealed class ParseOutcome
{
    public ReportSession? Session { get; set; }
    public ClientRecord? Client { get; set; }
    public TaxReportSummary? Report { get; set; }
    public TaxReportConflict? Conflict { get; set; }
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }
}
