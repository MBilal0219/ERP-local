using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Purchasing;

/// <summary>ERP module 08 — purchases into stock at landed cost, the vendor's payable, paid-now, cancel and ageing.</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchasingTests(ApiFactory factory)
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

    [Fact(DisplayName = "Purchasing at the same moment: one draft posted or cancelled twice counts once")]
    public async Task SameMoment()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var raw = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Raw store"));
        var kg = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG"));
        var product = await owner.PostAsync("/api/products", new { sku = "RACE-ROD", name = "Race rod", type = "Raw", baseUnitId = kg, units = Array.Empty<object>() });
        var (rod, rodKg) = (Id(product.Body), Id(product.Body.GetProperty("units")[0]));
        var vendor = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Race Metals" } })).Body);
        var draft = await owner.PostAsync("/api/purchasing/purchases", new
        {
            vendorPartyId = vendor, storeId = raw, date = Today, discount = 0m, freight = 0m, otherCharges = 0m, landedBasis = "Quantity", paidAmount = 0m,
            lines = new[] { new { productId = rod, productUnitId = rodKg, qty = 50m, rate = 1000m } },
        });
        Assert.True(draft.Status == 201, draft.Body.ToString());
        var id = Id(draft.Body);
        async Task<decimal> QtyAsync() => (await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body.EnumerateArray().Sum(x => Dec(x, "qty"));

        var posts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => owner.PostAsync($"/api/purchasing/purchases/{id}/post", new { })));
        Assert.Single(posts, r => r.Status == 200);
        Assert.Equal(50m, await QtyAsync());

        var cancels = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => owner.PostAsync($"/api/purchasing/purchases/{id}/cancel", new { date = Today, reason = "Twice" })));
        Assert.Single(cancels, r => r.Status == 200);
        Assert.Equal(0m, await QtyAsync());
    }

    [Fact(DisplayName = "Purchasing: 500 kg on credit makes a batch at landed cost, raises the vendor's balance, trial balance holds; paid-now, cancel and ageing")]
    public async Task PurchaseOnCreditThenPaidCancelAndAgeing()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);   // brings Stock, Cash & bank, Products, Accounts
        var owner = await LoginAsync(t.OwnerA.Email!);

        var stores = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, Id);
        var raw = stores["Raw store"];
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        async Task<(Guid Id, Guid Kg)> Product(string sku, string name)
        {
            var r = await owner.PostAsync("/api/products", new { sku, name, type = "Raw", baseUnitId = units["KG"], units = Array.Empty<object>() });
            Assert.Equal(201, r.Status);
            return (Id(r.Body), Id(r.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG")));
        }
        var rod = await Product("ROD-12", "Brass rod 12 mm");
        var rod16 = await Product("ROD-16", "Brass rod 16 mm");

        var vendorRes = await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Lahore Metals", creditDays = 30 } });
        Assert.Equal(201, vendorRes.Status);
        var (vendor, vendorAccount) = (Id(vendorRes.Body), vendorRes.Body.GetProperty("ledgerAccountId").GetGuid());
        var customer = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Not a vendor" } })).Body);

        // A draft: 500 KG at 1,900 less 2%, 100 KG at 2,100; freight 6,000 + loading 1,200 − bill discount 1,000, spread by weight.
        object Body(Guid party, decimal paid = 0, Guid? paidFrom = null, decimal discount = 1000) => new
        {
            vendorPartyId = party, storeId = raw, date = Today, vendorBillNo = "LM-881", biltyNo = "B-77", vehicleNo = "LES-1234",
            discount, freight = 6000m, otherCharges = 1200m, landedBasis = "Quantity", paidAmount = paid, paidFromAccountId = paidFrom,
            lines = new object[]
            {
                new { productId = rod.Id, productUnitId = rod.Kg, qty = 500m, rate = 1900m, discountPercent = 2m, weightSlipNo = "WS-1" },
                new { productId = rod16.Id, productUnitId = rod16.Kg, qty = 100m, rate = 2100m },
            },
        };
        Assert.Equal("purchase_invalid", (await owner.PostAsync("/api/purchasing/purchases", Body(customer))).Code);
        var draft = await owner.PostAsync("/api/purchasing/purchases", Body(vendor));
        Assert.True(draft.Status == 201, draft.Body.ToString());
        var id = Id(draft.Body);
        // 500 × 1,900 = 950,000 − 19,000 = 931,000; + 210,000 = 1,141,000; − 1,000 + 6,000 + 1,200 = 1,147,200.
        Assert.Equal(("Draft", 1141000m, 1147200m), (draft.Body.GetProperty("status").GetString(), Dec(draft.Body, "subtotal"), Dec(draft.Body, "total")));
        var shares = draft.Body.GetProperty("lines").EnumerateArray().Select(l => Dec(l, "landedShare")).ToArray();
        Assert.Equal([5166.67m, 1033.33m], shares);   // 6,200 by 500 : 100 KG
        Assert.Equal(JsonValueKind.Null, draft.Body.GetProperty("purchaseNo").ValueKind);
        Assert.Equal(DateOnly.Parse(Today).AddDays(30).ToString("yyyy-MM-dd"), draft.Body.GetProperty("dueDate").GetString());   // vendor's credit days
        Assert.Equal(0, (await owner.GetAsync($"/api/stock/products/{rod.Id}/batches")).Body.GetArrayLength());   // a draft moves nothing

        // Edit the draft, then post.
        var edited = await owner.PutAsync($"/api/purchasing/purchases/{id}", Body(vendor));
        Assert.True(edited.Status == 200, edited.Body.ToString());
        var posted = await owner.PostAsync($"/api/purchasing/purchases/{id}/post", new { });
        Assert.True(posted.Status == 200, posted.Body.ToString());
        Assert.Equal("Posted", posted.Body.GetProperty("status").GetString());
        Assert.StartsWith("PUR-", posted.Body.GetProperty("purchaseNo").GetString());
        Assert.StartsWith("PUV-", posted.Body.GetProperty("voucherNo").GetString());
        Assert.Equal((1147200m, true), (Dec(posted.Body, "outstanding"), posted.Body.GetProperty("canCancel").GetBoolean()));
        Assert.Equal("cannot change", (await owner.PutAsync($"/api/purchasing/purchases/{id}", Body(vendor))).Code is "purchase_invalid" ? "cannot change" : "?");

        // The batch: (931,000 + 5,166.67) / 500 = 1,872.3333 per KG; the books hold exactly the stock value.
        var batch = (await owner.GetAsync($"/api/stock/products/{rod.Id}/batches")).Body[0];
        Assert.Equal((500m, 1872.3333m), (Dec(batch, "qty"), Dec(batch, "unitCost")));
        var stockValue = Dec((await owner.GetAsync("/api/stock/balances")).Body, "totalValue");
        Assert.Equal(1147200m, stockValue);
        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray().ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        Assert.Equal(stockValue, Dec((await owner.GetAsync($"/api/accounts/ledger/{mappings["INV_RAW"]}?from={Today}&to={Today}")).Body, "closing"));
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());

        // The vendor owes nothing yet is due (30 days): all of it "not due".
        var ageing = (await owner.GetAsync("/api/purchasing/payables")).Body;
        var row = ageing.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("partyId").GetGuid() == vendor);
        Assert.Equal((1147200m, 1147200m), (Dec(row, "balance"), Dec(row, "notDue")));

        // A second purchase paid in full in cash: its own payment voucher, nothing left on it.
        var cash = mappings["CASH_DEFAULT"];
        var paid = await owner.PostAsync("/api/purchasing/purchases?post=true", Body(vendor, paid: 1147200m, paidFrom: cash));
        Assert.True(paid.Status == 201, paid.Body.ToString());
        Assert.StartsWith("CPV-", paid.Body.GetProperty("paymentVoucherNo").GetString());
        Assert.Equal(0m, Dec(paid.Body, "outstanding"));
        Assert.Equal("purchase_invalid", (await owner.PostAsync("/api/purchasing/purchases", Body(vendor, paid: 5000m, paidFrom: mappings["INV_RAW"]))).Code);

        // A cash payment of 147,200 later pays the oldest bill first.
        Assert.Equal(201, (await owner.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = "CPV", date = Today, narration = "on account",
            lines = new[] { new { accountId = vendorAccount, debit = 147200m, credit = 0m }, new { accountId = cash, debit = 0m, credit = 147200m } },
        })).Status);
        Assert.Equal(1000000m, Dec((await owner.GetAsync($"/api/purchasing/purchases/{id}")).Body, "outstanding"));

        // Cancel: the second purchase's stock is untouched, so it goes; its vouchers are reversed.
        var cancel = await owner.PostAsync($"/api/purchasing/purchases/{Id(paid.Body)}/cancel", new { date = Today, reason = "Entered twice" });
        Assert.True(cancel.Status == 200, cancel.Body.ToString());
        Assert.Equal("Cancelled", cancel.Body.GetProperty("status").GetString());
        Assert.Equal(1147200m, Dec((await owner.GetAsync("/api/stock/balances")).Body, "totalValue"));
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());
        row = (await owner.GetAsync("/api/purchasing/payables")).Body.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("partyId").GetGuid() == vendor);
        Assert.Equal(1000000m, Dec(row, "balance"));

        // Once its stock is used, a purchase cannot be cancelled.
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/transfer", new
        {
            fromStoreId = raw, toStoreId = stores["Factory floor"], date = Today, lines = new[] { new { productId = rod.Id, productUnitId = rod.Kg, qty = 10m } },
        })).Status);
        Assert.False((await owner.GetAsync($"/api/purchasing/purchases/{id}")).Body.GetProperty("canCancel").GetBoolean());
        Assert.Equal((409, "purchase_in_use"),
            (await owner.PostAsync($"/api/purchasing/purchases/{id}/cancel", new { date = Today, reason = "x" })) is var c ? (c.Status, c.Code) : default);

        // Drafts can be deleted; the vendor and a used product cannot.
        var spare = Id((await owner.PostAsync("/api/purchasing/purchases", Body(vendor))).Body);
        Assert.Equal(204, (await owner.DeleteAsync($"/api/purchasing/purchases/{spare}")).Status);
        Assert.Equal(409, (await owner.DeleteAsync($"/api/accounts/parties/{vendor}")).Status);
        Assert.Equal(409, (await owner.DeleteAsync($"/api/products/{rod16.Id}")).Status);

        // Tenants see only their own.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Purchasing);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(404, (await ownerB.GetAsync($"/api/purchasing/purchases/{id}")).Status);
        Assert.Equal(0, (await ownerB.GetAsync("/api/purchasing/purchases")).Body.GetProperty("items").GetArrayLength());
    }
}
