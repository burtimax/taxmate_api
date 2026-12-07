namespace TaxMate.Modules.Platform.Data;

/// <summary>
/// SQL-константы для чтения СТАРЫХ таблиц app.tax_reports / app.open_position_lots
/// (созданы прежним AppDbContext, Platform их больше не моделирует).
/// Используются при миграции данных в модуль UltimaBcs через raw SQL (Npgsql / Database.SqlQueryRaw).
/// Все запросы учитывают soft-delete (deleted_at IS NULL).
/// </summary>
public static class LegacyReportTables
{
    public const string Schema = "app";
    public const string TaxReportsTable = "tax_reports";
    public const string OpenPositionLotsTable = "open_position_lots";

    public const string TaxReportsFullName = Schema + "." + TaxReportsTable;
    public const string OpenPositionLotsFullName = Schema + "." + OpenPositionLotsTable;

    /// <summary>Значение tax_reports.report_type для отчётов Ultima/BCS.</summary>
    public const string UltimaBcsReportType = "ultima-bcs";

    /// <summary>Проверка существования старой таблицы (to_regclass возвращает NULL, если её нет).</summary>
    public const string TaxReportsExistsSql =
        "SELECT to_regclass('app.tax_reports') IS NOT NULL AS \"Value\"";

    public const string OpenPositionLotsExistsSql =
        "SELECT to_regclass('app.open_position_lots') IS NOT NULL AS \"Value\"";

    /// <summary>
    /// Отчёты (без soft-deleted). status: 0 = Draft, 1 = Ready, 2 = Exported.
    /// calculation_json / manual_expenses_json / document_json — jsonb, читать как text.
    /// </summary>
    public const string SelectTaxReports = """
        SELECT
            id,
            client_id,
            tax_year,
            period_from,
            period_to,
            report_type,
            source_file_name,
            broker_name,
            agreement,
            status,
            calculation_json::text    AS calculation_json,
            manual_expenses_json::text AS manual_expenses_json,
            document_json::text        AS document_json,
            session_id,
            created_at,
            created_by_id,
            updated_at,
            updated_by_id
        FROM app.tax_reports
        WHERE deleted_at IS NULL
        """;

    /// <summary>Отчёты только заданного типа; параметр {0} / @reportType подставляет вызывающий код.</summary>
    public const string SelectTaxReportsByType = SelectTaxReports + """

          AND report_type = @reportType
        """;

    /// <summary>Открытые лоты (без soft-deleted). Владение — через source_report_id → tax_reports.</summary>
    public const string SelectOpenPositionLots = """
        SELECT
            id,
            origin_tax_year,
            instrument_key,
            ticker,
            asset_kind,
            quantity_remaining,
            quantity_original,
            purchase_date,
            currency,
            purchase_cost_fx,
            purchase_cost_rub,
            commission_fx,
            commission_rub,
            tax_code_hint,
            venue,
            source_report_id,
            created_at,
            created_by_id,
            updated_at,
            updated_by_id
        FROM app.open_position_lots
        WHERE deleted_at IS NULL
        """;

    /// <summary>
    /// Идемпотентное наполнение каталога из старых отчётов: module_report_id = tax_reports.id.
    /// Повторный запуск не создаёт дубликатов (partial unique index по report_type_id + module_report_id).
    /// </summary>
    public const string BackfillReportCatalog = """
        INSERT INTO app.report_catalog (
            id, client_id, report_type_id, module_report_id, tax_year,
            period_from, period_to, title, status, source_file_name, agreement,
            created_at, created_by_id, updated_at, updated_by_id)
        SELECT
            t.id,
            t.client_id,
            t.report_type,
            t.id,
            t.tax_year,
            t.period_from,
            t.period_to,
            NULL,
            CASE t.status WHEN 1 THEN 'Ready' WHEN 2 THEN 'Exported' ELSE 'Draft' END,
            t.source_file_name,
            t.agreement,
            t.created_at,
            t.created_by_id,
            t.updated_at,
            t.updated_by_id
        FROM app.tax_reports t
        WHERE t.deleted_at IS NULL
        ON CONFLICT (report_type_id, module_report_id) WHERE deleted_at IS NULL DO NOTHING
        """;
}
