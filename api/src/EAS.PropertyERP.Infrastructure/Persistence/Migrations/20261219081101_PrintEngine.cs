using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PrintEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "CompanyProfiles",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "CompanyProfiles",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LetterheadUpdatedAt",
                table: "CompanyProfiles",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameUr",
                table: "CompanyProfiles",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Ntn",
                table: "CompanyProfiles",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "CompanyProfiles",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrintName",
                table: "CompanyProfiles",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Strn",
                table: "CompanyProfiles",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tagline",
                table: "CompanyProfiles",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Website",
                table: "CompanyProfiles",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PrintDocumentSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Paper = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    ShowLogo = table.Column<bool>(type: "bit", nullable: false),
                    ShowUrdu = table.Column<bool>(type: "bit", nullable: false),
                    Terms = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Footer = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Signatures = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Copies = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrintDocumentSettings", x => x.Id);
                    table.UniqueConstraint("AK_PrintDocumentSettings_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PrintDocumentSettings_Copies", "[Copies] BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_PrintDocumentSettings_Paper", "[Paper] BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_PrintDocumentSettings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PrintDocumentSettings_TenantId",
                table: "PrintDocumentSettings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PrintDocumentSettings_TenantId_Kind",
                table: "PrintDocumentSettings",
                columns: new[] { "TenantId", "Kind" },
                unique: true);

            RlsScripts.Apply(migrationBuilder, "023_print_settings.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "023_print_settings.down.sql");

            migrationBuilder.DropTable(
                name: "PrintDocumentSettings");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "LetterheadUpdatedAt",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "NameUr",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "Ntn",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "PrintName",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "Strn",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "Tagline",
                table: "CompanyProfiles");

            migrationBuilder.DropColumn(
                name: "Website",
                table: "CompanyProfiles");
        }
    }
}
