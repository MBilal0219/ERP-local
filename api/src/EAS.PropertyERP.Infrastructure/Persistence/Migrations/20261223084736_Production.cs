using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Production : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProductionOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    OrderNo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    RawStoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FinishedStoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractorPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StandardUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CompletedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    GoodQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    RejectedQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    MaterialCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LabourCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ScrapValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    OutputBatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FinishEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CancelDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionOrders", x => x.Id);
                    table.UniqueConstraint("AK_ProductionOrders_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductionOrders_Qty", "[PlannedQty] > 0 AND [GoodQty] >= 0 AND [RejectedQty] >= 0 AND [LabourCost] >= 0 AND [ScrapValue] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductionOrders_Branches_TenantId_BranchId",
                        columns: x => new { x.TenantId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_JournalEntries_TenantId_FinishEntryId",
                        columns: x => new { x.TenantId, x.FinishEntryId },
                        principalTable: "JournalEntries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_Parties_TenantId_ContractorPartyId",
                        columns: x => new { x.TenantId, x.ContractorPartyId },
                        principalTable: "Parties",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_ProductBoms_TenantId_BomId",
                        columns: x => new { x.TenantId, x.BomId },
                        principalTable: "ProductBoms",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_Products_TenantId_ProductId",
                        columns: x => new { x.TenantId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_StockBatches_TenantId_OutputBatchId",
                        columns: x => new { x.TenantId, x.OutputBatchId },
                        principalTable: "StockBatches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_Stores_TenantId_FinishedStoreId",
                        columns: x => new { x.TenantId, x.FinishedStoreId },
                        principalTable: "Stores",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_Stores_TenantId_RawStoreId",
                        columns: x => new { x.TenantId, x.RawStoreId },
                        principalTable: "Stores",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductionIssues",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionIssues", x => x.Id);
                    table.UniqueConstraint("AK_ProductionIssues_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductionIssues_Value", "[Value] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductionIssues_JournalEntries_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalTable: "JournalEntries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionIssues_ProductionOrders_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalTable: "ProductionOrders",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductionMaterials",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LineNo = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    IssuedQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    IssuedValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionMaterials", x => x.Id);
                    table.UniqueConstraint("AK_ProductionMaterials_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductionMaterials_Qty", "[PlannedQty] >= 0 AND [IssuedQty] >= 0 AND [IssuedValue] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductionMaterials_ProductionOrders_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalTable: "ProductionOrders",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductionMaterials_Products_TenantId_ProductId",
                        columns: x => new { x.TenantId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductionScrap",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Qty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionScrap", x => x.Id);
                    table.UniqueConstraint("AK_ProductionScrap_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductionScrap_Qty", "[Qty] > 0 AND [Rate] >= 0 AND [Value] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductionScrap_ProductionOrders_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalTable: "ProductionOrders",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductionScrap_Products_TenantId_ProductId",
                        columns: x => new { x.TenantId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionScrap_StockBatches_TenantId_BatchId",
                        columns: x => new { x.TenantId, x.BatchId },
                        principalTable: "StockBatches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionIssues_TenantId",
                table: "ProductionIssues",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionIssues_TenantId_JournalEntryId",
                table: "ProductionIssues",
                columns: new[] { "TenantId", "JournalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionIssues_TenantId_OrderId_Date",
                table: "ProductionIssues",
                columns: new[] { "TenantId", "OrderId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionMaterials_TenantId",
                table: "ProductionMaterials",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionMaterials_TenantId_OrderId_LineNo",
                table: "ProductionMaterials",
                columns: new[] { "TenantId", "OrderId", "LineNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionMaterials_TenantId_ProductId",
                table: "ProductionMaterials",
                columns: new[] { "TenantId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId",
                table: "ProductionOrders",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_BomId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "BomId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_BranchId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_ContractorPartyId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "ContractorPartyId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_FinishedStoreId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "FinishedStoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_FinishEntryId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "FinishEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_OutputBatchId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "OutputBatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_ProductId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_RawStoreId",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "RawStoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_Status_Date",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "UX_ProductionOrders_No",
                table: "ProductionOrders",
                columns: new[] { "TenantId", "OrderNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionScrap_TenantId",
                table: "ProductionScrap",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionScrap_TenantId_BatchId",
                table: "ProductionScrap",
                columns: new[] { "TenantId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionScrap_TenantId_OrderId",
                table: "ProductionScrap",
                columns: new[] { "TenantId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionScrap_TenantId_ProductId",
                table: "ProductionScrap",
                columns: new[] { "TenantId", "ProductId" });

            RlsScripts.Apply(migrationBuilder, "027_production.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "027_production.down.sql");

            migrationBuilder.DropTable(
                name: "ProductionIssues");

            migrationBuilder.DropTable(
                name: "ProductionMaterials");

            migrationBuilder.DropTable(
                name: "ProductionScrap");

            migrationBuilder.DropTable(
                name: "ProductionOrders");
        }
    }
}
