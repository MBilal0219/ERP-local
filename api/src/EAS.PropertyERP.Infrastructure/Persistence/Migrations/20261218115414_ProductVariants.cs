using System;
using Microsoft.EntityFrameworkCore.Migrations;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductVariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "StockLedger",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "StockDocumentLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "StockBatches",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "SaleLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "PurchaseLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "ProductVariants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sku = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    WeightPerPieceG = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    CostRate = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariants", x => x.Id);
                    table.UniqueConstraint("AK_ProductVariants_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ProductVariants_CostRate", "[CostRate] IS NULL OR [CostRate] >= 0");
                    table.CheckConstraint("CK_ProductVariants_Weight", "[WeightPerPieceG] IS NULL OR [WeightPerPieceG] > 0");
                    table.ForeignKey(
                        name: "FK_ProductVariants_Products_TenantId_ProductId",
                        columns: x => new { x.TenantId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VariantAttributes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VariantAttributes", x => x.Id);
                    table.UniqueConstraint("AK_VariantAttributes_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "VariantAttributeValues",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttributeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VariantAttributeValues", x => x.Id);
                    table.UniqueConstraint("AK_VariantAttributeValues_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_VariantAttributeValues_VariantAttributes_TenantId_AttributeId",
                        columns: x => new { x.TenantId, x.AttributeId },
                        principalTable: "VariantAttributes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductVariantValues",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttributeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ValueId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariantValues", x => new { x.TenantId, x.VariantId, x.AttributeId });
                    table.ForeignKey(
                        name: "FK_ProductVariantValues_ProductVariants_TenantId_VariantId",
                        columns: x => new { x.TenantId, x.VariantId },
                        principalTable: "ProductVariants",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductVariantValues_VariantAttributeValues_TenantId_ValueId",
                        columns: x => new { x.TenantId, x.ValueId },
                        principalTable: "VariantAttributeValues",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductVariantValues_VariantAttributes_TenantId_AttributeId",
                        columns: x => new { x.TenantId, x.AttributeId },
                        principalTable: "VariantAttributes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockLedger_TenantId_VariantId",
                table: "StockLedger",
                columns: new[] { "TenantId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockDocumentLines_TenantId_VariantId",
                table: "StockDocumentLines",
                columns: new[] { "TenantId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockBatches_TenantId_VariantId",
                table: "StockBatches",
                columns: new[] { "TenantId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_TenantId_VariantId",
                table: "SaleLines",
                columns: new[] { "TenantId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseLines_TenantId_VariantId",
                table: "PurchaseLines",
                columns: new[] { "TenantId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariants_TenantId",
                table: "ProductVariants",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_ProductVariants_Default",
                table: "ProductVariants",
                columns: new[] { "TenantId", "ProductId" },
                unique: true,
                filter: "[IsDefault] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_ProductVariants_Sku",
                table: "ProductVariants",
                columns: new[] { "TenantId", "Sku" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantValues_TenantId",
                table: "ProductVariantValues",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantValues_TenantId_AttributeId",
                table: "ProductVariantValues",
                columns: new[] { "TenantId", "AttributeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantValues_TenantId_ValueId",
                table: "ProductVariantValues",
                columns: new[] { "TenantId", "ValueId" });

            migrationBuilder.CreateIndex(
                name: "IX_VariantAttributes_TenantId",
                table: "VariantAttributes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_VariantAttributes_Name",
                table: "VariantAttributes",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VariantAttributeValues_TenantId",
                table: "VariantAttributeValues",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_VariantAttributeValues_Code",
                table: "VariantAttributeValues",
                columns: new[] { "TenantId", "AttributeId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_VariantAttributeValues_Value",
                table: "VariantAttributeValues",
                columns: new[] { "TenantId", "AttributeId", "Value" },
                unique: true);

            // Every existing product gets its default variant (the product's SKU), and every stock, purchase and sale row
            // points at it, before the foreign keys are added.
            migrationBuilder.Sql("""
                EXEC sp_set_session_context N'IsPlatform', 1;
                INSERT INTO dbo.ProductVariants (Id, TenantId, ProductId, Sku, IsDefault, SortOrder, IsActive, CreatedAt)
                SELECT NEWID(), p.TenantId, p.Id, p.Sku, 1, 0, 1, SYSDATETIMEOFFSET()
                FROM dbo.Products p
                WHERE NOT EXISTS (SELECT 1 FROM dbo.ProductVariants v WHERE v.TenantId = p.TenantId AND v.ProductId = p.Id AND v.IsDefault = 1);
                UPDATE x SET VariantId = v.Id FROM dbo.StockBatches x JOIN dbo.ProductVariants v ON v.TenantId = x.TenantId AND v.ProductId = x.ProductId AND v.IsDefault = 1;
                UPDATE x SET VariantId = v.Id FROM dbo.StockLedger x JOIN dbo.ProductVariants v ON v.TenantId = x.TenantId AND v.ProductId = x.ProductId AND v.IsDefault = 1;
                UPDATE x SET VariantId = v.Id FROM dbo.StockDocumentLines x JOIN dbo.ProductVariants v ON v.TenantId = x.TenantId AND v.ProductId = x.ProductId AND v.IsDefault = 1;
                UPDATE x SET VariantId = v.Id FROM dbo.PurchaseLines x JOIN dbo.ProductVariants v ON v.TenantId = x.TenantId AND v.ProductId = x.ProductId AND v.IsDefault = 1;
                UPDATE x SET VariantId = v.Id FROM dbo.SaleLines x JOIN dbo.ProductVariants v ON v.TenantId = x.TenantId AND v.ProductId = x.ProductId AND v.IsDefault = 1;
                EXEC sp_set_session_context N'IsPlatform', NULL;
                """);

            RlsScripts.Apply(migrationBuilder, "018_product_variants.sql");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseLines_ProductVariants_TenantId_VariantId",
                table: "PurchaseLines",
                columns: new[] { "TenantId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SaleLines_ProductVariants_TenantId_VariantId",
                table: "SaleLines",
                columns: new[] { "TenantId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StockBatches_ProductVariants_TenantId_VariantId",
                table: "StockBatches",
                columns: new[] { "TenantId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StockDocumentLines_ProductVariants_TenantId_VariantId",
                table: "StockDocumentLines",
                columns: new[] { "TenantId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StockLedger_ProductVariants_TenantId_VariantId",
                table: "StockLedger",
                columns: new[] { "TenantId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "018_product_variants.down.sql");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseLines_ProductVariants_TenantId_VariantId",
                table: "PurchaseLines");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleLines_ProductVariants_TenantId_VariantId",
                table: "SaleLines");

            migrationBuilder.DropForeignKey(
                name: "FK_StockBatches_ProductVariants_TenantId_VariantId",
                table: "StockBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_StockDocumentLines_ProductVariants_TenantId_VariantId",
                table: "StockDocumentLines");

            migrationBuilder.DropForeignKey(
                name: "FK_StockLedger_ProductVariants_TenantId_VariantId",
                table: "StockLedger");

            migrationBuilder.DropTable(
                name: "ProductVariantValues");

            migrationBuilder.DropTable(
                name: "ProductVariants");

            migrationBuilder.DropTable(
                name: "VariantAttributeValues");

            migrationBuilder.DropTable(
                name: "VariantAttributes");

            migrationBuilder.DropIndex(
                name: "IX_StockLedger_TenantId_VariantId",
                table: "StockLedger");

            migrationBuilder.DropIndex(
                name: "IX_StockDocumentLines_TenantId_VariantId",
                table: "StockDocumentLines");

            migrationBuilder.DropIndex(
                name: "IX_StockBatches_TenantId_VariantId",
                table: "StockBatches");

            migrationBuilder.DropIndex(
                name: "IX_SaleLines_TenantId_VariantId",
                table: "SaleLines");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseLines_TenantId_VariantId",
                table: "PurchaseLines");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "StockLedger");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "StockDocumentLines");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "StockBatches");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "SaleLines");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "PurchaseLines");
        }
    }
}
