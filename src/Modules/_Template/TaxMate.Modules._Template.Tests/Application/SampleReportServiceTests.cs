using FluentAssertions;
using TaxMate.Core.Abstractions;
using TaxMate.Modules._Template.Application;
using TaxMate.Modules._Template.Infrastructure;
using Xunit;

namespace TaxMate.Modules._Template.Tests.Application;

public class SampleReportServiceTests
{
    [Fact]
    public void Constructor_WhenDependenciesProvided_CreatesService()
    {
        var service = new SampleReportService(
            new SampleReportParser(),
            new FakeClientStore(),
            new FakeReportCatalogWriter());

        service.Should().NotBeNull();
    }

    // TODO: добавьте тесты оркестрации (ParseAsync, RegisterInCatalogAsync) по мере реализации модуля.

    private sealed class FakeClientStore : IClientStore
    {
        public Task<IReadOnlyList<ClientRecord>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<ClientRecord>>(Array.Empty<ClientRecord>());

        public Task<ClientDetailRecord?> GetAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult<ClientDetailRecord?>(null);

        public Task<ClientRecord> CreateAsync(ClientCreateRequest request, CancellationToken ct = default)
            => Task.FromResult(new ClientRecord { Id = Guid.NewGuid(), FullName = request.FullName });

        public Task<ClientRecord> UpdateAsync(Guid id, ClientUpdateRequest request, CancellationToken ct = default)
            => Task.FromResult(new ClientRecord { Id = id, FullName = request.FullName });

        public Task DeleteAsync(Guid id, CancellationToken ct = default) => Task.CompletedTask;

        public Task<ClientRecord?> FindByIdentifierAsync(string type, string value, CancellationToken ct = default)
            => Task.FromResult<ClientRecord?>(null);

        public Task EnsureIdentifierAsync(Guid clientId, string type, string value, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task LinkReportAsync(Guid moduleReportId, LinkReportClientRequest request, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task ChangeReportClientAsync(Guid moduleReportId, ChangeReportClientRequest request, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeReportCatalogWriter : IReportCatalogWriter
    {
        public Task UpsertAsync(ReportCatalogUpsert entry, CancellationToken ct = default) => Task.CompletedTask;

        public Task SoftDeleteByModuleReportAsync(string reportTypeId, Guid moduleReportId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task SetClientAsync(string reportTypeId, Guid moduleReportId, Guid? clientId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task ClearClientAsync(Guid clientId, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
