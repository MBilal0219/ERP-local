using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Sales;

/// <summary>Sales tax: off by default, a rate by date (old rates kept), the rate copied onto each line, output and input tax posted.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesTaxTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Sales tax: off adds nothing; on, each line keeps the rate of its date (or its product's), a later rate change leaves a saved invoice alone; output and input tax posted")]
    public async Task RatesSnapshotsAndPosting()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var stores = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, Id);
        var pcs = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Pcs"));
        async Task<(Guid Product, Guid Unit)> ProductAsync(string sku, decimal? taxPercent)
        {
            var p = await owner.PostAsync("/api/products", new { sku, name = sku, type = "Finished", baseUnitId = pcs, taxPercent });
            Assert.True(p.Status == 201, p.Body.ToString());
            Assert.Equal(taxPercent, p.Body.GetProperty("taxPercent").ValueKind == JsonValueKind.Null ? null : Dec(p.Body, "taxPercent"));
            return (Id(p.Body), Id(p.Body.GetProperty("units")[0]));
        }
        var tap = await ProductAsync("TAX-TAP", null);         // company rate
        var free = await ProductAsync("TAX-FREE", 0m);         // exempt
        var fg = stores["Finished store"];
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = fg, date = Day(Today.AddDays(-30)),
            lines = new[] { new { productId = tap.Product, productUnitId = tap.Unit, qty = 100m, rate = 50m }, new { productId = free.Product, productUnitId = free.Unit, qty = 100m, rate = 50m } },
        })).Status);
        var customer = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Tax Traders" } })).Body);
        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray().ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());

        // Lines 10 × 100 = 1,000 (tap) and 10 × 100 = 1,000 (exempt); bill discount 200 takes 100 off each line's taxable amount.
        object Sale(DateOnly date) => new
        {
            customerPartyId = customer, storeId = fg, date = Day(date), priceList = "Wholesale", discount = 200m, freight = 0m, receivedAmount = 0m,
            lines = new[] { new { productId = tap.Product, productUnitId = tap.Unit, qty = 10m, rate = 100m }, new { productId = free.Product, productUnitId = free.Unit, qty = 10m, rate = 100m } },
        };

        // Off: no tax at all, whatever the products say.
        var off = (await owner.PostAsync("/api/sales/invoices/preview", Sale(Today))).Body;
        Assert.Equal((0m, 1800m), (Dec(off, "taxTotal"), Dec(off, "total")));

        Assert.Equal(200, (await owner.PutAsync("/api/accounts/tax", new { enabled = true })).Status);
        Assert.Equal(200, (await owner.PostAsync("/api/accounts/tax/rates", new { percent = 17m, effectiveFrom = Day(Today.AddDays(-60)), notes = "Old rate" })).Status);
        Assert.Equal(200, (await owner.PostAsync("/api/accounts/tax/rates", new { percent = 18m, effectiveFrom = Day(Today.AddDays(-10)) })).Status);
        Assert.Equal("tax_invalid", (await owner.PostAsync("/api/accounts/tax/rates", new { percent = 19m, effectiveFrom = Day(Today.AddDays(-10)) })).Code);
        var settings = (await owner.GetAsync("/api/accounts/tax")).Body;
        Assert.Equal((18m, 2), (Dec(settings, "currentPercent"), settings.GetProperty("rates").GetArrayLength()));

        // Each date takes its own rate: 900 taxable × 17% = 153 twenty days ago, × 18% = 162 today; the exempt line pays none.
        Assert.Equal(153m, Dec((await owner.PostAsync("/api/sales/invoices/preview", Sale(Today.AddDays(-20)))).Body, "taxTotal"));
        var draft = await owner.PostAsync("/api/sales/invoices", Sale(Today));
        Assert.True(draft.Status == 201, draft.Body.ToString());
        var lines = draft.Body.GetProperty("lines");
        Assert.Equal((18m, 162m, 0m, 0m), (Dec(lines[0], "taxPercent"), Dec(lines[0], "taxAmount"), Dec(lines[1], "taxPercent"), Dec(lines[1], "taxAmount")));
        Assert.Equal((162m, 1962m), (Dec(draft.Body, "taxTotal"), Dec(draft.Body, "total")));

        // The rate changes after the draft was saved: the invoice keeps the 18% it was saved with.
        Assert.Equal(200, (await owner.PostAsync("/api/accounts/tax/rates", new { percent = 20m, effectiveFrom = Day(Today.AddDays(-1)) })).Status);
        var posted = await owner.PostAsync($"/api/sales/invoices/{Id(draft.Body)}/post", new { });
        Assert.True(posted.Status == 200, posted.Body.ToString());
        Assert.Equal((18m, 162m, 1962m), (Dec(posted.Body.GetProperty("lines")[0], "taxPercent"), Dec(posted.Body, "taxTotal"), Dec(posted.Body, "outstanding")));
        Assert.Equal(-162m, Dec((await owner.GetAsync($"/api/accounts/ledger/{mappings["OUTPUT_TAX"]}?from={Day(Today)}&to={Day(Today)}")).Body, "closing"));

        // Purchase: input tax is claimed back, so the batch costs the price without tax.
        var vendor = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Tax Metals" } })).Body);
        var bill = new
        {
            vendorPartyId = vendor, storeId = fg, date = Day(Today), discount = 0m, freight = 0m, otherCharges = 0m, landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = tap.Product, productUnitId = tap.Unit, qty = 10m, rate = 40m } },
        };
        var billPreview = (await owner.PostAsync("/api/purchasing/purchases/preview", bill)).Body;
        Assert.Equal((80m, 480m), (Dec(billPreview, "taxTotal"), Dec(billPreview, "total")));
        var purchase = await owner.PostAsync("/api/purchasing/purchases?post=true", bill);
        Assert.True(purchase.Status == 201, purchase.Body.ToString());
        Assert.Equal((80m, 480m, 40m), (Dec(purchase.Body, "taxTotal"), Dec(purchase.Body, "total"), Dec(purchase.Body.GetProperty("lines")[0], "unitCost")));
        Assert.Equal(80m, Dec((await owner.GetAsync($"/api/accounts/ledger/{mappings["INPUT_TAX"]}?from={Day(Today)}&to={Day(Today)}")).Body, "closing"));
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());

        // Old rates stay on record; removing one leaves posted documents as they were.
        var rates = (await owner.GetAsync("/api/accounts/tax")).Body.GetProperty("rates").EnumerateArray().ToList();
        Assert.Equal([20m, 18m, 17m], rates.Select(r => Dec(r, "percent")));
        Assert.Equal(200, (await owner.DeleteAsync($"/api/accounts/tax/rates/{Id(rates[0])}")).Status);
        Assert.Equal(162m, Dec((await owner.GetAsync($"/api/sales/invoices/{Id(draft.Body)}")).Body, "taxTotal"));

        // A walk-in pays the whole bill with its tax, even when the screen sent the amount without it.
        var walkIn = await owner.PostAsync("/api/sales/invoices", new
        {
            customerPartyId = (Guid?)null, walkInName = "Counter", storeId = fg, date = Day(Today), priceList = "Retail", discount = 0m, freight = 0m,
            receivedAmount = 1000m, receivedAccountId = mappings["CASH_DEFAULT"],
            lines = new[] { new { productId = tap.Product, productUnitId = tap.Unit, qty = 10m, rate = 100m } },
        });
        Assert.True(walkIn.Status == 201, walkIn.Body.ToString());
        Assert.Equal((1180m, 1180m), (Dec(walkIn.Body, "total"), Dec(walkIn.Body, "receivedAmount")));

        // Another company sees none of it.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Accounts);
        var ownerB = new AuthClient(factory.CreateApiClient());
        await ownerB.LoginAsync(t.OwnerB.Email!);
        var b = await ownerB.GetAsync("/api/accounts/tax");
        Assert.Equal((false, 0), (b.Body.GetProperty("enabled").GetBoolean(), b.Body.GetProperty("rates").GetArrayLength()));
    }
}
