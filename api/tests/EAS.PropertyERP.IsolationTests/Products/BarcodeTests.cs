using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.IsolationTests.Harness;
using EAS.PropertyERP.Modules.Products.Barcodes;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 06b step 1: codes on items, number rules, the scan lookup and the company logo.</summary>
[Collection(ApiCollection.Name)]
public sealed class BarcodeTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    [Fact(DisplayName = "Barcode rules: check digits, typed codes, patterns and EAN-13 numbers")]
    public void Rules()
    {
        Assert.Equal(7, BarcodeRules.Gs1CheckDigit("590123412345"));                       // EAN-13 5901234123457
        Assert.Equal("5901234123457", BarcodeRules.Normalize(BarcodeSymbology.Ean13, "590123412345", out _));
        Assert.Null(BarcodeRules.Normalize(BarcodeSymbology.Ean13, "5901234123458", out var wrongCheck));
        Assert.Contains("should be 7", wrongCheck);
        Assert.Null(BarcodeRules.Normalize(BarcodeSymbology.Code128, "نل", out _));
        Assert.Equal("TAP-1", BarcodeRules.Normalize(BarcodeSymbology.Code39, " tap-1 ", out _));

        var c = new BarcodeContext("MM-H-050-RED-12", "Mora mechanisms", null, null, 2026);
        Assert.Equal("EAS-MORA-00012", BarcodeRules.Expand("{PREFIX}-{CATEGORY}-{SEQ:5}", "EAS", c, 12));
        Assert.Equal("MORA-00012", BarcodeRules.Expand("{PREFIX}-{CATEGORY}-{SEQ:5}", null, c, 12));            // no doubled dash
        Assert.Equal("MM-H-050-RED-12-DOZEN", BarcodeRules.Expand("{SKU}", null, c with { Unit = "Dozen" }, 1));  // a pack code
        Assert.Equal("2026000125", BarcodeRules.Expand("{YEAR}{SEQ:5}{CHECK}", null, c, 12)[..10]);
        Assert.Null(BarcodeRules.PatternProblem("{SKU}-{SEQ:4}"));
        Assert.NotNull(BarcodeRules.PatternProblem("{NAME}"));
        Assert.NotNull(BarcodeRules.PatternProblem("EAS-{YEAR}"));                                                // nothing unique

        Assert.Equal("2000000000015", BarcodeRules.Ean13(null, 1, out _));                                        // in-store range
        Assert.Equal("8964000000052", BarcodeRules.Ean13("8964000", 5, out _));
        Assert.Null(BarcodeRules.Ean13("89640001234", 12, out _));                                               // one digit left
    }

    [Fact(DisplayName = "Codes: made by the rule or typed, unique, one primary, packs scan as their quantity; generate for all; tenants apart")]
    public async Task CodesOnItems()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);

        async Task<JsonElement> Product(string sku, string name, object[]? extra = null)
        {
            var r = await owner.PostAsync("/api/products", new
            {
                sku, name, type = "Finished", baseUnitId = units["Pcs"],
                units = new object[] { new { kind = "Standard", unitId = units["Pcs"] } }.Concat(extra ?? []).ToArray(),
            });
            Assert.True(r.Status == 201, r.Body.ToString());
            return r.Body;
        }
        var tap = await Product("TAP", "Tap", [new { kind = "Standard", unitId = units["Dozen"] }]);
        var valve = await Product("VLV", "Valve");
        var tapVariant = Id(tap.GetProperty("variants")[0]);
        var dozen = Id(tap.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Dozen"));

        // The default rule {SKU} makes the item's own SKU the code.
        var made = await owner.PostAsync($"/api/products/{Id(tap)}/barcodes", new { variantId = tapVariant });
        Assert.True(made.Status == 201, made.Body.ToString());
        Assert.Equal(("TAP", true, "Generated"), (made.Body.GetProperty("code").GetString(), made.Body.GetProperty("isPrimary").GetBoolean(),
            made.Body.GetProperty("source").GetString()));

        // A supplier's EAN typed without its check digit gets it; the same code twice, or another item's SKU, is refused.
        var supplier = await owner.PostAsync($"/api/products/{Id(tap)}/barcodes", new { variantId = tapVariant, code = "590123412345", symbology = "Ean13", source = "Supplier" });
        Assert.True(supplier.Status == 201, supplier.Body.ToString());
        Assert.Equal(("5901234123457", false), (supplier.Body.GetProperty("code").GetString(), supplier.Body.GetProperty("isPrimary").GetBoolean()));
        Assert.Equal(409, (await owner.PostAsync($"/api/products/{Id(tap)}/barcodes", new { variantId = tapVariant, code = "5901234123457", symbology = "Ean13" })).Status);
        Assert.Equal(409, (await owner.PostAsync($"/api/products/{Id(tap)}/barcodes", new { variantId = tapVariant, code = "VLV" })).Status);
        Assert.Equal(400, (await owner.PostAsync($"/api/products/{Id(tap)}/barcodes", new { variantId = Id(valve.GetProperty("variants")[0]) })).Status);

        // A dozen code scans as 12 pieces.
        var pack = await owner.PostAsync($"/api/products/{Id(tap)}/barcodes", new { variantId = tapVariant, productUnitId = dozen });
        Assert.Equal("TAP-DOZEN", pack.Body.GetProperty("code").GetString());
        var hit = (await owner.GetAsync("/api/barcodes/lookup?code=TAP-DOZEN")).Body;
        Assert.Equal((Id(tap), tapVariant, "Dozen", 12m), (hit.GetProperty("productId").GetGuid(), hit.GetProperty("variantId").GetGuid(),
            hit.GetProperty("unitCode").GetString(), hit.GetProperty("qty").GetDecimal()));
        Assert.Equal(1m, (await owner.GetAsync("/api/barcodes/lookup?code=5901234123457")).Body.GetProperty("qty").GetDecimal());
        Assert.Equal(Id(valve), (await owner.GetAsync("/api/barcodes/lookup?code=VLV")).Body.GetProperty("productId").GetGuid());   // a SKU scans too

        // The supplier code becomes primary; switched off, it no longer scans.
        var sup = Id(supplier.Body);
        Assert.True((await owner.PutAsync($"/api/barcodes/{sup}", new { isPrimary = true, isActive = true })).Body.GetProperty("isPrimary").GetBoolean());
        var list = (await owner.GetAsync($"/api/products/{Id(tap)}/barcodes")).Body.EnumerateArray().ToList();
        Assert.Equal(["5901234123457"], list.Where(b => b.GetProperty("isPrimary").GetBoolean() && b.GetProperty("productUnitId").ValueKind == JsonValueKind.Null)
            .Select(b => b.GetProperty("code").GetString()!).ToArray());
        Assert.Equal(200, (await owner.PutAsync($"/api/barcodes/{sup}", new { isPrimary = false, isActive = false })).Status);
        Assert.Equal(404, (await owner.GetAsync("/api/barcodes/lookup?code=5901234123457")).Status);

        // EAN-13 rule in the in-store range; generate gives the valve (no code yet) one, and leaves the tap alone.
        var bad = await owner.PutAsync("/api/barcodes/settings", new { itemSymbology = "Ean13", itemPattern = "{SKU}", gs1Prefix = "12", nextSeq = 1, qrLogo = true, qrLogoPercent = 16 });
        Assert.Equal(400, bad.Status);
        var rules = await owner.PutAsync("/api/barcodes/settings", new { itemSymbology = "Ean13", itemPattern = "{SKU}", nextSeq = 41, qrLogo = true, qrLogoPercent = 16 });
        Assert.True(rules.Status == 200, rules.Body.ToString());
        Assert.Equal("2000000000411", rules.Body.GetProperty("sample").GetString());
        var generated = await owner.PostAsync("/api/barcodes/generate", new { });
        Assert.Equal(1, generated.Body.GetProperty("made").GetInt32());
        var valveCode = (await owner.GetAsync($"/api/products/{Id(valve)}/barcodes")).Body[0];
        Assert.Equal(("2000000000411", "Ean13"), (valveCode.GetProperty("code").GetString(), valveCode.GetProperty("symbology").GetString()));
        Assert.Equal(42, (await owner.GetAsync("/api/barcodes/settings")).Body.GetProperty("nextSeq").GetInt64());
        Assert.Equal(400, (await owner.PutAsync("/api/barcodes/settings", new { itemSymbology = "Ean13", itemPattern = "{SKU}", nextSeq = 3, qrLogo = true, qrLogoPercent = 16 })).Status);

        // The other company sees none of it.
        var other = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(404, (await other.GetAsync("/api/barcodes/lookup?code=TAP-DOZEN")).Status);
        Assert.Equal(1, (await other.GetAsync("/api/barcodes/settings")).Body.GetProperty("nextSeq").GetInt64());
    }

    [Fact(DisplayName = "Company logo: PNG, JPEG or WebP only, read back as a data URL; removed again")]
    public async Task CompanyLogo()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal(204, (await owner.GetAsync("/api/company/logo")).Status);
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var saved = await owner.PostFileAsync("/api/company/logo", png, "logo.png");
        Assert.True(saved.Status == 200, saved.Body.ToString());
        Assert.StartsWith("data:image/png;base64,", saved.Body.GetProperty("dataUrl").GetString());
        Assert.Equal(400, (await owner.PostFileAsync("/api/company/logo", "<svg onload='x'/>"u8.ToArray(), "logo.svg")).Status);
        Assert.Equal(204, (await (await LoginAsync(t.OwnerB.Email!)).GetAsync("/api/company/logo")).Status);
        Assert.Equal(204, (await owner.DeleteAsync("/api/company/logo")).Status);
        Assert.Equal(204, (await owner.GetAsync("/api/company/logo")).Status);
    }
}
