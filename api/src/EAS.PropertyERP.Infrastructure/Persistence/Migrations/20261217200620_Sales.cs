using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Sales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SaleInvoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WalkInName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    WalkInPhone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    PriceList = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: true),
                    InvoiceNo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CustomerRef = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    BiltyNo = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    VehicleNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Discount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Freight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ReceivedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ReceivedAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CostTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReceiptEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PostedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PostedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CancelDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleInvoices", x => x.Id);
                    table.UniqueConstraint("AK_SaleInvoices_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SaleInvoices_Money", "[Subtotal] >= 0 AND [Discount] >= 0 AND [Freight] >= 0 AND [Total] >= 0 AND [ReceivedAmount] >= 0 AND [ReceivedAmount] <= [Total]");
                    table.ForeignKey(
                        name: "FK_SaleInvoices_AccountNodes_TenantId_ReceivedAccountId",
                        columns: x => new { x.TenantId, x.ReceivedAccountId },
                        principalTable: "AccountNodes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_Branches_TenantId_BranchId",
                        columns: x => new { x.TenantId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_JournalEntries_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalTable: "JournalEntries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_JournalEntries_TenantId_ReceiptEntryId",
                        columns: x => new { x.TenantId, x.ReceiptEntryId },
                        principalTable: "JournalEntries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_Parties_TenantId_CustomerPartyId",
                        columns: x => new { x.TenantId, x.CustomerPartyId },
                        principalTable: "Parties",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleInvoices_Stores_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalTable: "Stores",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SalesSettings",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreditLimit = table.Column<int>(type: "int", nullable: false),
                    BelowCost = table.Column<int>(type: "int", nullable: false),
                    DefaultPriceList = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesSettings", x => x.TenantId);
                });

            migrationBuilder.CreateTable(
                name: "SaleLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleInvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LineNo = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Qty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    Factor = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    BaseQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CostAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleLines", x => x.Id);
                    table.UniqueConstraint("AK_SaleLines_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SaleLines_Qty", "[Qty] > 0 AND [BaseQty] > 0 AND [Rate] >= 0 AND [Amount] >= 0");
                    table.ForeignKey(
                        name: "FK_SaleLines_ProductUnits_TenantId_ProductUnitId",
                        columns: x => new { x.TenantId, x.ProductUnitId },
                        principalTable: "ProductUnits",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleLines_Products_TenantId_ProductId",
                        columns: x => new { x.TenantId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleLines_SaleInvoices_TenantId_SaleInvoiceId",
                        columns: x => new { x.TenantId, x.SaleInvoiceId },
                        principalTable: "SaleInvoices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SaleLines_StockBatches_TenantId_BatchId",
                        columns: x => new { x.TenantId, x.BatchId },
                        principalTable: "StockBatches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SaleLineBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BaseQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleLineBatches", x => x.Id);
                    table.UniqueConstraint("AK_SaleLineBatches_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SaleLineBatches_Qty", "[BaseQty] > 0 AND [Value] >= 0");
                    table.ForeignKey(
                        name: "FK_SaleLineBatches_SaleLines_TenantId_SaleLineId",
                        columns: x => new { x.TenantId, x.SaleLineId },
                        principalTable: "SaleLines",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SaleLineBatches_StockBatches_TenantId_BatchId",
                        columns: x => new { x.TenantId, x.BatchId },
                        principalTable: "StockBatches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId",
                table: "SaleInvoices",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId_BranchId",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId_CustomerPartyId_Date",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "CustomerPartyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId_JournalEntryId",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "JournalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId_ReceiptEntryId",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "ReceiptEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId_ReceivedAccountId",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "ReceivedAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId_Status_Date",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleInvoices_TenantId_StoreId",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "UX_SaleInvoices_No",
                table: "SaleInvoices",
                columns: new[] { "TenantId", "InvoiceNo" },
                unique: true,
                filter: "[InvoiceNo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SaleLineBatches_TenantId",
                table: "SaleLineBatches",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleLineBatches_TenantId_BatchId",
                table: "SaleLineBatches",
                columns: new[] { "TenantId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLineBatches_TenantId_SaleLineId",
                table: "SaleLineBatches",
                columns: new[] { "TenantId", "SaleLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_TenantId",
                table: "SaleLines",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_TenantId_BatchId",
                table: "SaleLines",
                columns: new[] { "TenantId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_TenantId_ProductId",
                table: "SaleLines",
                columns: new[] { "TenantId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_TenantId_ProductUnitId",
                table: "SaleLines",
                columns: new[] { "TenantId", "ProductUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_TenantId_SaleInvoiceId_LineNo",
                table: "SaleLines",
                columns: new[] { "TenantId", "SaleInvoiceId", "LineNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SalesSettings_TenantId",
                table: "SalesSettings",
                column: "TenantId");

            RlsScripts.Apply(migrationBuilder, "014_sale_tables.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "014_sale_tables.down.sql");

            migrationBuilder.DropTable(
                name: "SaleLineBatches");

            migrationBuilder.DropTable(
                name: "SalesSettings");

            migrationBuilder.DropTable(
                name: "SaleLines");

            migrationBuilder.DropTable(
                name: "SaleInvoices");
        }
    }
}
