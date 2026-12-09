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

    [Fact(DisplayName = "Cash book: opening, day by day receipts and payments with the other side, closing; one account or all")]
    public async Task CashBook()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var mainCash = await NodeAsync(owner, "Main cash", true);
        var customer = (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Gujranwala Brass" } })).Body.GetProperty("ledgerAccountId").GetGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
        string D(int days) => today.AddDays(days).ToString("yyyy-MM-dd");

        Assert.Equal(201, (await owner.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = "CRV", date = D(-2), lines = new[] { new { accountId = mainCash, debit = 1000m, credit = 0m }, new { accountId = customer, debit = 0m, credit = 1000m } },
        })).Status);
        Assert.Equal(201, (await owner.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = "CPV", date = D(0), lines = new[] { new { accountId = customer, debit = 300m, credit = 0m }, new { accountId = mainCash, debit = 0m, credit = 300m } },
        })).Status);

        var book = await owner.GetAsync($"/api/accounts/cash-bank/book?kind=Cash&from={D(-1)}&to={D(0)}");
        Assert.Equal(200, book.Status);
        Assert.Equal((1000m, 0m, 300m, 700m), (book.Body.GetProperty("opening").GetDecimal(), book.Body.GetProperty("receipts").GetDecimal(),
            book.Body.GetProperty("payments").GetDecimal(), book.Body.GetProperty("closing").GetDecimal()));
        var day = Assert.Single(book.Body.GetProperty("days").EnumerateArray());
        Assert.Equal((1000m, 700m), (day.GetProperty("opening").GetDecimal(), day.GetProperty("closing").GetDecimal()));
        var line = Assert.Single(day.GetProperty("lines").EnumerateArray());
        Assert.Equal(("Gujranwala Brass", 300m, 700m), (line.GetProperty("against").GetString(), line.GetProperty("payment").GetDecimal(), line.GetProperty("balance").GetDecimal()));

        var petty = await NodeAsync(owner, "Petty cash", true);
        Assert.Empty((await owner.GetAsync($"/api/accounts/cash-bank/book?kind=Cash&accountId={petty}&from={D(-5)}&to={D(0)}")).Body.GetProperty("days").EnumerateArray());
        Assert.Equal(404, (await owner.GetAsync($"/api/accounts/cash-bank/book?kind=Bank&accountId={mainCash}")).Status);
        Assert.Equal(400, (await owner.GetAsync("/api/accounts/cash-bank/book?kind=Customer")).Status);
    }

    [Fact(DisplayName = "Voucher print: company, branch and lines; balances only when Account Control's day book print balance is on")]
    public async Task VoucherPrint()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var mainCash = await NodeAsync(owner, "Main cash", true);
        var customer = (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Wazirabad Brass" } })).Body.GetProperty("ledgerAccountId").GetGuid();
        var voucher = await owner.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = "CRV", date = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd"),
            lines = new[] { new { accountId = mainCash, debit = 2500m, credit = 0m }, new { accountId = customer, debit = 0m, credit = 2500m } },
        });
        var id = voucher.Str("id");

        var print = await owner.GetAsync($"/api/accounts/vouchers/{id}/print");
        Assert.Equal(200, print.Status);
        Assert.Equal((t.A.Name, "Head office", false), (print.Str("companyName"), print.Str("branchName"), print.Body.GetProperty("showBalance").GetBoolean()));
        Assert.Equal(2, print.Body.GetProperty("voucher").GetProperty("lines").GetArrayLength());
        Assert.Empty(print.Body.GetProperty("balances").EnumerateObject());

        Assert.Equal(200, (await owner.PutAsync("/api/accounts/control", new
        {
            isActive = false, useMainGroup = true, useGroup = true, maxGroupDepth = 3, requireAllEnabledLevels = false, allowDirectAccountUnderControl = true,
            useAccountClass = false, showExtraDetails = false, useCountry = false, useCurrency = false, salePersonLabel = (string?)null,
            multiSalePerson = false, salePersonControlIds = Array.Empty<Guid>(), dayBookPrintBalance = true,
        })).Status);
        print = await owner.GetAsync($"/api/accounts/vouchers/{id}/print");
        Assert.True(print.Body.GetProperty("showBalance").GetBoolean());
        Assert.Equal(-2500m, print.Body.GetProperty("balances").GetProperty(customer.ToString()).GetDecimal());

        await data.EnableModuleAsync(t.B.Id, ErpModules.Accounts);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(404, (await ownerB.GetAsync($"/api/accounts/vouchers/{id}/print")).Status);
    }
}
