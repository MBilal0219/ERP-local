using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Sales;

/// <summary>Module 10/11 — goods back: on a sales return (SRT) or as R lines on an invoice; back into their batches at the sold cost and rate.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesReturnTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Sales: 10 sold, 4 back on a return and 3 on an exchange at the sold rate and cost; no more than is left; the invoice stays locked; cancel takes the goods out again")]
    public async Task GoodsBack()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var pcs = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Pcs"));
        var p = (await owner.PostAsync("/api/products", new { sku = "SR-1", name = "Return tap", type = "Finished", baseUnitId = pcs })).Body;
        var (product, unit) = (Id(p), Id(p.GetProperty("units")[0]));
        var fg = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().First(s => s.GetProperty("name").GetString() == "Finished store"));
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = fg, date = Today, lines = new[] { new { productId = product, productUnitId = unit, qty = 100m, rate = 50m } },
        })).Status);
        var customerRes = (await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Return Traders", creditLimit = 500m } })).Body;
        var (customer, account) = (Id(customerRes), customerRes.GetProperty("ledgerAccountId").GetGuid());
        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray()
            .ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        async Task<decimal> Closing(Guid a) => Dec((await owner.GetAsync($"/api/accounts/ledger/{a}?from={Today}&to={Today}")).Body, "closing");
        async Task<decimal> Qty() => (await owner.GetAsync($"/api/stock/products/{product}/batches")).Body.EnumerateArray().Sum(b => Dec(b, "qty"));

        // 10 at 100 with 100 off the bill: the customer owes 900; 500 cost.
        var sale = await owner.PostAsync("/api/sales/invoices?post=true", new
        {
            customerPartyId = customer, storeId = fg, date = Today, priceList = "Wholesale", discount = 100m, freight = 0m, receivedAmount = 0m,
            lines = new[] { new { productId = product, productUnitId = unit, qty = 10m, rate = 100m } },
        });
        Assert.True(sale.Status == 201, sale.Body.ToString());
        var (saleId, line) = (Id(sale.Body), Id(sale.Body.GetProperty("lines")[0]));
        Assert.Equal((900m, 90m), (Math.Abs(await Closing(account)), await Qty()));
        var offered = (await owner.GetAsync($"/api/sales/invoices/returnable?customerId={customer}")).Body.EnumerateArray().Single();
        Assert.Equal((line, 0m), (offered.GetProperty("lineId").GetGuid(), Dec(offered, "returned")));

        object Back(decimal qty, string kind = "Return", object[]? more = null) => new
        {
            kind, customerPartyId = customer, storeId = fg, date = Today, priceList = "Wholesale", discount = 0m, freight = 0m, receivedAmount = 0m,
            lines = new object[] { new { productId = Guid.Empty, productUnitId = Guid.Empty, qty, rate = 0m, isReturn = true, returnOfLineId = line } }
                .Concat(more ?? []).ToArray(),
        };
        Assert.Equal("sale_invalid", (await owner.PostAsync("/api/sales/invoices", Back(11m))).Code);   // more than was sold

        // 4 back on a sales return: 4 × 100 less 40 of the bill discount = 360 credited; 200 of cost back into the batch.
        // The customer is past the 500 limit and the limit blocks: a return lowers the balance, so it still goes through.
        Assert.Equal(200, (await owner.PutAsync("/api/sales/settings", new { creditLimit = "Block", belowCost = "Warn", defaultPriceList = "Wholesale" })).Status);
        var ret = await owner.PostAsync("/api/sales/invoices?post=true", Back(4m));
        Assert.True(ret.Status == 201, ret.Body.ToString());
        Assert.Equal(200, (await owner.PutAsync("/api/sales/settings", new { creditLimit = "Warn", belowCost = "Warn", defaultPriceList = "Wholesale" })).Status);
        Assert.StartsWith("SRT-", ret.Body.GetProperty("invoiceNo").GetString());
        Assert.StartsWith("SRV-", ret.Body.GetProperty("voucherNo").GetString());
        Assert.Equal((-360m, 94m), (Dec(ret.Body, "total"), await Qty()));
        Assert.Equal(540m, Math.Abs(await Closing(account)));
        Assert.Equal(400m, Math.Abs(await Closing(mappings["SALES_RETURNS"])));
        Assert.Equal(300m, Math.Abs(await Closing(mappings["COGS"])));

        // An exchange: 2 more sold and 3 back on one invoice; then only 3 are left to come back.
        var exchange = await owner.PostAsync("/api/sales/invoices?post=true", Back(3m, "Invoice",
            [new { productId = product, productUnitId = unit, qty = 2m, rate = 100m, isReturn = false, returnOfLineId = (Guid?)null }]));
        Assert.True(exchange.Status == 201, exchange.Body.ToString());
        Assert.StartsWith("INV-", exchange.Body.GetProperty("invoiceNo").GetString());
        Assert.Equal((-70m, 95m), (Dec(exchange.Body, "total"), await Qty()));   // 200 sold − 270 back
        Assert.Equal(470m, Math.Abs(await Closing(account)));
        Assert.Equal("sale_invalid", (await owner.PostAsync("/api/sales/invoices", Back(4m))).Code);

        // The invoice cannot be cancelled while goods of it are back.
        var source = (await owner.GetAsync($"/api/sales/invoices/{saleId}")).Body;
        Assert.Equal((2, false), (source.GetProperty("returns").GetArrayLength(), source.GetProperty("canCancel").GetBoolean()));
        Assert.Equal(409, (await owner.PostAsync($"/api/sales/invoices/{saleId}/cancel", new { date = Today, reason = "Wrong" })).Status);

        // Cancel the return: its 4 go out of the batch again and the credit is reversed.
        Assert.Equal(200, (await owner.PostAsync($"/api/sales/invoices/{Id(ret.Body)}/cancel", new { date = Today, reason = "Customer kept them" })).Status);
        Assert.Equal((91m, 830m), (await Qty(), Math.Abs(await Closing(account))));

        // Without an invoice: off in the rules → refused; on → into the latest batch at its cost.
        object Loose() => new
        {
            kind = "Return", customerPartyId = customer, storeId = fg, date = Today, priceList = "Wholesale", discount = 0m, freight = 0m, receivedAmount = 0m,
            lines = new[] { new { productId = product, productUnitId = unit, qty = 1m, rate = 80m, isReturn = true } },
        };
        Assert.Equal(200, (await owner.PutAsync("/api/sales/settings", new { creditLimit = "Warn", belowCost = "Warn", defaultPriceList = "Wholesale", returnWithoutInvoice = false })).Status);
        Assert.Equal("sale_invalid", (await owner.PostAsync("/api/sales/invoices", Loose())).Code);
        Assert.Equal(200, (await owner.PutAsync("/api/sales/settings", new { creditLimit = "Warn", belowCost = "Warn", defaultPriceList = "Wholesale", returnWithoutInvoice = true })).Status);
        var loose = await owner.PostAsync("/api/sales/invoices?post=true", Loose());
        Assert.True(loose.Status == 201, loose.Body.ToString());
        Assert.Equal((-80m, 92m), (Dec(loose.Body, "total"), await Qty()));
        Assert.Equal(50m, Dec(loose.Body.GetProperty("lines")[0], "costAmount"));

        // The dashboard's sales: 900 sold − 70 on the exchange − 80 back = 750 net; the cancelled return does not count.
        var kpi = (await owner.GetAsync($"/api/sales/dashboard?from={Today}&to={Today}")).Body;
        Assert.Equal((750m, 2, 80m, 1, 0m, 0), (Dec(kpi, "total"), kpi.GetProperty("count").GetInt32(), Dec(kpi, "returns"),
            kpi.GetProperty("returnCount").GetInt32(), Dec(kpi, "previousTotal"), kpi.GetProperty("drafts").GetInt32()));
    }
}
