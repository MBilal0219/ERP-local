using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListExportPaper : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ListPaper",
                table: "CompanyProfiles",
                type: "int",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ListPaper",
                table: "CompanyProfiles");
        }
    }
}
