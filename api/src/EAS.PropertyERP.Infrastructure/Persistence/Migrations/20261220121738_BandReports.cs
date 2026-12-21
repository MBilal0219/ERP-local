using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BandReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PrintDocumentSettings_PrintTemplates_TemplateId",
                table: "PrintDocumentSettings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PrintDocumentSettings_Copies",
                table: "PrintDocumentSettings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PrintDocumentSettings_Paper",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Copies",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Footer",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Layout",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Paper",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "ShowLogo",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "ShowUrdu",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Signatures",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Terms",
                table: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "PrintDocumentSettings");

            migrationBuilder.RenameColumn(
                name: "TemplateId",
                table: "PrintDocumentSettings",
                newName: "ReportId");

            migrationBuilder.RenameIndex(
                name: "IX_PrintDocumentSettings_TemplateId",
                table: "PrintDocumentSettings",
                newName: "IX_PrintDocumentSettings_ReportId");

            // The free-canvas templates of the first designer cannot be read by the report designer: they go, and documents
            // print with their default report again. Rows of every tenant, so RLS is opened for this batch only.
            migrationBuilder.Sql("""
                EXEC sp_set_session_context N'IsPlatform', 1;
                UPDATE dbo.PrintDocumentSettings SET ReportId = NULL;
                DELETE FROM dbo.PrintTemplates;
                EXEC sp_set_session_context N'IsPlatform', NULL;
                """);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "PrintTemplates",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SystemKey",
                table: "PrintTemplates",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LetterheadDesign",
                table: "CompanyProfiles",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PrintTemplates_TenantId_SystemKey",
                table: "PrintTemplates",
                columns: new[] { "TenantId", "SystemKey" },
                unique: true,
                filter: "[SystemKey] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_PrintDocumentSettings_PrintTemplates_ReportId",
                table: "PrintDocumentSettings",
                column: "ReportId",
                principalTable: "PrintTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PrintDocumentSettings_PrintTemplates_ReportId",
                table: "PrintDocumentSettings");

            migrationBuilder.DropIndex(
                name: "IX_PrintTemplates_TenantId_SystemKey",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "SystemKey",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "LetterheadDesign",
                table: "CompanyProfiles");

            migrationBuilder.RenameColumn(
                name: "ReportId",
                table: "PrintDocumentSettings",
                newName: "TemplateId");

            migrationBuilder.RenameIndex(
                name: "IX_PrintDocumentSettings_ReportId",
                table: "PrintDocumentSettings",
                newName: "IX_PrintDocumentSettings_TemplateId");

            migrationBuilder.AddColumn<int>(
                name: "Copies",
                table: "PrintDocumentSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Footer",
                table: "PrintDocumentSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Layout",
                table: "PrintDocumentSettings",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Paper",
                table: "PrintDocumentSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ShowLogo",
                table: "PrintDocumentSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ShowUrdu",
                table: "PrintDocumentSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Signatures",
                table: "PrintDocumentSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Terms",
                table: "PrintDocumentSettings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "PrintDocumentSettings",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PrintDocumentSettings_Copies",
                table: "PrintDocumentSettings",
                sql: "[Copies] BETWEEN 1 AND 3");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PrintDocumentSettings_Paper",
                table: "PrintDocumentSettings",
                sql: "[Paper] BETWEEN 1 AND 4");

            migrationBuilder.AddForeignKey(
                name: "FK_PrintDocumentSettings_PrintTemplates_TemplateId",
                table: "PrintDocumentSettings",
                column: "TemplateId",
                principalTable: "PrintTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
