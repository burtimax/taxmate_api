using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.Platform.Infrastructure.Persistence;
using TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;
using Xunit;

namespace TaxMate.Modules.Platform.Tests;

public class ReportCatalogStoreTests
{
    private const string ReportType = "ultima-bcs";

    private static PlatformDbContext CreateDb(string name, Guid? userId = null)
    {
        var currentUser = new FakeCurrentUser(userId);

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase(name)
            .AddInterceptors(new SetByUserIdInterceptor(currentUser))
            .Options;
        return new PlatformDbContext(options);
    }

    [Fact]
    public async Task Upsert_SameModuleReport_IsIdempotentAndUpdatesFields()
    {
        var dbName = Guid.NewGuid().ToString();
        var clientId = Guid.NewGuid();
        var moduleReportId = Guid.NewGuid();

        await using var db = CreateDb(dbName);
        var store = new ReportCatalogStore(db);

        var request = new ReportCatalogUpsert
        {
            ClientId = clientId,
            ReportTypeId = ReportType,
            ModuleReportId = moduleReportId,
            TaxYear = 2024,
            Title = "Первый",
            Status = "Draft",
            SourceFileName = "report.pdf"
        };

        await store.UpsertAsync(request);
        await store.UpsertAsync(request);

        (await db.ReportCatalogEntries.CountAsync()).Should().Be(1);

        request.Title = "Обновлённый";
        request.Status = "Ready";
        await store.UpsertAsync(request);

        var all = await store.ListAsync();
        all.Should().ContainSingle();
        all[0].Title.Should().Be("Обновлённый");
        all[0].Status.Should().Be("Ready");
        all[0].TaxYear.Should().Be(2024);
        all[0].ClientId.Should().Be(clientId);
        all[0].Id.Should().NotBe(Guid.Empty);
        all[0].CreatedAt.Should().NotBe(default);
    }

    [Fact]
    public async Task Upsert_DifferentModuleReports_CreatesSeparateEntries()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString());
        var store = new ReportCatalogStore(db);
        var clientId = Guid.NewGuid();

        await store.UpsertAsync(new ReportCatalogUpsert
            { ClientId = clientId, ReportTypeId = ReportType, ModuleReportId = Guid.NewGuid() });
        await store.UpsertAsync(new ReportCatalogUpsert
            { ClientId = clientId, ReportTypeId = ReportType, ModuleReportId = Guid.NewGuid() });
        await store.UpsertAsync(new ReportCatalogUpsert
            { ClientId = Guid.NewGuid(), ReportTypeId = ReportType, ModuleReportId = Guid.NewGuid() });

        (await store.ListAsync()).Should().HaveCount(3);
        (await store.ListByClientAsync(clientId)).Should().HaveCount(2);
    }

    [Fact]
    public async Task List_IncludesClientName()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString());
        var clientId = Guid.NewGuid();
        db.Clients.Add(new ClientEntity { Id = clientId, FullName = "Иванов Иван" });
        await db.SaveChangesAsync();

        var store = new ReportCatalogStore(db);
        var moduleReportId = Guid.NewGuid();
        await store.UpsertAsync(new ReportCatalogUpsert
            { ClientId = clientId, ReportTypeId = ReportType, ModuleReportId = moduleReportId });

        var entry = await store.GetByModuleReportAsync(ReportType, moduleReportId);
        entry.Should().NotBeNull();
        entry!.ClientName.Should().Be("Иванов Иван");
    }

    [Fact]
    public async Task SoftDelete_HidesEntry_AndUpsertCreatesNewOne()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString(), Guid.NewGuid());
        var store = new ReportCatalogStore(db);
        var moduleReportId = Guid.NewGuid();
        var request = new ReportCatalogUpsert
            { ClientId = Guid.NewGuid(), ReportTypeId = ReportType, ModuleReportId = moduleReportId };

        await store.UpsertAsync(request);
        await store.SoftDeleteByModuleReportAsync(ReportType, moduleReportId);

        (await store.GetByModuleReportAsync(ReportType, moduleReportId)).Should().BeNull();
        (await db.ReportCatalogEntries.IgnoreQueryFilters().CountAsync()).Should().Be(1);
        (await db.ReportCatalogEntries.IgnoreQueryFilters().SingleAsync()).DeletedAt.Should().NotBeNull();

        await store.UpsertAsync(request);
        (await store.ListAsync()).Should().ContainSingle();
    }

    private sealed class FakeCurrentUser(Guid? userId) : ICurrentUserAccessor
    {
        public Guid? GetCurrentUserId() => userId;
    }
}
