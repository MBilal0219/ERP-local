using System;
using Microsoft.EntityFrameworkCore.Migrations;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LabelPrinting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PrinterProfileId",
                table: "LabelTemplates",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LabelPrintLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PrinterProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Labels = table.Column<int>(type: "int", nullable: false),
                    Items = table.Column<int>(type: "int", nullable: false),
                    Summary = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabelPrintLogs", x => x.Id);
                    table.UniqueConstraint("AK_LabelPrintLogs_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_LabelPrintLogs_Labels", "[Labels] > 0");
                });

            migrationBuilder.CreateTable(
                name: "PrinterProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Dpi = table.Column<int>(type: "int", nullable: false),
                    OffsetXMm = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    OffsetYMm = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrinterProfiles", x => x.Id);
                    table.UniqueConstraint("AK_PrinterProfiles_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PrinterProfiles_Dpi", "[Dpi] IN (203, 300, 600)");
                });

            migrationBuilder.CreateIndex(
                name: "IX_LabelPrintLogs_TenantId",
                table: "LabelPrintLogs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_LabelPrintLogs_TenantId_CreatedAt",
                table: "LabelPrintLogs",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LabelPrintLogs_TenantId_TemplateId",
                table: "LabelPrintLogs",
                columns: new[] { "TenantId", "TemplateId" });

            migrationBuilder.CreateIndex(
                name: "IX_PrinterProfiles_TenantId",
                table: "PrinterProfiles",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PrinterProfiles_TenantId_BranchId",
                table: "PrinterProfiles",
                columns: new[] { "TenantId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "UX_PrinterProfiles_Name",
                table: "PrinterProfiles",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            RlsScripts.Apply(migrationBuilder, "022_label_printing.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "022_label_printing.down.sql");

            migrationBuilder.DropTable(
                name: "LabelPrintLogs");

            migrationBuilder.DropTable(
                name: "PrinterProfiles");

            migrationBuilder.DropColumn(
                name: "PrinterProfileId",
                table: "LabelTemplates");
        }
    }
}
