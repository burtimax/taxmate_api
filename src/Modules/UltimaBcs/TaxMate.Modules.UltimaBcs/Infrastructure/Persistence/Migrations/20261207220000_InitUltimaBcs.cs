using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(UltimaBcsDbContext))]
    [Migration("20261207220000_InitUltimaBcs")]
    public partial class InitUltimaBcs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ultima_bcs");

            migrationBuilder.CreateTable(
                name: "tax_reports",
                schema: "ultima_bcs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "ИД сущности."),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "Клиент."),
                    tax_year = table.Column<int>(type: "integer", nullable: false, comment: "Налоговый год."),
                    period_from = table.Column<DateOnly>(type: "date", nullable: false, comment: "Начало периода."),
                    period_to = table.Column<DateOnly>(type: "date", nullable: false, comment: "Конец периода."),
                    report_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, comment: "Тип отчёта (ultima-bcs)."),
                    source_file_name = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true, comment: "Имя исходного PDF."),
                    broker_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, comment: "Брокер."),
                    agreement = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, comment: "Договор из выписки."),
                    status = table.Column<int>(type: "integer", nullable: false, comment: "Статус отчёта."),
                    calculation_json = table.Column<string>(type: "jsonb", nullable: true, comment: "Последний снимок расчёта (JSON)."),
                    manual_expenses_json = table.Column<string>(type: "jsonb", nullable: true, comment: "Ручные расходы (JSON)."),
                    document_json = table.Column<string>(type: "jsonb", nullable: true, comment: "Распарсенный документ (JSON)."),
                    session_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, comment: "Идентификатор рабочей сессии (кэш)."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "Когда сущность была создана."),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто создал сущность."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была в последний раз обновлена."),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто обновил сущность."),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была удалена."),
                    deleted_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто удалил сущность.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_reports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "open_position_lots",
                schema: "ultima_bcs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "ИД сущности."),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "Клиент."),
                    origin_tax_year = table.Column<int>(type: "integer", nullable: false, comment: "Год происхождения лота."),
                    instrument_key = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "ISIN / ключ инструмента."),
                    ticker = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true, comment: "Тикер / эмитент."),
                    asset_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "Вид актива: share, bond, other."),
                    quantity_remaining = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false, comment: "Остаток количества."),
                    quantity_original = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false, comment: "Исходное количество."),
                    purchase_date = table.Column<DateOnly>(type: "date", nullable: false, comment: "Дата покупки."),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false, comment: "Валюта покупки."),
                    purchase_cost_fx = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false, comment: "Себестоимость покупки в валюте (без комиссии)."),
                    purchase_cost_rub = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true, comment: "Себестоимость покупки в рублях."),
                    commission_fx = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false, comment: "Комиссия покупки в валюте."),
                    commission_rub = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true, comment: "Комиссия покупки в рублях."),
                    tax_code_hint = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true, comment: "Подсказка кода дохода 1530/1531."),
                    venue = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, comment: "Площадка (venue)."),
                    source_report_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Отчёт-источник."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "Когда сущность была создана."),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто создал сущность."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была в последний раз обновлена."),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто обновил сущность."),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была удалена."),
                    deleted_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто удалил сущность.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_open_position_lots", x => x.id);
                    table.ForeignKey(
                        name: "fk_open_position_lots_tax_reports_source_report_id",
                        column: x => x.source_report_id,
                        principalSchema: "ultima_bcs",
                        principalTable: "tax_reports",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_open_lots_client_instrument",
                schema: "ultima_bcs",
                table: "open_position_lots",
                columns: new[] { "client_id", "instrument_key" },
                filter: "deleted_at IS NULL AND quantity_remaining > 0");

            migrationBuilder.CreateIndex(
                name: "ix_open_position_lots_source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots",
                column: "source_report_id");

            migrationBuilder.CreateIndex(
                name: "ix_tax_reports_client_year_type",
                schema: "ultima_bcs",
                table: "tax_reports",
                columns: new[] { "client_id", "tax_year", "report_type" },
                unique: true,
                filter: "deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "open_position_lots",
                schema: "ultima_bcs");

            migrationBuilder.DropTable(
                name: "tax_reports",
                schema: "ultima_bcs");
        }
    }
}
