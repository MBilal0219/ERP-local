using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DriverName",
                table: "Purchases",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GatePassNo",
                table: "Purchases",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Transporter",
                table: "Purchases",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReturnOfLineId",
                table: "PurchaseLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseLines_TenantId_ReturnOfLineId",
                table: "PurchaseLines",
                columns: new[] { "TenantId", "ReturnOfLineId" });

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseLines_PurchaseLines_TenantId_ReturnOfLineId",
                table: "PurchaseLines",
                columns: new[] { "TenantId", "ReturnOfLineId" },
                principalTable: "PurchaseLines",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseLines_PurchaseLines_TenantId_ReturnOfLineId",
                table: "PurchaseLines");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseLines_TenantId_ReturnOfLineId",
                table: "PurchaseLines");

            migrationBuilder.DropColumn(
                name: "DriverName",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "GatePassNo",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "Transporter",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "ReturnOfLineId",
                table: "PurchaseLines");
        }
    }
}
