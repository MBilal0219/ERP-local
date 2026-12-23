using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Production;

/// <summary>ERP module 09 — production orders: plan, issue material into WIP, finish at actual cost, cancel.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProductionTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Production: 200 planned, 8.4 kg rod issued, 180 good with 540 labour and 1.2 kg chips back → 67 a piece; WIP nets to 0; cancel puts stock back")]
    public async Task PlanIssueFinishCancel()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Production);
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var stores = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, Id);
        var (raw, fg) = (stores["Raw store"], stores["Finished store"]);
        var u = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        async Task<JsonElement> Product(string sku, string type, string unit, decimal? costRate)
        {
            var r = await owner.PostAsync("/api/products", new { sku, name = sku, type, baseUnitId = u[unit], costRate });
            Assert.True(r.Status == 201, r.Body.ToString());
            return r.Body;
        }
        var rod = await Product("ROD-12", "Raw", "KG", 1500m);
        var chips = await Product("CHIPS", "Scrap", "KG", 900m);
        var body = await Product("BODY-050", "Finished", "Pcs", null);
        Guid BaseUnit(JsonElement p) => Id(p.GetProperty("units")[0]);

        // 100 pcs from 4.2 kg rod leaving 0.6 kg chips; turning 3 a piece.
        Assert.Equal(201, (await owner.PostAsync($"/api/products/{Id(body)}/boms", new
        {
            outputQty = 100m,
            lines = new[] { new { componentId = Id(rod), productUnitId = BaseUnit(rod), qty = 4.2m, scrapProductId = (Guid?)Id(chips), scrapQty = (decimal?)0.6m } },
            labour = new[] { new { operation = "Turning", rateType = "PerPiece", rate = 3m, hours = (decimal?)null } },
            overheads = new[] { new { name = "Electricity", basis = "PerPiece", value = 0.5m } },   // not booked by production: left out of its standard
        })).Status);
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = raw, date = Today, lines = new[] { new { productId = Id(rod), productUnitId = BaseUnit(rod), qty = 10m, rate = 1500m } },
        })).Status);
        var contractorRes = await owner.PostAsync("/api/accounts/parties", new { type = "Contractor", profile = new { name = "Ustad Lathe Works" } });
        Assert.Equal(201, contractorRes.Status);
        var (contractor, contractorAccount) = (Id(contractorRes.Body), contractorRes.Body.GetProperty("ledgerAccountId").GetGuid());

        Assert.Contains((await owner.GetAsync("/api/production/makeable")).Body.EnumerateArray(), m => Id(m) == Id(body));

        // The plan: 8.4 kg needed of 10 in the raw store; standard cost (6300 + 300 − 540) / 100 = 60.6.
        var plan = await owner.GetAsync($"/api/production/plan?productId={Id(body)}&qty=200&rawStoreId={raw}");
        Assert.True(plan.Status == 200, plan.Body.ToString());
        var need = plan.Body.GetProperty("materials")[0];
        Assert.Equal((8.4m, 10m, 60.6m, 3m), (Dec(need, "required"), Dec(need, "available"), Dec(plan.Body, "standardUnitCost"), Dec(plan.Body, "labourPerPiece")));

        object Order(decimal qty) => new { productId = Id(body), plannedQty = qty, date = Today, rawStoreId = raw, finishedStoreId = fg, contractorPartyId = (Guid?)contractor, notes = "Rush" };

        // A planned order can be changed and deleted.
        var spare = await owner.PostAsync("/api/production/orders", Order(50m));
        Assert.Equal(201, spare.Status);
        Assert.Equal(200, (await owner.PutAsync($"/api/production/orders/{Id(spare.Body)}", Order(60m))).Status);
        Assert.Equal(204, (await owner.DeleteAsync($"/api/production/orders/{Id(spare.Body)}")).Status);

        var created = await owner.PostAsync("/api/production/orders", Order(200m));
        Assert.True(created.Status == 201, created.Body.ToString());
        var id = Id(created.Body);
        Assert.Equal("Planned", created.Body.GetProperty("status").GetString());
        Assert.StartsWith("PRD-", created.Body.GetProperty("orderNo").GetString());

        // More rod than the store holds is refused; 8.4 kg goes into WIP at 1500.
        object Issue(decimal qty) => new { date = Today, lines = new[] { new { productId = Id(rod), qty } } };
        Assert.NotEqual(200, (await owner.PostAsync($"/api/production/orders/{id}/issue", Issue(11m))).Status);
        var issued = await owner.PostAsync($"/api/production/orders/{id}/issue", Issue(8.4m));
        Assert.True(issued.Status == 200, issued.Body.ToString());
        Assert.Equal(("InProgress", 8.4m), (issued.Body.GetProperty("status").GetString(), Dec(issued.Body.GetProperty("materials")[0], "issued")));
        Assert.Equal("production_invalid", (await owner.DeleteAsync($"/api/production/orders/{id}")).Code);

        // 180 good, 20 rejected, labour 540, chips 1.2 kg at 900 → 12600 + 540 − 1080 = 12060 / 180 = 67.
        var finished = await owner.PostAsync($"/api/production/orders/{id}/finish", new
        {
            date = Today, goodQty = 180m, rejectedQty = 20m, labourCost = 540m, scrap = new[] { new { productId = Id(chips), qty = 1.2m } },
        });
        Assert.True(finished.Status == 200, finished.Body.ToString());
        var f = finished.Body;
        Assert.Equal(("Completed", 12600m, 540m, 1080m, 12060m, 67m),
            (f.GetProperty("status").GetString(), Dec(f, "materialCost"), Dec(f, "labourCost"), Dec(f, "scrapValue"), Dec(f, "totalCost"), Dec(f, "unitCost")));

        async Task<JsonElement[]> BatchesAsync(JsonElement p) => (await owner.GetAsync($"/api/stock/products/{Id(p)}/batches")).Body.EnumerateArray().ToArray();
        var made = Assert.Single(await BatchesAsync(body));
        Assert.Equal((180m, 67m, fg), (Dec(made, "qty"), Dec(made, "unitCost"), made.GetProperty("storeId").GetGuid()));
        Assert.Equal(1.6m, (await BatchesAsync(rod)).Sum(b => Dec(b, "qty")));
        Assert.Equal(1.2m, (await BatchesAsync(chips)).Sum(b => Dec(b, "qty")));

        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray().ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        async Task<decimal> ClosingAsync(Guid account) => Dec((await owner.GetAsync($"/api/accounts/ledger/{account}?from={Today}&to={Today}")).Body, "closing");
        Assert.Equal(0m, await ClosingAsync(mappings["INV_WIP"]));
        Assert.Equal(540m, Math.Abs(await ClosingAsync(contractorAccount)));
        Assert.Equal(12060m, await ClosingAsync(mappings["INV_FG"]));
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());

        // Another tenant sees nothing.
        var ownerB = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await ownerB.LoginAsync(t.OwnerB.Email!)).Status);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Production);
        Assert.Equal(404, (await ownerB.GetAsync($"/api/production/orders/{id}")).Status);
        Assert.Empty((await ownerB.GetAsync("/api/production/orders")).Body.EnumerateArray());

        // Cancel the finished order: goods and chips go out, rod comes back, every account back to where it was.
        var cancelled = await owner.PostAsync($"/api/production/orders/{id}/cancel", new { date = Today, reason = "Wrong size" });
        Assert.True(cancelled.Status == 200, cancelled.Body.ToString());
        Assert.Equal("Cancelled", cancelled.Body.GetProperty("status").GetString());
        Assert.Equal(0m, (await BatchesAsync(body)).Sum(b => Dec(b, "qty")));
        Assert.Equal(0m, (await BatchesAsync(chips)).Sum(b => Dec(b, "qty")));
        Assert.Equal(10m, (await BatchesAsync(rod)).Sum(b => Dec(b, "qty")));
        Assert.Equal((0m, 0m, 0m), (await ClosingAsync(mappings["INV_WIP"]), await ClosingAsync(contractorAccount), await ClosingAsync(mappings["INV_FG"])));
        Assert.Equal(15000m, await ClosingAsync(mappings["INV_RAW"]));
        Assert.True((await owner.GetAsync("/api/accounts/reports/trial-balance")).Body.GetProperty("isBalanced").GetBoolean());
        Assert.NotEqual(200, (await owner.PostAsync($"/api/production/orders/{id}/cancel", new { date = Today, reason = "Again" })).Status);
    }
}
