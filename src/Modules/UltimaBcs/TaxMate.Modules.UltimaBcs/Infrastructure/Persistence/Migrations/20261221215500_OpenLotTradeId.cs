using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OpenLotTradeId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "trade_id",
                schema: "ultima_bcs",
                table: "open_position_lots",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                comment: "Trade ID покупки / открытия позиции.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "trade_id",
                schema: "ultima_bcs",
                table: "open_position_lots");
        }
    }
}
