using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BatchExpiryRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoSelectNearestExpiry",
                table: "InventorySettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "BlockExpiredBatches",
                table: "InventorySettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "NearExpiryDays",
                table: "InventorySettings",
                type: "int",
                nullable: false,
                defaultValue: 30);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutoSelectNearestExpiry",
                table: "InventorySettings");

            migrationBuilder.DropColumn(
                name: "BlockExpiredBatches",
                table: "InventorySettings");

            migrationBuilder.DropColumn(
                name: "NearExpiryDays",
                table: "InventorySettings");
        }
    }
}
