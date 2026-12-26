using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BatchMfgExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "MfgDate",
                table: "StockBatches",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Expiry",
                table: "PurchaseLines",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "MfgDate",
                table: "PurchaseLines",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MfgDate",
                table: "StockBatches");

            migrationBuilder.DropColumn(
                name: "Expiry",
                table: "PurchaseLines");

            migrationBuilder.DropColumn(
                name: "MfgDate",
                table: "PurchaseLines");
        }
    }
}
