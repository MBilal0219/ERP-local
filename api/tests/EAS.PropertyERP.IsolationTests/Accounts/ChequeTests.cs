using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Accounts;

/// <summary>ERP module 04 — the cheque register: receiving and issuing cheques, their vouchers, timeline and summary.</summary>
[Collection(ApiCollection.Name)]
public sealed class ChequeTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> OwnerAsync(TwoTenants t, bool tenantB = false)
    {
        await data.EnableModuleAsync(tenantB ? t.B.Id : t.A.Id, ErpModules.Accounts);
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync((tenantB ? t.OwnerB : t.OwnerA).Email!)).Status);
        return client;
    }

    private static async Task<Guid> NodeAsync(AuthClient c, string name, bool postable) =>
        (await c.GetAsync("/api/accounts/chart")).Body.EnumerateArray()
            .First(n => n.GetProperty("name").GetString() == name && n.GetProperty("isPostable").GetBoolean() == postable).GetProperty("id").GetGuid();

    private static async Task<Guid> PartyAsync(AuthClient c, string type, string name)
    {
        var party = await c.PostAsync("/api/accounts/parties", new { type, profile = new { name } });
        Assert.Equal(201, party.Status);
        return party.Body.GetProperty("ledgerAccountId").GetGuid();
    }

    private static async Task<Guid> BankAsync(AuthClient c, string name) =>
        (await c.PostAsync("/api/accounts/chart", new { parentId = await NodeAsync(c, "Banks", false), name, isPostable = true })).Body.GetProperty("id").GetGuid();

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");
    private static string InDays(int days) => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).AddDays(days).ToString("yyyy-MM-dd");

    /// <summary>(account type, debit, credit) of every line of the cheque's voucher.</summary>
    private static async Task<List<(string Name, decimal Debit, decimal Credit)>> LinesAsync(AuthClient c, JsonElement cheque)
    {
        var voucher = await c.GetAsync($"/api/accounts/vouchers/{cheque.GetProperty("journalEntryId").GetGuid()}");
        Assert.Equal(200, voucher.Status);
        Assert.False(voucher.Body.GetProperty("canReverse").GetBoolean());   // undone through the cheque, never the voucher
        return voucher.Body.GetProperty("lines").EnumerateArray()
            .Select(l => (l.GetProperty("accountName").GetString()!, l.GetProperty("debit").GetDecimal(), l.GetProperty("credit").GetDecimal())).ToList();
    }

    [Fact(DisplayName = "Received cheque: Dr Cheques in hand / Cr customer, in hand with a timeline; duplicates and bank accounts refused")]
    public async Task Receive()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var customer = await PartyAsync(owner, "Customer", "Bilal Brass");

        var created = await owner.PostAsync("/api/accounts/cheques/received", new
        {
            accountId = customer, chequeNo = "100234", bankName = "HBL", chequeDate = InDays(10), entryDate = Today, amount = 50000,
        });
        Assert.Equal(201, created.Status);
        Assert.Equal(("Received", "InHand", "CQR"), (created.Str("direction"), created.Str("status"), created.Str("voucherNo")[..3]));
        var events = created.Body.GetProperty("events").EnumerateArray().ToList();
        Assert.Equal("InHand", Assert.Single(events).GetProperty("status").GetString());

        var lines = await LinesAsync(owner, created.Body);
        Assert.Contains(lines, l => l.Debit == 50000 && l.Name == "Cheques in hand");
        Assert.Contains(lines, l => l.Credit == 50000 && l.Name == "Bilal Brass");

        // Same cheque twice → 409; a different bank's cheque with the same number is fine.
        Assert.Equal("cheque_duplicate", (await owner.PostAsync("/api/accounts/cheques/received", new
        {
            accountId = customer, chequeNo = "100234", bankName = "HBL", chequeDate = Today, entryDate = Today, amount = 10,
        })).Code);
        Assert.Equal(201, (await owner.PostAsync("/api/accounts/cheques/received", new
        {
            accountId = customer, chequeNo = "100234", bankName = "MCB", chequeDate = InDays(-3), entryDate = Today, amount = 7000,
        })).Status);

        // The other side cannot be a cash or bank account.
        Assert.Equal("cheque_invalid", (await owner.PostAsync("/api/accounts/cheques/received", new
        {
            accountId = await NodeAsync(owner, "Main cash", true), chequeNo = "9", bankName = "HBL", chequeDate = Today, entryDate = Today, amount = 10,
        })).Code);

        // Register: waiting cheques first, earliest date first; summary splits overdue and due this week.
        var register = await owner.GetAsync("/api/accounts/cheques?direction=Received&pending=true");
        Assert.Equal(200, register.Status);
        var items = register.Body.GetProperty("page").GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["MCB", "HBL"], items.Select(i => i.GetProperty("bankName").GetString()));
        var summary = register.Body.GetProperty("summary");
        Assert.Equal((2, 57000m, 1, 7000m, 0), (summary.GetProperty("inHandCount").GetInt32(), summary.GetProperty("inHandAmount").GetDecimal(),
            summary.GetProperty("overdueCount").GetInt32(), summary.GetProperty("overdueAmount").GetDecimal(), summary.GetProperty("dueCount").GetInt32()));
        Assert.Single(register.Body.GetProperty("page").GetProperty("items").EnumerateArray(), i => i.GetProperty("chequeNo").GetString() == "100234"
            && i.GetProperty("bankName").GetString() == "HBL" && i.GetProperty("accountName").GetString() == "Bilal Brass");

        // Tenant B sees none of it.
        var ownerB = await OwnerAsync(t, tenantB: true);
        Assert.Equal(0, (await ownerB.GetAsync("/api/accounts/cheques")).Body.GetProperty("page").GetProperty("total").GetInt32());
        Assert.Equal(404, (await ownerB.GetAsync($"/api/accounts/cheques/{created.Str("id")}")).Status);
    }

    [Fact(DisplayName = "Issued cheque: Dr vendor / Cr Issued cheques (bank untouched until it clears); needs a bank account")]
    public async Task Issue()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var vendor = await PartyAsync(owner, "Vendor", "Copper Supply Co");
        var bank = await BankAsync(owner, "Meezan current");

        Assert.Equal("cheque_invalid", (await owner.PostAsync("/api/accounts/cheques/issued", new
        {
            accountId = vendor, bankAccountId = await NodeAsync(owner, "Main cash", true), chequeNo = "555", chequeDate = Today, entryDate = Today, amount = 100,
        })).Code);

        var issued = await owner.PostAsync("/api/accounts/cheques/issued", new
        {
            accountId = vendor, bankAccountId = bank, chequeNo = "000555", chequeDate = Today, entryDate = Today, amount = 120000.456m,
        });
        Assert.Equal(201, issued.Status);
        Assert.Equal(("Issued", "Issued", "Meezan current", 120000.46m),
            (issued.Str("direction"), issued.Str("status"), issued.Str("bankName"), issued.Body.GetProperty("amount").GetDecimal()));
        var lines = await LinesAsync(owner, issued.Body);
        Assert.Contains(lines, l => l.Debit == 120000.46m && l.Name == "Copper Supply Co");
        Assert.Contains(lines, l => l.Credit == 120000.46m && l.Name == "Issued cheques");
        Assert.DoesNotContain(lines, l => l.Name == "Meezan current");

        Assert.Equal("cheque_duplicate", (await owner.PostAsync("/api/accounts/cheques/issued", new
        {
            accountId = vendor, bankAccountId = bank, chequeNo = "000555", chequeDate = Today, entryDate = Today, amount = 1,
        })).Code);

        var summary = (await owner.GetAsync("/api/accounts/cheques")).Body.GetProperty("summary");
        Assert.Equal((1, 120000.46m), (summary.GetProperty("issuedCount").GetInt32(), summary.GetProperty("issuedAmount").GetDecimal()));
    }
}
