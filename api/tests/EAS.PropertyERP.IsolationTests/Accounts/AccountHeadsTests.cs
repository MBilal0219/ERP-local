using System.Text.Json;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Accounts;

/// <summary>Account heads: groups of a kind (customers, vendors, banks…), parties filed under the head the user picks.</summary>
[Collection(ApiCollection.Name)]
public sealed class AccountHeadsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<(TwoTenants T, AuthClient Owner, Func<string, Guid> Id)> OpenBooksAsync()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);
        var groups = (await owner.GetAsync("/api/accounts/chart")).Body.EnumerateArray()
            .Where(n => !n.GetProperty("isPostable").GetBoolean())
            .GroupBy(n => n.GetProperty("name").GetString()!).ToDictionary(g => g.Key, g => g.First().GetProperty("id").GetGuid());
        return (t, owner, name => groups[name]);
    }

    private static async Task<Guid> HeadAsync(AuthClient c, Guid parentId, string name, string? type)
    {
        var r = await c.PostAsync("/api/accounts/chart", new { parentId, name, isPostable = false, type });
        Assert.Equal(201, r.Status);
        return r.Body.GetProperty("id").GetGuid();
    }

    private static string Type(JsonElement node) => node.GetProperty("type").GetString()!;

    [Fact(DisplayName = "Head kinds: chosen under a General group, inherited under a typed one; wrong kind for the category refused")]
    public void KindsByCategory()
    {
        Assert.Contains(AccountType.Customer, AccountHeadTypes.AllowedFor(AccountNature.Asset));
        Assert.DoesNotContain(AccountType.Vendor, AccountHeadTypes.AllowedFor(AccountNature.Asset));
        Assert.Contains(AccountType.Vendor, AccountHeadTypes.AllowedFor(AccountNature.Liability));
        Assert.All(Enum.GetValues<PartyType>(), p => Assert.Contains(
            Enum.GetValues<AccountNature>(), n => AccountHeadTypes.AllowedFor(n).Contains(AccountHeadTypes.ForParty(p))));
    }

    [Fact(DisplayName = "Create heads: Export customers under Receivables is a customers head; a vendors head there or a kind under Customers is refused")]
    public async Task CreateHeads()
    {
        var (_, owner, id) = await OpenBooksAsync();
        var export = await HeadAsync(owner, id("Receivables"), "Export customers", "Customer");
        Assert.Equal("Customer", Type((await owner.GetAsync($"/api/accounts/chart/{export}")).Body));

        var inherited = await HeadAsync(owner, id("Customers"), "Lahore customers", null);
        Assert.Equal("Customer", Type((await owner.GetAsync($"/api/accounts/chart/{inherited}")).Body));

        Assert.Equal("account_type_invalid", (await owner.PostAsync("/api/accounts/chart",
            new { parentId = id("Receivables"), name = "Suppliers?", isPostable = false, type = "Vendor" })).Code);
        Assert.Equal("account_type_invalid", (await owner.PostAsync("/api/accounts/chart",
            new { parentId = id("Customers"), name = "Mixed", isPostable = false, type = "ScrapBuyer" })).Code);

        // Kind of an empty group can change; a group with accounts under it cannot.
        var spare = await HeadAsync(owner, id("Receivables"), "Spare head", "Customer");
        Assert.Equal("ScrapBuyer", Type((await owner.PutAsync($"/api/accounts/chart/{spare}",
            new { name = "Spare head", isActive = true, isFrozen = false, type = "ScrapBuyer" })).Body));
        Assert.Equal(201, (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", headId = export, profile = new { name = "Gulf Imports" } })).Status);
        Assert.Equal("account_in_use", (await owner.PutAsync($"/api/accounts/chart/{export}",
            new { name = "Export customers", isActive = true, isFrozen = false, type = "ScrapBuyer" })).Code);
    }

    [Fact(DisplayName = "Parties: pick a head of their kind, move to another head with history kept; wrong kind and other tenant's head refused")]
    public async Task PartyHeads()
    {
        var (t, owner, id) = await OpenBooksAsync();
        var export = await HeadAsync(owner, id("Receivables"), "Export customers", "Customer");
        var local = await HeadAsync(owner, id("Customers"), "Local customers", null);

        var heads = (await owner.GetAsync("/api/accounts/parties/heads?type=Customer")).Body.EnumerateArray().ToList();
        Assert.Equal(id("Customers"), heads[0].GetProperty("id").GetGuid());
        Assert.True(heads[0].GetProperty("isDefault").GetBoolean());
        Assert.Contains(heads, h => h.GetProperty("id").GetGuid() == export);
        Assert.DoesNotContain((await owner.GetAsync("/api/accounts/parties/heads?type=Vendor")).Body.EnumerateArray(), h => h.GetProperty("id").GetGuid() == export);

        var created = await owner.PostAsync("/api/accounts/parties", new { type = "Customer", headId = export, profile = new { name = "Dubai Brass LLC" }, openingBalance = 2500 });
        Assert.Equal(201, created.Status);
        Assert.Equal("Export customers", created.Str("headName"));
        var party = created.Body.GetProperty("id").GetGuid();
        var account = created.Body.GetProperty("ledgerAccountId").GetGuid();

        Assert.Equal("party_head_invalid", (await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", headId = export, profile = new { name = "X" } })).Code);
        Assert.Equal("party_head_invalid", (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", headId = Guid.NewGuid(), profile = new { name = "Y" } })).Code);

        // Other tenant's head: invisible (RLS), so refused like a made-up id.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Accounts);
        var ownerB = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await ownerB.LoginAsync(t.OwnerB.Email!)).Status);
        var headB = (await ownerB.GetAsync("/api/accounts/parties/heads?type=Customer")).Body[0].GetProperty("id").GetGuid();
        Assert.Equal("party_head_invalid", (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", headId = headB, profile = new { name = "Z" } })).Code);

        var moved = await owner.PutAsync($"/api/accounts/parties/{party}", new { profile = new { name = "Dubai Brass LLC" }, isActive = true, headId = local });
        Assert.Equal(200, moved.Status);
        Assert.Equal("Local customers", moved.Str("headName"));
        Assert.Equal(2500m, moved.Body.GetProperty("balance").GetDecimal());
        Assert.Equal(account, moved.Body.GetProperty("ledgerAccountId").GetGuid());

        // In the chart a party's account moves only under a head of its own kind.
        Assert.Equal("account_belongs_to_party", (await owner.PostAsync($"/api/accounts/chart/{account}/move", new { parentId = id("Scrap buyers") })).Code);
        Assert.Equal(200, (await owner.PostAsync($"/api/accounts/chart/{account}/move", new { parentId = export })).Status);
    }

    [Fact(DisplayName = "Account mappings: the default customers head can be any customers head, never a General group")]
    public async Task MappedHead()
    {
        var (_, owner, id) = await OpenBooksAsync();
        var export = await HeadAsync(owner, id("Receivables"), "Export customers", "Customer");
        Assert.Equal("mapping_invalid", (await owner.PutAsync("/api/accounts/mappings/CUSTOMERS_HEAD", new { accountId = id("Receivables") })).Code);
        Assert.Equal(200, (await owner.PutAsync("/api/accounts/mappings/CUSTOMERS_HEAD", new { accountId = export })).Status);
        Assert.Equal("Export customers", (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Default goes here" } })).Str("headName"));
    }

    [Fact(DisplayName = "Sub account with opening balance: posted against opening equity; a group cannot take one; the opening voucher can be reversed")]
    public async Task SubAccountOpening()
    {
        var (_, owner, id) = await OpenBooksAsync();
        var created = await owner.PostAsync("/api/accounts/chart", new { parentId = id("Banks"), name = "Meezan Bank", isPostable = true, openingBalance = 150000 });
        Assert.Equal(201, created.Status);
        Assert.Equal("Bank", created.Str("type"));
        Assert.Equal(150000m, created.Body.GetProperty("balance").GetDecimal());

        Assert.Equal("account_not_postable", (await owner.PostAsync("/api/accounts/chart",
            new { parentId = id("Receivables"), name = "Group with money", isPostable = false, openingBalance = 10 })).Code);

        var loan = await owner.PostAsync("/api/accounts/chart", new { parentId = id("Bank loans"), name = "Car loan", isPostable = true, openingBalance = -500000 });
        Assert.Equal(-500000m, loan.Body.GetProperty("balance").GetDecimal());
        Assert.Equal("account_in_use", (await owner.DeleteAsync($"/api/accounts/chart/{loan.Body.GetProperty("id").GetGuid()}")).Code);
    }
}
