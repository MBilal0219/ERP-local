using System.Text.Json;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Auth;

/// <summary>M02 §6.5a "My sessions": list my devices, sign one or all other devices out — never anyone else's.</summary>
[Collection(ApiCollection.Name)]
public sealed class AccountSessionsTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);
    private AuthClient NewClient() => new(factory.CreateApiClient());

    [Fact(DisplayName = "Sessions: I see only my own active devices, the current one first and marked")]
    public async Task ListsOnlyOwnSessions()
    {
        var t = await _data.TwoTenantsAsync();
        var laptop = NewClient();
        await laptop.LoginAsync(t.OwnerA.Email!);
        var phone = NewClient();
        await phone.LoginAsync(t.OwnerA.Email!);
        await NewClient().LoginAsync(t.OwnerB.Email!);   // someone else

        var list = await laptop.GetAsync("/api/auth/sessions");
        Assert.Equal(200, list.Status);
        var rows = list.Body.EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        Assert.True(rows[0].GetProperty("current").GetBoolean());
        Assert.False(rows[1].GetProperty("current").GetBoolean());
        Assert.All(rows, r => Assert.Equal(t.A.Name, r.GetProperty("workspace").GetString()));
    }

    [Fact(DisplayName = "Sessions: signing another device out ends it at once; current or foreign sessions are 404")]
    public async Task RevokeOne()
    {
        var t = await _data.TwoTenantsAsync();
        var laptop = NewClient();
        await laptop.LoginAsync(t.OwnerA.Email!);
        var phone = NewClient();
        await phone.LoginAsync(t.OwnerA.Email!);
        var stranger = NewClient();
        await stranger.LoginAsync(t.OwnerB.Email!);

        var rows = (await laptop.GetAsync("/api/auth/sessions")).Body.EnumerateArray().ToList();
        var currentId = IdOf(rows.Single(r => r.GetProperty("current").GetBoolean()));
        var phoneId = IdOf(rows.Single(r => !r.GetProperty("current").GetBoolean()));
        var strangerId = IdOf((await stranger.GetAsync("/api/auth/sessions")).Body.EnumerateArray().Single());

        Assert.Equal(404, (await laptop.DeleteAsync($"/api/auth/sessions/{currentId}")).Status);
        Assert.Equal(404, (await laptop.DeleteAsync($"/api/auth/sessions/{strangerId}")).Status);
        Assert.Equal(200, (await stranger.GetAsync("/api/auth/me")).Status);

        Assert.Equal(204, (await laptop.DeleteAsync($"/api/auth/sessions/{phoneId}")).Status);
        var me = await phone.GetAsync("/api/auth/me");
        Assert.Equal(401, me.Status);
        Assert.Equal(AuthErrors.SessionRevoked, me.Code);
        Assert.Equal(200, (await laptop.GetAsync("/api/auth/me")).Status);
        Assert.Single((await laptop.GetAsync("/api/auth/sessions")).Body.EnumerateArray());
    }

    [Fact(DisplayName = "Sessions: 'sign out all other devices' keeps only this one")]
    public async Task RevokeOthers()
    {
        var t = await _data.TwoTenantsAsync();
        var laptop = NewClient();
        await laptop.LoginAsync(t.OwnerA.Email!);
        var phone = NewClient();
        await phone.LoginAsync(t.OwnerA.Email!);
        var tablet = NewClient();
        await tablet.LoginAsync(t.OwnerA.Email!);

        var result = await laptop.PostAsync("/api/auth/sessions/revoke-others");
        Assert.Equal(200, result.Status);
        Assert.Equal(2, result.Body.GetProperty("revoked").GetInt32());
        Assert.Equal(401, (await phone.GetAsync("/api/auth/me")).Status);
        Assert.Equal(401, (await tablet.GetAsync("/api/auth/me")).Status);
        Assert.Equal(200, (await laptop.GetAsync("/api/auth/me")).Status);
    }

    [Fact(DisplayName = "Sessions: device names come from the user agent; private addresses count as local")]
    public void DescribesDevices()
    {
        var chrome = DeviceDescription.Parse("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        Assert.Equal(new DeviceDescription("desktop", "Chrome", "Windows"), chrome);
        var iphone = DeviceDescription.Parse("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1");
        Assert.Equal(new DeviceDescription("mobile", "Safari", "iOS"), iphone);
        var tablet = DeviceDescription.Parse("Mozilla/5.0 (Linux; Android 14; SM-X710) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        Assert.Equal("tablet", tablet.Kind);
        Assert.Equal("unknown", DeviceDescription.Parse(null).Kind);

        Assert.True(AccountSessionService.IsLocalAddress("::1"));
        Assert.True(AccountSessionService.IsLocalAddress("::ffff:192.168.1.20"));
        Assert.True(AccountSessionService.IsLocalAddress("10.0.0.5"));
        Assert.False(AccountSessionService.IsLocalAddress("39.45.10.2"));
        Assert.Equal("192.168.1.20", AccountSessionService.PlainAddress("::ffff:192.168.1.20"));
    }

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();
}
