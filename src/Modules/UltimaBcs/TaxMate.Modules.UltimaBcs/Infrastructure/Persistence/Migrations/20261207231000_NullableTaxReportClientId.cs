using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NullableTaxReportClientId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "client_id",
                schema: "ultima_bcs",
                table: "tax_reports",
                type: "uuid",
                nullable: true,
                comment: "Клиент (без FK на Platform). Null — отчёт ещё не привязан.",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldComment: "Клиент.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "client_id",
                schema: "ultima_bcs",
                table: "tax_reports",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                comment: "Клиент.",
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true,
                oldComment: "Клиент (без FK на Platform). Null — отчёт ещё не привязан.");
        }
    }
}
