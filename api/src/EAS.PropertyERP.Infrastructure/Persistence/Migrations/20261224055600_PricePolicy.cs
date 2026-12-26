using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PricePolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PolicyAllowManualRate",
                table: "SalesSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PricePolicyVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNo = table.Column<int>(type: "int", nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PricePolicyVersions", x => x.Id);
                    table.UniqueConstraint("AK_PricePolicyVersions_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_PricePolicyVersions_Parties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "Parties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PricePolicyRates",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PricePolicyRates", x => new { x.VersionId, x.ProductId });
                    table.CheckConstraint("CK_PricePolicyRates_Rate", "[Rate] >= 0");
                    table.ForeignKey(
                        name: "FK_PricePolicyRates_PricePolicyVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "PricePolicyVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PricePolicyRates_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PricePolicyRates_ProductId",
                table: "PricePolicyRates",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PricePolicyRates_TenantId",
                table: "PricePolicyRates",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PricePolicyVersions_PartyId",
                table: "PricePolicyVersions",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_PricePolicyVersions_TenantId",
                table: "PricePolicyVersions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PricePolicyVersions_TenantId_PartyId_EffectiveDate",
                table: "PricePolicyVersions",
                columns: new[] { "TenantId", "PartyId", "EffectiveDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PricePolicyVersions_TenantId_PartyId_VersionNo",
                table: "PricePolicyVersions",
                columns: new[] { "TenantId", "PartyId", "VersionNo" },
                unique: true);

            RlsScripts.Apply(migrationBuilder, "032_price_policy.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "032_price_policy.down.sql");
            migrationBuilder.DropTable(
                name: "PricePolicyRates");

            migrationBuilder.DropTable(
                name: "PricePolicyVersions");

            migrationBuilder.DropColumn(
                name: "PolicyAllowManualRate",
                table: "SalesSettings");
        }
    }
}
