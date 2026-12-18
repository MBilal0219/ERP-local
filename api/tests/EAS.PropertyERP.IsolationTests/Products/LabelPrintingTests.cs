using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 06b step 3: printer profiles, print rows and data, the print log, and templates kept once printed.</summary>
[Collection(ApiCollection.Name)]
public sealed class LabelPrintingTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    [Fact(DisplayName = "Printers: first is the default, one default per branch, A4 is 600 dpi, names unique, bad offset refused; Viewer cannot print")]
    public async Task Printers()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var zebra = await owner.PostAsync("/api/labels/printers", new { name = "Zebra counter", kind = "LabelRoll", dpi = 203, offsetXMm = 0.5m });
        Assert.True(zebra.Status == 201, zebra.Body.ToString());
        Assert.True(zebra.Body.GetProperty("isDefault").GetBoolean());
        var laser = await owner.PostAsync("/api/labels/printers", new { name = "Office laser", kind = "Sheet", dpi = 203, isDefault = true });
        Assert.Equal(600, laser.Body.GetProperty("dpi").GetInt32());
        var list = (await owner.GetAsync("/api/labels/printers")).Body.EnumerateArray().ToList();
        Assert.Single(list, p => p.GetProperty("isDefault").GetBoolean());
        Assert.Equal(409, (await owner.PostAsync("/api/labels/printers", new { name = "zebra counter", kind = "LabelRoll", dpi = 203 })).Status);
        Assert.Equal(400, (await owner.PostAsync("/api/labels/printers", new { name = "Off", kind = "LabelRoll", dpi = 203, offsetXMm = 25 })).Status);
        Assert.Equal(400, (await owner.PostAsync("/api/labels/printers", new { name = "Odd", kind = "LabelRoll", dpi = 250 })).Status);

        var updated = await owner.PutAsync($"/api/labels/printers/{Id(zebra.Body)}", new { name = "Zebra counter", kind = "LabelRoll", dpi = 300, offsetYMm = -1, isDefault = true });
        Assert.Equal((300, -1m, true), (updated.Body.GetProperty("dpi").GetInt32(), updated.Body.GetProperty("offsetYMm").GetDecimal(), updated.Body.GetProperty("isDefault").GetBoolean()));
        Assert.Equal(204, (await owner.DeleteAsync($"/api/labels/printers/{Id(laser.Body)}")).Status);

        var viewer = await LoginAsync((await data.MemberWithRoleAsync(t.A.Id, "Viewer", "viewer")).Email!);
        Assert.Equal(403, (await viewer.GetAsync("/api/labels/printers")).Status);
    }

    [Fact(DisplayName = "Printing: rows from a product, data per line in order, print log; a printed template is kept, not deleted")]
    public async Task PrintAndLog()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        var product = await owner.PostAsync("/api/products", new
        {
            sku = "VALVE", name = "Ball valve", type = "Finished", baseUnitId = units["Pcs"],
            units = new object[] { new { kind = "Standard", unitId = units["Pcs"], retail = 400 }, new { kind = "Standard", unitId = units["Dozen"] } },
        });
        Assert.True(product.Status == 201, product.Body.ToString());
        var productId = Id(product.Body);
        var variant = Id(product.Body.GetProperty("variants")[0]);
        var dozen = Id(product.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Dozen"));

        var rows = await owner.GetAsync($"/api/labels/print/rows?source=product&id={productId}");
        Assert.True(rows.Status == 200, rows.Body.ToString());
        Assert.Equal(("Ball valve", 1), (rows.Body.GetProperty("sourceLabel").GetString(), rows.Body.GetProperty("rows").GetArrayLength()));
        Assert.Equal(404, (await owner.GetAsync($"/api/labels/print/rows?source=purchase&id={Guid.NewGuid()}")).Status);
        Assert.Equal(400, (await owner.GetAsync($"/api/labels/print/rows?source=nothing&id={productId}")).Status);

        var labels = await owner.PostAsync("/api/labels/print/data", new
        {
            rows = new object[] { new { variantId = variant, copies = 2 }, new { variantId = variant, productUnitId = dozen, copies = 1 } },
        });
        Assert.True(labels.Status == 200, labels.Body.ToString());
        Assert.Equal(("400", "4,800"), (labels.Body[0].GetProperty("fields").GetProperty("price").GetString(), labels.Body[1].GetProperty("fields").GetProperty("price").GetString()));
        Assert.Equal(400, (await owner.PostAsync("/api/labels/print/data", new { rows = Array.Empty<object>() })).Status);

        var starter = (await owner.GetAsync("/api/labels/starters")).Body.EnumerateArray().Single(s => s.GetProperty("key").GetString() == "item");
        var template = await owner.PostAsync("/api/labels/templates", new
        {
            name = "Valve label", targetType = "Variant", widthMm = 50, heightMm = 25, design = starter.GetProperty("design"), isActive = true,
        });
        var templateId = Id(template.Body);
        Assert.False(template.Body.GetProperty("printed").GetBoolean());

        var log = await owner.PostAsync("/api/labels/print/log", new { templateId, source = "product", sourceId = productId, labels = 3, items = 2, summary = "Ball valve × 2, Ball valve · Dozen × 1" });
        Assert.True(log.Status == 201, log.Body.ToString());
        Assert.Equal(400, (await owner.PostAsync("/api/labels/print/log", new { templateId, source = "product", labels = 1, items = 2 })).Status);
        var entries = (await owner.GetAsync($"/api/labels/print/log?sourceId={productId}")).Body.EnumerateArray().ToList();
        Assert.Equal(("Valve label", 3, "owner-a"), (entries.Single().GetProperty("templateName").GetString(), entries.Single().GetProperty("labels").GetInt32(),
            entries.Single().GetProperty("printedBy").GetString()));

        Assert.True((await owner.GetAsync($"/api/labels/templates/{templateId}")).Body.GetProperty("printed").GetBoolean());
        var delete = await owner.DeleteAsync($"/api/labels/templates/{templateId}");
        Assert.Equal((409, "label_template_printed"), (delete.Status, delete.Code));

        var other = await LoginAsync(t.OwnerB.Email!);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        other = await LoginAsync(t.OwnerB.Email!);
        Assert.Empty((await other.GetAsync("/api/labels/print/log")).Body.EnumerateArray());
        Assert.Equal(404, (await other.GetAsync($"/api/labels/print/rows?source=product&id={productId}")).Status);
    }
}
