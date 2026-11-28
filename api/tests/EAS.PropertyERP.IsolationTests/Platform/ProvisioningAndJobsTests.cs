using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.IsolationTests.Harness;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.IsolationTests.Platform;

/// <summary>M01 §9 T14 (tenant-aware Hangfire job) and T15 (provisioning), plus the full platform → owner flow.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProvisioningAndJobsTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);

    private async Task<AuthClient> PlatformAsync()
    {
        var admin = await _data.UserAsync("platform", platformAdmin: true);
        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(admin.Email!);
        return client;
    }

    [Fact(DisplayName = "T14 Hangfire job for A touches only A rows (EF filter + RLS); suspended tenant skipped")]
    public async Task T14_TenantJobIsolation()
    {
        var t = await _data.TwoTenantsAsync();
        await _data.AuditRowAsync(t.A.Id);
        await _data.AuditRowAsync(t.B.Id);
        var jobs = factory.Services.GetRequiredService<IBackgroundJobClient>();

        var marker = Guid.NewGuid();
        jobs.Enqueue<ProbeTenantJob>(j => j.RunAsync(t.A.Id, marker));
        var seen = await WaitAsync(marker);
        Assert.Equal([t.A.Id], seen.EfVisible);
        Assert.Equal([t.A.Id], seen.RawSqlVisible);   // RLS backstop inside the job
        await using (var dbA = TestDatabase.CreateContext(t.A.Id))
            Assert.True(await dbA.AuditLogs.AnyAsync(a => a.Id == seen.WrittenRowId));

        await _data.SetTenantStatusAsync(t.B.Id, TenantStatus.Suspended);
        var skipped = Guid.NewGuid();
        jobs.Enqueue<ProbeTenantJob>(j => j.RunAsync(t.B.Id, skipped));
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(ProbeTenantJob.Seen.ContainsKey(skipped));
    }

    [Fact(DisplayName = "T15 Provisioning creates tenant, system roles and owner under the new tenant only; owner can join")]
    public async Task T15_Provisioning()
    {
        var existing = await _data.TwoTenantsAsync();
        var rolesBefore = (await _data.SystemRolesAsync(existing.A.Id)).Count;
        var platform = await PlatformAsync();
        var ownerEmail = $"owner.{Guid.NewGuid():N}@test.local";
        var code = $"t15-{Guid.NewGuid():N}"[..20];

        var organizationId = existing.A.OrganizationId;
        var created = await platform.PostAsync("/api/platform/tenants", new { organizationId, name = "Provisioned Co", code, ownerEmail, ownerFullName = "Prov Owner", limits = new { maxUsers = 10 } });
        Assert.Equal(201, created.Status);
        var tenantId = created.Body.GetProperty("id").GetGuid();
        Assert.Equal(3, created.Body.GetProperty("roles").GetInt32());
        Assert.Equal("Active", created.Body.GetProperty("status").GetString());   // enums serialize as names
        Assert.Equal("Invited", created.Body.GetProperty("owner").GetProperty("status").GetString());

        await using (var db = TestDatabase.CreateContext(tenantId))
            Assert.Equal(["Admin", "Owner", "Viewer"], await db.Roles.OrderBy(r => r.Name).Select(r => r.Name).ToListAsync());
        Assert.Equal(rolesBefore, (await _data.SystemRolesAsync(existing.A.Id)).Count);   // other tenants untouched
        await using (var db = TestDatabase.CreateContext(null, platform: true))
            Assert.True(await db.PlatformAuditLogs.AnyAsync(a => a.Action == "tenant.created" && a.TenantId == tenantId));

        Assert.Equal("tenant_code_taken", (await platform.PostAsync("/api/platform/tenants", new { organizationId, name = "Dup", code, ownerEmail = $"x.{Guid.NewGuid():N}@test.local" })).Code);

        var mail = await factory.Emails.WaitForAsync(ownerEmail, "invited");
        var token = Regex.Match(mail.Text, "token=([A-Za-z0-9_-]+)").Groups[1].Value;
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.PostAsync("/api/auth/invite/accept", new { token, fullName = "Prov Owner", password = "Owner-Pass#2026" })).Status);
        var me = await owner.GetAsync("/api/auth/me");
        Assert.True(me.Body.GetProperty("isOwner").GetBoolean());
        Assert.Equal(tenantId, me.Body.GetProperty("session").GetProperty("tenant").GetProperty("id").GetGuid());
    }

    [Fact(DisplayName = "Platform suspend/reactivate: members locked out on next request, restored after (T9 via API)")]
    public async Task SuspendReactivateViaApi()
    {
        var t = await _data.TwoTenantsAsync();
        var platform = await PlatformAsync();
        var member = new AuthClient(factory.CreateApiClient());
        await member.LoginAsync(t.OwnerA.Email!);
        Assert.Equal(200, (await member.GetAsync("/api/users")).Status);

        Assert.Equal(200, (await platform.PostAsync($"/api/platform/tenants/{t.A.Id}/suspend", new { reason = "Unpaid AMC" })).Status);
        Assert.Equal("tenant_suspended", (await member.GetAsync("/api/users")).Code);
        // Refresh is refused too: 403 tenant_suspended (the stale access token hits the tenant check first) or 401.
        var refresh = await member.PostAsync("/api/auth/refresh");
        Assert.Contains(refresh.Status, new[] { 401, 403 });
        Assert.False(refresh.Body.ValueKind == System.Text.Json.JsonValueKind.Object && refresh.Body.TryGetProperty("accessToken", out _));
        Assert.Equal("no_active_tenant", (await new AuthClient(factory.CreateApiClient()).LoginAsync(t.OwnerA.Email!)).Code);

        Assert.Equal(200, (await platform.PostAsync($"/api/platform/tenants/{t.A.Id}/reactivate")).Status);
        Assert.Equal(200, (await new AuthClient(factory.CreateApiClient()).LoginAsync(t.OwnerA.Email!)).Status);
    }

    [Fact(DisplayName = "Platform: owner reset-access signs owner out + emails reset; resend-invite rules; detail has counts only")]
    public async Task OwnerAccessAndDetail()
    {
        var t = await _data.TwoTenantsAsync();
        var platform = await PlatformAsync();
        var owner = new AuthClient(factory.CreateApiClient());
        await owner.LoginAsync(t.OwnerA.Email!);

        Assert.Equal("owner_already_active", (await platform.PostAsync($"/api/platform/tenants/{t.A.Id}/owner/resend-invite")).Code);
        Assert.Equal(204, (await platform.PostAsync($"/api/platform/tenants/{t.A.Id}/owner/reset-access")).Status);
        Assert.Equal("token_revoked", (await owner.GetAsync("/api/auth/me")).Code);
        await factory.Emails.WaitForAsync(t.OwnerA.Email!, "Reset");

        var detail = await platform.GetAsync($"/api/platform/tenants/{t.A.Id}");
        Assert.Equal(2, detail.Body.GetProperty("activeUsers").GetInt32());
        Assert.Equal(t.OwnerA.Email, detail.Body.GetProperty("owner").GetProperty("email").GetString());

        var list = await platform.GetAsync($"/api/platform/tenants?search={Uri.EscapeDataString(t.A.Code)}");
        Assert.Equal(1, list.Body.GetProperty("total").GetInt32());
        var audit = await platform.GetAsync($"/api/platform/audit?tenantId={t.A.Id}");
        Assert.Contains(audit.Body.GetProperty("items").EnumerateArray(), a => a.GetProperty("action").GetString() == "tenant.owner.access_reset");
    }

    [Fact(DisplayName = "Jobs dashboard: denied without the platform cookie, allowed after POST /api/platform/jobs-session")]
    public async Task JobsDashboardAccess()
    {
        var http = factory.CreateApiClient();
        Assert.Equal(401, (int)(await http.GetAsync("/jobs")).StatusCode);

        var platform = await PlatformAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/platform/jobs-session") { Content = new StringContent("") };
        request.Headers.Authorization = new("Bearer", platform.AccessToken);
        var session = await http.SendAsync(request);
        var cookie = session.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("eas_jobs="));
        using var dashboard = new HttpRequestMessage(HttpMethod.Get, "/jobs");
        dashboard.Headers.Add("Cookie", cookie[..cookie.IndexOf(';')]);
        Assert.Equal(200, (int)(await http.SendAsync(dashboard)).StatusCode);
    }

    private static async Task<ProbeTenantJob.Observation> WaitAsync(Guid marker)
    {
        for (var i = 0; i < 150; i++)
        {
            if (ProbeTenantJob.Seen.TryGetValue(marker, out var seen)) return seen;
            await Task.Delay(200);
        }
        throw new TimeoutException("Hangfire job did not run.");
    }
}
