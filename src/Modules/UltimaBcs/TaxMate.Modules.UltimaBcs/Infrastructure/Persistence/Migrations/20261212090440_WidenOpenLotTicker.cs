using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WidenOpenLotTicker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ticker",
                schema: "ultima_bcs",
                table: "open_position_lots",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true,
                comment: "Тикер / эмитент.",
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128,
                oldNullable: true,
                oldComment: "Тикер / эмитент.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ticker",
                schema: "ultima_bcs",
                table: "open_position_lots",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true,
                comment: "Тикер / эмитент.",
                oldClrType: typeof(string),
                oldType: "character varying(512)",
                oldMaxLength: 512,
                oldNullable: true,
                oldComment: "Тикер / эмитент.");
        }
    }
}
