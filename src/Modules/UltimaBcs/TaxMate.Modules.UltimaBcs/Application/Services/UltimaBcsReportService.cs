using TaxMate.Core.Abstractions;
using TaxMate.Modules.UltimaBcs.Application.Abstractions;
using TaxMate.Modules.UltimaBcs.Application.Tax;
using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.Shared.Contracts;
using TaxMate.TaxKit.Common;
using TaxMate.TaxKit.Export;
using TaxMate.TaxKit.Models;

namespace TaxMate.Modules.UltimaBcs.Application.Services;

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
    private readonly IReportCatalogWriter _catalog;

    public UltimaBcsReportService(
        IUltimaBcsReportParser parser,
        UltimaBcsTaxCalculator calculator,
        IFxRateService fx,
        IReportSessionStore sessions,
        IExplanationExcelExporter excel,
        IDeclarationDeExporter declaration,
        IClientStore clients,
        ITaxReportStore reports,
        IOpenPositionStore openLots,
        IReportCatalogWriter catalog)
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
        _catalog = catalog;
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
            ClientIdentifierDto? unmatched = null;
            ClientRecord? client = null;

            if (!string.IsNullOrEmpty(agreementKey))
            {
                client = await _clients.FindByIdentifierAsync(
                    ClientIdentifierTypes.AgreementNumber,
                    agreementKey,
                    ct);

                if (client is null)
                {
                    unmatched = new ClientIdentifierDto
                    {
                        Type = ClientIdentifierTypes.AgreementNumber,
                        Value = agreementKey
                    };
                }
            }

            TaxReportSummary? existing = null;
            if (client is not null)
            {
                existing = await _reports.FindActiveAsync(client.Id, taxYear, ReportTypeIds.UltimaBcs, ct);
                if (existing is not null)
                    existing.ClientName ??= client.FullName;
            }
            else if (!string.IsNullOrEmpty(agreementKey))
            {
                existing = await _reports.FindActiveByAgreementKeyAsync(agreementKey, taxYear, ReportTypeIds.UltimaBcs, ct);
                if (existing is not null)
                    existing.ClientName ??= document.Client;
            }

            if (existing is not null && !overwriteExisting)
            {
                return Result.Success(new ParseOutcome
                {
                    Conflict = new TaxReportConflict
                    {
                        ExistingReportId = existing.Id,
                        Existing = existing
                    },
                    UnmatchedIdentifier = unmatched,
                    Client = client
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

            List<PriorSecurityLot> priorLots = [];
            if (client is not null)
            {
                var instrumentKeys = CollectPriorInstrumentKeys(document);
                var priorRecords = await _openLots.GetOpenLotsAsync(client.Id, instrumentKeys, ct);
                priorLots = await MapPriorLotsAsync(priorRecords, taxYear, ct);
            }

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
                ClientId = client?.Id,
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
                return Result.Success(new ParseOutcome
                {
                    Conflict = conflict,
                    UnmatchedIdentifier = unmatched,
                    Client = client
                });

            if (saved is not null)
            {
                await UpsertCatalogAsync(saved.Summary, client?.Id, ct);
                await PersistOpenLotsAsync(saved.Summary.Id, taxYear, calculation, ct);

                session.ReportId = saved.Summary.Id;
                session.ClientId = client?.Id;
                _sessions.Save(session);
            }

            return Result.Success(new ParseOutcome
            {
                Session = session,
                Client = client,
                Report = saved?.Summary,
                PeriodFrom = periodFrom,
                PeriodTo = periodTo,
                UnmatchedIdentifier = unmatched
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

    public async Task<Result<LoadedReport>> LoadReportWithClientAsync(Guid reportId, CancellationToken ct = default)
    {
        var loaded = await LoadReportAsync(reportId, ct);
        if (!loaded.IsSuccess || loaded.Value is null)
            return Result.Failure<LoadedReport>(loaded.Error ?? "Отчёт не найден");

        var session = loaded.Value;
        ClientRecord? client = null;
        ClientIdentifierDto? unmatched = null;

        if (session.ClientId is Guid clientId)
        {
            client = await _clients.GetAsync(clientId, ct);
        }
        else
        {
            var agreementKey = ExtractAgreementKey(session.Document.Agreement ?? session.Calculation.Agreement);
            if (!string.IsNullOrEmpty(agreementKey))
            {
                unmatched = new ClientIdentifierDto
                {
                    Type = ClientIdentifierTypes.AgreementNumber,
                    Value = agreementKey
                };
            }
        }

        return Result.Success(new LoadedReport
        {
            Session = session,
            Client = client,
            UnmatchedIdentifier = unmatched
        });
    }

    public async Task<Result> DeleteAsync(Guid reportId, CancellationToken ct = default)
    {
        var snapshot = await _reports.GetAsync(reportId, ct);
        if (snapshot is null)
            return Result.Failure("Отчёт не найден");

        var consumptions = snapshot.Calculation?.PriorLotConsumptions
            .GroupBy(x => x.LotId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.QuantityConsumed));
        if (consumptions is { Count: > 0 })
            await _openLots.RestoreConsumptionsAsync(consumptions, ct);

        await _openLots.SoftDeleteByReportAsync(reportId, ct);
        await _reports.DeleteAsync(reportId, ct);
        await _catalog.SoftDeleteByModuleReportAsync(ReportTypeIds.UltimaBcs, reportId, ct);

        if (!string.IsNullOrWhiteSpace(snapshot.Summary.SessionId))
            _sessions.Remove(snapshot.Summary.SessionId);

        return Result.Success();
    }

    public async Task<Result<ReportSession>> RecalculateAsync(
        string sessionId,
        IReadOnlyList<ManualAdjustment> manualExpenses,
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
            await PersistOpenLotsAsync(reportId, session.Calculation.TaxYear, session.Calculation, ct);
        }

        return Result.Success(session);
    }

    public async Task<Result<DeclarationExportResult>> ExportExcelAsync(
        string sessionId,
        IReadOnlyList<ManualAdjustment>? manualExpenses,
        string? inn,
        CancellationToken ct = default)
    {
        var sessionResult = await EnsureSessionReadyAsync(sessionId, manualExpenses, ct);
        if (!sessionResult.IsSuccess || sessionResult.Value is null)
            return Result.Failure<DeclarationExportResult>(sessionResult.Error ?? "Сессия не найдена");

        var session = sessionResult.Value;
        var bytes = _excel.Export(session.Calculation, inn);
        await MarkExportedAsync(session, ct);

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
        IReadOnlyList<ManualAdjustment>? manualExpenses,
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
        await MarkExportedAsync(session, ct);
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
        IReadOnlyList<ManualAdjustment>? manualExpenses,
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

    private async Task MarkExportedAsync(ReportSession session, CancellationToken ct)
    {
        if (session.ReportId is not Guid reportId)
            return;

        await _reports.UpdateSnapshotAsync(
            reportId, session.Calculation, session.ManualExpenses, session.SessionId, "Exported", ct);

        var calc = session.Calculation;
        var taxYear = calc.TaxYear;
        await _catalog.UpsertAsync(new ReportCatalogUpsert
        {
            ClientId = session.ClientId,
            ReportTypeId = ReportTypeIds.UltimaBcs,
            ModuleReportId = reportId,
            TaxYear = taxYear,
            PeriodFrom = new DateOnly(taxYear, 1, 1),
            PeriodTo = new DateOnly(taxYear, 12, 31),
            Title = $"Ultima / BCS {taxYear}",
            Status = "Exported",
            SourceFileName = session.FileName,
            Agreement = calc.Agreement
        }, ct);
    }

    private Task UpsertCatalogAsync(TaxReportSummary summary, Guid? clientId, CancellationToken ct)
        => _catalog.UpsertAsync(new ReportCatalogUpsert
        {
            ClientId = clientId,
            ReportTypeId = ReportTypeIds.UltimaBcs,
            ModuleReportId = summary.Id,
            TaxYear = summary.TaxYear,
            PeriodFrom = summary.PeriodFrom,
            PeriodTo = summary.PeriodTo,
            Title = $"Ultima / BCS {summary.TaxYear}",
            Status = summary.Status,
            SourceFileName = summary.SourceFileName,
            Agreement = summary.Agreement
        }, ct);

    private async Task PersistOpenLotsAsync(
        Guid reportId,
        int taxYear,
        TaxCalculationResult calculation,
        CancellationToken ct)
    {
        var writes = calculation.OpenPositions.Select(x => new OpenPositionLotWrite
        {
            InstrumentKey = x.InstrumentKey,
            TradeId = x.TradeId,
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

        await _openLots.ReplaceOpenLotsFromReportAsync(reportId, taxYear, writes, consumed, ct);
    }

    private async Task<List<PriorSecurityLot>> LoadPriorLotsForSessionAsync(ReportSession session, CancellationToken ct)
    {
        if (session.ClientId is not Guid clientId)
            return [];

        var instrumentKeys = CollectPriorInstrumentKeys(session.Document);
        var taxYear = session.Calculation.TaxYear;
        var records = await _openLots.GetOpenLotsAsync(clientId, instrumentKeys, ct);
        return await MapPriorLotsAsync(records, taxYear, ct);
    }

    private async Task<List<PriorSecurityLot>> MapPriorLotsAsync(
        IReadOnlyList<OpenPositionLotRecord> records,
        int taxYear,
        CancellationToken ct)
    {
        var lots = new List<PriorSecurityLot>();
        var sourceDocuments = new Dictionary<Guid, UltimaBcsReportDocument?>();

        foreach (var record in records.Where(x => x.OriginTaxYear < taxYear))
        {
            var lot = ToPriorLot(record);
            if (string.IsNullOrWhiteSpace(lot.TradeId))
                lot.TradeId = await RecoverLotTradeIdAsync(record, sourceDocuments, ct);
            lots.Add(lot);
        }

        return lots;
    }

    private async Task<string?> RecoverLotTradeIdAsync(
        OpenPositionLotRecord record,
        Dictionary<Guid, UltimaBcsReportDocument?> sourceDocuments,
        CancellationToken ct)
    {
        if (string.Equals(record.AssetKind, "derivative", StringComparison.OrdinalIgnoreCase) ||
            record.InstrumentKey.StartsWith('F'))
            return record.InstrumentKey;

        if (!sourceDocuments.TryGetValue(record.SourceReportId, out var document))
        {
            var snapshot = await _reports.GetAsync(record.SourceReportId, ct);
            document = snapshot?.Document;
            sourceDocuments[record.SourceReportId] = document;
        }

        if (document is null) return null;

        var matches = document.SecurityTransfers
            .Where(x =>
                (string.Equals(x.OperationType, "Buy", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(x.OperationType, "Purchase", StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(x.Isin, record.InstrumentKey, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(x.TradeId))
            .Where(x =>
            {
                var date = DateParsing.ParseRu(x.PaymentDate) ?? DateParsing.ParseRu(x.TradeDate);
                return date == record.PurchaseDate;
            })
            .Select(x => x.TradeId!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>
    /// ISIN продаж ЦБ + TradeId закрытий/открытых ПФИ — чтобы подтянуть prior lots обоих типов.
    /// </summary>
    private static List<string> CollectPriorInstrumentKeys(UltimaBcsReportDocument document)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sell in document.SecurityTransfers
                     .Where(x => string.Equals(x.OperationType, "Sell", StringComparison.OrdinalIgnoreCase)))
        {
            if (!string.IsNullOrWhiteSpace(sell.Isin))
                keys.Add(sell.Isin!);
        }

        foreach (var cash in document.CashTransfers)
        {
            var details = cash.Details ?? "";
            if (details.Contains("Early termination", StringComparison.OrdinalIgnoreCase) ||
                details.StartsWith("Execution", StringComparison.OrdinalIgnoreCase))
            {
                var id = ExtractTradeId(details);
                if (!string.IsNullOrWhiteSpace(id))
                    keys.Add(id!);
            }
        }

        foreach (var pos in document.OutstandingOtcPositions)
        {
            if (!string.IsNullOrWhiteSpace(pos.TradeId))
                keys.Add(pos.TradeId!);
        }

        return keys.ToList();
    }

    private static string? ExtractTradeId(string details)
    {
        var m = System.Text.RegularExpressions.Regex.Match(
            details, @"№\s*(?<id>F[A-Z0-9]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? m.Groups["id"].Value : null;
    }

    private static PriorSecurityLot ToPriorLot(OpenPositionLotRecord r) => new()
    {
        LotId = r.Id,
        InstrumentKey = r.InstrumentKey,
        TradeId = r.TradeId,
        PurchaseDate = r.PurchaseDate,
        Currency = r.Currency,
        RemainingQty = r.QuantityRemaining,
        UnitCostFx = r.QuantityOriginal > 0 ? r.PurchaseCostFx / r.QuantityOriginal : 0,
        CommissionFxPerUnit = r.QuantityOriginal > 0 ? r.CommissionFx / r.QuantityOriginal : 0,
        AssetKind = r.AssetKind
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
    public ClientIdentifierDto? UnmatchedIdentifier { get; set; }
}

public sealed class LoadedReport
{
    public ReportSession Session { get; set; } = new();
    public ClientRecord? Client { get; set; }
    public ClientIdentifierDto? UnmatchedIdentifier { get; set; }
}
