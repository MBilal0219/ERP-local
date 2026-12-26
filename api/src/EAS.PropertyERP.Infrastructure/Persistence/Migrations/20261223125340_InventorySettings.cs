using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InventorySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InventorySettings",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VariantsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    ItemImageEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AlternateBarcodeEnabled = table.Column<bool>(type: "bit", nullable: false),
                    BatchExpiryEnabled = table.Column<bool>(type: "bit", nullable: false),
                    ExpiryRequired = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventorySettings", x => x.TenantId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventorySettings_TenantId",
                table: "InventorySettings",
                column: "TenantId");

            RlsScripts.Apply(migrationBuilder, "030_inventory_settings.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "030_inventory_settings.down.sql");
            migrationBuilder.DropTable(
                name: "InventorySettings");
        }
    }
}
