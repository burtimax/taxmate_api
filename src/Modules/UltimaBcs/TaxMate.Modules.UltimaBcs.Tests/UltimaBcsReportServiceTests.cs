using FluentAssertions;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.UltimaBcs.Application.Abstractions;
using TaxMate.Modules.UltimaBcs.Application.Services;
using TaxMate.Modules.UltimaBcs.Application.Tax;
using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.TaxKit.Export;
using TaxMate.TaxKit.Models;
using Xunit;

namespace TaxMate.Modules.UltimaBcs.Tests;

public class UltimaBcsReportServiceTests
{
    private readonly ClientRecord _client = new()
    {
        Id = Guid.NewGuid(),
        FullName = "Test Client",
        Identifiers =
        [
            new ClientIdentifierDto
            {
                Type = ClientIdentifierTypes.AgreementNumber,
                Value = "12345"
            }
        ]
    };

    private readonly UltimaBcsReportDocument _document = new()
    {
        Client = "Test Client",
        Agreement = "12345 от 01.01.2020",
        PeriodFrom = "01.01.2024",
        PeriodTo = "31.12.2024"
    };

    [Fact]
    public async Task ParseAsync_WhenActiveReportExistsAndOverwriteFalse_ReturnsConflict()
    {
        var existing = new TaxReportSummary
        {
            Id = Guid.NewGuid(),
            ClientId = _client.Id,
            TaxYear = 2024,
            ReportType = ReportTypeIds.UltimaBcs,
            Status = "Draft",
            CreatedAt = DateTimeOffset.UtcNow
        };

        var parser = new FakeParser(canParse: true, _document);
        var reports = new FakeTaxReportStore { Active = existing };
        var catalog = new FakeCatalogWriter();
        var sessions = new FakeSessionStore();
        var service = CreateService(parser, reports, catalog, sessions);

        using var stream = new MemoryStream([1, 2, 3]);
        var result = await service.ParseAsync(stream, "report.pdf", overwriteExisting: false);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Conflict.Should().NotBeNull();
        result.Value.Conflict!.ExistingReportId.Should().Be(existing.Id);
        result.Value.Conflict.Existing.ClientName.Should().Be("Test Client");
        result.Value.Session.Should().BeNull();
        reports.SaveCalls.Should().Be(0);
        catalog.Upserts.Should().BeEmpty();
        sessions.Saved.Should().BeEmpty();
    }

    [Fact]
    public async Task ParseAsync_WhenReportSaved_UpsertsCatalogEntry()
    {
        var reportId = Guid.NewGuid();
        var parser = new FakeParser(canParse: true, _document);
        var reports = new FakeTaxReportStore { NextSaveId = reportId };
        var catalog = new FakeCatalogWriter();
        var sessions = new FakeSessionStore();
        var service = CreateService(parser, reports, catalog, sessions);

        using var stream = new MemoryStream([1, 2, 3]);
        var result = await service.ParseAsync(stream, "report.pdf");

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Session!.ReportId.Should().Be(reportId);
        catalog.Upserts.Should().ContainSingle(e =>
            e.ReportTypeId == ReportTypeIds.UltimaBcs &&
            e.ModuleReportId == reportId &&
            e.ClientId == _client.Id &&
            e.TaxYear == 2024 &&
            e.Status == "Draft" &&
            e.SourceFileName == "report.pdf");
    }

    [Fact]
    public async Task ParseAsync_WhenClientNotFound_SavesUnlinkedReport()
    {
        var reportId = Guid.NewGuid();
        var parser = new FakeParser(canParse: true, _document);
        var reports = new FakeTaxReportStore { NextSaveId = reportId };
        var catalog = new FakeCatalogWriter();
        var sessions = new FakeSessionStore();
        var service = CreateService(parser, reports, catalog, sessions, clients: new FakeClients(null));

        using var stream = new MemoryStream([1, 2, 3]);
        var result = await service.ParseAsync(stream, "report.pdf");

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.UnmatchedIdentifier.Should().NotBeNull();
        result.Value.UnmatchedIdentifier!.Type.Should().Be(ClientIdentifierTypes.AgreementNumber);
        result.Value.UnmatchedIdentifier.Value.Should().Be("12345");
        result.Value.Session!.ClientId.Should().BeNull();
        catalog.Upserts.Should().ContainSingle(e => e.ClientId == null && e.ModuleReportId == reportId);
    }

