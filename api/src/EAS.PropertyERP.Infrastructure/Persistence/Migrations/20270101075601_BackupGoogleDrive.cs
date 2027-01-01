using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackupGoogleDrive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DriveEmail",
                table: "BackupSettings",
                type: "nvarchar(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DriveFolderId",
                table: "BackupSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DriveRefreshCipher",
                table: "BackupSettings",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DriveError",
                table: "BackupRuns",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DriveFileId",
                table: "BackupRuns",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DriveEmail",
                table: "BackupSettings");

            migrationBuilder.DropColumn(
                name: "DriveFolderId",
                table: "BackupSettings");

            migrationBuilder.DropColumn(
                name: "DriveRefreshCipher",
                table: "BackupSettings");

            migrationBuilder.DropColumn(
                name: "DriveError",
                table: "BackupRuns");

            migrationBuilder.DropColumn(
                name: "DriveFileId",
                table: "BackupRuns");
        }
    }
}
