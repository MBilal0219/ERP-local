using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Company;

/// <summary>General settings: date format, time zone and 12/24-hour time, per company, checked before they are kept.</summary>
[Collection(ApiCollection.Name)]
public sealed class GeneralSettingsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    [Fact(DisplayName = "General settings: defaults, saved per company, unknown format or time zone refused, saving needs Settings.Manage")]
    public async Task SavePerCompany()
    {
        var t = await data.TwoTenantsAsync();
        var (ownerA, ownerB) = (await LoginAsync(t.OwnerA.Email!), await LoginAsync(t.OwnerB.Email!));

        var start = (await ownerA.GetAsync("/api/settings/general")).Body;
        Assert.Equal("dd-MMM-yyyy", start.GetProperty("dateFormat").GetString());
        Assert.Equal("Asia/Karachi", start.GetProperty("timeZone").GetString());
        Assert.False(start.GetProperty("use12Hour").GetBoolean());

        var saved = await ownerA.PutAsync("/api/settings/general", new { dateFormat = "dd/MM/yyyy", timeZone = "Asia/Dubai", use12Hour = true });
        Assert.True(saved.Status == 200, saved.Status + " " + saved.Body);
        var again = (await ownerA.GetAsync("/api/settings/general")).Body;
        Assert.Equal("dd/MM/yyyy", again.GetProperty("dateFormat").GetString());
        Assert.Equal("Asia/Dubai", again.GetProperty("timeZone").GetString());
        Assert.True(again.GetProperty("use12Hour").GetBoolean());
        // The other company keeps its own.
        Assert.Equal("Asia/Karachi", (await ownerB.GetAsync("/api/settings/general")).Body.GetProperty("timeZone").GetString());

        Assert.Equal(400, (await ownerA.PutAsync("/api/settings/general", new { dateFormat = "yyyy/dd", timeZone = "Asia/Dubai", use12Hour = false })).Status);
        Assert.Equal(400, (await ownerA.PutAsync("/api/settings/general", new { dateFormat = "dd/MM/yyyy", timeZone = "Mars/Base", use12Hour = false })).Status);

        // A plain member reads the settings (every screen formats dates) but cannot change them.
        var member = await LoginAsync((await data.MemberWithRoleAsync(t.A.Id, "Viewer", "gs-viewer")).Email!);
        Assert.Equal(200, (await member.GetAsync("/api/settings/general")).Status);
        Assert.Equal(403, (await member.PutAsync("/api/settings/general", new { dateFormat = "dd/MM/yyyy", timeZone = "Asia/Dubai", use12Hour = false })).Status);
    }
}
