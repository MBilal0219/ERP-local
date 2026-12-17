using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Stock;

/// <summary>ERP module 07 — stores, batches at their own cost, FIFO issues, transfers, counts and their vouchers.</summary>
[Collection(ApiCollection.Name)]
public sealed class StockTests(ApiFactory factory)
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

    [Fact(DisplayName = "Stock: two prices make two batches; FIFO takes the rest from the second; transfers, counts and vouchers agree with the ledger")]
    public async Task FifoBatchesTransfersAndCounts()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Stock);   // brings Products and Accounts
        var owner = await LoginAsync(t.OwnerA.Email!);

        // Switching STOCK on gives the head office its four stores.
        var stores = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, Id);
        Assert.Equal(["Factory floor", "Finished store", "Raw store", "Scrap yard"], stores.Keys.Order().ToArray());
        var (raw, floor) = (stores["Raw store"], stores["Factory floor"]);

        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        var rod = await owner.PostAsync("/api/products", new { sku = "ROD-12", name = "Brass rod 12 mm", type = "Raw", baseUnitId = units["KG"], units = Array.Empty<object>() });
        Assert.Equal(201, rod.Status);
        var rodId = Id(rod.Body);
        var kg = Id(rod.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG"));

        // Bought at two prices: 100 KG at 1,950 and 50 KG at 2,200.
        async Task<JsonElement> Opening(decimal qty, decimal rate, string? batchNo = null)
        {
            var r = await owner.PostAsync("/api/stock/documents/opening", new
            {
                storeId = raw, date = Today, notes = "test", lines = new[] { new { productId = rodId, productUnitId = kg, qty, rate, batchNo } },
            });
            Assert.Equal(201, r.Status);
            return r.Body;
        }
        var first = await Opening(100m, 1950m, "LOT-A");
        Assert.Equal((195000m, "Opening"), (Dec(first, "value"), first.GetProperty("kind").GetString()));
        Assert.NotNull(first.GetProperty("voucherNo").GetString());
        await Opening(50m, 2200m);

        var batches = (await owner.GetAsync($"/api/stock/products/{rodId}/batches")).Body;
        Assert.Equal(2, batches.GetArrayLength());
        Assert.Equal(("LOT-A", 1950m, 100m), (batches[0].GetProperty("batchNo").GetString(), Dec(batches[0], "unitCost"), Dec(batches[0], "qty")));
        Assert.Equal((2200m, 50m), (Dec(batches[1], "unitCost"), Dec(batches[1], "qty")));

        // 120 KG takes all of the first batch and 20 KG of the second, each at its own cost.
        var pick = (await owner.GetAsync($"/api/stock/pick?storeId={raw}&productId={rodId}&qty=120")).Body;
        Assert.Equal((150m, 239000m, 2), (Dec(pick, "available"), Dec(pick, "value"), pick.GetProperty("parts").GetArrayLength()));
        Assert.Equal((100m, 1950m), (Dec(pick.GetProperty("parts")[0], "qty"), Dec(pick.GetProperty("parts")[0], "unitCost")));
        Assert.Equal((20m, 2200m), (Dec(pick.GetProperty("parts")[1], "qty"), Dec(pick.GetProperty("parts")[1], "unitCost")));

        var move = await owner.PostAsync("/api/stock/documents/transfer", new
        {
            fromStoreId = raw, toStoreId = floor, date = Today, lines = new[] { new { productId = rodId, productUnitId = kg, qty = 120m } },
        });
        Assert.Equal(201, move.Status);
        Assert.Equal(239000m, Dec(move.Body, "value"));
        Assert.Equal(JsonValueKind.Null, move.Body.GetProperty("voucherNo").ValueKind);   // same branch, same account: nothing to post
        Assert.Equal(4, move.Body.GetProperty("lines")[0].GetProperty("parts").GetArrayLength());   // two batches out, two in

        var byStore = (await owner.GetAsync("/api/stock/balances?byStore=true")).Body.GetProperty("rows").EnumerateArray()
            .ToDictionary(r => r.GetProperty("storeName").GetString()!, r => (Dec(r, "qty"), Dec(r, "value")));
        Assert.Equal((30m, 66000m), byStore["Raw store"]);
        Assert.Equal((120m, 239000m), byStore["Factory floor"]);

        // More than the store has is refused, and nothing is written.
        var tooMuch = await owner.PostAsync("/api/stock/documents/transfer", new
        {
            fromStoreId = raw, toStoreId = floor, date = Today, lines = new[] { new { productId = rodId, productUnitId = kg, qty = 31m } },
        });
        Assert.Equal((409, "stock_insufficient"), (tooMuch.Status, tooMuch.Code));

        // Count: 25 KG found in the raw store (5 KG at 2,200 lost); 125 KG on the floor (5 KG gained at the latest cost).
        var loss = await owner.PostAsync("/api/stock/documents/count", new
        {
            storeId = raw, date = Today, lines = new[] { new { productId = rodId, productUnitId = kg, qty = 25m } },
        });
        Assert.Equal(201, loss.Status);
        Assert.Equal((-11000m, 30m, -5m), (Dec(loss.Body, "value"), Dec(loss.Body.GetProperty("lines")[0], "bookQty"), Dec(loss.Body.GetProperty("lines")[0], "difference")));
        var gain = await owner.PostAsync("/api/stock/documents/count", new
        {
            storeId = floor, date = Today, lines = new[] { new { productId = rodId, productUnitId = kg, qty = 125m } },
        });
        Assert.Equal(11000m, Dec(gain.Body, "value"));

        // The books: the raw stock account holds exactly the stock value; the count went to Stock gain / loss.
        var balances = await owner.GetAsync("/api/stock/balances");
        Assert.True(balances.Status == 200, balances.Body.ToString());
        var total = Dec(balances.Body, "totalValue");
        Assert.Equal(305000m, total);   // 195,000 + 110,000 − 11,000 + 11,000
        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray().ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        var rawLedger = await owner.GetAsync($"/api/accounts/ledger/{mappings["INV_RAW"]}?from={Today}&to={Today}");
        Assert.True(rawLedger.Status == 200, rawLedger.Body.ToString());
        Assert.Equal(total, Dec(rawLedger.Body, "closing"));
        Assert.Equal(0m, Dec((await owner.GetAsync($"/api/accounts/ledger/{mappings["STOCK_ADJUSTMENT"]}?from={Today}&to={Today}")).Body, "closing"));

        // The stock card runs to the same balance.
        var card = (await owner.GetAsync($"/api/stock/products/{rodId}/movements?from={Today}")).Body;
        Assert.Equal((150m, 305000m), (Dec(card, "closingQty"), Dec(card, "closingValue")));

        // Another branch: its own store; the transfer posts Dr stock (receiving branch) / Cr stock (sending branch).
        var branch2 = await data.BranchAsync(t.A.Id, "B2");
        var b2Store = await owner.PostAsync("/api/stock/stores", new { branchId = branch2, name = "Raw store", kind = "Raw" });
        Assert.Equal(201, b2Store.Status);
        var across = await owner.PostAsync("/api/stock/documents/transfer", new
        {
            fromStoreId = floor, toStoreId = Id(b2Store.Body), date = Today, lines = new[] { new { productId = rodId, productUnitId = kg, qty = 10m } },
        });
        Assert.Equal(201, across.Status);
        Assert.Equal(19500m, Dec(across.Body, "value"));   // still the first batch at 1,950
        Assert.NotNull(across.Body.GetProperty("voucherNo").GetString());
        Assert.Equal("Branch B2", across.Body.GetProperty("toBranchName").GetString());

        // Guards: a used store or product cannot be deleted; a duplicate store name is refused.
        Assert.Equal((409, "store_in_use"), (await owner.DeleteAsync($"/api/stock/stores/{raw}")) is var d ? (d.Status, d.Code) : default);
        Assert.Equal(409, (await owner.DeleteAsync($"/api/products/{rodId}")).Status);
        Assert.Equal("store_name_taken", (await owner.PostAsync("/api/stock/stores", new { name = "Raw store", kind = "Raw" })).Code);
        Assert.Equal(204, (await owner.DeleteAsync($"/api/stock/stores/{stores["Scrap yard"]}")).Status);

        // Tenants see only their own.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Stock);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(404, (await ownerB.GetAsync($"/api/stock/documents/{Id(first)}")).Status);
        Assert.Equal(404, (await ownerB.GetAsync($"/api/stock/products/{rodId}/batches")).Status);
        Assert.Equal(0, (await ownerB.GetAsync("/api/stock/balances")).Body.GetProperty("rows").GetArrayLength());
        Assert.Equal(404, (await ownerB.PostAsync("/api/stock/documents/opening", new
        {
            storeId = raw, date = Today, lines = new[] { new { productId = rodId, productUnitId = kg, qty = 1m, rate = 1m } },
        })).Status);
    }
}
