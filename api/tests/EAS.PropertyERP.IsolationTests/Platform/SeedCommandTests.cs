using EAS.PropertyERP.Infrastructure.Seeding;
using EAS.PropertyERP.IsolationTests.Harness;
using Microsoft.Extensions.Configuration;

namespace EAS.PropertyERP.IsolationTests.Platform;

/// <summary>`seed-platform-admin`: credentials only from configuration, idempotent, refuses tenant users (Q7).</summary>
[Collection(ApiCollection.Name)]
public sealed class SeedCommandTests(ApiFactory factory)
{
    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact(DisplayName = "seed-platform-admin creates an admin once, is idempotent, rejects missing config and tenant users")]
    public async Task SeedPlatformAdmin()
    {
        var root = factory.Services;
        var email = $"eas.admin.{Guid.NewGuid():N}@test.local";
        var output = new StringWriter();

        Assert.Equal(2, await PlatformAdminSeedCommand.RunAsync(root, output, Config(new() { ["PlatformAdmin:Email"] = email })));

        var config = Config(new() { ["PlatformAdmin:Email"] = email, ["PlatformAdmin:Password"] = "Seeded-Admin#2026" });
        Assert.Equal(0, await PlatformAdminSeedCommand.RunAsync(root, output, config));
        Assert.Equal(0, await PlatformAdminSeedCommand.RunAsync(root, output, config));   // idempotent
        Assert.DoesNotContain("Seeded-Admin#2026", output.ToString());         // never prints the password

        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(email, "Seeded-Admin#2026");
        Assert.Equal("platform", (await client.GetAsync("/api/auth/me")).Body.GetProperty("session").GetProperty("type").GetString());

        var tenantUser = await new TestData(factory).UserAsync("tenant-user");
        var refuse = Config(new() { ["PlatformAdmin:Email"] = tenantUser.Email, ["PlatformAdmin:Password"] = "Seeded-Admin#2026" });
        Assert.Equal(4, await PlatformAdminSeedCommand.RunAsync(root, output, refuse));
    }
}
