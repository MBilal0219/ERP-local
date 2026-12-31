using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;
using EAS.PropertyERP.Modules.Search;

namespace EAS.PropertyERP.IsolationTests.Search;

/// <summary>The top bar's record search: numbers open straight away, the rest lists by kind, inside the user's own tenant.</summary>
[Collection(ApiCollection.Name)]
public sealed class SearchTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Search term: a scanned invoice QR line gives its number; plain text is kept")]
    public void Term()
    {
        Assert.Equal("INV-2627-00004", SearchService.Term("EAS Universal INV-2627-00004 12,345.00"));
        Assert.Equal("INV-2627-00004", SearchService.Term("  INV-2627-00004 "));
        Assert.Equal("Ali Traders", SearchService.Term("Ali Traders"));
        Assert.Equal("2340", SearchService.Term("2340"));
    }

    [Fact(DisplayName = "Search: a full bill number (or its QR line) or a SKU opens the record; a name lists sales and parties; other tenants find nothing")]
    public async Task FindAndOpen()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var pcs = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Pcs"));
        var p = (await owner.PostAsync("/api/products", new { sku = "FIND-77", name = "Search tap", type = "Finished", baseUnitId = pcs })).Body;
        var (product, unit) = (Id(p), Id(p.GetProperty("units")[0]));
        var fg = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().First(s => s.GetProperty("name").GetString() == "Finished store"));
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = fg, date = Today, lines = new[] { new { productId = product, productUnitId = unit, qty = 10m, rate = 50m } },
        })).Status);
        var customer = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Findme Traders", phone = "0300-5552340" } })).Body);
        var sale = await owner.PostAsync("/api/sales/invoices?post=true", new
        {
            customerPartyId = customer, storeId = fg, date = Today, priceList = "Wholesale", discount = 0m, freight = 0m, receivedAmount = 0m,
            lines = new[] { new { productId = product, productUnitId = unit, qty = 2m, rate = 100m } },
        });
        Assert.True(sale.Status == 201, sale.Body.ToString());
        var (saleId, number) = (Id(sale.Body), sale.Body.GetProperty("invoiceNo").GetString()!);

        // The list's live patch: only the named sales, with the list's filters still applied.
        var only = (await owner.GetAsync($"/api/sales/invoices?ids={saleId}&ids={Guid.NewGuid()}")).Body;
        Assert.Equal(saleId, Id(Assert.Single(only.GetProperty("items").EnumerateArray())));
        Assert.Empty((await owner.GetAsync($"/api/sales/invoices?ids={saleId}&status=Draft")).Body.GetProperty("items").EnumerateArray());

        async Task<JsonElement> Search(AuthClient c, string q) => (await c.GetAsync($"/api/search?q={Uri.EscapeDataString(q)}")).Body;
        static string? Exact(JsonElement r) => r.GetProperty("exact").GetString();
        static Dictionary<string, int> Counts(JsonElement r) =>
            r.GetProperty("groups").EnumerateArray().ToDictionary(g => g.GetProperty("kind").GetString()!, g => g.GetProperty("count").GetInt32());

        Assert.Equal($"/app/sales/invoices/{saleId}", Exact(await Search(owner, number)));
        Assert.Equal($"/app/sales/invoices/{saleId}", Exact(await Search(owner, $"Company A {number} 200.00")));   // the invoice QR
        Assert.Equal($"/app/products/items/{product}", Exact(await Search(owner, "FIND-77")));

        // A name or part of a phone lists, it does not open: the sale (by its customer) and the party.
        var byName = await Search(owner, "Findme");
        Assert.Null(Exact(byName));
        Assert.Equal((1, 1), (Counts(byName)["sales"], Counts(byName)["parties"]));
        Assert.Equal(1, Counts(await Search(owner, "2340"))["parties"]);

        Assert.Empty((await Search(owner, "F")).GetProperty("groups").EnumerateArray());   // too short

        // Filters, with or without text: the 200 nothing was received on is unpaid; dates and status narrow it; parties drop out.
        async Task<Dictionary<string, int>> Filtered(string query) => Counts((await owner.GetAsync($"/api/search?{query}")).Body);
        var unpaid = await Filtered("due=Unpaid&kind=sales");
        Assert.Equal(1, unpaid["sales"]);
        Assert.Equal(1, (await Filtered("q=Findme&due=Unpaid"))["sales"]);
        Assert.False((await Filtered("q=Findme&due=Unpaid")).ContainsKey("parties"));
        Assert.False((await Filtered("q=Findme&status=Draft")).ContainsKey("sales"));
        Assert.False((await Filtered($"q=Findme&from={DateOnly.Parse(Today).AddDays(1):yyyy-MM-dd}")).ContainsKey("sales"));
        Assert.Equal(1, (await Filtered("q=Findme&mine=true&status=Posted&min=150&max=250"))["sales"]);
        Assert.False((await Filtered("q=Findme&due=Overdue")).ContainsKey("sales"));   // no due date: not late
        Assert.False((await Filtered("q=Findme")).ContainsKey("returns"));   // the invoice is not a return

        var ownerB = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await ownerB.LoginAsync(t.OwnerB.Email!)).Status);
        var fromB = await Search(ownerB, "Findme");
        Assert.Null(Exact(fromB));
        Assert.Empty(fromB.GetProperty("groups").EnumerateArray());
        // The sales list is paged on the server, and its search box looks at the number and the customer there.
        var draft = await owner.PostAsync("/api/sales/invoices", new
        {
            customerPartyId = customer, storeId = fg, date = Today, priceList = "Wholesale", discount = 0m, freight = 0m, receivedAmount = 0m,
            lines = new[] { new { productId = product, productUnitId = unit, qty = 1m, rate = 100m } },
        });
        Assert.True(draft.Status == 201, draft.Body.ToString());
        var first = (await owner.GetAsync("/api/sales/invoices?pageSize=1")).Body;
        Assert.Equal(2, first.GetProperty("total").GetInt32());
        var second = (await owner.GetAsync("/api/sales/invoices?pageSize=1&page=2")).Body.GetProperty("items");
        Assert.NotEqual(Id(first.GetProperty("items")[0]), Id(Assert.Single(second.EnumerateArray())));
        Assert.Equal(saleId, Id(Assert.Single((await owner.GetAsync($"/api/sales/invoices?search={number}")).Body.GetProperty("items").EnumerateArray())));
        Assert.Equal(2, (await owner.GetAsync("/api/sales/invoices?search=findme")).Body.GetProperty("total").GetInt32());
    }
}
