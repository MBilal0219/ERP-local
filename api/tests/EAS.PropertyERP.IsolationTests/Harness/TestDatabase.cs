using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Infrastructure.Persistence.Interceptors;
using EAS.PropertyERP.Infrastructure.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace EAS.PropertyERP.IsolationTests.Harness;

/// <summary>
/// The isolation suite runs against a REAL SQL Server database (RLS cannot be tested on InMemory/SQLite).
/// Connection string: ConnectionStrings:Test from the Api project's user-secrets, or env var
/// ConnectionStrings__Test (CI). The database name must end with "_Test" — the harness wipes it.
/// </summary>
public static class TestDatabase
{
    private static readonly Lazy<string> Cs = new(() =>
    {
        var config = new ConfigurationBuilder()
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build();
        var cs = config.GetConnectionString("Test");
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException("ConnectionStrings:Test is not configured (user-secrets of EAS.PropertyERP.Api).");

        var db = new SqlConnectionStringBuilder(cs).InitialCatalog;
        if (!db.EndsWith("_Test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing to run: the test database name must end with '_Test'.");
        return cs;
    });

    public static string ConnectionString => Cs.Value;

    /// <summary>Drops every object (RLS policy, FKs, tables) and re-applies all migrations from scratch.</summary>
    public static async Task ResetAsync()
    {
        await using (var connection = new SqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = 'TenantPolicy') DROP SECURITY POLICY security.TenantPolicy;
                DROP FUNCTION IF EXISTS security.fn_tenant_access;
                IF SCHEMA_ID('security') IS NOT NULL DROP SCHEMA security;
                DECLARE @sql nvarchar(max) = N'';
                SELECT @sql += N'ALTER TABLE ' + QUOTENAME(s.name) + '.' + QUOTENAME(t.name) + ' DROP CONSTRAINT ' + QUOTENAME(f.name) + ';'
                  FROM sys.foreign_keys f JOIN sys.tables t ON f.parent_object_id = t.object_id JOIN sys.schemas s ON t.schema_id = s.schema_id;
                EXEC sp_executesql @sql;
                SET @sql = N'';
                SELECT @sql += N'DROP TABLE ' + QUOTENAME(s.name) + '.' + QUOTENAME(t.name) + ';'
                  FROM sys.tables t JOIN sys.schemas s ON t.schema_id = s.schema_id;
                EXEC sp_executesql @sql;
                """;
            await command.ExecuteNonQueryAsync();
        }

        await using var db = CreateContext(null);
        await db.Database.MigrateAsync();
    }

    /// <summary>A DbContext running as a tenant (tenantId), as the platform (platform=true), or anonymous (neither).</summary>
    public static AppDbContext CreateContext(Guid? tenantId, bool platform = false, string? connectionString = null)
    {
        var tenant = new TenantContext();
        if (tenantId is { } id) tenant.SetTenant(id, Guid.Empty);
        else if (platform) tenant.SetPlatform(Guid.Empty);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString ?? ConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(tenant))
            .Options;
        return new AppDbContext(options, tenant);
    }
}
