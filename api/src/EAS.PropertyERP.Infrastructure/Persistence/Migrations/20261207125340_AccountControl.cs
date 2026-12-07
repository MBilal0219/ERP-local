using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountControl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "AccountNodes",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BalanceType",
                table: "AccountNodes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "ClassId",
                table: "AccountNodes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactPerson",
                table: "AccountNodes",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CountryId",
                table: "AccountNodes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CreditLimit",
                table: "AccountNodes",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CurrencyId",
                table: "AccountNodes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCoaItem",
                table: "AccountNodes",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsControl",
                table: "AccountNodes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Ntn",
                table: "AccountNodes",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "AccountNodes",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SalePercent",
                table: "AccountNodes",
                type: "decimal(9,4)",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Strn",
                table: "AccountNodes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccountClasses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NameUr = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountClasses", x => x.Id);
                    table.UniqueConstraint("AK_AccountClasses_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "AccountControlSettings",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    UseMainGroup = table.Column<bool>(type: "bit", nullable: false),
                    UseGroup = table.Column<bool>(type: "bit", nullable: false),
                    MaxGroupDepth = table.Column<int>(type: "int", nullable: false),
                    RequireAllEnabledLevels = table.Column<bool>(type: "bit", nullable: false),
                    AllowDirectAccountUnderControl = table.Column<bool>(type: "bit", nullable: false),
                    UseAccountClass = table.Column<bool>(type: "bit", nullable: false),
                    ShowExtraDetails = table.Column<bool>(type: "bit", nullable: false),
                    UseCountry = table.Column<bool>(type: "bit", nullable: false),
                    UseCurrency = table.Column<bool>(type: "bit", nullable: false),
                    SalePersonLabel = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    MultiSalePerson = table.Column<bool>(type: "bit", nullable: false),
                    SalePersonControlIds = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    DayBookPrintBalance = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountControlSettings", x => x.TenantId);
                });

            migrationBuilder.CreateTable(
                name: "AccountSalePersons",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SalePersonAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountSalePersons", x => new { x.TenantId, x.AccountId, x.SalePersonAccountId });
                    table.ForeignKey(
                        name: "FK_AccountSalePersons_AccountNodes_TenantId_AccountId",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalTable: "AccountNodes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AccountSalePersons_AccountNodes_TenantId_SalePersonAccountId",
                        columns: x => new { x.TenantId, x.SalePersonAccountId },
                        principalTable: "AccountNodes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Countries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Countries", x => x.Id);
                    table.UniqueConstraint("AK_Countries_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "Currencies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RatePkr = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Currencies", x => x.Id);
                    table.UniqueConstraint("AK_Currencies_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountNodes_TenantId_ClassId",
                table: "AccountNodes",
                columns: new[] { "TenantId", "ClassId" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountNodes_TenantId_CountryId",
                table: "AccountNodes",
                columns: new[] { "TenantId", "CountryId" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountNodes_TenantId_CurrencyId",
                table: "AccountNodes",
                columns: new[] { "TenantId", "CurrencyId" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountClasses_TenantId",
                table: "AccountClasses",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountClasses_TenantId_Name",
                table: "AccountClasses",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountControlSettings_TenantId",
                table: "AccountControlSettings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountSalePersons_TenantId",
                table: "AccountSalePersons",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountSalePersons_TenantId_SalePersonAccountId",
                table: "AccountSalePersons",
                columns: new[] { "TenantId", "SalePersonAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_Countries_TenantId",
                table: "Countries",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Countries_TenantId_Name",
                table: "Countries",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Currencies_TenantId",
                table: "Currencies",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Currencies_TenantId_Code",
                table: "Currencies",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AccountNodes_AccountClasses_TenantId_ClassId",
                table: "AccountNodes",
                columns: new[] { "TenantId", "ClassId" },
                principalTable: "AccountClasses",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AccountNodes_Countries_TenantId_CountryId",
                table: "AccountNodes",
                columns: new[] { "TenantId", "CountryId" },
                principalTable: "Countries",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AccountNodes_Currencies_TenantId_CurrencyId",
                table: "AccountNodes",
                columns: new[] { "TenantId", "CurrencyId" },
                principalTable: "Currencies",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            RlsScripts.Apply(migrationBuilder, "006_account_control_tables.sql");

            // Existing charts: the groups accounts are filed under become controls (level-3 heads first, then level 4
            // unless a control is above it), and controls of a party kind count on the dashboard.
            migrationBuilder.Sql("""
                EXEC sp_set_session_context N'IsPlatform', 1;
                UPDATE n SET IsControl = 1 FROM dbo.AccountNodes n
                WHERE n.IsPostable = 0 AND n.Level = 3
                  AND (n.Type <> 0 OR EXISTS (SELECT 1 FROM dbo.AccountNodes c WHERE c.TenantId = n.TenantId AND c.ParentId = n.Id AND c.IsPostable = 1));
                UPDATE n SET IsControl = 1 FROM dbo.AccountNodes n
                JOIN dbo.AccountNodes p ON p.TenantId = n.TenantId AND p.Id = n.ParentId
                WHERE n.IsPostable = 0 AND n.Level = 4 AND p.IsControl = 0;
                UPDATE dbo.AccountNodes SET BalanceType = CASE WHEN Type IN (10, 12, 14, 21) THEN 1 WHEN Type IN (11, 13, 20) THEN 2 ELSE 0 END
                WHERE IsControl = 1;
                EXEC sp_set_session_context N'IsPlatform', NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "006_account_control_tables.down.sql");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountNodes_AccountClasses_TenantId_ClassId",
                table: "AccountNodes");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountNodes_Countries_TenantId_CountryId",
                table: "AccountNodes");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountNodes_Currencies_TenantId_CurrencyId",
                table: "AccountNodes");

            migrationBuilder.DropTable(
                name: "AccountClasses");

            migrationBuilder.DropTable(
                name: "AccountControlSettings");

            migrationBuilder.DropTable(
                name: "AccountSalePersons");

            migrationBuilder.DropTable(
                name: "Countries");

            migrationBuilder.DropTable(
                name: "Currencies");

            migrationBuilder.DropIndex(
                name: "IX_AccountNodes_TenantId_ClassId",
                table: "AccountNodes");

            migrationBuilder.DropIndex(
                name: "IX_AccountNodes_TenantId_CountryId",
                table: "AccountNodes");

            migrationBuilder.DropIndex(
                name: "IX_AccountNodes_TenantId_CurrencyId",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "BalanceType",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "ClassId",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "ContactPerson",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "CountryId",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "CreditLimit",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "CurrencyId",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "IsCoaItem",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "IsControl",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "Ntn",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "SalePercent",
                table: "AccountNodes");

            migrationBuilder.DropColumn(
                name: "Strn",
                table: "AccountNodes");
        }
    }
}
