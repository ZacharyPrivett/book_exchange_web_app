using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookExchange.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLibraryOwnsCopy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "OwnsCopy",
                table: "LibraryEntries",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OwnsCopy",
                table: "LibraryEntries");
        }
    }
}
