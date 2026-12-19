using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PrintTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Layout",
                table: "PrintDocumentSettings",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TemplateId",
                table: "PrintDocumentSettings",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankDetails",
                table: "CompanyProfiles",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PrintTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Design = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrintTemplates", x => x.Id);
                    table.UniqueConstraint("AK_PrintTemplates_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_PrintTemplates_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PrintDocumentSettings_TemplateId",
                table: "PrintDocumentSettings",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_PrintTemplates_TenantId",
                table: "PrintTemplates",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PrintTemplates_TenantId_Name",
                table: "PrintTemplates",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_PrintDocumentSettings_PrintTemplates_TemplateId",
                table: "PrintDocumentSettings",
                column: "TemplateId",
                principalTable: "PrintTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            RlsScripts.Apply(migrationBuilder, "024_print_templates.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "024_print_templates.down.sql");

            migrationBuilder.DropForeignKey(
                name: "FK_PrintDocumentSettings_PrintTemplates_TemplateId",
                table: "PrintDocumentSettings");

            migrationBuilder.DropTable(
                name: "PrintTemplates");

            migrationBuilder.DropIndex(
                name: "IX_PrintDocumentSettings_TemplateId",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Layout",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "TemplateId",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "BankDetails",
                table: "CompanyProfiles");
        }
    }
}
