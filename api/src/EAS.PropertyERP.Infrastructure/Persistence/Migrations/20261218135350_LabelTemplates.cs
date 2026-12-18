using System;
using Microsoft.EntityFrameworkCore.Migrations;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LabelTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LabelTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    TargetType = table.Column<int>(type: "int", nullable: false),
                    WidthMm = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    HeightMm = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    Design = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StarterKey = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabelTemplates", x => x.Id);
                    table.UniqueConstraint("AK_LabelTemplates_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_LabelTemplates_Height", "[HeightMm] > 0");
                    table.CheckConstraint("CK_LabelTemplates_Width", "[WidthMm] > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_LabelTemplates_TenantId",
                table: "LabelTemplates",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_LabelTemplates_TenantId_TargetType",
                table: "LabelTemplates",
                columns: new[] { "TenantId", "TargetType" });

            migrationBuilder.CreateIndex(
                name: "UX_LabelTemplates_Name",
                table: "LabelTemplates",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            RlsScripts.Apply(migrationBuilder, "020_label_templates.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "020_label_templates.down.sql");

            migrationBuilder.DropTable(
                name: "LabelTemplates");
        }
    }
}
