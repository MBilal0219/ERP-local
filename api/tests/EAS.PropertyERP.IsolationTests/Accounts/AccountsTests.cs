using System.Text.Json;
using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;
using EAS.PropertyERP.Modules.Accounts.Chart;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.IsolationTests.Accounts;

/// <summary>ERP module 03 — chart, parties, posting, periods, branches and statements through the real API.</summary>
[Collection(ApiCollection.Name)]
public sealed class AccountsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private sealed record Books(TwoTenants T, AuthClient Owner, Dictionary<string, JsonElement> ByName)
    {
        public Guid Id(string name) => ByName[name].GetProperty("id").GetGuid();
    }

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private async Task<Books> OpenBooksAsync()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);
        return new Books(t, owner, await ChartAsync(owner));
    }

    /// <summary>Accounts and groups by name; groups win a tie ("Sales" group vs account → use "Sales#account").</summary>
    private static async Task<Dictionary<string, JsonElement>> ChartAsync(AuthClient client)
    {
        var map = new Dictionary<string, JsonElement>();
        foreach (var n in (await client.GetAsync("/api/accounts/chart")).Body.EnumerateArray())
            map.TryAdd(n.GetProperty("name").GetString() + (n.GetProperty("isPostable").GetBoolean() ? "#account" : ""), n);
        return map;
    }

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    private static Task<ApiResult> PostAsync(AuthClient c, string type, Guid dr, Guid cr, decimal amount, decimal? credit = null, Guid? branchId = null, string? date = null) =>
        c.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = type, branchId, date = date ?? Today, narration = "test",
            lines = new[] { new { accountId = dr, debit = amount, credit = 0m }, new { accountId = cr, debit = 0m, credit = credit ?? amount } },
        });

    [Fact(DisplayName = "Template: unique keys, every mapping key points at a node of the right kind, depth within limits")]
    public void TemplateIsConsistent()
    {
        var all = new Dictionary<string, (TemplateNode Node, int Level)>();
        void Visit(TemplateNode n, int level)
        {
            all.Add(n.Key, (n, level));
            Assert.False(n.IsAccount && (n.Children.Count > 0 || level < AccountNode.MinPostableLevel), n.Key);
            foreach (var c in n.Children) Visit(c, level + 1);
        }
        foreach (var (_, root) in ChartTemplate.Roots) Visit(root, 1);
        Assert.True(all.Values.Max(v => v.Level) <= AccountNode.MaxLevel);
        foreach (var key in AccountMappingKeys.All) Assert.Equal(key.IsHead, !all[key.DefaultNode].Node.IsAccount);
    }

    [Fact(DisplayName = "Switching ACCOUNTS on seeds chart, mappings and the year once; off and on again adds nothing; other tenant has none")]
    public async Task SeedsOnce()
    {
        var b = await OpenBooksAsync();
        Assert.Equal(5, b.ByName.Values.Count(n => n.GetProperty("level").GetInt32() == 1));
        var count = (await b.Owner.GetAsync("/api/accounts/chart")).Body.GetArrayLength();
        Assert.All((await b.Owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray(), m => Assert.Equal(JsonValueKind.String, m.GetProperty("accountId").ValueKind));
        Assert.Equal(12, (await b.Owner.GetAsync("/api/accounts/fiscal-years")).Body[0].GetProperty("periods").GetArrayLength());

        await data.EnableModuleAsync(b.T.A.Id, ErpModules.Accounts, enabled: false);
        Assert.Equal("module_disabled", (await b.Owner.GetAsync("/api/accounts/chart")).Code);
        await data.EnableModuleAsync(b.T.A.Id, ErpModules.Accounts);
        Assert.Equal(count, (await b.Owner.GetAsync("/api/accounts/chart")).Body.GetArrayLength());

        await using var other = TestDatabase.CreateContext(b.T.B.Id);
        Assert.Equal(0, await other.AccountNodes.IgnoreQueryFilters().CountAsync());   // RLS, not only the query filter
    }

    [Fact(DisplayName = "Chart: add groups to level 7 and an account on 8; deeper, duplicate name and account-under-account refused")]
    public async Task ChartDepth()
    {
        var b = await OpenBooksAsync();
        var (parent, parentCode) = (b.Id("Banks"), b.ByName["Banks"].GetProperty("code").GetString()!);
        for (var level = 5; level <= 7; level++)
        {
            var group = await b.Owner.PostAsync("/api/accounts/chart", new { parentId = parent, name = $"Group {level}", isPostable = false });
            Assert.Equal(201, group.Status);
            Assert.Equal(level, group.Body.GetProperty("level").GetInt32());
            Assert.Equal("Bank", group.Str("type"));   // inherited all the way down
            Assert.Equal(parentCode.Length + 3, group.Str("code").Length);
            (parent, parentCode) = (group.Body.GetProperty("id").GetGuid(), group.Str("code"));
        }
        Assert.Equal("account_too_deep", (await b.Owner.PostAsync("/api/accounts/chart", new { parentId = parent, name = "Too deep", isPostable = false })).Code);
        var account = await b.Owner.PostAsync("/api/accounts/chart", new { parentId = parent, name = "Meezan", isPostable = true });
        Assert.Equal((201, 8), (account.Status, account.Body.GetProperty("level").GetInt32()));
        // Flex code, eas-accounts style: digits only, the parent's code plus the account's own three digits.
        Assert.Matches("^[0-9]+$", account.Str("code"));
        Assert.Equal(parentCode + "001", account.Str("code"));

        Assert.Equal("account_name_taken", (await b.Owner.PostAsync("/api/accounts/chart", new { parentId = parent, name = "meezan", isPostable = true })).Code);
        Assert.Equal("account_parent_invalid", (await b.Owner.PostAsync("/api/accounts/chart", new { parentId = account.Str("id"), name = "X", isPostable = true })).Code);
        Assert.Equal("account_parent_invalid", (await b.Owner.PostAsync("/api/accounts/chart", new { parentId = b.Id("Current assets"), name = "X", isPostable = true })).Code);
        Assert.Equal("account_system_locked", (await b.Owner.DeleteAsync($"/api/accounts/chart/{b.Id("Main cash#account")}")).Code);
    }

    [Fact(DisplayName = "Moving a group re-codes everything under it; across categories refused")]
    public async Task Move()
    {
        var b = await OpenBooksAsync();
        var group = await b.Owner.PostAsync("/api/accounts/chart", new { parentId = b.Id("Banks"), name = "Islamic", isPostable = false });
        var account = await b.Owner.PostAsync("/api/accounts/chart", new { parentId = group.Str("id"), name = "Meezan", isPostable = true });
        Assert.Equal("account_parent_invalid", (await b.Owner.PostAsync($"/api/accounts/chart/{group.Str("id")}/move", new { parentId = b.Id("Vendors") })).Code);
        var moved = await b.Owner.PostAsync($"/api/accounts/chart/{group.Str("id")}/move", new { parentId = b.Id("Cash in hand") });
        Assert.Equal(200, moved.Status);
        var after = await b.Owner.GetAsync($"/api/accounts/chart/{account.Str("id")}");
        Assert.StartsWith(moved.Str("code"), after.Str("code"));
        Assert.Equal(moved.Str("code").Length + 3, after.Str("code").Length);
        Assert.Equal("Cash", after.Str("type"));
    }

    [Fact(DisplayName = "Voucher posts and numbers in sequence; unbalanced, group account, wrong cash side and frozen account refused")]
    public async Task Posting()
    {
        var b = await OpenBooksAsync();
        var (cash, sales, rent) = (b.Id("Main cash#account"), b.Id("Sales#account"), b.Id("Rent#account"));
        var first = await PostAsync(b.Owner, "CRV", cash, sales, 1000.50m);
        var second = await PostAsync(b.Owner, "CRV", cash, sales, 10);
        Assert.Equal(201, first.Status);
        Assert.EndsWith("-00001", first.Str("voucherNo"));
        Assert.EndsWith("-00002", second.Str("voucherNo"));

        Assert.Equal("voucher_unbalanced", (await PostAsync(b.Owner, "JV", cash, sales, 100, 99.99m)).Code);
        Assert.Equal("account_not_postable", (await PostAsync(b.Owner, "JV", b.Id("Banks"), sales, 100)).Code);
        Assert.Equal("voucher_invalid", (await PostAsync(b.Owner, "CRV", rent, cash, 100)).Code);
        Assert.Equal("fiscal_year_not_found", (await PostAsync(b.Owner, "JV", cash, sales, 100, date: "2001-01-01")).Code);

        await b.Owner.PutAsync($"/api/accounts/chart/{rent}", new { name = "Rent", isActive = true, isFrozen = true });
        Assert.Equal("account_not_postable", (await PostAsync(b.Owner, "CPV", rent, cash, 100)).Code);
        Assert.EndsWith("-00003", (await PostAsync(b.Owner, "CRV", cash, sales, 5)).Str("voucherNo"));   // refused vouchers take no number
    }

    [Fact(DisplayName = "Parallel posting: numbers stay unique and without gaps")]
    public async Task ParallelNumbers()
    {
        var b = await OpenBooksAsync();
        var (cash, sales) = (b.Id("Main cash#account"), b.Id("Sales#account"));
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PostAsync(b.Owner, "JV", cash, sales, 1)));
        Assert.All(results, r => Assert.Equal(201, r.Status));
        Assert.Equal(Enumerable.Range(1, 8), results.Select(r => int.Parse(r.Str("voucherNo")[^5..])).Order());
    }

    [Fact(DisplayName = "Reversal brings balances back and links both; twice, or reversing a reversal, refused; lines cannot be changed in SQL")]
    public async Task Reversal()
    {
        var b = await OpenBooksAsync();
        var (cash, sales) = (b.Id("Main cash#account"), b.Id("Sales#account"));
        var v = await PostAsync(b.Owner, "CRV", cash, sales, 700);
        var id = v.Str("id");
        var reversal = await b.Owner.PostAsync($"/api/accounts/vouchers/{id}/reverse", new { date = Today, reason = "Wrong amount" });
        Assert.Equal(200, reversal.Status);
        Assert.Equal(id, reversal.Body.GetProperty("reversalOf").GetProperty("id").GetString());
        Assert.Equal("Reversed", (await b.Owner.GetAsync($"/api/accounts/vouchers/{id}")).Str("status"));
        Assert.Equal("voucher_already_reversed", (await b.Owner.PostAsync($"/api/accounts/vouchers/{id}/reverse", new { date = Today, reason = "again" })).Code);
        Assert.Equal("voucher_is_reversal", (await b.Owner.PostAsync($"/api/accounts/vouchers/{reversal.Str("id")}/reverse", new { date = Today, reason = "again" })).Code);
        Assert.Equal(0, (await b.Owner.GetAsync($"/api/accounts/ledger/{cash}")).Body.GetProperty("closing").GetDecimal());

        await using var db = TestDatabase.CreateContext(b.T.A.Id);
        await Assert.ThrowsAnyAsync<Exception>(() => db.JournalLines.ExecuteDeleteAsync());
        await Assert.ThrowsAnyAsync<Exception>(() => db.JournalLines.ExecuteUpdateAsync(s => s.SetProperty(l => l.Debit, 1m)));
    }

    [Fact(DisplayName = "Locked month needs Periods.PostToLocked; closed year takes nothing, even from the owner")]
    public async Task Periods()
    {
        var b = await OpenBooksAsync();
        var (cash, sales) = (b.Id("Main cash#account"), b.Id("Sales#account"));
        var role = await b.Owner.PostAsync("/api/roles", new { name = "Cashier", permissions = new[] { Permissions.Vouchers.Create, Permissions.Vouchers.View } });
        var cashier = await data.UserAsync("cashier");
        await data.MemberAsync(b.T.A.Id, cashier.Id);
        await data.AssignRoleAsync(b.T.A.Id, cashier.Id, role.Body.GetProperty("id").GetGuid());
        var client = await LoginAsync(cashier.Email!);
        Assert.Equal(201, (await PostAsync(client, "CRV", cash, sales, 5)).Status);

        var year = (await b.Owner.GetAsync("/api/accounts/fiscal-years")).Body[0];
        var month = year.GetProperty("periods").EnumerateArray().Single(p =>
            string.CompareOrdinal(p.GetProperty("startDate").GetString(), Today) <= 0 && string.CompareOrdinal(p.GetProperty("endDate").GetString(), Today) >= 0);
        Assert.Equal(200, (await b.Owner.PutAsync($"/api/accounts/fiscal-years/periods/{month.GetProperty("id").GetString()}/locked", new { locked = true })).Status);
        Assert.Equal("period_locked", (await PostAsync(client, "CRV", cash, sales, 5)).Code);
        Assert.Equal(201, (await PostAsync(b.Owner, "CRV", cash, sales, 5)).Status);

        Assert.Equal(200, (await b.Owner.PutAsync($"/api/accounts/fiscal-years/{year.GetProperty("id").GetString()}/closed", new { closed = true })).Status);
        Assert.Equal("fiscal_year_closed", (await PostAsync(b.Owner, "CRV", cash, sales, 5)).Code);
    }

    [Fact(DisplayName = "Party: account under its head, opening balance posted, rename follows, roles add no account; in use → not deletable")]
    public async Task Parties()
    {
        var b = await OpenBooksAsync();
        var created = await b.Owner.PostAsync("/api/accounts/parties", new
        {
            type = "Customer", roles = new[] { "Vendor" }, profile = new { name = "Ali Traders", creditLimit = 50000 }, openingBalance = 4000,
        });
        Assert.Equal(201, created.Status);
        Assert.Equal(4000, created.Body.GetProperty("balance").GetDecimal());
        Assert.Equal(["Customer", "Vendor"], created.Body.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!).ToArray());
        var account = (await ChartAsync(b.Owner))["Ali Traders#account"];
        Assert.Equal(b.Id("Customers"), account.GetProperty("parentId").GetGuid());
        Assert.Equal("Customer", account.GetProperty("type").GetString());

        var id = created.Str("id");
        Assert.Equal("party_name_taken", (await b.Owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "ali traders" } })).Code);
        Assert.Equal(200, (await b.Owner.PutAsync($"/api/accounts/parties/{id}", new { profile = new { name = "Ali & Sons" }, isActive = true })).Status);
        Assert.Contains("Ali & Sons#account", (await ChartAsync(b.Owner)).Keys);
        Assert.Equal("party_in_use", (await b.Owner.DeleteAsync($"/api/accounts/parties/{id}")).Code);
        Assert.Equal("account_belongs_to_party", (await b.Owner.DeleteAsync($"/api/accounts/chart/{account.GetProperty("id").GetString()}")).Code);

        var employee = await b.Owner.PostAsync("/api/accounts/parties", new { type = "Employee", profile = new { name = "Aslam" } });
        Assert.Equal(JsonValueKind.String, employee.Body.GetProperty("advanceAccountId").ValueKind);
        Assert.Equal(204, (await b.Owner.DeleteAsync($"/api/accounts/parties/{employee.Str("id")}")).Status);
        Assert.DoesNotContain("Aslam#account", (await ChartAsync(b.Owner)).Keys);
    }

    [Fact(DisplayName = "Branch user: voucher of another branch is 404, its money is not in their ledger; cannot post there")]
    public async Task BranchScope()
    {
        var b = await OpenBooksAsync();
        var (cash, sales) = (b.Id("Main cash#account"), b.Id("Sales#account"));
        var branch2 = await data.BranchAsync(b.T.A.Id, "B2");
        var manager = await data.MemberWithRoleAsync(b.T.A.Id, SystemRoles.Viewer);
        await b.Owner.PutAsync($"/api/users/{manager.Id}/branches", new { branchIds = new[] { branch2 } });
        var headVoucher = await PostAsync(b.Owner, "CRV", cash, sales, 900);
        var ownVoucher = await PostAsync(b.Owner, "CRV", cash, sales, 50, branchId: branch2);

        var client = await LoginAsync(manager.Email!);
        Assert.Equal(404, (await client.GetAsync($"/api/accounts/vouchers/{headVoucher.Str("id")}")).Status);
        Assert.Equal(200, (await client.GetAsync($"/api/accounts/vouchers/{ownVoucher.Str("id")}")).Status);
        Assert.Equal(1, (await client.GetAsync("/api/accounts/vouchers")).Body.GetProperty("total").GetInt32());
        Assert.Equal(50, (await client.GetAsync($"/api/accounts/ledger/{cash}")).Body.GetProperty("closing").GetDecimal());
        Assert.Equal(950, (await b.Owner.GetAsync($"/api/accounts/ledger/{cash}")).Body.GetProperty("closing").GetDecimal());
        Assert.Equal(403, (await PostAsync(client, "CRV", cash, sales, 5)).Status);   // Viewer cannot post at all
        Assert.True((await client.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());
    }

    [Fact(DisplayName = "Another tenant cannot read or post to this tenant's accounts")]
    public async Task TenantIsolation()
    {
        var b = await OpenBooksAsync();
        await data.EnableModuleAsync(b.T.B.Id, ErpModules.Accounts);
        var v = await PostAsync(b.Owner, "CRV", b.Id("Main cash#account"), b.Id("Sales#account"), 900);
        var other = await LoginAsync(b.T.OwnerB.Email!);
        Assert.Equal(404, (await other.GetAsync($"/api/accounts/vouchers/{v.Str("id")}")).Status);
        Assert.Equal(404, (await other.GetAsync($"/api/accounts/ledger/{b.Id("Main cash#account")}")).Status);
        Assert.Equal("account_not_found", (await PostAsync(other, "JV", b.Id("Main cash#account"), b.Id("Sales#account"), 1)).Code);
    }

    [Fact(DisplayName = "Statements agree: trial balance balances, profit = income − costs − expenses, balance sheet balances")]
    public async Task Statements()
    {
        var b = await OpenBooksAsync();
        Guid Id(string n) => b.Id(n + "#account");
        var opening = await b.Owner.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = "OPN", date = Today, lines = new[] { new { accountId = Id("Main cash"), debit = 10000m, credit = 0m } },
        });
        Assert.Equal(201, opening.Status);   // the other side is added automatically
        Assert.Equal(2, opening.Body.GetProperty("lines").GetArrayLength());
        await PostAsync(b.Owner, "CRV", Id("Main cash"), Id("Sales"), 5000);
        await PostAsync(b.Owner, "JV", Id("Cost of goods sold"), Id("Finished goods"), 3000);
        await PostAsync(b.Owner, "CPV", Id("Rent"), Id("Main cash"), 800);

        var tb = (await b.Owner.GetAsync("/api/accounts/reports/trial-balance")).Body;
        Assert.True(tb.GetProperty("isBalanced").GetBoolean());
        var pl = (await b.Owner.GetAsync("/api/accounts/reports/profit-and-loss")).Body;
        Assert.Equal((5000m, 3000m, 2000m, 800m, 1200m), (pl.GetProperty("totalIncome").GetDecimal(), pl.GetProperty("totalCostOfSales").GetDecimal(),
            pl.GetProperty("grossProfit").GetDecimal(), pl.GetProperty("totalExpenses").GetDecimal(), pl.GetProperty("netProfit").GetDecimal()));
        var bs = (await b.Owner.GetAsync("/api/accounts/reports/balance-sheet")).Body;
        Assert.True(bs.GetProperty("isBalanced").GetBoolean());
        Assert.Equal((11200m, 1200m), (bs.GetProperty("totalAssets").GetDecimal(), bs.GetProperty("currentProfit").GetDecimal()));
        var summary = (await b.Owner.GetAsync("/api/accounts/reports/summary")).Body;
        Assert.Equal((14200m, 1200m), (summary.GetProperty("cash").GetDecimal(), summary.GetProperty("monthProfit").GetDecimal()));
    }

    [Fact(DisplayName = "Dashboard: six months of income and costs, biggest receivables first, parties over their credit limit counted")]
    public async Task Dashboard()
    {
        var b = await OpenBooksAsync();
        Guid Id(string n) => b.Id(n + "#account");
        foreach (var (name, opening, limit) in new[] { ("Ali Traders", 4000m, 1000m), ("Bilal Metals", 2500m, 0m) })
            Assert.Equal(201, (await b.Owner.PostAsync("/api/accounts/parties", new
            {
                type = "Customer", profile = new { name, creditLimit = limit == 0 ? (decimal?)null : limit }, openingBalance = opening,
            })).Status);
        await PostAsync(b.Owner, "CRV", Id("Main cash"), Id("Sales"), 5000);
        await PostAsync(b.Owner, "CPV", Id("Rent"), Id("Main cash"), 800);

        var d = (await b.Owner.GetAsync("/api/accounts/reports/dashboard")).Body;
        var months = d.GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(6, months.Count);
        Assert.Equal((5000m, 800m), (months[^1].GetProperty("income").GetDecimal(), months[^1].GetProperty("expense").GetDecimal()));
        Assert.Equal((2, 1), (d.GetProperty("receivableParties").GetInt32(), d.GetProperty("overCreditLimit").GetInt32()));
        var first = d.GetProperty("topReceivables")[0];
        Assert.Equal(("Ali Traders", 4000m), (first.GetProperty("name").GetString(), first.GetProperty("balance").GetDecimal()));
        Assert.Equal(4200m, d.GetProperty("summary").GetProperty("monthProfit").GetDecimal());
    }

    [Fact(DisplayName = "Mapping can be pointed at another account of the same category only; a mapped account cannot be deactivated")]
    public async Task Mappings()
    {
        var b = await OpenBooksAsync();
        Assert.Equal(200, (await b.Owner.PutAsync("/api/accounts/mappings/CASH_DEFAULT", new { accountId = b.Id("Petty cash#account") })).Status);
        Assert.Equal("mapping_invalid", (await b.Owner.PutAsync("/api/accounts/mappings/SALES_INCOME", new { accountId = b.Id("Rent#account") })).Code);
        Assert.Equal("mapping_invalid", (await b.Owner.PutAsync("/api/accounts/mappings/CUSTOMERS_HEAD", new { accountId = b.Id("Main cash#account") })).Code);
        Assert.Equal("account_mapped", (await b.Owner.PutAsync($"/api/accounts/chart/{b.Id("Petty cash#account")}", new { name = "Petty cash", isActive = false, isFrozen = false })).Code);
    }
}
