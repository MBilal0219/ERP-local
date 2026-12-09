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

    private static async Task<List<(string Name, decimal Debit, decimal Credit)>> VoucherLinesAsync(AuthClient c, Guid voucherId) =>
        (await c.GetAsync($"/api/accounts/vouchers/{voucherId}")).Body.GetProperty("lines").EnumerateArray()
            .Select(l => (l.GetProperty("accountName").GetString()!, l.GetProperty("debit").GetDecimal(), l.GetProperty("credit").GetDecimal())).ToList();

    /// <summary>The voucher of the cheque's last timeline step.</summary>
    private static Guid LastVoucher(ApiResult cheque) =>
        cheque.Body.GetProperty("events").EnumerateArray().Last().GetProperty("journalEntryId").GetGuid();

    private static async Task<ApiResult> ReceiveAsync(AuthClient c, Guid party, string no, decimal amount, string? chequeDate = null) =>
        await c.PostAsync("/api/accounts/cheques/received", new { accountId = party, chequeNo = no, bankName = "HBL", chequeDate = chequeDate ?? Today, entryDate = Today, amount });

    [Fact(DisplayName = "Received cheque: deposit (status only, not before its date) → clear (Dr bank / Cr cheques in hand); no second clear")]
    public async Task DepositAndClear()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var customer = await PartyAsync(owner, "Customer", "Karachi Fittings");
        var bank = await BankAsync(owner, "Meezan current");

        var later = await ReceiveAsync(owner, customer, "PDC1", 3000, InDays(20));
        Assert.Equal("cheque_invalid", (await owner.PostAsync($"/api/accounts/cheques/{later.Str("id")}/deposit", new { date = Today, bankAccountId = bank })).Code);

        var cheque = await ReceiveAsync(owner, customer, "C1", 25000);
        Assert.Equal(["Deposit", "Clear", "Bounce", "Endorse", "Cancel"], cheque.Body.GetProperty("actions").EnumerateArray().Select(a => a.GetString()));
        var id = cheque.Str("id");
        var deposited = await owner.PostAsync($"/api/accounts/cheques/{id}/deposit", new { date = Today, bankAccountId = bank });
        Assert.Equal(200, deposited.Status);
        Assert.Equal(("Deposited", "Meezan current"), (deposited.Str("status"), deposited.Str("bankAccountName")));
        Assert.Equal(JsonValueKind.Null, deposited.Body.GetProperty("events").EnumerateArray().Last().GetProperty("journalEntryId").ValueKind);

        var cleared = await owner.PostAsync($"/api/accounts/cheques/{id}/clear", new { date = Today });   // bank comes from the deposit
        Assert.Equal("Cleared", cleared.Str("status"));
        Assert.Empty(cleared.Body.GetProperty("actions").EnumerateArray());
        var lines = await VoucherLinesAsync(owner, LastVoucher(cleared));
        Assert.Contains(lines, l => l.Debit == 25000 && l.Name == "Meezan current");
        Assert.Contains(lines, l => l.Credit == 25000 && l.Name == "Cheques in hand");
        Assert.Equal(3, cleared.Body.GetProperty("events").GetArrayLength());

        Assert.Equal("cheque_transition_invalid", (await owner.PostAsync($"/api/accounts/cheques/{id}/clear", new { date = Today })).Code);
        Assert.Equal("cheque_transition_invalid", (await owner.PostAsync($"/api/accounts/cheques/{id}/cancel", new { date = Today, reason = "x" })).Code);

        // Tenant B cannot move A's cheque.
        var ownerB = await OwnerAsync(t, tenantB: true);
        Assert.Equal(404, (await ownerB.PostAsync($"/api/accounts/cheques/{later.Str("id")}/cancel", new { date = Today, reason = "x" })).Status);
    }

    [Fact(DisplayName = "Bounce with charges to the party or to bank charges; endorse to a vendor; cancel reverses the cheque's voucher")]
    public async Task BounceEndorseCancel()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var customer = await PartyAsync(owner, "Customer", "Lahore Taps");
        var vendor = await PartyAsync(owner, "Vendor", "Zinc Traders");
        var bank = await BankAsync(owner, "HBL current");

        // Received bounce: reason required; charges need who pays.
        var b1 = (await ReceiveAsync(owner, customer, "B1", 10000)).Str("id");
        await owner.PostAsync($"/api/accounts/cheques/{b1}/deposit", new { date = Today, bankAccountId = bank });
        Assert.Equal("cheque_invalid", (await owner.PostAsync($"/api/accounts/cheques/{b1}/bounce", new { date = Today })).Code);
        Assert.Equal("cheque_invalid", (await owner.PostAsync($"/api/accounts/cheques/{b1}/bounce", new { date = Today, reason = "Insufficient funds", charges = 500 })).Code);
        var bounced = await owner.PostAsync($"/api/accounts/cheques/{b1}/bounce", new { date = Today, reason = "Insufficient funds", charges = 500, chargesTo = "Party" });
        Assert.Equal("Bounced", bounced.Str("status"));
        var lines = await VoucherLinesAsync(owner, LastVoucher(bounced));
        Assert.Equal(10500m, lines.Where(l => l.Name == "Lahore Taps").Sum(l => l.Debit));
        Assert.Contains(lines, l => l.Credit == 10000 && l.Name == "Cheques in hand");
        Assert.Contains(lines, l => l.Credit == 500 && l.Name == "HBL current");

        // Issued bounce with charges to our expense.
        var i1 = (await owner.PostAsync("/api/accounts/cheques/issued", new { accountId = vendor, bankAccountId = bank, chequeNo = "I1", chequeDate = Today, entryDate = Today, amount = 7000 })).Str("id");
        var ib = await owner.PostAsync($"/api/accounts/cheques/{i1}/bounce", new { date = Today, reason = "Signature differs", charges = 200, chargesTo = "Expense" });
        lines = await VoucherLinesAsync(owner, LastVoucher(ib));
        Assert.Contains(lines, l => l.Debit == 7000 && l.Name == "Issued cheques");
        Assert.Contains(lines, l => l.Credit == 7000 && l.Name == "Zinc Traders");
        Assert.Contains(lines, l => l.Debit == 200 && l.Name == "Bank charges");

        // Endorse: Dr vendor / Cr cheques in hand.
        var e1 = (await ReceiveAsync(owner, customer, "E1", 4000)).Str("id");
        var endorsed = await owner.PostAsync($"/api/accounts/cheques/{e1}/endorse", new { date = Today, toAccountId = vendor });
        Assert.Equal(("Endorsed", "Zinc Traders"), (endorsed.Str("status"), endorsed.Str("endorsedToName")));
        lines = await VoucherLinesAsync(owner, LastVoucher(endorsed));
        Assert.Contains(lines, l => l.Debit == 4000 && l.Name == "Zinc Traders");
        Assert.Contains(lines, l => l.Credit == 4000 && l.Name == "Cheques in hand");

        // Cancel: the receiving voucher is reversed.
        var x1 = await ReceiveAsync(owner, customer, "X1", 900);
        var cancelled = await owner.PostAsync($"/api/accounts/cheques/{x1.Str("id")}/cancel", new { date = Today, reason = "Returned to the customer" });
        Assert.Equal("Cancelled", cancelled.Str("status"));
        Assert.Equal("Reversed", (await owner.GetAsync($"/api/accounts/vouchers/{x1.Str("journalEntryId")}")).Str("status"));
        // A cancelled cheque's number can be recorded again.
        Assert.Equal(201, (await ReceiveAsync(owner, customer, "X1", 900)).Status);

        var byParty = (await owner.GetAsync("/api/accounts/cheques/bounced-by-party")).Body.EnumerateArray()
            .Select(r => (r.GetProperty("accountName").GetString(), r.GetProperty("direction").GetString(), r.GetProperty("count").GetInt32(), r.GetProperty("amount").GetDecimal()))
            .ToList();
        Assert.Equal([("Lahore Taps", "Received", 1, 10000m), ("Zinc Traders", "Issued", 1, 7000m)], byParty);

        var summary = (await owner.GetAsync("/api/accounts/cheques")).Body.GetProperty("summary");
        Assert.Equal((2, 17000m), (summary.GetProperty("bouncedCount").GetInt32(), summary.GetProperty("bouncedAmount").GetDecimal()));
    }

    [Fact(DisplayName = "Clear together: several cheques on one date, each its own voucher; one bad cheque clears none")]
    public async Task ClearTogether()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var customer = await PartyAsync(owner, "Customer", "Sialkot Valves");
        var vendor = await PartyAsync(owner, "Vendor", "Brass Scrap Co");
        var bank = await BankAsync(owner, "UBL current");

        var r1 = (await ReceiveAsync(owner, customer, "T1", 1000)).Str("id");
        var r2 = (await ReceiveAsync(owner, customer, "T2", 2000)).Str("id");
        var i1 = (await owner.PostAsync("/api/accounts/cheques/issued", new { accountId = vendor, bankAccountId = bank, chequeNo = "T3", chequeDate = Today, entryDate = Today, amount = 500 })).Str("id");
        var pdc = (await ReceiveAsync(owner, customer, "T4", 100, InDays(30))).Str("id");

        Assert.Equal("cheque_invalid", (await owner.PostAsync("/api/accounts/cheques/clear", new { ids = new[] { r1, pdc }, date = Today, bankAccountId = bank })).Code);
        Assert.Equal("InHand", (await owner.GetAsync($"/api/accounts/cheques/{r1}")).Str("status"));   // all or none

        var result = await owner.PostAsync("/api/accounts/cheques/clear", new { ids = new[] { r1, r2, i1 }, date = Today, bankAccountId = bank });
        Assert.Equal(200, result.Status);
        Assert.Equal(3, result.Body.GetProperty("cleared").GetInt32());
        var vouchers = new HashSet<Guid>();
        foreach (var id in new[] { r1, r2, i1 })
        {
            var c = await owner.GetAsync($"/api/accounts/cheques/{id}");
            Assert.Equal("Cleared", c.Str("status"));
            vouchers.Add(LastVoucher(c));
        }
        Assert.Equal(3, vouchers.Count);
    }
}
