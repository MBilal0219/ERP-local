using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SalesReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SaleInvoices_Money",
                table: "SaleInvoices");

            migrationBuilder.AddColumn<bool>(
                name: "ReturnWithoutInvoice",
                table: "SalesSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsReturn",
                table: "SaleLines",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "ReturnOfLineId",
                table: "SaleLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "SaleInvoices",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_TenantId_ReturnOfLineId",
                table: "SaleLines",
                columns: new[] { "TenantId", "ReturnOfLineId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaleInvoices_Money",
                table: "SaleInvoices",
                sql: "[Discount] >= 0 AND [Freight] >= 0 AND (([Total] >= 0 AND [ReceivedAmount] >= 0 AND [ReceivedAmount] <= [Total]) OR ([Total] < 0 AND [ReceivedAmount] <= 0 AND [ReceivedAmount] >= [Total]))");

            migrationBuilder.AddForeignKey(
                name: "FK_SaleLines_SaleLines_TenantId_ReturnOfLineId",
                table: "SaleLines",
                columns: new[] { "TenantId", "ReturnOfLineId" },
                principalTable: "SaleLines",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SaleLines_SaleLines_TenantId_ReturnOfLineId",
                table: "SaleLines");

            migrationBuilder.DropIndex(
                name: "IX_SaleLines_TenantId_ReturnOfLineId",
                table: "SaleLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SaleInvoices_Money",
                table: "SaleInvoices");

            migrationBuilder.DropColumn(
                name: "ReturnWithoutInvoice",
                table: "SalesSettings");

            migrationBuilder.DropColumn(
                name: "IsReturn",
                table: "SaleLines");

            migrationBuilder.DropColumn(
                name: "ReturnOfLineId",
                table: "SaleLines");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "SaleInvoices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaleInvoices_Money",
                table: "SaleInvoices",
                sql: "[Subtotal] >= 0 AND [Discount] >= 0 AND [Freight] >= 0 AND [Total] >= 0 AND [ReceivedAmount] >= 0 AND [ReceivedAmount] <= [Total]");
        }
    }
}
