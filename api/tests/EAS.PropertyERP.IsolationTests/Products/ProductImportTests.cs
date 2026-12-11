using System.Text.Json;
using ClosedXML.Excel;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 06 step 4 — the first product list from an Excel workbook.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProductImportTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Url = "/api/products/import";

    private static readonly string[] ProductHeaders =
        ["SKU *", "Name *", "Type *", "Category", "Family", "Base unit *", "Weight per piece (g)", "Cost rate", "Retail price", "Attributes"];
    private static readonly string[] UnitHeaders = ["SKU *", "Unit or packing *", "Qty", "Of", "Retail price", "Default sale"];

    private static byte[] Workbook(object?[][] products, object?[][] units, string[]? productHeaders = null)
    {
        using var wb = new XLWorkbook();
        void Fill(IXLWorksheet ws, string[] headers, object?[][] rows)
        {
            for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
            for (var r = 0; r < rows.Length; r++)
                for (var c = 0; c < rows[r].Length; c++)
                    ws.Cell(r + 2, c + 1).Value = rows[r][c] switch
                    {
                        null => Blank.Value,
                        decimal d => d,
                        int i => i,
                        var o => o.ToString(),
                    };
        }
        Fill(wb.AddWorksheet("Products"), productHeaders ?? ProductHeaders, products);
        Fill(wb.AddWorksheet("Units"), UnitHeaders, units);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static readonly object?[][] GoodProducts =
    [
        ["BV-050", "Ball valve 1/2\"", "Finished", "Finished goods > Valves", "Ball valve", "Pcs", 38m, null, 120m, "Size = 1/2\"; Finish = Chrome"],
        ["BV-075", "Ball valve 3/4\"", "finished goods", "finished goods › valves", "ball valve", "Pcs", null, null, 150m, null],
        ["ROD-IMP", "Brass rod 10 mm", "Raw material", null, null, "KG", null, 1500m, null, null],
    ];
    private static readonly object?[][] GoodUnits =
    [
        ["BV-050", "Dozen", null, null, 1400m, "Yes"],
        ["BV-050", "Box", 12m, "Dozen", null, null],
    ];

    private static JsonElement Row(JsonElement preview, string sku) =>
        preview.GetProperty("rows").EnumerateArray().First(r => r.GetProperty("sku").GetString() == sku);
    private static string Status(JsonElement row) => row.GetProperty("status").GetString()!;
    private static string Errors(JsonElement row) => string.Join(" | ", row.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));

    [Fact(DisplayName = "Import: template, preview with row errors, all-or-nothing import, new categories and families, units and packings, re-upload skips")]
    public async Task ImportProducts()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        // The template opens and lists the company's units.
        var template = await owner.GetBytesAsync($"{Url}/template");
        Assert.Equal(200, template.Status);
        using (var wb = new XLWorkbook(new MemoryStream(template.Bytes)))
        {
            Assert.Equal("SKU *", wb.Worksheet("Products").Cell(1, 1).GetString());
            Assert.Equal("Unit or packing *", wb.Worksheet("Units").Cell(1, 2).GetString());
            Assert.Contains(wb.Worksheet("Lists").Column(2).CellsUsed(), c => c.GetString() == "Pcs");
        }

        // A file with problems: every row says what is wrong, and nothing is imported.
        object?[][] bad =
        [
            .. GoodProducts,
            ["GADGET-1", "Gadget", "Gizmo", null, null, "Crate", null, null, null, "Size"],
            ["BV-050", "Ball valve again", "Finished", null, null, "Pcs", null, null, null, null],
            ["NUT-1", "Nut", "Consumable", null, null, "Pcs", null, null, null, null],
        ];
        object?[][] badUnits = [.. GoodUnits, ["NUT-1", "KG", null, null, null, null], ["GHOST", "Dozen", null, null, null, null]];
        var preview = await owner.PostFileAsync($"{Url}/preview", Workbook(bad, badUnits), "bad.xlsx");
        Assert.Equal(200, preview.Status);
        var p = preview.Body;
        Assert.Equal((6, 3, 0, 3), (p.GetProperty("total").GetInt32(), p.GetProperty("ready").GetInt32(), p.GetProperty("existing").GetInt32(), p.GetProperty("invalid").GetInt32()));
        var gadget = Row(p, "GADGET-1");
        Assert.Equal("Error", Status(gadget));
        Assert.Contains("is not a product type", Errors(gadget));
        Assert.Contains("\"Crate\" is not in Units of measure", Errors(gadget));
        Assert.Contains("name = value", Errors(gadget));
        Assert.Contains("also on row 2", Errors(p.GetProperty("rows")[4]));
        var nut = Row(p, "NUT-1");
        Assert.Contains("weight per piece", Errors(nut));   // KG on a piece product needs the weight per piece
        Assert.Contains(p.GetProperty("fileErrors").EnumerateArray(), e => e.GetString()!.Contains("GHOST"));
        Assert.Equal(["Finished goods", "Finished goods › Valves"], p.GetProperty("newCategories").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Equal(["Ball valve"], p.GetProperty("newFamilies").EnumerateArray().Select(e => e.GetString()!).ToArray());

        var refused = await owner.PostFileAsync(Url, Workbook(bad, badUnits), "bad.xlsx");
        Assert.Equal(400, refused.Status);
        Assert.Equal("product_import_rows_invalid", refused.Code);
        Assert.Equal(0, (await owner.GetAsync("/api/products")).Body.GetArrayLength());

        // The fixed file imports in one go.
        var good = Workbook(GoodProducts, GoodUnits);
        var ok = await owner.PostFileAsync($"{Url}/preview", good, "good.xlsx");
        Assert.Equal(3, ok.Body.GetProperty("ready").GetInt32());
        Assert.Equal("Pcs, Dozen, Box (12 Dozen)", Row(ok.Body, "BV-050").GetProperty("units").GetString());
        var done = await owner.PostFileAsync(Url, good, "good.xlsx");
        Assert.Equal(200, done.Status);
        Assert.Equal((3, 0, 2, 1), (done.Body.GetProperty("created").GetInt32(), done.Body.GetProperty("skipped").GetInt32(),
            done.Body.GetProperty("categoriesCreated").GetInt32(), done.Body.GetProperty("familiesCreated").GetInt32()));

        var list = (await owner.GetAsync("/api/products")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("sku").GetString()!);
        Assert.Equal(3, list.Count);
        var valve = (await owner.GetAsync($"/api/products/{list["BV-050"].GetProperty("id").GetGuid()}")).Body;
        Assert.Equal("Finished goods › Valves", valve.GetProperty("categoryPath").GetString());
        Assert.Equal("Ball valve", valve.GetProperty("familyName").GetString());
        Assert.Equal(2, valve.GetProperty("attributes").GetArrayLength());
        var units = valve.GetProperty("units").EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!);
        Assert.Equal(120m, units["Pcs"].GetProperty("retail").GetDecimal());
        Assert.Equal(1400m, units["Dozen"].GetProperty("retail").GetDecimal());
        Assert.True(units["Dozen"].GetProperty("isSaleDefault").GetBoolean());
        Assert.Equal(144m, units["Box"].GetProperty("factorToBase").GetDecimal());
        Assert.Equal("Ball valve", list["BV-075"].GetProperty("familyName").GetString());   // "ball valve" matched the new family
        Assert.Equal("Raw", list["ROD-IMP"].GetProperty("type").GetString());

        // The same file again: every SKU exists, so nothing is left to import.
        var again = await owner.PostFileAsync($"{Url}/preview", good, "good.xlsx");
        Assert.Equal((0, 3), (again.Body.GetProperty("ready").GetInt32(), again.Body.GetProperty("existing").GetInt32()));
        Assert.Empty(again.Body.GetProperty("fileErrors").EnumerateArray());   // the Units rows of existing SKUs are no file error
        Assert.Equal(400, (await owner.PostFileAsync(Url, good, "good.xlsx")).Status);

        // Not a workbook, and a workbook without the needed columns.
        var junk = await owner.PostFileAsync($"{Url}/preview", "hello"u8.ToArray(), "notes.txt");
        Assert.Equal((400, "product_import_file_invalid"), (junk.Status, junk.Code));
        var noColumns = await owner.PostFileAsync($"{Url}/preview", Workbook([["X", "Y"]], [], ["SKU *", "Name *"]), "short.xlsx");
        Assert.Contains("Type, Base unit", noColumns.Body.GetProperty("fileErrors")[0].GetString());

        // Another company sees none of it: the same SKUs are new there.
        var ownerB = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await ownerB.LoginAsync(t.OwnerB.Email!)).Status);
        var b = await ownerB.PostFileAsync($"{Url}/preview", good, "good.xlsx");
        Assert.Equal((3, 0), (b.Body.GetProperty("ready").GetInt32(), b.Body.GetProperty("existing").GetInt32()));
    }
}
