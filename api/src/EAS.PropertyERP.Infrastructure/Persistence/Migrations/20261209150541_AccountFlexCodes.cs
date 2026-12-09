using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EAS.PropertyERP.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountFlexCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing charts get eas-accounts flex codes: digits only, the parent's code plus three digits per level,
            // numbered in today's order (groups first, then accounts). Codes are unique, so park them first.
            migrationBuilder.Sql(Recode("""
                RIGHT('00' + CAST(ROW_NUMBER() OVER (PARTITION BY TenantId, ParentId ORDER BY IsPostable, Code) AS varchar(4)), 3)
                """, ""));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to dashed codes: groups two digits, accounts four, each numbered on its own.
            migrationBuilder.Sql(Recode("""
                CASE WHEN IsPostable = 1
                     THEN RIGHT('000' + CAST(ROW_NUMBER() OVER (PARTITION BY TenantId, ParentId, IsPostable ORDER BY Code) AS varchar(5)), 4)
                     ELSE RIGHT('0' + CAST(ROW_NUMBER() OVER (PARTITION BY TenantId, ParentId, IsPostable ORDER BY Code) AS varchar(5)), 2) END
                """, "-"));
        }

        /// <summary>Rebuilds every account code from the root down: parent code + separator + the node's own part.</summary>
        private static string Recode(string ownPart, string separator) => $"""
            EXEC sp_set_session_context N'IsPlatform', 1;
            WITH numbered AS (
                SELECT Id, TenantId, ParentId, {ownPart} AS Part
                FROM dbo.AccountNodes WHERE ParentId IS NOT NULL
            ), tree AS (
                SELECT Id, TenantId, CAST(Code AS nvarchar(60)) AS NewCode FROM dbo.AccountNodes WHERE ParentId IS NULL
                UNION ALL
                SELECT c.Id, c.TenantId, CAST(t.NewCode + N'{separator}' + c.Part AS nvarchar(60))
                FROM numbered c JOIN tree t ON t.TenantId = c.TenantId AND t.Id = c.ParentId
            )
            SELECT Id, TenantId, NewCode INTO #recode FROM tree OPTION (MAXRECURSION 20);
            UPDATE n SET Code = N'~' + REPLACE(CAST(n.Id AS nvarchar(36)), N'-', N'')
            FROM dbo.AccountNodes n JOIN #recode r ON r.TenantId = n.TenantId AND r.Id = n.Id;
            UPDATE n SET Code = r.NewCode
            FROM dbo.AccountNodes n JOIN #recode r ON r.TenantId = n.TenantId AND r.Id = n.Id;
            DROP TABLE #recode;
            EXEC sp_set_session_context N'IsPlatform', NULL;
            """;

    }
}
