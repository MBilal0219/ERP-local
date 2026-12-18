using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VariantPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DealerPrice",
                table: "ProductVariants",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RetailPrice",
                table: "ProductVariants",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WholesalePrice",
                table: "ProductVariants",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductVariants_Prices",
                table: "ProductVariants",
                sql: "([RetailPrice] IS NULL OR [RetailPrice] >= 0) AND ([WholesalePrice] IS NULL OR [WholesalePrice] >= 0) AND ([DealerPrice] IS NULL OR [DealerPrice] >= 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductVariants_Prices",
                table: "ProductVariants");

            migrationBuilder.DropColumn(
                name: "DealerPrice",
                table: "ProductVariants");

            migrationBuilder.DropColumn(
                name: "RetailPrice",
                table: "ProductVariants");

            migrationBuilder.DropColumn(
                name: "WholesalePrice",
                table: "ProductVariants");
        }
    }
}
