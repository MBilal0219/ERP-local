using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Purchasing;

/// <summary>Module 08 — purchase order → GRN (stock in, goods received not billed) → bill (vendor credited, rate difference booked).</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchaseOrderGrnTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Purchasing: order 500 kg, receive 480 on a GRN, bill it at a new rate with freight; cancel order is bill first, then GRN")]
    public async Task OrderReceiveBill()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var raw = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Raw store"));
        var kg = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG"));
        var product = await owner.PostAsync("/api/products", new { sku = "GRN-ROD", name = "GRN rod", type = "Raw", baseUnitId = kg, units = Array.Empty<object>() });
        var (rod, rodKg) = (Id(product.Body), Id(product.Body.GetProperty("units")[0]));
        var vendorRes = await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Ali Metals" } });
        var (vendor, vendorAccount) = (Id(vendorRes.Body), vendorRes.Body.GetProperty("ledgerAccountId").GetGuid());
        var other = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Other Metals" } })).Body);

        // 1. The order: 500 KG at 1,400. No stock, a PO number.
        var order = await owner.PostAsync("/api/purchasing/orders", new
        {
            vendorPartyId = vendor, storeId = raw, date = Today, expectedDate = (string?)null, notes = "Rods",
            lines = new[] { new { productId = rod, productUnitId = rodKg, qty = 500m, rate = 1400m } },
        });
        Assert.True(order.Status == 201, order.Body.ToString());
        var orderId = Id(order.Body);
        var orderLine = Id(order.Body.GetProperty("lines")[0]);
        Assert.StartsWith("PO-", order.Body.GetProperty("orderNo").GetString());
        Assert.Equal((700000m, true), (Dec(order.Body, "total"), order.Body.GetProperty("canChange").GetBoolean()));

        // 2. The GRN: 480 KG came, at the order's rate. Another vendor cannot receive on this order.
        object Grn(Guid party) => new
        {
            kind = "Grn", vendorPartyId = party, storeId = raw, date = Today, vendorBillNo = "DC-12", discount = 0m, freight = 0m, otherCharges = 0m,
            landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = rod, productUnitId = rodKg, qty = 480m, rate = 1400m, orderLineId = orderLine } },
        };
        Assert.Equal("purchase_invalid", (await owner.PostAsync("/api/purchasing/purchases?post=true", Grn(other))).Code);
        var grn = await owner.PostAsync("/api/purchasing/purchases?post=true", Grn(vendor));
        Assert.True(grn.Status == 201, grn.Body.ToString());
        var grnId = Id(grn.Body);
        var grnLine = Id(grn.Body.GetProperty("lines")[0]);
        Assert.StartsWith("GRN-", grn.Body.GetProperty("purchaseNo").GetString());
        Assert.StartsWith("GRV-", grn.Body.GetProperty("voucherNo").GetString());
        Assert.Equal(JsonValueKind.Null, grn.Body.GetProperty("outstanding").ValueKind);   // nothing owed until the bill

        var batch = (await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body[0];
        Assert.Equal((480m, 1400m), (Dec(batch, "qty"), Dec(batch, "unitCost")));
        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray()
            .ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        async Task<decimal> Closing(Guid account) => Math.Abs(Dec((await owner.GetAsync($"/api/accounts/ledger/{account}?from={Today}&to={Today}")).Body, "closing"));
        Assert.Equal((672000m, 0m), (await Closing(mappings["GRNI"]), await Closing(vendorAccount)));

        // Unpost to correct: back to a draft with its number, stock and GRNI out; posted again it comes back the same.
        var grnNo = grn.Body.GetProperty("purchaseNo").GetString();
        var unposted = await owner.PostAsync($"/api/purchasing/purchases/{grnId}/unpost", new { });
        Assert.True(unposted.Status == 200, unposted.Body.ToString());
        Assert.Equal(("Draft", grnNo), (unposted.Body.GetProperty("status").GetString(), unposted.Body.GetProperty("purchaseNo").GetString()));
        Assert.Empty((await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body.EnumerateArray());
        Assert.Equal(0m, await Closing(mappings["GRNI"]));
        var reposted = await owner.PostAsync($"/api/purchasing/purchases/{grnId}/post", new { });
        Assert.True(reposted.Status == 200, reposted.Body.ToString());
        Assert.Equal(grnNo, reposted.Body.GetProperty("purchaseNo").GetString());
        Assert.Equal((480m, 672000m), (Dec((await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body[0], "qty"), await Closing(mappings["GRNI"])));

        // The order shows 480 received, 20 to come, and cannot be changed now.
        var po = (await owner.GetAsync($"/api/purchasing/orders/{orderId}")).Body;
        Assert.Equal((480m, 20m), (Dec(po.GetProperty("lines")[0], "receivedQty"), Dec(po.GetProperty("lines")[0], "remainingQty")));
        Assert.Equal((0.96m, false), (Dec(po, "received"), po.GetProperty("canChange").GetBoolean()));
        Assert.Equal(409, (await owner.DeleteAsync($"/api/purchasing/orders/{orderId}")).Status);

        // 3. The bill: the vendor bills 1,410 a KG plus 2,000 freight.
        Assert.Single((await owner.GetAsync($"/api/purchasing/grns/unbilled?vendorId={vendor}")).Body.EnumerateArray());
        object Bill(decimal rate) => new
        {
            kind = "Bill", vendorPartyId = vendor, storeId = raw, date = Today, vendorBillNo = "AM-77", discount = 0m, freight = 2000m, otherCharges = 0m,
            landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = Guid.Empty, productUnitId = Guid.Empty, qty = 0m, rate, grnLineId = grnLine } },
        };
        var bill = await owner.PostAsync("/api/purchasing/purchases?post=true", Bill(1410m));
        Assert.True(bill.Status == 201, bill.Body.ToString());
        var billId = Id(bill.Body);
        Assert.Equal((678800m, 678800m), (Dec(bill.Body, "total"), Dec(bill.Body, "outstanding")));   // 480 × 1,410 + 2,000
        Assert.Equal((480m, 1400m), (Dec(bill.Body.GetProperty("lines")[0], "qty"), Dec(bill.Body.GetProperty("lines")[0], "grnRate")));
        Assert.Equal((0m, 678800m, 6800m), (await Closing(mappings["GRNI"]), await Closing(vendorAccount), await Closing(mappings["PURCHASE_PRICE_DIFF"])));
        Assert.Equal(480m, Dec((await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body[0], "qty"));   // the bill moved no stock
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());

        // One GRN line, one bill; the GRN cannot be cancelled under its bill.
        Assert.Equal("purchase_invalid", (await owner.PostAsync("/api/purchasing/purchases", Bill(1400m))).Code);
        Assert.Empty((await owner.GetAsync($"/api/purchasing/grns/unbilled?vendorId={vendor}")).Body.EnumerateArray());
        Assert.Equal("purchase_in_use", (await owner.PostAsync($"/api/purchasing/purchases/{grnId}/cancel", new { date = Today, reason = "Wrong" })).Code);
        Assert.Equal(1, (await owner.GetAsync($"/api/purchasing/purchases?kind=Grn")).Body.GetProperty("items")[0].GetProperty("billedLines").GetInt32());
        Assert.Equal("purchase_in_use", (await owner.PostAsync($"/api/purchasing/purchases/{grnId}/unpost", new { })).Code);

        // The bill unposted: the vendor owes nothing, the GRN waits again under the draft; posted again, the same number.
        Assert.Equal(200, (await owner.PostAsync($"/api/purchasing/purchases/{billId}/unpost", new { })).Status);
        Assert.Equal((672000m, 0m), (await Closing(mappings["GRNI"]), await Closing(vendorAccount)));
        var billAgain = await owner.PostAsync($"/api/purchasing/purchases/{billId}/post", new { });
        Assert.Equal(bill.Body.GetProperty("purchaseNo").GetString(), billAgain.Body.GetProperty("purchaseNo").GetString());
        Assert.Equal(678800m, await Closing(vendorAccount));

        // 4. Cancel the bill (no stock moves), then the GRN: stock and the books back to nothing.
        Assert.Equal(200, (await owner.PostAsync($"/api/purchasing/purchases/{billId}/cancel", new { date = Today, reason = "Wrong rate" })).Status);
        Assert.Single((await owner.GetAsync($"/api/purchasing/grns/unbilled?vendorId={vendor}")).Body.EnumerateArray());
        Assert.Equal(200, (await owner.PostAsync($"/api/purchasing/purchases/{grnId}/cancel", new { date = Today, reason = "Wrong" })).Status);
        Assert.Equal(0m, (await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body.EnumerateArray().Sum(x => Dec(x, "qty")));
        Assert.Equal((0m, 0m), (await Closing(mappings["GRNI"]), await Closing(vendorAccount)));

        // A closed order takes no more goods; opened again it does.
        Assert.Equal(200, (await owner.PostAsync($"/api/purchasing/orders/{orderId}/close", new { })).Status);
        Assert.Equal("purchase_invalid", (await owner.PostAsync("/api/purchasing/purchases?post=true", Grn(vendor))).Code);
        Assert.Equal(200, (await owner.PostAsync($"/api/purchasing/orders/{orderId}/reopen", new { })).Status);
        Assert.Equal(201, (await owner.PostAsync("/api/purchasing/purchases", Grn(vendor))).Status);

        // Tenant B sees none of it.
        var ownerB = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await ownerB.LoginAsync(t.OwnerB.Email!)).Status);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Purchasing);
        Assert.Equal(404, (await ownerB.GetAsync($"/api/purchasing/orders/{orderId}")).Status);
        Assert.Empty((await ownerB.GetAsync("/api/purchasing/orders")).Body.EnumerateArray());
    }
}
