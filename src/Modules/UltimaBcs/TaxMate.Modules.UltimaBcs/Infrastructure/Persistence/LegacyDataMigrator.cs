using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;

/// <summary>
/// Однократный перенос данных из старой схемы <c>app</c> (monolith) в схему <c>ultima_bcs</c>.
/// Выполняется только если legacy-таблицы существуют, а целевые таблицы пусты.
/// </summary>
public static class LegacyDataMigrator
{
    private const string CopyReportsSql = """
        INSERT INTO ultima_bcs.tax_reports (
            id, client_id, tax_year, period_from, period_to, report_type, source_file_name,
            broker_name, agreement, status, calculation_json, manual_expenses_json, document_json,
            session_id, created_at, created_by_id, updated_at, updated_by_id, deleted_at, deleted_by_id)
        SELECT
            id, client_id, tax_year, period_from, period_to, report_type, source_file_name,
            broker_name, agreement, status, calculation_json, manual_expenses_json, document_json,
            session_id, created_at, created_by_id, updated_at, updated_by_id, deleted_at, deleted_by_id
        FROM app.tax_reports
        ON CONFLICT (id) DO NOTHING
        """;

    private const string CopyLotsSql = """
        INSERT INTO ultima_bcs.open_position_lots (
            id, client_id, origin_tax_year, instrument_key, ticker, asset_kind,
            quantity_remaining, quantity_original, purchase_date, currency,
            purchase_cost_fx, purchase_cost_rub, commission_fx, commission_rub,
            tax_code_hint, venue, source_report_id,
            created_at, created_by_id, updated_at, updated_by_id, deleted_at, deleted_by_id)
        SELECT
            id, client_id, origin_tax_year, instrument_key, ticker, asset_kind,
            quantity_remaining, quantity_original, purchase_date, currency,
            purchase_cost_fx, purchase_cost_rub, commission_fx, commission_rub,
            tax_code_hint, venue, source_report_id,
            created_at, created_by_id, updated_at, updated_by_id, deleted_at, deleted_by_id
        FROM app.open_position_lots
        ON CONFLICT (id) DO NOTHING
        """;

    /// <summary>
    /// Копирует данные. Возвращает количество перенесённых (reports, lots); (0, 0) — если переносить нечего.
    /// </summary>
    public static async Task<(int Reports, int Lots)> RunAsync(UltimaBcsDbContext db, CancellationToken ct = default)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var openedHere = false;
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
            openedHere = true;
        }

        try
        {
            if (!await TableExistsAsync(connection, "app.tax_reports", ct))
                return (0, 0);

            if (!await IsEmptyAsync(connection, "ultima_bcs.tax_reports", ct)
                || !await IsEmptyAsync(connection, "ultima_bcs.open_position_lots", ct))
                return (0, 0);

            await using var tx = await connection.BeginTransactionAsync(ct);

            var reports = await ExecuteAsync(connection, tx, CopyReportsSql, ct);

            var lots = 0;
            if (await TableExistsAsync(connection, "app.open_position_lots", ct, tx))
                lots = await ExecuteAsync(connection, tx, CopyLotsSql, ct);

            await tx.CommitAsync(ct);
            return (reports, lots);
        }
        finally
        {
            if (openedHere)
                await connection.CloseAsync();
        }
    }

    private static async Task<bool> TableExistsAsync(
        NpgsqlConnection connection,
        string qualifiedName,
        CancellationToken ct,
        NpgsqlTransaction? tx = null)
    {
        await using var cmd = new NpgsqlCommand("SELECT to_regclass(@name) IS NOT NULL", connection, tx);
        cmd.Parameters.AddWithValue("name", qualifiedName);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    private static async Task<bool> IsEmptyAsync(NpgsqlConnection connection, string qualifiedName, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"SELECT NOT EXISTS (SELECT 1 FROM {qualifiedName})", connection);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    private static async Task<int> ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction tx,
        string sql,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, connection, tx);
        return await cmd.ExecuteNonQueryAsync(ct);
    }
}
