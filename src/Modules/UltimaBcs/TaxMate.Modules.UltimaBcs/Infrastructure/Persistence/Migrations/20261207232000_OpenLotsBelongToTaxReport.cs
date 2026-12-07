using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OpenLotsBelongToTaxReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_open_position_lots_tax_reports_source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots");

            migrationBuilder.DropIndex(
                name: "ix_open_lots_client_instrument",
                schema: "ultima_bcs",
                table: "open_position_lots");

            migrationBuilder.DropIndex(
                name: "ix_open_position_lots_source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots");

            // Лоты без отчёта-источника нельзя сделать NOT NULL — удаляем.
            migrationBuilder.Sql("""
                DELETE FROM ultima_bcs.open_position_lots
                WHERE source_report_id IS NULL;
                """);

            migrationBuilder.DropColumn(
                name: "client_id",
                schema: "ultima_bcs",
                table: "open_position_lots");

            migrationBuilder.AlterColumn<Guid>(
                name: "source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots",
                type: "uuid",
                nullable: false,
                comment: "Отчёт-источник.",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true,
                oldComment: "Отчёт-источник.");

            migrationBuilder.CreateIndex(
                name: "ix_open_lots_report_instrument",
                schema: "ultima_bcs",
                table: "open_position_lots",
                columns: new[] { "source_report_id", "instrument_key" },
                filter: "deleted_at IS NULL AND quantity_remaining > 0");

            migrationBuilder.AddForeignKey(
                name: "fk_open_position_lots_tax_reports_source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots",
                column: "source_report_id",
                principalSchema: "ultima_bcs",
                principalTable: "tax_reports",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_open_position_lots_tax_reports_source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots");

            migrationBuilder.DropIndex(
                name: "ix_open_lots_report_instrument",
                schema: "ultima_bcs",
                table: "open_position_lots");

            migrationBuilder.AlterColumn<Guid>(
                name: "source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots",
                type: "uuid",
                nullable: true,
                comment: "Отчёт-источник.",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldComment: "Отчёт-источник.");

            migrationBuilder.AddColumn<Guid>(
                name: "client_id",
                schema: "ultima_bcs",
                table: "open_position_lots",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                comment: "Клиент.");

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

            migrationBuilder.AddForeignKey(
                name: "fk_open_position_lots_tax_reports_source_report_id",
                schema: "ultima_bcs",
                table: "open_position_lots",
                column: "source_report_id",
                principalSchema: "ultima_bcs",
                principalTable: "tax_reports",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
