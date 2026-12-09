using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Accounts;

/// <summary>ERP module 04 — cash boxes and bank accounts in one place, bank details, and each branch's default cash.</summary>
[Collection(ApiCollection.Name)]
public sealed class CashBankTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static async Task<Guid> NodeAsync(AuthClient c, string name, bool postable) =>
        (await c.GetAsync("/api/accounts/chart")).Body.EnumerateArray()
            .First(n => n.GetProperty("name").GetString() == name && n.GetProperty("isPostable").GetBoolean() == postable).GetProperty("id").GetGuid();

    private static IEnumerable<JsonElement> Accounts(ApiResult overview) => overview.Body.GetProperty("accounts").EnumerateArray();

    [Fact(DisplayName = "Overview: seeded cash boxes with the head office starting on Main cash; a bank account keeps its details; IBAN checked")]
    public async Task OverviewAndBankDetails()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var mainCash = await NodeAsync(owner, "Main cash", true);

        var overview = await owner.GetAsync("/api/accounts/cash-bank");
        Assert.Equal(200, overview.Status);
        Assert.Contains(Accounts(overview), a => a.GetProperty("id").GetGuid() == mainCash && a.GetProperty("type").GetString() == "Cash");
        var headOffice = overview.Body.GetProperty("branches").EnumerateArray().Single(b => b.GetProperty("isHeadOffice").GetBoolean());
        Assert.Equal(mainCash, headOffice.GetProperty("defaultCashAccountId").GetGuid());
        Assert.Contains(overview.Body.GetProperty("heads").EnumerateArray(), h => h.GetProperty("type").GetString() == "Bank");

        var banks = await NodeAsync(owner, "Banks", false);
        Assert.Equal("account_details_invalid", (await owner.PostAsync("/api/accounts/chart", new
        {
            parentId = banks, name = "Bad IBAN", isPostable = true, details = new { iban = "not an iban" },
        })).Code);
        var meezan = await owner.PostAsync("/api/accounts/chart", new
        {
            parentId = banks, name = "Meezan current", isPostable = true,
            details = new { bankBranch = "Mall Road", bankAccountNo = "0101-2345", iban = "pk36 scbl 0000 0011 2345 6702" },
        });
        Assert.Equal(201, meezan.Status);

        var row = Accounts(await owner.GetAsync("/api/accounts/cash-bank")).Single(a => a.GetProperty("id").GetGuid() == meezan.Body.GetProperty("id").GetGuid());
        Assert.Equal(("Bank", "Mall Road", "0101-2345", "PK36SCBL0000001123456702"),
            (row.GetProperty("type").GetString(), row.GetProperty("bankBranch").GetString(), row.GetProperty("bankAccountNo").GetString(), row.GetProperty("iban").GetString()));

        // Bank details belong to bank accounts only.
        var petty = await owner.PostAsync("/api/accounts/chart", new
        {
            parentId = await NodeAsync(owner, "Cash in hand", false), name = "Shop till", isPostable = true, details = new { bankAccountNo = "123" },
        });
        Assert.Equal(JsonValueKind.Null, petty.Body.GetProperty("details").GetProperty("bankAccountNo").ValueKind);

        // Tenant B never sees A's accounts.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Accounts);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.DoesNotContain(Accounts(await ownerB.GetAsync("/api/accounts/cash-bank")), a => a.GetProperty("id").GetGuid() == meezan.Body.GetProperty("id").GetGuid());
    }

    [Fact(DisplayName = "Default cash: a branch takes an active cash account only; the session carries it to cash vouchers")]
    public async Task DefaultCash()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var petty = await NodeAsync(owner, "Petty cash", true);
        var branchId = (await owner.GetAsync("/api/accounts/cash-bank")).Body.GetProperty("branches").EnumerateArray().First().GetProperty("branchId").GetGuid();

        var bank = await owner.PostAsync("/api/accounts/chart", new { parentId = await NodeAsync(owner, "Banks", false), name = "HBL", isPostable = true });
        Assert.Equal("account_type_invalid", (await owner.PutAsync($"/api/accounts/cash-bank/branches/{branchId}/default-cash", new { accountId = bank.Str("id") })).Code);
        Assert.Equal(404, (await owner.PutAsync($"/api/accounts/cash-bank/branches/{Guid.NewGuid()}/default-cash", new { accountId = petty })).Status);

        var set = await owner.PutAsync($"/api/accounts/cash-bank/branches/{branchId}/default-cash", new { accountId = petty });
        Assert.Equal(200, set.Status);
        var me = await owner.GetAsync("/api/auth/me");
        var branch = me.Body.GetProperty("branches").EnumerateArray().Single(b => b.GetProperty("id").GetGuid() == branchId);
        Assert.Equal(petty, branch.GetProperty("defaultCashAccountId").GetGuid());
    }
}
