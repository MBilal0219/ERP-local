using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductTaxCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TaxCategory",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Products kept at 0% were exempt before the category existed. RLS lets a platform session update every company.
            migrationBuilder.Sql("""
                EXEC sp_set_session_context N'IsPlatform', 1;
                UPDATE dbo.Products SET TaxCategory = 2 WHERE TaxPercent = 0;
                EXEC sp_set_session_context N'IsPlatform', NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TaxCategory",
                table: "Products");
        }
    }
}
