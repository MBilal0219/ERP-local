using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.IsolationTests.Harness;
using EAS.PropertyERP.Modules.Products.Labels;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 06b step 2: label templates, starters, the design rules and the designer's preview data.</summary>
[Collection(ApiCollection.Name)]
public sealed class LabelTemplateTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static SaveLabelTemplateCommand Command(LabelStarter s) => new(s.Name, s.TargetType, s.WidthMm, s.HeightMm, s.Design, false, true, s.Key);

    [Fact(DisplayName = "Label rules: every starter is valid; elements stay inside, codes big enough, logos only in QR, sheets fit the page")]
    public void Rules()
    {
        foreach (var s in LabelStarters.All) Assert.True(LabelRules.Problem(Command(s)) is null, $"{s.Key}: {LabelRules.Problem(Command(s))}");

        var item = Command(LabelStarters.Find("item")!);
        LabelSaveWith(item, e => e with { X = 40 }, "sticks out");
        LabelSaveWith(item, e => e.Kind == LabelElementKind.Code ? e with { H = 3 } : e, "4 mm");
        LabelSaveWith(item, e => e.Kind == LabelElementKind.Code ? e with { Logo = true } : e, "Only a QR code");
        LabelSaveWith(item, e => e.Kind == LabelElementKind.Code ? e with { Symbology = BarcodeSymbology.QrCode, W = 7, H = 7 } : e, "8 × 8");
        LabelSaveWith(item, e => e.Kind == LabelElementKind.Field ? e with { Field = "salary" } : e, "what each field shows");

        // 3 × 8 labels of 70 × 37 fit A4; 4 across do not.
        var sheet = new LabelSheet(LabelLayout.Sheet, 210, 297, 3, 8, 0, 0, 0, 0);
        var a4 = item with { WidthMm = 70, HeightMm = 37, Design = new LabelDesign(sheet, []) };
        Assert.Null(LabelRules.Problem(a4));
        Assert.Contains("labels across", LabelRules.Problem(a4 with { Design = new LabelDesign(sheet with { Columns = 4 }, []) }));
    }

    private static void LabelSaveWith(SaveLabelTemplateCommand c, Func<LabelElement, LabelElement> change, string expected)
    {
        var changed = c with { Design = c.Design with { Elements = c.Design.Elements.Select((e, i) => i == 1 || e.Kind == LabelElementKind.Field ? change(e) : e).ToList() } };
        var problem = LabelRules.Problem(changed);
        Assert.True(problem is not null && problem.Contains(expected), $"expected '{expected}', got '{problem}'");
    }

    [Fact(DisplayName = "Templates: from a starter, first one is the default, names unique, duplicate, default kept, delete; preview data; tenants apart")]
    public async Task Templates()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var starters = (await owner.GetAsync("/api/labels/starters")).Body;
        Assert.Equal(LabelStarters.All.Count, starters.GetArrayLength());
        var item = starters.EnumerateArray().Single(s => s.GetProperty("key").GetString() == "item");

        object Body(string name, JsonElement starter, bool isDefault = false) => new
        {
            name, targetType = starter.GetProperty("targetType").GetString(), widthMm = starter.GetProperty("widthMm").GetDecimal(),
            heightMm = starter.GetProperty("heightMm").GetDecimal(), design = starter.GetProperty("design"), isDefault, isActive = true,
            starterKey = starter.GetProperty("key").GetString(),
        };

        var first = await owner.PostAsync("/api/labels/templates", Body("Shop label", item));
        Assert.True(first.Status == 201, first.Body.ToString());
        Assert.True(first.Body.GetProperty("isDefault").GetBoolean());                                    // the first of its kind
        Assert.Equal(4, first.Body.GetProperty("design").GetProperty("elements").GetArrayLength());
        Assert.Equal("Code128", first.Body.GetProperty("design").GetProperty("elements")[1].GetProperty("symbology").GetString());

        Assert.Equal(409, (await owner.PostAsync("/api/labels/templates", Body("shop label", item))).Status);   // name taken
        var bad = await owner.PostAsync("/api/labels/templates", new { name = "Tiny", targetType = "Variant", widthMm = 5, heightMm = 5,
            design = item.GetProperty("design"), isActive = true });
        Assert.Equal(400, bad.Status);

        // The only template of its kind stays the default; a duplicate is not the default; making it the default moves it.
        var update = await owner.PutAsync($"/api/labels/templates/{Id(first.Body)}", Body("Shop label", item, isDefault: false));
        Assert.True(update.Body.GetProperty("isDefault").GetBoolean());
        var copy = await owner.PostAsync($"/api/labels/templates/{Id(first.Body)}/duplicate", new { });
        Assert.Equal((201, "Shop label copy", false), (copy.Status, copy.Body.GetProperty("name").GetString(), copy.Body.GetProperty("isDefault").GetBoolean()));
        Assert.Equal(409, (await owner.DeleteAsync($"/api/labels/templates/{Id(first.Body)}")).Status);       // the default, with others
        var moved = await owner.PutAsync($"/api/labels/templates/{Id(copy.Body)}", Body("Shop label copy", item, isDefault: true));
        Assert.True(moved.Body.GetProperty("isDefault").GetBoolean());
        Assert.False((await owner.GetAsync($"/api/labels/templates/{Id(first.Body)}")).Body.GetProperty("isDefault").GetBoolean());
        Assert.Equal(204, (await owner.DeleteAsync($"/api/labels/templates/{Id(first.Body)}")).Status);
        Assert.Equal(1, (await owner.GetAsync("/api/labels/templates")).Body.GetArrayLength());

        // Preview data: no products yet = 204; then the item's name, SKU, code, price.
        Assert.Equal(204, (await owner.GetAsync("/api/labels/data")).Status);
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        var product = await owner.PostAsync("/api/products", new
        {
            sku = "TAP", name = "Mixer tap", type = "Finished", baseUnitId = units["Pcs"],
            units = new object[] { new { kind = "Standard", unitId = units["Pcs"], retail = 250 }, new { kind = "Standard", unitId = units["Dozen"] } },
        });
        Assert.True(product.Status == 201, product.Body.ToString());
        var variant = Id(product.Body.GetProperty("variants")[0]);
        await owner.PostAsync($"/api/products/{Id(product.Body)}/barcodes", new { variantId = variant });
        var label = await owner.GetAsync("/api/labels/data");
        Assert.True(label.Status == 200, label.Body.ToString());
        var fields = label.Body.GetProperty("fields");
        Assert.Equal(("Mixer tap", "TAP", "250", "TAP"), (fields.GetProperty("name").GetString(), fields.GetProperty("sku").GetString(),
            fields.GetProperty("price").GetString(), label.Body.GetProperty("code").GetString()));
        var dozen = Id(product.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Dozen"));
        var pack = await owner.GetAsync($"/api/labels/data?variantId={variant}&productUnitId={dozen}");
        Assert.Equal(("3,000", "Dozen · 12 Pcs"), (pack.Body.GetProperty("fields").GetProperty("price").GetString(),
            pack.Body.GetProperty("fields").GetProperty("pack").GetString()));

        // Another company sees none of it.
        var other = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(0, (await other.GetAsync("/api/labels/templates")).Body.GetArrayLength());
        Assert.Equal(404, (await other.GetAsync($"/api/labels/templates/{Id(copy.Body)}")).Status);
        Assert.Equal(204, (await other.GetAsync("/api/labels/data")).Status);
    }
}
