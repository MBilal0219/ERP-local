using Dapper;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.IsolationTests.Harness;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.IsolationTests;

/// <summary>
/// M01 §9 Two-Tenant Isolation Suite. Until tenant business tables exist (M03+), the tenant-owned
/// AuditLog table is the subject (it carries the named filter, SaveChanges guards and RLS policy).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class IsolationTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);

    [Fact(DisplayName = "T1 Tenant A lists only A's rows")]
    public async Task T1_ListOnlyOwnRows()
    {
        var t = await _data.TwoTenantsAsync();
        await _data.AuditRowAsync(t.A.Id);
        await _data.AuditRowAsync(t.B.Id);

        await using var db = TestDatabase.CreateContext(t.A.Id);
        var tenants = await db.AuditLogs.Select(a => a.TenantId).Distinct().ToListAsync();
        Assert.Equal([t.A.Id], tenants);

        // API level (M01 §9 wording): A lists roles → only A's roles.
        var rolesA = await _data.SystemRolesAsync(t.A.Id);
        var rolesB = await _data.SystemRolesAsync(t.B.Id);
        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(t.OwnerA.Email!);
        var listed = (await client.GetAsync("/api/roles")).Body.EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
        Assert.All(rolesA.Values, r => Assert.Contains(r.Id, listed));
        Assert.All(rolesB.Values, r => Assert.DoesNotContain(r.Id, listed));
    }

    [Fact(DisplayName = "T2 Tenant A reading B's row by id gets nothing (404, not 403)")]
    public async Task T2_GetOtherTenantsRowById()
    {
        var t = await _data.TwoTenantsAsync();
        var bRow = await _data.AuditRowAsync(t.B.Id);

        await using (var db = TestDatabase.CreateContext(t.A.Id))
            Assert.Null(await db.AuditLogs.FirstOrDefaultAsync(a => a.Id == bRow));

        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(t.OwnerA.Email!);
        var response = await client.GetAsync($"/api/test-probe/{bRow}");
        Assert.Equal(404, response.Status);

        var bAdmin = (await _data.SystemRolesAsync(t.B.Id))["Admin"].Id;
        var role = await client.GetAsync($"/api/roles/{bAdmin}");
        Assert.Equal(404, role.Status);
        Assert.Equal("role_not_found", role.Code);
    }

    [Fact(DisplayName = "T3 Tenant A update/delete of B's row changes nothing")]
    public async Task T3_UpdateDeleteOtherTenantsRow()
    {
        var t = await _data.TwoTenantsAsync();
        var bRow = await _data.AuditRowAsync(t.B.Id, "original");

        await using (var db = TestDatabase.CreateContext(t.A.Id))
        {
            Assert.Equal(0, await db.AuditLogs.Where(a => a.Id == bRow).ExecuteUpdateAsync(s => s.SetProperty(a => a.Action, "hacked")));
            Assert.Equal(0, await db.AuditLogs.Where(a => a.Id == bRow).ExecuteDeleteAsync());
            // Raw SQL bypasses the EF filter — RLS filter predicate still hides the row.
            Assert.Equal(0, await db.Database.ExecuteSqlAsync($"UPDATE dbo.AuditLog SET Action = 'hacked' WHERE Id = {bRow}"));
            Assert.Equal(0, await db.Database.ExecuteSqlAsync($"DELETE FROM dbo.AuditLog WHERE Id = {bRow}"));
        }

        await using var dbB = TestDatabase.CreateContext(t.B.Id);
        Assert.Equal("original", (await dbB.AuditLogs.SingleAsync(a => a.Id == bRow)).Action);

        // API level: A PUT/DELETE of B's custom role → 404, B's role unchanged.
        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(t.OwnerB.Email!);
        var created = await client.PostAsync("/api/roles", new { name = "Cashier", permissions = new[] { "Users.View" } });
        var bRole = created.Body.GetProperty("id").GetGuid();

        await client.LoginAsync(t.OwnerA.Email!);
        using var put = new HttpRequestMessage(HttpMethod.Put, $"/api/roles/{bRole}") { Content = System.Net.Http.Json.JsonContent.Create(new { name = "Hacked", permissions = Array.Empty<string>() }) };
        Assert.Equal(404, await client.SendRawAsync(put));
        using var del = new HttpRequestMessage(HttpMethod.Delete, $"/api/roles/{bRole}");
        Assert.Equal(404, await client.SendRawAsync(del));

        await client.LoginAsync(t.OwnerB.Email!);
        var still = await client.GetAsync($"/api/roles/{bRole}");
        Assert.Equal("Cashier", still.Str("name"));
    }

    [Fact(DisplayName = "T4 Tenant A inserting a row with TenantId = B is rejected; empty TenantId is stamped A")]
    public async Task T4_InsertWithForeignTenantId()
    {
        var t = await _data.TwoTenantsAsync();

        await using var db = TestDatabase.CreateContext(t.A.Id);
        db.AuditLogs.Add(new AuditLog { Id = Uuid.New(), TenantId = t.B.Id, Action = "x", At = DateTimeOffset.UtcNow });
        await Assert.ThrowsAsync<CrossTenantWriteException>(() => db.SaveChangesAsync());

        db.ChangeTracker.Clear();
        var stamped = new AuditLog { Id = Uuid.New(), Action = "y", At = DateTimeOffset.UtcNow };
        db.AuditLogs.Add(stamped);
        await db.SaveChangesAsync();
        Assert.Equal(t.A.Id, stamped.TenantId);

        stamped.TenantId = t.B.Id;   // TenantId is immutable
        await Assert.ThrowsAsync<CrossTenantWriteException>(() => db.SaveChangesAsync());
    }

    [Fact(DisplayName = "T5 Dapper query without tenant WHERE under A returns only A rows (RLS)")]
    public async Task T5_DapperWithoutWhereIsFilteredByRls()
    {
        var t = await _data.TwoTenantsAsync();
        await _data.AuditRowAsync(t.A.Id);
        await _data.AuditRowAsync(t.B.Id);

        await using var db = TestDatabase.CreateContext(t.A.Id);
        await db.Database.OpenConnectionAsync();   // interceptor sets SESSION_CONTEXT
        var connection = db.Database.GetDbConnection();
        var tenantIds = (await connection.QueryAsync<Guid>("SELECT DISTINCT TenantId FROM dbo.AuditLog")).ToList();

        Assert.Equal([t.A.Id], tenantIds);
    }

    [Fact(DisplayName = "T6 Raw SQL insert with B's TenantId under A is blocked by RLS")]
    public async Task T6_RawInsertBlockedByRls()
    {
        var t = await _data.TwoTenantsAsync();

        await using var db = TestDatabase.CreateContext(t.A.Id);
        var ex = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlAsync(
            $"INSERT INTO dbo.AuditLog (Id, TenantId, Action, At) VALUES ({Uuid.New()}, {t.B.Id}, 'smuggled', SYSDATETIMEOFFSET())"));
        Assert.Contains("block predicate", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "T7 Pooled connection reuse: A then B then anonymous each see only their own rows")]
    public async Task T7_PooledConnectionReuse()
    {
        var t = await _data.TwoTenantsAsync();
        await _data.AuditRowAsync(t.A.Id);
        await _data.AuditRowAsync(t.B.Id);

        // A dedicated pool of size 1 guarantees the same physical connection is reused.
        var pooled = new SqlConnectionStringBuilder(TestDatabase.ConnectionString)
        {
            ApplicationName = $"t7-{Guid.NewGuid():N}", MaxPoolSize = 1, Pooling = true,
        }.ConnectionString;

        async Task<(List<Guid> Visible, int Spid)> Probe(Guid? tenant)
        {
            await using var db = TestDatabase.CreateContext(tenant, connectionString: pooled);
            await db.Database.OpenConnectionAsync();
            var c = db.Database.GetDbConnection();
            var spid = await c.ExecuteScalarAsync<int>("SELECT @@SPID");
            var visible = (await c.QueryAsync<Guid>("SELECT DISTINCT TenantId FROM dbo.AuditLog")).ToList();
            return (visible, spid);
        }

        var a = await Probe(t.A.Id);
        var b = await Probe(t.B.Id);
        var anon = await Probe(null);

        Assert.Equal(a.Spid, b.Spid);            // same physical connection
        Assert.Equal([t.A.Id], a.Visible);
        Assert.Equal([t.B.Id], b.Visible);
        Assert.Empty(anon.Visible);
    }

    [Fact(DisplayName = "T8 both@ with a token for A cannot read B until switch-tenant")]
    public async Task T8_MultiTenantUserSeesOnlySelectedTenant()
    {
        var t = await _data.TwoTenantsAsync();
        await _data.AuditRowAsync(t.A.Id);
        await _data.AuditRowAsync(t.B.Id);
        var client = new AuthClient(factory.CreateApiClient());

        var login = await client.LoginAsync(t.Both.Email!);
        Assert.True(login.Body.GetProperty("requiresTenantSelection").GetBoolean());
        var selected = await client.PostAsync("/api/auth/select-tenant", new { tenantId = t.A.Id }, bearer: login.Str("preAuthToken"));
        Assert.Equal(200, selected.Status);

        var probeA = await client.GetAsync("/api/test-probe");
        Assert.Equal(t.A.Id, probeA.Body.GetProperty("tenantId").GetGuid());
        Assert.All(probeA.Body.GetProperty("visibleTenantIds").EnumerateArray(), id => Assert.Equal(t.A.Id, id.GetGuid()));

        Assert.Equal(200, (await client.PostAsync("/api/auth/switch-tenant", new { tenantId = t.B.Id })).Status);
        var probeB = await client.GetAsync("/api/test-probe");
        Assert.Equal(t.B.Id, probeB.Body.GetProperty("tenantId").GetGuid());
        Assert.All(probeB.Body.GetProperty("visibleTenantIds").EnumerateArray(), id => Assert.Equal(t.B.Id, id.GetGuid()));
    }

    [Fact(DisplayName = "T9 Suspending tenant A blocks A's existing token on the next request")]
    public async Task T9_SuspendedTenantTokenRejected()
    {
        var t = await _data.TwoTenantsAsync();
        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(t.OwnerA.Email!);
        Assert.Equal(200, (await client.GetAsync("/api/test-probe")).Status);

        await _data.SetTenantStatusAsync(t.A.Id, TenantStatus.Suspended);

        var response = await client.GetAsync("/api/test-probe");
        Assert.Equal(403, response.Status);
        Assert.Equal("tenant_suspended", response.Code);
    }

    [Fact(DisplayName = "T10 Deactivated membership blocks the user's token on the next request")]
    public async Task T10_DeactivatedMembershipRejected()
    {
        var t = await _data.TwoTenantsAsync();
        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(t.OwnerA.Email!);

        await _data.SetMembershipActiveAsync(t.A.Id, t.OwnerA.Id, false);

        var response = await client.GetAsync("/api/test-probe");
        Assert.Equal(403, response.Status);
        Assert.Equal("membership_inactive", response.Code);
    }

    [Fact(DisplayName = "T11 Tenant token calling /api/platform/* gets 403")]
    public async Task T11_TenantTokenOnPlatformRoute()
    {
        var t = await _data.TwoTenantsAsync();
        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(t.OwnerA.Email!);

        var response = await client.GetAsync("/api/platform/tenants");
        Assert.Equal(403, response.Status);
        Assert.Equal("tenant_token_not_allowed", response.Code);
    }

    [Fact(DisplayName = "T12 Platform token calling a tenant endpoint gets 403")]
    public async Task T12_PlatformTokenOnTenantRoute()
    {
        var admin = await _data.UserAsync("platform", platformAdmin: true);
        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(admin.Email!);

        var response = await client.GetAsync("/api/test-probe");
        Assert.Equal(403, response.Status);
        Assert.Equal("platform_token_not_allowed", response.Code);
    }

    [Fact(DisplayName = "T13 No tenant context: zero tenant rows, writes rejected, anonymous HTTP 401")]
    public async Task T13_AnonymousFailsClosed()
    {
        var t = await _data.TwoTenantsAsync();
        await _data.AuditRowAsync(t.A.Id);

        await using (var db = TestDatabase.CreateContext(null))
        {
            Assert.Equal(0, await db.AuditLogs.CountAsync());
            Assert.Equal(0, await db.AuditLogs.IgnoreQueryFilters([EAS.PropertyERP.Infrastructure.Persistence.AppDbContext.TenantFilter]).CountAsync());
            db.AuditLogs.Add(new AuditLog { Id = Uuid.New(), Action = "x", At = DateTimeOffset.UtcNow });
            await Assert.ThrowsAsync<TenantContextMissingException>(() => db.SaveChangesAsync());
        }

        var anonymous = await new AuthClient(factory.CreateApiClient()).GetAsync("/api/test-probe");
        Assert.Equal(401, anonymous.Status);
    }
}
