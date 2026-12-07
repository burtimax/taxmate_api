using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Infrastructure.Db.App.Migrations
{
    /// <inheritdoc />
    public partial class InitTaxMateDb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "app");

            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.CreateTable(
                name: "roles",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    concurrency_stamp = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    email_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: true),
                    security_stamp = table.Column<string>(type: "text", nullable: true),
                    concurrency_stamp = table.Column<string>(type: "text", nullable: true),
                    phone_number = table.Column<string>(type: "text", nullable: true),
                    phone_number_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    two_factor_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    lockout_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lockout_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    access_failed_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "role_claims",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_type = table.Column<string>(type: "text", nullable: true),
                    claim_value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_claims", x => x.id);
                    table.ForeignKey(
                        name: "fk_role_claims_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "identity",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "clients",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "ИД сущности."),
                    full_name = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false, comment: "ФИО клиента."),
                    inn = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, comment: "ИНН."),
                    agreement_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true, comment: "Номер договора / соглашения."),
                    phone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, comment: "Телефон."),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, comment: "Email."),
                    notes = table.Column<string>(type: "text", nullable: true, comment: "Заметки."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "Когда сущность была создана."),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто создал сущность."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была в последний раз обновлена."),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто обновил сущность."),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была удалена."),
                    deleted_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто удалил сущность.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clients", x => x.id);
                    table.ForeignKey(
                        name: "fk_clients_users_created_by_id",
                        column: x => x.created_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_clients_users_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_clients_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "user_claims",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_type = table.Column<string>(type: "text", nullable: true),
                    claim_value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_claims", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_claims_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_logins",
                schema: "identity",
                columns: table => new
                {
                    login_provider = table.Column<string>(type: "text", nullable: false),
                    provider_key = table.Column<string>(type: "text", nullable: false),
                    provider_display_name = table.Column<string>(type: "text", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_logins", x => new { x.login_provider, x.provider_key });
                    table.ForeignKey(
                        name: "fk_user_logins_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_roles",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_roles", x => new { x.user_id, x.role_id });
                    table.ForeignKey(
                        name: "fk_user_roles_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "identity",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_roles_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_tokens",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    login_provider = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_tokens", x => new { x.user_id, x.login_provider, x.name });
                    table.ForeignKey(
                        name: "fk_user_tokens_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tax_reports",
                schema: "app",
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
                    table.ForeignKey(
                        name: "fk_tax_reports_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "app",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tax_reports_users_created_by_id",
                        column: x => x.created_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_tax_reports_users_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_tax_reports_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "open_position_lots",
                schema: "app",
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
                        name: "fk_open_position_lots_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "app",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_open_position_lots_tax_reports_source_report_id",
                        column: x => x.source_report_id,
                        principalSchema: "app",
                        principalTable: "tax_reports",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_open_position_lots_users_created_by_id",
                        column: x => x.created_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_open_position_lots_users_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_open_position_lots_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_clients_agreement_number",
                schema: "app",
                table: "clients",
                column: "agreement_number",
                unique: true,
                filter: "deleted_at IS NULL AND agreement_number IS NOT NULL AND agreement_number <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_clients_created_by_id",
                schema: "app",
                table: "clients",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_clients_deleted_by_id",
                schema: "app",
                table: "clients",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_clients_full_name",
                schema: "app",
                table: "clients",
                column: "full_name");

            migrationBuilder.CreateIndex(
                name: "ix_clients_inn",
                schema: "app",
                table: "clients",
                column: "inn",
                unique: true,
                filter: "deleted_at IS NULL AND inn IS NOT NULL AND inn <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_clients_phone",
                schema: "app",
                table: "clients",
                column: "phone",
                filter: "deleted_at IS NULL AND phone IS NOT NULL AND phone <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_clients_updated_by_id",
                schema: "app",
                table: "clients",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_open_lots_client_instrument",
                schema: "app",
                table: "open_position_lots",
                columns: new[] { "client_id", "instrument_key" },
                filter: "deleted_at IS NULL AND quantity_remaining > 0");

            migrationBuilder.CreateIndex(
                name: "ix_open_position_lots_created_by_id",
                schema: "app",
                table: "open_position_lots",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_open_position_lots_deleted_by_id",
                schema: "app",
                table: "open_position_lots",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_open_position_lots_source_report_id",
                schema: "app",
                table: "open_position_lots",
                column: "source_report_id");

            migrationBuilder.CreateIndex(
                name: "ix_open_position_lots_updated_by_id",
                schema: "app",
                table: "open_position_lots",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_role_claims_role_id",
                schema: "identity",
                table: "role_claims",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "role_name_index",
                schema: "identity",
                table: "roles",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tax_reports_client_year_type",
                schema: "app",
                table: "tax_reports",
                columns: new[] { "client_id", "tax_year", "report_type" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_tax_reports_created_by_id",
                schema: "app",
                table: "tax_reports",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_tax_reports_deleted_by_id",
                schema: "app",
                table: "tax_reports",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_tax_reports_updated_by_id",
                schema: "app",
                table: "tax_reports",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_claims_user_id",
                schema: "identity",
                table: "user_claims",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_logins_user_id",
                schema: "identity",
                table: "user_logins",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_roles_role_id",
                schema: "identity",
                table: "user_roles",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_normalized_email",
                schema: "identity",
                table: "users",
                column: "normalized_email",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "user_name_index",
                schema: "identity",
                table: "users",
                column: "normalized_user_name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "open_position_lots",
                schema: "app");

            migrationBuilder.DropTable(
                name: "role_claims",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_claims",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_logins",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_roles",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_tokens",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "tax_reports",
                schema: "app");

            migrationBuilder.DropTable(
                name: "roles",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "clients",
                schema: "app");

            migrationBuilder.DropTable(
                name: "users",
                schema: "identity");
        }
    }
}
