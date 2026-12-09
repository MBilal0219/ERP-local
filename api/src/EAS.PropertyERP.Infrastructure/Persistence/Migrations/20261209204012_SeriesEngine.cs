using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeriesEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DocumentSeries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DocumentType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Prefix = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Suffix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Digits = table.Column<int>(type: "int", nullable: false),
                    Reset = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentSeries", x => x.Id);
                    table.UniqueConstraint("AK_DocumentSeries_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_DocumentSeries_Digits", "[Digits] BETWEEN 3 AND 8");
                    table.ForeignKey(
                        name: "FK_DocumentSeries_Branches_TenantId_BranchId",
                        columns: x => new { x.TenantId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentSeriesCounters",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodKey = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentSeriesCounters", x => new { x.TenantId, x.SeriesId, x.PeriodKey });
                    table.ForeignKey(
                        name: "FK_DocumentSeriesCounters_DocumentSeries_TenantId_SeriesId",
                        columns: x => new { x.TenantId, x.SeriesId },
                        principalTable: "DocumentSeries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentSeries_TenantId",
                table: "DocumentSeries",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentSeries_TenantId_BranchId",
                table: "DocumentSeries",
                columns: new[] { "TenantId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "UX_DocumentSeries_ActiveAll",
                table: "DocumentSeries",
                columns: new[] { "TenantId", "DocumentType" },
                unique: true,
                filter: "[IsActive] = 1 AND [BranchId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_DocumentSeries_ActiveBranch",
                table: "DocumentSeries",
                columns: new[] { "TenantId", "DocumentType", "BranchId" },
                unique: true,
                filter: "[IsActive] = 1 AND [BranchId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentSeriesCounters_TenantId",
                table: "DocumentSeriesCounters",
                column: "TenantId");

            RlsScripts.Apply(migrationBuilder, "008_series_tables.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "008_series_tables.down.sql");

            migrationBuilder.DropTable(
                name: "DocumentSeriesCounters");

            migrationBuilder.DropTable(
                name: "DocumentSeries");
        }
    }
}
