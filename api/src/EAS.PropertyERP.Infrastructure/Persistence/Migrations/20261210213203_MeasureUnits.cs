using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MeasureUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeasureUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Group = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DefQty = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                    DefUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GroupFactor = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                    IsGroupBase = table.Column<bool>(type: "bit", nullable: false),
                    AllowItemOverride = table.Column<bool>(type: "bit", nullable: false),
                    AllowLineOverride = table.Column<bool>(type: "bit", nullable: false),
                    IsSystem = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasureUnits", x => x.Id);
                    table.UniqueConstraint("AK_MeasureUnits_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_MeasureUnits_Base", "([IsGroupBase] = 1 AND [DefUnitId] IS NULL AND [GroupFactor] = 1) OR ([IsGroupBase] = 0 AND [DefUnitId] IS NOT NULL)");
                    table.CheckConstraint("CK_MeasureUnits_Factor", "[DefQty] > 0 AND [GroupFactor] > 0");
                    table.ForeignKey(
                        name: "FK_MeasureUnits_MeasureUnits_TenantId_DefUnitId",
                        columns: x => new { x.TenantId, x.DefUnitId },
                        principalTable: "MeasureUnits",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeasureUnits_TenantId",
                table: "MeasureUnits",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_MeasureUnits_TenantId_DefUnitId",
                table: "MeasureUnits",
                columns: new[] { "TenantId", "DefUnitId" });

            migrationBuilder.CreateIndex(
                name: "UX_MeasureUnits_Code",
                table: "MeasureUnits",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_MeasureUnits_GroupBase",
                table: "MeasureUnits",
                columns: new[] { "TenantId", "Group" },
                unique: true,
                filter: "[IsGroupBase] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_MeasureUnits_Name",
                table: "MeasureUnits",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            RlsScripts.Apply(migrationBuilder, "009_measure_units.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "009_measure_units.down.sql");

            migrationBuilder.DropTable(
                name: "MeasureUnits");
        }
    }
}
