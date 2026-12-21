using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;
using Xunit;

namespace TaxMate.Modules.UltimaBcs.Tests;

public class UltimaBcsPersistenceModelTests
{
    private static UltimaBcsDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<UltimaBcsDbContext>()
            .UseNpgsql("Host=localhost;Database=unused", npgsql =>
                npgsql.MigrationsHistoryTable(UltimaBcsDbContext.MigrationsHistoryTable, UltimaBcsDbContext.Schema))
            .Options;
        return new UltimaBcsDbContext(options);
    }

    [Fact]
    public void Migrations_ContainInitUltimaBcs()
    {
        using var db = CreateContext();

        db.Database.GetMigrations().Should().Equal(
            "20261207220000_InitUltimaBcs",
            "20261207231000_NullableTaxReportClientId",
            "20261207232000_OpenLotsBelongToTaxReport",
            "20261212090440_WidenOpenLotTicker",
            "20261221215500_OpenLotTradeId");
    }

    [Fact]
    public void Model_MatchesMigrationSnapshot()
    {
        using var db = CreateContext();

        db.Database.HasPendingModelChanges().Should().BeFalse(
            "ручная миграция и снимок модели должны соответствовать UltimaBcsDbContext");
    }

    [Fact]
    public void Model_UsesModuleSchemaAndTables()
    {
        using var db = CreateContext();

        db.Model.FindEntityType(typeof(Infrastructure.Persistence.Entities.TaxReportEntity))!
            .GetSchemaQualifiedTableName().Should().Be("ultima_bcs.tax_reports");
        db.Model.FindEntityType(typeof(Infrastructure.Persistence.Entities.OpenPositionLotEntity))!
            .GetSchemaQualifiedTableName().Should().Be("ultima_bcs.open_position_lots");
    }
}
