using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductBoms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CostRate",
                table: "Products",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProductBoms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    OutputQty = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductBoms", x => x.Id);
                    table.UniqueConstraint("AK_ProductBoms_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductBoms_Output", "[OutputQty] > 0 AND [Version] > 0");
                    table.ForeignKey(
                        name: "FK_ProductBoms_Products_TenantId_ProductId",
                        columns: x => new { x.TenantId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductBomLabour",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Operation = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RateType = table.Column<int>(type: "int", nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Hours = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductBomLabour", x => x.Id);
                    table.UniqueConstraint("AK_ProductBomLabour_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductBomLabour_Rate", "[Rate] >= 0 AND (([RateType] = 1 AND [Hours] IS NULL) OR ([RateType] = 2 AND [Hours] > 0))");
                    table.ForeignKey(
                        name: "FK_ProductBomLabour_ProductBoms_TenantId_BomId",
                        columns: x => new { x.TenantId, x.BomId },
                        principalTable: "ProductBoms",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductBomLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ComponentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Qty = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    ScrapProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ScrapQty = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductBomLines", x => x.Id);
                    table.UniqueConstraint("AK_ProductBomLines_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductBomLines_Qty", "[Qty] > 0");
                    table.CheckConstraint("CK_ProductBomLines_Scrap", "([ScrapProductId] IS NULL AND [ScrapQty] IS NULL) OR ([ScrapProductId] IS NOT NULL AND [ScrapQty] > 0)");
                    table.ForeignKey(
                        name: "FK_ProductBomLines_ProductBoms_TenantId_BomId",
                        columns: x => new { x.TenantId, x.BomId },
                        principalTable: "ProductBoms",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductBomLines_ProductUnits_TenantId_ProductUnitId",
                        columns: x => new { x.TenantId, x.ProductUnitId },
                        principalTable: "ProductUnits",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductBomLines_Products_TenantId_ComponentId",
                        columns: x => new { x.TenantId, x.ComponentId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductBomLines_Products_TenantId_ScrapProductId",
                        columns: x => new { x.TenantId, x.ScrapProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductBomOverheads",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Basis = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductBomOverheads", x => x.Id);
                    table.UniqueConstraint("AK_ProductBomOverheads_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductBomOverheads_Value", "[Value] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductBomOverheads_ProductBoms_TenantId_BomId",
                        columns: x => new { x.TenantId, x.BomId },
                        principalTable: "ProductBoms",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_CostRate",
                table: "Products",
                sql: "[CostRate] IS NULL OR [CostRate] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomLabour_TenantId",
                table: "ProductBomLabour",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomLabour_TenantId_BomId",
                table: "ProductBomLabour",
                columns: new[] { "TenantId", "BomId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomLines_TenantId",
                table: "ProductBomLines",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomLines_TenantId_BomId",
                table: "ProductBomLines",
                columns: new[] { "TenantId", "BomId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomLines_TenantId_ComponentId",
                table: "ProductBomLines",
                columns: new[] { "TenantId", "ComponentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomLines_TenantId_ProductUnitId",
                table: "ProductBomLines",
                columns: new[] { "TenantId", "ProductUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomLines_TenantId_ScrapProductId",
                table: "ProductBomLines",
                columns: new[] { "TenantId", "ScrapProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomOverheads_TenantId",
                table: "ProductBomOverheads",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductBomOverheads_TenantId_BomId",
                table: "ProductBomOverheads",
                columns: new[] { "TenantId", "BomId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductBoms_TenantId",
                table: "ProductBoms",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_ProductBoms_Active",
                table: "ProductBoms",
                columns: new[] { "TenantId", "ProductId" },
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_ProductBoms_Version",
                table: "ProductBoms",
                columns: new[] { "TenantId", "ProductId", "Version" },
                unique: true);

            RlsScripts.Apply(migrationBuilder, "011_bom_tables.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "011_bom_tables.down.sql");

            migrationBuilder.DropTable(
                name: "ProductBomLabour");

            migrationBuilder.DropTable(
                name: "ProductBomLines");

            migrationBuilder.DropTable(
                name: "ProductBomOverheads");

            migrationBuilder.DropTable(
                name: "ProductBoms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Products_CostRate",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "CostRate",
                table: "Products");
        }
    }
}
