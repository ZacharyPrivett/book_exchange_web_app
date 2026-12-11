using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookExchange.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTradeClosedReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClosedReason",
                table: "Trades",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClosedReason",
                table: "Trades");
        }
    }
}