    [Fact]
    public async Task ParseAsync_WhenFileIsNotUltimaReport_ReturnsFailure()
    {
        var parser = new FakeParser(canParse: false, _document);
        var reports = new FakeTaxReportStore();
        var catalog = new FakeCatalogWriter();
        var sessions = new FakeSessionStore();
        var service = CreateService(parser, reports, catalog, sessions);

        using var stream = new MemoryStream([1, 2, 3]);
        var result = await service.ParseAsync(stream, "other.pdf");

        result.IsSuccess.Should().BeFalse();
        catalog.Upserts.Should().BeEmpty();
    }

    private UltimaBcsReportService CreateService(
        IUltimaBcsReportParser parser,
        ITaxReportStore reports,
        IReportCatalogWriter catalog,
        IReportSessionStore sessions,
        IClientStore? clients = null)
        => new(
            parser,
            new UltimaBcsTaxCalculator(),
            new FakeFx(),
            sessions,
            new FakeExcel(),
            new FakeDeclaration(),
            clients ?? new FakeClients(_client),
            reports,
            new FakeOpenLots(),
            catalog);

    private sealed class FakeParser(bool canParse, UltimaBcsReportDocument document) : IUltimaBcsReportParser
    {
        public bool CanParse(Stream pdfStream) => canParse;
        public UltimaBcsReportDocument Parse(Stream pdfStream, string? fileName = null) => document;
    }

    private sealed class FakeClients(ClientRecord? client) : IClientStore
    {
        public Task<IReadOnlyList<ClientRecord>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<ClientRecord>>(client is null ? [] : [client]);

        public Task<ClientDetailRecord?> GetAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(client is null
                ? null
                : new ClientDetailRecord
                {
                    Id = client.Id,
                    FullName = client.FullName,
                    Description = client.Description,
                    Identifiers = client.Identifiers,
                    ReportsCount = client.ReportsCount,
                    CreatedAt = client.CreatedAt,
                    UpdatedAt = client.UpdatedAt
                });

        public Task<ClientRecord> CreateAsync(ClientCreateRequest request, CancellationToken ct = default)
            => Task.FromResult(client ?? new ClientRecord { Id = Guid.NewGuid(), FullName = request.FullName });

        public Task<ClientRecord> UpdateAsync(Guid id, ClientUpdateRequest request, CancellationToken ct = default)
            => Task.FromResult(client ?? new ClientRecord { Id = id, FullName = request.FullName });

        public Task DeleteAsync(Guid id, CancellationToken ct = default) => Task.CompletedTask;

        public Task<ClientRecord?> FindByIdentifierAsync(string type, string value, CancellationToken ct = default)
            => Task.FromResult(
                client is not null &&
                client.Identifiers.Any(i => i.Type == type && i.Value == value)
                    ? client
                    : null);

