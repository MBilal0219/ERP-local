using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Accounts;

/// <summary>Account Control: Category › Control › Main group › Group › Account levels, their rules, migration, recode and form options.</summary>
[Collection(ApiCollection.Name)]
public sealed class AccountControlTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<(TwoTenants T, AuthClient Owner)> OpenBooksAsync()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);
        return (t, owner);
    }

    private static async Task<List<JsonElement>> ChartAsync(AuthClient c) => (await c.GetAsync("/api/accounts/chart")).Body.EnumerateArray().ToList();

    private static async Task<Guid> IdAsync(AuthClient c, string name) =>
        (await ChartAsync(c)).First(n => n.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();

    private static async Task<JsonElement> NodeAsync(AuthClient c, Guid id) => (await c.GetAsync($"/api/accounts/chart/{id}")).Body;

    private static async Task<Guid> AddAsync(AuthClient c, Guid parentId, string name, bool postable, bool? isControl = null, object? details = null)
    {
        var r = await c.PostAsync("/api/accounts/chart", new { parentId, name, isPostable = postable, isControl, details });
        Assert.True(r.Status == 201, $"{name}: {r.Status} {r.Code}");
        return r.Body.GetProperty("id").GetGuid();
    }

    private static object Settings(bool active, bool main = true, bool group = true, int depth = 3, bool direct = true, bool requireAll = false,
        Guid[]? salePersonControls = null, bool multi = false) => new
    {
        isActive = active, useMainGroup = main, useGroup = group, maxGroupDepth = depth, requireAllEnabledLevels = requireAll,
        allowDirectAccountUnderControl = direct, useAccountClass = true, showExtraDetails = true, useCountry = true, useCurrency = true,
        salePersonLabel = "Broker", multiSalePerson = multi, salePersonControlIds = salePersonControls ?? [], dayBookPrintBalance = true,
    };

    [Fact(DisplayName = "Levels: seeded heads are controls with a dashboard side; defaults are OFF and unsaved until Save Control")]
    public async Task Roles()
    {
        var (_, owner) = await OpenBooksAsync();
        var control = await owner.GetAsync("/api/accounts/control");
        Assert.False(control.Body.GetProperty("hasSaved").GetBoolean());
        Assert.False(control.Body.GetProperty("isActive").GetBoolean());

        var chart = await ChartAsync(owner);
        JsonElement N(string name) => chart.First(n => n.GetProperty("name").GetString() == name);
        Assert.Equal("Category", N("Receivables").GetProperty("role").GetString());
        Assert.Equal("Control", N("Customers").GetProperty("role").GetString());
        Assert.Equal("Receivable", N("Customers").GetProperty("balanceType").GetString());
        Assert.Equal("Payable", N("Vendors").GetProperty("balanceType").GetString());
        Assert.Equal("Account", N("Main cash").GetProperty("role").GetString());

        Assert.Equal(200, (await owner.PutAsync("/api/accounts/control", Settings(false))).Status);
        var saved = (await owner.GetAsync("/api/accounts/control")).Body;
        Assert.True(saved.GetProperty("hasSaved").GetBoolean());
        Assert.Equal("Broker", saved.GetProperty("salePersonLabel").GetString());

        var history = (await owner.GetAsync("/api/accounts/control/history")).Body.EnumerateArray();
        Assert.Contains(history, h => h.GetProperty("action").GetString() == "account.control.changed");
    }

    [Fact(DisplayName = "Control ON: no accounts under a category or directly under a control, groups only as deep as allowed, no control in a control")]
    public async Task RulesWhenActive()
    {
        var (_, owner) = await OpenBooksAsync();
        var customers = await IdAsync(owner, "Customers");
        var receivables = await IdAsync(owner, "Receivables");

        // OFF: legacy — an account straight under a category is allowed, but the audit reports it.
        var loose = await AddAsync(owner, receivables, "Loose account", true);
        var postings = (await owner.GetAsync("/api/accounts/control/audit/postings")).Body.EnumerateArray().ToList();
        Assert.Contains(postings.First(c => c.GetProperty("kind").GetString() == "under_category").GetProperty("rows").EnumerateArray(),
            r => r.GetProperty("id").GetGuid() == loose);

        Assert.Equal(200, (await owner.PutAsync("/api/accounts/control", Settings(true, depth: 1, direct: false))).Status);
        Assert.Equal("account_structure_invalid", (await owner.PostAsync("/api/accounts/chart", new { parentId = receivables, name = "Another loose", isPostable = true })).Code);
        Assert.Equal("account_structure_invalid", (await owner.PostAsync("/api/accounts/chart", new { parentId = customers, name = "Direct", isPostable = true })).Code);

        var lahore = await AddAsync(owner, customers, "Lahore", false);
        Assert.Equal("MainGroup", (await NodeAsync(owner, lahore)).GetProperty("role").GetString());
        var gulberg = await AddAsync(owner, lahore, "Gulberg", false);
        Assert.Equal("Group", (await NodeAsync(owner, gulberg)).GetProperty("role").GetString());
        Assert.Equal("account_structure_invalid", (await owner.PostAsync("/api/accounts/chart", new { parentId = gulberg, name = "Too deep", isPostable = false })).Code);
        Assert.Equal("account_structure_invalid", (await owner.PostAsync("/api/accounts/chart", new { parentId = customers, name = "Head in head", isPostable = false, isControl = true })).Code);
        await AddAsync(owner, gulberg, "Shop 1", true);

        // Parties follow the same rules: the Customers control itself cannot hold one, Lahore can.
        var heads = (await owner.GetAsync("/api/accounts/parties/heads?type=Customer")).Body.EnumerateArray().Select(h => h.GetProperty("id").GetGuid()).ToList();
        Assert.DoesNotContain(customers, heads);
        Assert.Contains(lahore, heads);
        Assert.Equal("account_structure_invalid", (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", headId = customers, profile = new { name = "Direct party" } })).Code);
        Assert.Equal(201, (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", headId = lahore, profile = new { name = "Lahore party" } })).Status);

        // A category grouping (not a control) cannot hold accounts while control is ON.
        var grouping = await AddAsync(owner, receivables, "Regional", false, isControl: false);
        Assert.Equal("Category", (await NodeAsync(owner, grouping)).GetProperty("role").GetString());
        Assert.Equal("account_structure_invalid", (await owner.PostAsync("/api/accounts/chart", new { parentId = grouping, name = "X", isPostable = true })).Code);
    }

    [Fact(DisplayName = "Level migration: preview, apply moves accounts up and removes emptied groups; a changed chart makes the preview stale")]
    public async Task LevelMigration()
    {
        var (_, owner) = await OpenBooksAsync();
        var customers = await IdAsync(owner, "Customers");
        var lahore = await AddAsync(owner, customers, "Lahore", false);
        var gulberg = await AddAsync(owner, lahore, "Gulberg", false);
        var block = await AddAsync(owner, gulberg, "Block A", false);
        var shop1 = await AddAsync(owner, block, "Shop 1", true);
        var shop2 = await AddAsync(owner, gulberg, "Shop 2", true);
        var party = await owner.PostAsync("/api/accounts/parties", new { type = "Customer", headId = block, profile = new { name = "Block party" }, openingBalance = 1000 });
        var partyAccount = party.Body.GetProperty("ledgerAccountId").GetGuid();

        var target = new { mode = "Levels", useMainGroup = true, useGroup = false, maxGroupDepth = 3 };
        var preview = await owner.PostAsync("/api/accounts/control/migration/preview", target);
        Assert.Equal(200, preview.Status);
        var rows = preview.Body.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.EndsWith("Lahore", r.GetProperty("newParent").GetString()));
        Assert.Equal(2, preview.Body.GetProperty("removedGroups").GetArrayLength());
        Assert.Equal(0, preview.Body.GetProperty("blocked").GetInt32());
        var token = preview.Str("token");

        var applied = await owner.PostAsync("/api/accounts/control/migration/apply", new { target, token });
        Assert.Equal(200, applied.Status);
        Assert.Equal(lahore, (await NodeAsync(owner, shop1)).GetProperty("parentId").GetGuid());
        Assert.Equal(lahore, (await NodeAsync(owner, shop2)).GetProperty("parentId").GetGuid());
        var moved = await NodeAsync(owner, partyAccount);
        Assert.Equal(lahore, moved.GetProperty("parentId").GetGuid());
        Assert.Equal(1000m, moved.GetProperty("balance").GetDecimal());
        Assert.Equal(404, (await owner.GetAsync($"/api/accounts/chart/{gulberg}")).Status);
        Assert.False((await owner.GetAsync("/api/accounts/control")).Body.GetProperty("useGroup").GetBoolean());

        Assert.Equal("account_migration_stale", (await owner.PostAsync("/api/accounts/control/migration/apply", new { target, token })).Code);
    }

    [Fact(DisplayName = "Level migration: a name already at the new place blocks the row and apply")]
    public async Task MigrationBlocked()
    {
        var (_, owner) = await OpenBooksAsync();
        var lahore = await AddAsync(owner, await IdAsync(owner, "Customers"), "Lahore", false);
        var gulberg = await AddAsync(owner, lahore, "Gulberg", false);
        await AddAsync(owner, gulberg, "Shop 1", true);
        await AddAsync(owner, lahore, "Shop 1", true);
        var target = new { mode = "Levels", useMainGroup = true, useGroup = false, maxGroupDepth = 1 };
        var preview = await owner.PostAsync("/api/accounts/control/migration/preview", target);
        Assert.Equal(1, preview.Body.GetProperty("blocked").GetInt32());
        Assert.Equal("account_migration_blocked", (await owner.PostAsync("/api/accounts/control/migration/apply", new { target, token = preview.Str("token") })).Code);
    }

    [Fact(DisplayName = "Order and recode: an account moves up among its siblings; recode closes the gaps a delete left")]
    public async Task ReorderAndRecode()
    {
        var (_, owner) = await OpenBooksAsync();
        var banks = await IdAsync(owner, "Banks");
        var a = await AddAsync(owner, banks, "Bank A", true);
        var b = await AddAsync(owner, banks, "Bank B", true);
        var c = await AddAsync(owner, banks, "Bank C", true);
        var (codeA, codeC) = ((await NodeAsync(owner, a)).GetProperty("code").GetString()!, (await NodeAsync(owner, c)).GetProperty("code").GetString()!);

        Assert.Equal(204, (await owner.PostAsync($"/api/accounts/chart/{c}/reorder", new { up = true })).Status);
        Assert.Equal(204, (await owner.PostAsync($"/api/accounts/chart/{c}/reorder", new { up = true })).Status);
        Assert.Equal(codeA, (await NodeAsync(owner, c)).GetProperty("code").GetString());

        Assert.Equal(204, (await owner.DeleteAsync($"/api/accounts/chart/{a}")).Status);
        var target = new { mode = "Recode", useMainGroup = true, useGroup = true, maxGroupDepth = 3 };
        var preview = await owner.PostAsync("/api/accounts/control/migration/preview", target);
        Assert.Contains(preview.Body.GetProperty("rows").EnumerateArray(), r => r.GetProperty("id").GetGuid() == b);
        Assert.Equal(200, (await owner.PostAsync("/api/accounts/control/migration/apply", new { target, token = preview.Str("token") })).Status);
        Assert.Equal(codeA, (await NodeAsync(owner, c)).GetProperty("code").GetString());
        Assert.Equal(codeC[..^4] + "0002", (await NodeAsync(owner, b)).GetProperty("code").GetString());
    }

    [Fact(DisplayName = "Form options: account type, currency and a sale person from the chosen control; one only unless multiple is on; masters stay per tenant")]
    public async Task FormOptions()
    {
        var (t, owner) = await OpenBooksAsync();
        var knitting = await owner.PostAsync("/api/accounts/masters/Classes", new { name = "Knitting" });
        Assert.Equal(201, knitting.Status);
        var classId = knitting.Body.GetProperty("id").GetGuid();
        var usd = await owner.PostAsync("/api/accounts/masters/Currencies", new { name = "US dollar", code = "usd", ratePkr = 280.5 });
        Assert.Equal("USD", usd.Str("code"));
        var currencyId = usd.Body.GetProperty("id").GetGuid();

        var brokers = await AddAsync(owner, await IdAsync(owner, "Other payables"), "Brokers", false);
        var ali = await AddAsync(owner, brokers, "Ali broker", true);
        var raza = await AddAsync(owner, brokers, "Raza broker", true);
        var banks = await IdAsync(owner, "Banks");
        var cash = await IdAsync(owner, "Main cash");

        Assert.Equal("account_details_invalid", (await owner.PostAsync("/api/accounts/chart",
            new { parentId = banks, name = "Too early", isPostable = true, details = new { salePersonIds = new[] { ali } } })).Code);
        Assert.Equal(200, (await owner.PutAsync("/api/accounts/control", Settings(false, salePersonControls: [brokers]))).Status);

        var account = await AddAsync(owner, banks, "Dollar account", true, details: new { classId, currencyId, salePercent = 2.5, ntn = "1234567-8", salePersonIds = new[] { ali } });
        var details = (await NodeAsync(owner, account)).GetProperty("details");
        Assert.Equal(classId, details.GetProperty("classId").GetGuid());
        Assert.Equal(ali, details.GetProperty("salePersonIds")[0].GetGuid());

        Assert.Equal("account_details_invalid", (await owner.PostAsync("/api/accounts/chart",
            new { parentId = banks, name = "Two brokers", isPostable = true, details = new { salePersonIds = new[] { ali, raza } } })).Code);
        Assert.Equal("account_details_invalid", (await owner.PostAsync("/api/accounts/chart",
            new { parentId = banks, name = "Cash broker", isPostable = true, details = new { salePersonIds = new[] { cash } } })).Code);
        Assert.Equal(200, (await owner.PutAsync("/api/accounts/control", Settings(false, salePersonControls: [brokers], multi: true))).Status);
        var both = await AddAsync(owner, banks, "Two brokers", true, details: new { salePersonIds = new[] { raza, ali } });
        Assert.Equal(raza, (await NodeAsync(owner, both)).GetProperty("details").GetProperty("salePersonIds")[0].GetGuid());

        Assert.Equal("account_master_in_use", (await owner.DeleteAsync($"/api/accounts/masters/Classes/{classId}")).Code);
        Assert.Equal("account_in_use", (await owner.DeleteAsync($"/api/accounts/chart/{ali}")).Code);
        Assert.Equal(1, (await owner.GetAsync("/api/accounts/masters/Classes")).Body[0].GetProperty("accounts").GetInt32());

        // Party: the ledger account takes the options; contact details come from the profile.
        var party = await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Gulf Knit", ntn = "999" }, details = new { classId } });
        Assert.Equal(201, party.Status);
        var ledger = (await NodeAsync(owner, party.Body.GetProperty("ledgerAccountId").GetGuid())).GetProperty("details");
        Assert.Equal(classId, ledger.GetProperty("classId").GetGuid());
        Assert.Equal("999", ledger.GetProperty("ntn").GetString());

        await data.EnableModuleAsync(t.B.Id, ErpModules.Accounts);
        var ownerB = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await ownerB.LoginAsync(t.OwnerB.Email!)).Status);
        Assert.Equal(0, (await ownerB.GetAsync("/api/accounts/masters/Classes")).Body.GetArrayLength());
        Assert.Equal("account_details_invalid", (await ownerB.PostAsync("/api/accounts/chart",
            new { parentId = await IdAsync(ownerB, "Banks"), name = "Stolen class", isPostable = true, details = new { classId } })).Code);
    }

    [Fact(DisplayName = "Structure summary: counts per level and the receivable/payable totals of the controls")]
    public async Task Summary()
    {
        var (_, owner) = await OpenBooksAsync();
        Assert.Equal(201, (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Owes us" }, openingBalance = 5000 })).Status);
        Assert.Equal(201, (await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "We owe" }, openingBalance = -3000 })).Status);
        var s = (await owner.GetAsync("/api/accounts/control/summary")).Body;
        Assert.Equal(5000m, s.GetProperty("receivable").GetDecimal());
        Assert.Equal(3000m, s.GetProperty("payable").GetDecimal());
        Assert.Equal(0m, s.GetProperty("totalBalance").GetDecimal());
        Assert.True(s.GetProperty("levels").EnumerateArray().First(l => l.GetProperty("role").GetString() == "Control").GetProperty("count").GetInt32() > 10);
    }
}
