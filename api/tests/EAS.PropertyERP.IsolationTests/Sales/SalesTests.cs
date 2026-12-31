using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Sales;

/// <summary>ERP module 10 — sales invoices out of stock FIFO, cost and profit, the customer's receivable, rules, walk-in, cancel.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    [Fact(DisplayName = "Sales at the same moment: one draft posted or cancelled twice counts once, crossed lines do not deadlock, the credit limit holds")]
    public async Task SameMoment()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var fg = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Finished store"));
        var pcsUnit = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Pcs");
        async Task<(Guid Product, Guid Unit)> ProductAsync(string sku)
        {
            var p = await owner.PostAsync("/api/products", new { sku, name = sku, type = "Finished", baseUnitId = Id(pcsUnit) });
            Assert.True(p.Status == 201, p.Body.ToString());
            return (Id(p.Body), Id(p.Body.GetProperty("units")[0]));
        }
        var (a, b) = (await ProductAsync("RACE-A"), await ProductAsync("RACE-B"));
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = fg, date = Today,
            lines = new[] { new { productId = a.Product, productUnitId = a.Unit, qty = 100m, rate = 10m }, new { productId = b.Product, productUnitId = b.Unit, qty = 100m, rate = 10m } },
        })).Status);
        var customer = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Race Traders", creditLimit = 1000m } })).Body);
        object Body(params (Guid Product, Guid Unit)[] items) => new
        {
            customerPartyId = customer, storeId = fg, date = Today, priceList = "Wholesale", discount = 0m, freight = 0m, receivedAmount = 0m,
            lines = items.Select(i => new { productId = i.Product, productUnitId = i.Unit, qty = 1m, rate = 300m }).ToArray(),
        };
        async Task<Guid> DraftAsync(params (Guid, Guid)[] items) => Id((await owner.PostAsync("/api/sales/invoices", Body(items))).Body);
        async Task<decimal> QtyAsync(Guid product) => (await owner.GetAsync($"/api/stock/products/{product}/batches")).Body.EnumerateArray().Sum(x => Dec(x, "qty"));

        // Posted twice at once: one wins, the other is told it is no longer a draft; stock goes out once.
        var one = await DraftAsync(a, b);
        var twice = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => owner.PostAsync($"/api/sales/invoices/{one}/post", new { })));
        Assert.Single(twice, r => r.Status == 200);
        Assert.Equal((99m, 99m), (await QtyAsync(a.Product), await QtyAsync(b.Product)));

        // Cancelled twice at once: stock comes back once.
        var cancels = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => owner.PostAsync($"/api/sales/invoices/{one}/cancel", new { date = Today, reason = "Twice" })));
        Assert.Single(cancels, r => r.Status == 200);
        Assert.Equal((100m, 100m), (await QtyAsync(a.Product), await QtyAsync(b.Product)));

        // A then B against B then A, at once: both post (no deadlock, no "busy").
        var (ab, ba) = (await DraftAsync(a, b), await DraftAsync(b, a));
        var crossed = await Task.WhenAll(new[] { ab, ba }.Select(id => owner.PostAsync($"/api/sales/invoices/{id}/post", new { })));
        Assert.All(crossed, r => Assert.True(r.Status == 200, r.Body.ToString()));

        // Back to a balance of 0 against a limit of 1,000. With the rule on Block, two invoices of 600 at once cannot both get through.
        foreach (var id in new[] { ab, ba })
            Assert.Equal(200, (await owner.PostAsync($"/api/sales/invoices/{id}/cancel", new { date = Today, reason = "Make room" })).Status);
        Assert.Equal(200, (await owner.PutAsync("/api/sales/settings", new { creditLimit = "Block", belowCost = "Warn", defaultPriceList = "Wholesale" })).Status);
        var (x1, x2) = (await DraftAsync(a, b), await DraftAsync(a, b));
        var limited = await Task.WhenAll(new[] { x1, x2 }.Select(id => owner.PostAsync($"/api/sales/invoices/{id}/post", new { })));
        Assert.Single(limited, r => r.Status == 200);
        Assert.Single(limited, r => r.Code == "sale_over_credit_limit");
    }

    [Fact(DisplayName = "Sales: 3 GROSS on credit lowers stock by 432 pcs FIFO, raises the customer's balance by the total, profit = sale − batch cost; rules, walk-in, cancel, ageing")]
    public async Task SellOnCreditThenRulesWalkInCancelAndAgeing()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);   // brings Stock, Products, Accounts
        var owner = await LoginAsync(t.OwnerA.Email!);

        var store = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Finished store");
        var fg = Id(store);
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        var mora = await owner.PostAsync("/api/products", new
        {
            sku = "MORA-050", name = "Mora mechanism 1/2\"", type = "Finished", baseUnitId = units["Pcs"],
            units = new object[] { new { kind = "Standard", unitId = units["Gross"] } },
        });
        Assert.True(mora.Status == 201, mora.Body.ToString());
        var moraId = Id(mora.Body);
        Guid Unit(string code) => Id(mora.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == code));
        var (pcs, gross) = (Unit("Pcs"), Unit("Gross"));

        // Two batches: 300 pcs at 10, then 300 pcs at 12.
        foreach (var rate in new[] { 10m, 12m })
            Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
            {
                storeId = fg, date = Today, lines = new[] { new { productId = moraId, productUnitId = pcs, qty = 300m, rate } },
            })).Status);

        var customerRes = await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Karachi Sanitary", creditDays = 15, creditLimit = 6000m } });
        Assert.Equal(201, customerRes.Status);
        var customer = Id(customerRes.Body);
        var vendor = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Not a customer" } })).Body);
        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray().ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        var cash = mappings["CASH_DEFAULT"];

        // 3 GROSS at 2,000 less 5%, bill discount 100, freight 200 → 6,000 − 300 = 5,700; − 100 + 200 = 5,800.
        object Body(Guid? party, decimal qty = 3m, decimal rate = 2000m, decimal received = 0, Guid? into = null, string? walkIn = null, decimal discount = 100m) => new
        {
            customerPartyId = party, walkInName = walkIn, storeId = fg, date = Today, priceList = "Wholesale", customerRef = "PO-7",
            discount, freight = 200m, receivedAmount = received, receivedAccountId = into,
            lines = new[] { new { productId = moraId, productUnitId = gross, qty, rate, discountPercent = 5m } },
        };
        Assert.Equal("sale_invalid", (await owner.PostAsync("/api/sales/invoices", Body(vendor))).Code);

        // Preview: 432 pcs = 300 × 10 + 132 × 12 = 4,584 cost; profit 5,700 − 100 − 4,584 = 1,016; balance 0 → 5,800 within 6,000.
        var preview = await owner.PostAsync("/api/sales/invoices/preview", Body(customer));
        Assert.True(preview.Status == 200, preview.Body.ToString());
        Assert.Equal((5800m, 4584m, 1016m, 5800m), (Dec(preview.Body, "total"), Dec(preview.Body, "cost"), Dec(preview.Body, "profit"), Dec(preview.Body, "newBalance")));
        Assert.False(preview.Body.GetProperty("blocked").GetBoolean());

        var draft = await owner.PostAsync("/api/sales/invoices", Body(customer));
        Assert.True(draft.Status == 201, draft.Body.ToString());
        var id = Id(draft.Body);
        Assert.Equal(("Draft", 432m), (draft.Body.GetProperty("status").GetString(), Dec(draft.Body.GetProperty("lines")[0], "baseQty")));
        Assert.Equal(DateOnly.Parse(Today).AddDays(15).ToString("yyyy-MM-dd"), draft.Body.GetProperty("dueDate").GetString());   // customer's credit days

        var posted = await owner.PostAsync($"/api/sales/invoices/{id}/post", new { });
        Assert.True(posted.Status == 200, posted.Body.ToString());
        Assert.StartsWith("INV-", posted.Body.GetProperty("invoiceNo").GetString());
        Assert.StartsWith("SIV-", posted.Body.GetProperty("voucherNo").GetString());
        Assert.Equal((4584m, 1016m, 5800m), (Dec(posted.Body, "costTotal"), Dec(posted.Body, "profit"), Dec(posted.Body, "outstanding")));
        Assert.Equal(2, posted.Body.GetProperty("lines")[0].GetProperty("batches").GetArrayLength());   // the first batch ran out

        // Stock: 600 − 432 = 168 pcs, all from the second batch; the books hold exactly the stock value; trial balance holds.
        var batches = (await owner.GetAsync($"/api/stock/products/{moraId}/batches")).Body.EnumerateArray().ToList();
        Assert.Equal(168m, batches.Sum(b => Dec(b, "qty")));
        var stockValue = Dec((await owner.GetAsync("/api/stock/balances")).Body, "totalValue");
        Assert.Equal(168m * 12, stockValue);
        Assert.Equal(stockValue, Dec((await owner.GetAsync($"/api/accounts/ledger/{mappings["INV_FG"]}?from={Today}&to={Today}")).Body, "closing"));
        Assert.Equal(4584m, Dec((await owner.GetAsync($"/api/accounts/ledger/{mappings["COGS"]}?from={Today}&to={Today}")).Body, "closing"));
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());
        var ageing = (await owner.GetAsync("/api/sales/receivables")).Body;
        var row = ageing.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("partyId").GetGuid() == customer);
        Assert.Equal((5800m, 5800m), (Dec(row, "balance"), Dec(row, "notDue")));

        // Another 1 GROSS (1,900 − 100 + 200 = 2,000) would take the balance to 7,800 (> 6,000): a warning, or a stop when the rule says so.
        object Small() => Body(customer, qty: 1m);
        var warn = (await owner.PostAsync("/api/sales/invoices/preview", Small())).Body;
        Assert.Single(warn.GetProperty("warnings").EnumerateArray());
        var rules = await owner.PutAsync("/api/sales/settings", new { creditLimit = "Block", belowCost = "Block", defaultPriceList = "Wholesale" });
        Assert.True(rules.Status == 200, rules.Status + " " + rules.Body);
        Assert.Equal("sale_over_credit_limit", (await owner.PostAsync("/api/sales/invoices?post=true", Small())).Code);
        // Received in cash now keeps it inside the limit: posted, with its own receipt voucher.
        var paid = await owner.PostAsync("/api/sales/invoices?post=true", Body(customer, qty: 1m, received: 2000m, into: cash));
        Assert.True(paid.Status == 201, paid.Body.ToString());
        Assert.StartsWith("CRV-", paid.Body.GetProperty("receiptVoucherNo").GetString());
        // Below cost is stopped too (paid in cash, so the limit is not the reason): 14.4 pcs for 9.50 against a cost of 172.80.
        Assert.Equal("sale_below_cost", (await owner.PostAsync("/api/sales/invoices?post=true", Body(customer, qty: 0.1m, rate: 100m, received: 209.5m, into: cash, discount: 0m))).Code);

        // Not enough stock: refused, nothing written. 24 pcs are left.
        var shortPreview = (await owner.PostAsync("/api/sales/invoices/preview", Body(customer, qty: 1m))).Body;
        Assert.True(shortPreview.GetProperty("blocked").GetBoolean());
        Assert.Equal(409, (await owner.PostAsync("/api/sales/invoices?post=true", Body(customer, qty: 1m, received: 2000m, into: cash))).Status);

        // Walk-in: pays it all (the server takes the total), so a cash or bank account is a must; posted straight into cash.
        Assert.Equal("sale_invalid", (await owner.PostAsync("/api/sales/invoices", Body(null, qty: 0.1m, rate: 2000m, walkIn: "Counter", discount: 0m))).Code);
        var walkIn = await owner.PostAsync("/api/sales/invoices?post=true", new
        {
            customerPartyId = (Guid?)null, walkInName = "Counter", storeId = fg, date = Today, priceList = "Retail", discount = 0m, freight = 0m,
            receivedAmount = 480m, receivedAccountId = cash, lines = new[] { new { productId = moraId, productUnitId = pcs, qty = 24m, rate = 20m } },
        });
        Assert.True(walkIn.Status == 201, walkIn.Body.ToString());
        Assert.Equal(("Counter", 0m), (walkIn.Body.GetProperty("customerName").GetString(), Dec(walkIn.Body, "outstanding")));
        Assert.Equal(0m, (await owner.GetAsync($"/api/stock/products/{moraId}/batches")).Body.EnumerateArray().Sum(b => Dec(b, "qty")));

        // Cancel the first invoice: its 432 pcs come back in their own batches at their own cost; the customer is cleared of it.
        var cancel = await owner.PostAsync($"/api/sales/invoices/{id}/cancel", new { date = Today, reason = "Wrong customer" });
        Assert.True(cancel.Status == 200, cancel.Body.ToString());
        Assert.Equal("Cancelled", cancel.Body.GetProperty("status").GetString());
        Assert.Equal(432m, (await owner.GetAsync($"/api/stock/products/{moraId}/batches")).Body.EnumerateArray().Sum(b => Dec(b, "qty")));
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());
        // Left: the second invoice, 2,000 billed and 2,000 received with it — nothing owed, so the customer drops off the ageing.
        Assert.DoesNotContain((await owner.GetAsync("/api/sales/receivables")).Body.GetProperty("rows").EnumerateArray(),
            r => r.GetProperty("partyId").GetGuid() == customer);

        // Drafts can be deleted; the customer and a sold product cannot.
        var spare = Id((await owner.PostAsync("/api/sales/invoices", Body(customer, qty: 0.1m, discount: 0m))).Body);
        Assert.Equal(204, (await owner.DeleteAsync($"/api/sales/invoices/{spare}")).Status);
        Assert.Equal(409, (await owner.DeleteAsync($"/api/accounts/parties/{customer}")).Status);

        // Tenants see only their own.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Sales);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(404, (await ownerB.GetAsync($"/api/sales/invoices/{id}")).Status);
        Assert.Equal(0, (await ownerB.GetAsync("/api/sales/invoices")).Body.GetProperty("items").GetArrayLength());
    }
}