        public Task EnsureIdentifierAsync(Guid clientId, string type, string value, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task LinkReportAsync(Guid moduleReportId, LinkReportClientRequest request, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task ChangeReportClientAsync(Guid moduleReportId, ChangeReportClientRequest request, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeTaxReportStore : ITaxReportStore
    {
        public TaxReportSummary? Active { get; set; }
        public Guid NextSaveId { get; set; } = Guid.NewGuid();
        public int SaveCalls { get; private set; }

        public Task<TaxReportSummary?> FindActiveAsync(Guid clientId, int taxYear, string reportType, CancellationToken ct = default)
            => Task.FromResult(Active);

        public Task<TaxReportSummary?> FindActiveByAgreementKeyAsync(string agreementKey, int taxYear, string reportType, CancellationToken ct = default)
            => Task.FromResult<TaxReportSummary?>(null);

        public Task<TaxReportSnapshot?> GetAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult<TaxReportSnapshot?>(null);

        public Task<IReadOnlyList<TaxReportSummary>> ListByClientAsync(Guid clientId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<TaxReportSummary>>([]);

        public Task<IReadOnlyList<TaxReportSummary>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<TaxReportSummary>>([]);

        public Task DeleteAsync(Guid reportId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<(TaxReportSnapshot? Saved, TaxReportConflict? Conflict)> SaveAsync(TaxReportSaveRequest request, CancellationToken ct = default)
        {
            SaveCalls++;
            var snapshot = new TaxReportSnapshot
            {
                Summary = new TaxReportSummary
                {
                    Id = NextSaveId,
                    ClientId = request.ClientId,
                    TaxYear = request.TaxYear,
                    PeriodFrom = request.PeriodFrom,
                    PeriodTo = request.PeriodTo,
                    ReportType = request.ReportType,
                    SourceFileName = request.SourceFileName,
                    Agreement = request.Agreement,
                    Status = request.Status,
                    CreatedAt = DateTimeOffset.UtcNow
                }
            };
            return Task.FromResult<(TaxReportSnapshot?, TaxReportConflict?)>((snapshot, null));
        }

        public Task SetClientAsync(Guid reportId, Guid? clientId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task ClearClientAsync(Guid clientId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task UpdateSnapshotAsync(Guid reportId, TaxCalculationResult calculation, IReadOnlyList<ManualAdjustment> manualExpenses, string? sessionId, string? status = null, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeOpenLots : IOpenPositionStore
    {
        public Task<IReadOnlyList<OpenPositionLotRecord>> GetOpenLotsAsync(Guid clientId, IEnumerable<string>? instrumentKeys = null, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<OpenPositionLotRecord>>([]);

        public Task ReplaceOpenLotsFromReportAsync(Guid sourceReportId, int taxYear, IReadOnlyList<OpenPositionLotWrite> remainingLots, IReadOnlyDictionary<Guid, decimal> consumedByLotId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task RestoreConsumptionsAsync(IReadOnlyDictionary<Guid, decimal> consumedByLotId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task SoftDeleteByReportAsync(Guid sourceReportId, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeCatalogWriter : IReportCatalogWriter
    {
        public List<ReportCatalogUpsert> Upserts { get; } = [];
        public Task UpsertAsync(ReportCatalogUpsert entry, CancellationToken ct = default)
        {
            Upserts.Add(entry);
            return Task.CompletedTask;
        }

        public Task SoftDeleteByModuleReportAsync(string reportTypeId, Guid moduleReportId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task SetClientAsync(string reportTypeId, Guid moduleReportId, Guid? clientId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task ClearClientAsync(Guid clientId, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeSessionStore : IReportSessionStore
    {
        public List<ReportSession> Saved { get; } = [];
        public void Save(ReportSession session) => Saved.Add(session);
        public ReportSession? Get(string sessionId) => Saved.FirstOrDefault(s => s.SessionId == sessionId);
        public void Remove(string sessionId) => Saved.RemoveAll(s => s.SessionId == sessionId);
    }

    private sealed class FakeFx : IFxRateService
    {
        public Task EnsureRatesAsync(IEnumerable<(string Currency, DateOnly Date)> requests, CancellationToken ct = default)
            => Task.CompletedTask;
        public decimal? GetRate(string currency, DateOnly date) => 100m;
        public Task SyncMissingAsync(DateOnly from, DateOnly to, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeExcel : IExplanationExcelExporter
    {
        public byte[] Export(TaxCalculationResult result, string? inn = null) => [];
    }

    private sealed class FakeDeclaration : IDeclarationDeExporter
    {
        public DeclarationExportResult Export(TaxCalculationResult result, DeclarationExportOptions? options = null)
            => new() { FileName = "x.de4", Content = [] };
    }
}
