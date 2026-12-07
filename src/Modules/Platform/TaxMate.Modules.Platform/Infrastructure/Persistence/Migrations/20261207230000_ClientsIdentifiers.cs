using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxMate.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClientsIdentifiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_clients_agreement_number",
                schema: "app",
                table: "clients");

            migrationBuilder.DropIndex(
                name: "ix_clients_inn",
                schema: "app",
                table: "clients");

            migrationBuilder.DropIndex(
                name: "ix_clients_phone",
                schema: "app",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "agreement_number",
                schema: "app",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "app",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "inn",
                schema: "app",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "notes",
                schema: "app",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "phone",
                schema: "app",
                table: "clients");

            migrationBuilder.AlterColumn<Guid>(
                name: "client_id",
                schema: "app",
                table: "report_catalog",
                type: "uuid",
                nullable: true,
                comment: "Клиент (ссылка на app.clients без FK). Null — отчёт ещё не привязан.",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldComment: "Клиент (ссылка на app.clients без FK).");

            migrationBuilder.AddColumn<string>(
                name: "description",
                schema: "app",
                table: "clients",
                type: "text",
                nullable: true,
                comment: "Описание / заметки о клиенте.");

            migrationBuilder.CreateTable(
                name: "client_identifiers",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "ИД сущности."),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "Клиент."),
                    type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, comment: "Тип идентификатора: agreement_number, inn, account_id, external_id, …"),
                    value = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, comment: "Значение идентификатора."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "Когда сущность была создана."),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто создал сущность."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была в последний раз обновлена."),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто обновил сущность."),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Когда сущность была удалена."),
                    deleted_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Кто удалил сущность.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_identifiers", x => x.id);
                    table.ForeignKey(
                        name: "fk_client_identifiers_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "app",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_client_identifiers_client_id",
                schema: "app",
                table: "client_identifiers",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_identifiers_type_value",
                schema: "app",
                table: "client_identifiers",
                columns: new[] { "type", "value" },
                unique: true,
                filter: "deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_identifiers",
                schema: "app");

            migrationBuilder.DropColumn(
                name: "description",
                schema: "app",
                table: "clients");

            migrationBuilder.AlterColumn<Guid>(
                name: "client_id",
                schema: "app",
                table: "report_catalog",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                comment: "Клиент (ссылка на app.clients без FK).",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true,
                oldComment: "Клиент (ссылка на app.clients без FK). Null — отчёт ещё не привязан.");

            migrationBuilder.AddColumn<string>(
                name: "agreement_number",
                schema: "app",
                table: "clients",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true,
                comment: "Номер договора / соглашения.");

            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "app",
                table: "clients",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                comment: "Email.");

            migrationBuilder.AddColumn<string>(
                name: "inn",
                schema: "app",
                table: "clients",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                comment: "ИНН.");

            migrationBuilder.AddColumn<string>(
                name: "notes",
                schema: "app",
                table: "clients",
                type: "text",
                nullable: true,
                comment: "Заметки.");

            migrationBuilder.AddColumn<string>(
                name: "phone",
                schema: "app",
                table: "clients",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                comment: "Телефон.");

            migrationBuilder.CreateIndex(
                name: "ix_clients_agreement_number",
                schema: "app",
                table: "clients",
                column: "agreement_number",
                unique: true,
                filter: "deleted_at IS NULL AND agreement_number IS NOT NULL AND agreement_number <> ''");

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
        }
    }
}
