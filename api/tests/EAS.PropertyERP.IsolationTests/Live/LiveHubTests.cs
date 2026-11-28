using System.Collections.Concurrent;
using System.Net.Http.Headers;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.IsolationTests.Harness;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace EAS.PropertyERP.IsolationTests.Live;

/// <summary>
/// ERP module 01 §3: every committed write is announced (LiveChangesInterceptor) to the writer's tenant only;
/// account events go to that user's own connections; platform events to platform admins only.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LiveHubTests(ApiFactory factory)
{
    private const string Hub = "https://localhost/api/hubs/live";
    private readonly TestData _data = new(factory);
    private AuthClient NewClient() => new(factory.CreateApiClient());

    [Fact(DisplayName = "Live: a change in tenant A reaches every A session and nothing reaches tenant B")]
    public async Task ChangeReachesOnlyOwnTenant()
    {
        var t = await _data.TwoTenantsAsync();
        var writer = NewClient();
        await writer.LoginAsync(t.OwnerA.Email!);
        var otherA = NewClient();
        await otherA.LoginAsync(t.OwnerA.Email!);   // second browser, same tenant
        var tenantB = NewClient();
        await tenantB.LoginAsync(t.OwnerB.Email!);

        await using var a = await ConnectAsync(otherA.AccessToken!);
        await using var b = await ConnectAsync(tenantB.AccessToken!);

        var created = await writer.PostAsync("/api/roles", new { name = $"Live {Guid.NewGuid():N}", permissions = Array.Empty<string>() });
        Assert.Equal(201, created.Status);
        var roleId = created.Body.GetProperty("id").GetGuid();

        var roles = await a.WaitForAsync(LiveTopics.RolesChanged);
        Assert.Equal([roleId], roles.Ids);
        await a.WaitForAsync(LiveTopics.PermissionsChanged);
        await a.WaitForAsync(LiveTopics.AuditChanged);   // the audit row of the same action, raised by its own commit
        await a.WaitForAsync(LiveTopics.DashboardChanged);

        await Task.Delay(500);   // give a wrongly routed event time to arrive
        Assert.Empty(b.Received);
    }

    [Fact(DisplayName = "Live: a new sign-in reaches only that user's own connections")]
    public async Task SessionEventsReachOnlyTheUser()
    {
        var t = await _data.TwoTenantsAsync();
        var first = NewClient();
        await first.LoginAsync(t.OwnerA.Email!);
        var other = NewClient();
        await other.LoginAsync(t.OwnerB.Email!);
        await using var mine = await ConnectAsync(first.AccessToken!);
        await using var theirs = await ConnectAsync(other.AccessToken!);

        await NewClient().LoginAsync(t.OwnerA.Email!);   // the same user signs in on a second device

        Assert.NotEmpty((await mine.WaitForAsync(LiveTopics.SessionsChanged)).Ids);
        await Task.Delay(500);
        Assert.DoesNotContain(theirs.Received, e => e.Topic == LiveTopics.SessionsChanged);
    }

    [Fact(DisplayName = "Live: platform admins hear platform topics, never tenant data topics; tenants never hear platform events")]
    public async Task PlatformGroupIsSeparate()
    {
        var t = await _data.TwoTenantsAsync();
        var admin = await _data.UserAsync("platform", platformAdmin: true);
        var platform = NewClient();
        await platform.LoginAsync(admin.Email!);
        var writer = NewClient();
        await writer.LoginAsync(t.OwnerA.Email!);
        var tenantB = NewClient();
        await tenantB.LoginAsync(t.OwnerB.Email!);
        await using var p = await ConnectAsync(platform.AccessToken!);
        await using var b = await ConnectAsync(tenantB.AccessToken!);

        var created = await writer.PostAsync("/api/roles", new { name = $"Live {Guid.NewGuid():N}", permissions = Array.Empty<string>() });
        Assert.Equal(201, created.Status);

        Assert.Contains(t.A.Id, (await p.WaitForAsync(LiveTopics.TenantsChanged)).Ids);   // role counts on the tenant screens
        await Task.Delay(500);
        Assert.DoesNotContain(p.Received, e => e.Topic is LiveTopics.RolesChanged or LiveTopics.UsersChanged or LiveTopics.PermissionsChanged);
        Assert.Empty(b.Received);
    }

    [Fact(DisplayName = "Live: the hub takes ?access_token, other endpoints never do; platform tokens may connect")]
    public async Task QueryTokenOnlyOnHubPath()
    {
        var t = await _data.TwoTenantsAsync();
        var owner = NewClient();
        await owner.LoginAsync(t.OwnerA.Email!);
        var token = Uri.EscapeDataString(owner.AccessToken!);
        var http = factory.CreateApiClient();

        var negotiate = await http.PostAsync($"/api/hubs/live/negotiate?negotiateVersion=1&access_token={token}", null);
        Assert.Equal(200, (int)negotiate.StatusCode);
        Assert.Equal(401, (int)(await http.GetAsync($"/api/roles?access_token={token}")).StatusCode);
        Assert.Equal(401, (int)(await http.PostAsync("/api/hubs/live/negotiate?negotiateVersion=1", null)).StatusCode);

        var admin = await _data.UserAsync("platform", platformAdmin: true);
        var platform = NewClient();
        await platform.LoginAsync(admin.Email!);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/hubs/live/negotiate?negotiateVersion=1");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", platform.AccessToken);
        Assert.Equal(200, (int)(await http.SendAsync(request)).StatusCode);
    }

    private async Task<LiveListener> ConnectAsync(string accessToken)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(Hub, o =>
            {
                o.Transports = HttpTransportType.LongPolling;   // TestServer has no real sockets
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();
        var listener = new LiveListener(connection);
        await connection.StartAsync();
        return listener;
    }

    private sealed class LiveListener : IAsyncDisposable
    {
        private readonly HubConnection _connection;
        public ConcurrentQueue<LiveEvent> Received { get; } = new();

        public LiveListener(HubConnection connection)
        {
            _connection = connection;
            connection.On<LiveEvent>("live", Received.Enqueue);
        }

        public async Task<LiveEvent> WaitForAsync(string topic)
        {
            for (var i = 0; i < 100; i++)
            {
                if (Received.FirstOrDefault(e => e.Topic == topic) is { } match) return match;
                await Task.Delay(50);
            }
            throw new TimeoutException($"No live event '{topic}'.");
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }
}
