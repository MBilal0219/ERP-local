using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CashBankAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DefaultCashAccountId",
                table: "Branches",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankAccountNo",
                table: "AccountNodes",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankBranch",
                table: "AccountNodes",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Iban",
                table: "AccountNodes",
                type: "nvarchar(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Branches_TenantId_DefaultCashAccountId",
                table: "Branches",
                columns: new[] { "TenantId", "DefaultCashAccountId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Branches_AccountNodes_TenantId_DefaultCashAccountId",
                table: "Branches",
                columns: new[] { "TenantId", "DefaultCashAccountId" },
                principalTable: "AccountNodes",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // Existing branches start with their chart's Main cash (template key CASH_MAIN).
            migrationBuilder.Sql("""
                EXEC sp_set_session_context N'IsPlatform', 1;
                UPDATE b SET DefaultCashAccountId = n.Id
                FROM dbo.Branches b JOIN dbo.AccountNodes n ON n.TenantId = b.TenantId AND n.SystemKey = N'CASH_MAIN'
                WHERE b.DefaultCashAccountId IS NULL;
                EXEC sp_set_session_context N'IsPlatform', NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Branches_AccountNodes_TenantId_DefaultCashAccountId",
                table: "Branches");

            migrationBuilder.DropIndex(
                name: "IX_Branches_TenantId_DefaultCashAccountId",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "DefaultCashAccountId",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "BankAccountNo",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "BankBranch",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "Iban",
                table: "AccountNodes");
        }
    }
}
