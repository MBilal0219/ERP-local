using System;
using EAS.PropertyERP.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveProperty : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The property module (plazas and units, parked since 2026-11-28) is removed. Its switch, permissions and
            // grants go too; rows of every tenant, so RLS is opened for this batch only.
            migrationBuilder.Sql("""
                EXEC sp_set_session_context N'IsPlatform', 1;
                DELETE FROM dbo.TenantModules WHERE ModuleCode = N'PROPERTY';
                DELETE FROM dbo.RolePermissions WHERE PermissionCode IN (N'Plazas.View', N'Plazas.Manage');
                DELETE FROM dbo.UserPermissionOverrides WHERE PermissionCode IN (N'Plazas.View', N'Plazas.Manage');
                DELETE FROM dbo.Permissions WHERE Code IN (N'Plazas.View', N'Plazas.Manage');
                EXEC sp_set_session_context N'IsPlatform', NULL;
                """);
            RlsScripts.Apply(migrationBuilder, "003_property_tables.down.sql");
            RlsScripts.Apply(migrationBuilder, "025_remove_property.sql");

            migrationBuilder.DropTable(
                name: "Units");

            migrationBuilder.DropTable(
                name: "UserPlazaAccess");

            migrationBuilder.DropTable(
                name: "Plazas");

            migrationBuilder.DropColumn(
                name: "MaxPlazas",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "MaxUnits",
                table: "Tenants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxPlazas",
                table: "Tenants",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxUnits",
                table: "Tenants",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Plazas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Floors = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Plazas", x => x.Id);
                    table.UniqueConstraint("AK_Plazas_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "UserPlazaAccess",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlazaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserPlazaAccess", x => new { x.TenantId, x.UserId, x.PlazaId });
                    table.ForeignKey(
                        name: "FK_UserPlazaAccess_TenantMemberships_TenantId_UserId",
                        columns: x => new { x.TenantId, x.UserId },
                        principalTable: "TenantMemberships",
                        principalColumns: new[] { "TenantId", "UserId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Units",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AreaSqFt = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Floor = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    MonthlyRent = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    OccupantName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PlazaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SalePrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    UnitNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Units", x => x.Id);
                    table.UniqueConstraint("AK_Units_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_Units_Plazas_TenantId_PlazaId",
                        columns: x => new { x.TenantId, x.PlazaId },
                        principalTable: "Plazas",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Plazas_TenantId",
                table: "Plazas",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Plazas_TenantId_Name",
                table: "Plazas",
                columns: new[] { "TenantId", "Name" },
                unique: true,
                filter: "[DeletedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Units_TenantId",
                table: "Units",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Units_TenantId_PlazaId_UnitNo",
                table: "Units",
                columns: new[] { "TenantId", "PlazaId", "UnitNo" },
                unique: true,
                filter: "[DeletedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserPlazaAccess_TenantId",
                table: "UserPlazaAccess",
                column: "TenantId");

            RlsScripts.Apply(migrationBuilder, "003_property_tables.sql");
            RlsScripts.Apply(migrationBuilder, "025_remove_property.down.sql");
        }
    }
}
