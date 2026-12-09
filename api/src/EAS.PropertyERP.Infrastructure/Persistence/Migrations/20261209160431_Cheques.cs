using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Cheques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Cheques",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Direction = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ChequeNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    BankName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EndorsedToAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ChequeDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EntryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Narration = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cheques", x => x.Id);
                    table.UniqueConstraint("AK_Cheques_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Cheques_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_Cheques_AccountNodes_TenantId_AccountId",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalTable: "AccountNodes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_AccountNodes_TenantId_BankAccountId",
                        columns: x => new { x.TenantId, x.BankAccountId },
                        principalTable: "AccountNodes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_AccountNodes_TenantId_EndorsedToAccountId",
                        columns: x => new { x.TenantId, x.EndorsedToAccountId },
                        principalTable: "AccountNodes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_Branches_TenantId_BranchId",
                        columns: x => new { x.TenantId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_JournalEntries_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalTable: "JournalEntries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_Parties_TenantId_PartyId",
                        columns: x => new { x.TenantId, x.PartyId },
                        principalTable: "Parties",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChequeEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChequeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChequeEvents", x => x.Id);
                    table.UniqueConstraint("AK_ChequeEvents_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_ChequeEvents_Cheques_TenantId_ChequeId",
                        columns: x => new { x.TenantId, x.ChequeId },
                        principalTable: "Cheques",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeEvents_JournalEntries_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalTable: "JournalEntries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChequeEvents_TenantId",
                table: "ChequeEvents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeEvents_TenantId_ChequeId",
                table: "ChequeEvents",
                columns: new[] { "TenantId", "ChequeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChequeEvents_TenantId_JournalEntryId",
                table: "ChequeEvents",
                columns: new[] { "TenantId", "JournalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId",
                table: "Cheques",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_AccountId",
                table: "Cheques",
                columns: new[] { "TenantId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_BankAccountId",
                table: "Cheques",
                columns: new[] { "TenantId", "BankAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_BranchId",
                table: "Cheques",
                columns: new[] { "TenantId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_ChequeNo",
                table: "Cheques",
                columns: new[] { "TenantId", "ChequeNo" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_Direction_Status_ChequeDate",
                table: "Cheques",
                columns: new[] { "TenantId", "Direction", "Status", "ChequeDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_EndorsedToAccountId",
                table: "Cheques",
                columns: new[] { "TenantId", "EndorsedToAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_JournalEntryId",
                table: "Cheques",
                columns: new[] { "TenantId", "JournalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_TenantId_PartyId",
                table: "Cheques",
                columns: new[] { "TenantId", "PartyId" });

            RlsScripts.Apply(migrationBuilder, "007_cheque_tables.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RlsScripts.Apply(migrationBuilder, "007_cheque_tables.down.sql");

            migrationBuilder.DropTable(
                name: "ChequeEvents");

            migrationBuilder.DropTable(
                name: "Cheques");
        }
    }
}
