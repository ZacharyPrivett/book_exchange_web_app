using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookExchange.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTradeLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Old CompletedAt meant "marked exchanged", and old ReturnedAt meant "ready to return".
            // Renaming keeps any existing values. The new CompletedAt columns are added after the renames.
            migrationBuilder.RenameColumn(
                name: "RequesterCompletedAt",
                table: "Trades",
                newName: "RequesterExchangedAt");

            migrationBuilder.RenameColumn(
                name: "OwnerCompletedAt",
                table: "Trades",
                newName: "OwnerExchangedAt");

            migrationBuilder.RenameColumn(
                name: "RequesterReturnedAt",
                table: "Trades",
                newName: "RequesterReadyToReturnAt");

            migrationBuilder.RenameColumn(
                name: "OwnerReturnedAt",
                table: "Trades",
                newName: "OwnerReadyToReturnAt");

            migrationBuilder.AddColumn<DateTime>(
                name: "RequesterAcceptedAt",
                table: "Trades",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnerAcceptedAt",
                table: "Trades",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RequesterCompletedAt",
                table: "Trades",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnerCompletedAt",
                table: "Trades",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OwnerCompletedAt",
                table: "Trades");

            migrationBuilder.DropColumn(
                name: "RequesterCompletedAt",
                table: "Trades");

            migrationBuilder.DropColumn(
                name: "OwnerAcceptedAt",
                table: "Trades");

            migrationBuilder.DropColumn(
                name: "RequesterAcceptedAt",
                table: "Trades");

            migrationBuilder.RenameColumn(
                name: "OwnerReadyToReturnAt",
                table: "Trades",
                newName: "OwnerReturnedAt");

            migrationBuilder.RenameColumn(
                name: "RequesterReadyToReturnAt",
                table: "Trades",
                newName: "RequesterReturnedAt");

            migrationBuilder.RenameColumn(
                name: "OwnerExchangedAt",
                table: "Trades",
                newName: "OwnerCompletedAt");

            migrationBuilder.RenameColumn(
                name: "RequesterExchangedAt",
                table: "Trades",
                newName: "RequesterCompletedAt");
        }
    }
}

