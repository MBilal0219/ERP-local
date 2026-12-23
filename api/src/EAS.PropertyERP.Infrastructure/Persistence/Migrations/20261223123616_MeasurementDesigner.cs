using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MeasurementDesigner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MeasureCombinationId",
                table: "Products",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MeasureCombinations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasureCombinations", x => x.Id);
                    table.UniqueConstraint("AK_MeasureCombinations_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "MeasureCombinationLevels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CombinationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Caption = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Qty = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: true),
                    IsRateUnit = table.Column<bool>(type: "bit", nullable: false),
                    AllowTransaction = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasureCombinationLevels", x => x.Id);
                    table.UniqueConstraint("AK_MeasureCombinationLevels_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_MeasureCombinationLevels_Qty", "[Qty] IS NULL OR [Qty] > 0");
                    table.ForeignKey(
                        name: "FK_MeasureCombinationLevels_MeasureCombinations_TenantId_CombinationId",
                        columns: x => new { x.TenantId, x.CombinationId },
                        principalTable: "MeasureCombinations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MeasureCombinationLevels_MeasureUnits_TenantId_UnitId",
                        columns: x => new { x.TenantId, x.UnitId },
                        principalTable: "MeasureUnits",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_MeasureCombinationId",
                table: "Products",
                columns: new[] { "TenantId", "MeasureCombinationId" });

            migrationBuilder.CreateIndex(
                name: "IX_MeasureCombinationLevels_TenantId",
                table: "MeasureCombinationLevels",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_MeasureCombinationLevels_TenantId_CombinationId_SortOrder",
                table: "MeasureCombinationLevels",
                columns: new[] { "TenantId", "CombinationId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_MeasureCombinationLevels_TenantId_UnitId",
                table: "MeasureCombinationLevels",
                columns: new[] { "TenantId", "UnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_MeasureCombinations_TenantId",
                table: "MeasureCombinations",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_MeasureCombinations_Default",
                table: "MeasureCombinations",
                column: "TenantId",
                unique: true,
                filter: "[IsDefault] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_MeasureCombinations_Key",
                table: "MeasureCombinations",
                columns: new[] { "TenantId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_MeasureCombinations_Name",
                table: "MeasureCombinations",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Products_MeasureCombinations_TenantId_MeasureCombinationId",
                table: "Products",
                columns: new[] { "TenantId", "MeasureCombinationId" },
                principalTable: "MeasureCombinations",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
            RlsScripts.Apply(migrationBuilder, "029_measure_combinations.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "029_measure_combinations.down.sql");

            migrationBuilder.DropForeignKey(
                name: "FK_Products_MeasureCombinations_TenantId_MeasureCombinationId",
                table: "Products");

            migrationBuilder.DropTable(
                name: "MeasureCombinationLevels");

            migrationBuilder.DropTable(
                name: "MeasureCombinations");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_MeasureCombinationId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "MeasureCombinationId",
                table: "Products");
        }
    }
}
