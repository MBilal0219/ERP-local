using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Api.Modules.Products.Barcodes;
using EAS.PropertyERP.Modules.Products;
using EAS.PropertyERP.Modules.Products.Barcodes;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Variants;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Items;

public sealed record SaveProductUnitRequest(
    ProductUnitKind Kind, Guid? UnitId = null, string? PackName = null, decimal? DefQty = null, string? DefRef = null, bool AllowLineOverride = false,
    bool IsActive = true, bool IsPurchaseDefault = false, bool IsSaleDefault = false, decimal? Retail = null, decimal? Wholesale = null, decimal? Dealer = null)
{
    public SaveProductUnit ToCommand() =>
        new(Kind, UnitId, PackName, DefQty, DefRef, AllowLineOverride, IsActive, IsPurchaseDefault, IsSaleDefault, Retail, Wholesale, Dealer);
}

public sealed record SaveProductRequest(
    string? Sku, string Name, ProductType Type, Guid BaseUnitId, string? NameUr = null, Guid? CategoryId = null, Guid? FamilyId = null,
    decimal? WeightPerPieceG = null, bool IsBatchTracked = false, decimal? ReorderLevel = null, decimal? CostRate = null, string? Notes = null, bool IsActive = true,
    IReadOnlyList<ProductAttributeItem>? Attributes = null, IReadOnlyList<Guid>? BranchIds = null, IReadOnlyList<SaveProductUnitRequest>? Units = null,
    decimal? TaxPercent = null, string? Brand = null, string? HsCode = null, decimal? MinimumLevel = null, Guid? PreferredVendorId = null,
    bool ScanRequired = false, string? ExternalQr = null, bool MultiVendorBatch = false, Guid? MeasureCombinationId = null,
    TaxCategory TaxCategory = TaxCategory.Standard, string? LevelUnitCode = null)
{
    public SaveProductCommand ToCommand() => new(
        Sku ?? "", Name, NameUr, Type, CategoryId, FamilyId, BaseUnitId, WeightPerPieceG, IsBatchTracked, ReorderLevel, CostRate, Notes, IsActive,
        Attributes ?? [], BranchIds ?? [], (Units ?? []).Select(u => u.ToCommand()).ToList(), TaxPercent, Brand, HsCode, MinimumLevel,
        PreferredVendorId, ScanRequired, ExternalQr, MultiVendorBatch, MeasureCombinationId, TaxCategory, LevelUnitCode);
}

public sealed record SaveVariantRequest(
    Guid? Id, IReadOnlyList<Guid> ValueIds, string? Sku = null, bool IsActive = true, decimal? WeightPerPieceG = null, decimal? CostRate = null,
    decimal? RetailPrice = null, decimal? WholesalePrice = null, decimal? DealerPrice = null);

public sealed record SaveVariantsRequest(IReadOnlyList<Guid>? AttributeIds = null, IReadOnlyList<SaveVariantRequest>? Variants = null)
{
    public SaveVariantsCommand ToCommand() => new(AttributeIds ?? [], (Variants ?? []).Select(v => new SaveVariant(
        v.Id, v.ValueIds ?? [], v.Sku, v.IsActive, v.WeightPerPieceG, v.CostRate, v.RetailPrice, v.WholesalePrice, v.DealerPrice)).ToList());
}

public sealed record CombineItemRequest(Guid ProductId, IReadOnlyList<Guid>? ValueIds = null);

public sealed record CombineProductsRequest(
    IReadOnlyList<Guid>? AttributeIds = null, IReadOnlyList<Guid>? TargetValueIds = null, IReadOnlyList<CombineItemRequest>? Items = null)
{
    public CombineProductsCommand ToCommand() =>
        new(AttributeIds ?? [], TargetValueIds ?? [], (Items ?? []).Select(i => new CombineItem(i.ProductId, i.ValueIds ?? [])).ToList());
}

public sealed class CombineProductsRequestValidator : AbstractValidator<CombineProductsRequest>
{
    public CombineProductsRequestValidator()
    {
        RuleFor(x => x.AttributeIds).Must(a => a is null || a.Count <= ProductVariantService.MaxAttributes)
            .WithMessage($"A product can use at most {ProductVariantService.MaxAttributes} attributes.");
        RuleFor(x => x.Items).Must(i => i is not null && i.Count is > 0 and <= ProductCombineService.MaxItems)
            .WithMessage($"Choose 1 to {ProductCombineService.MaxItems} products to combine.");
    }
}

public sealed class SaveVariantsRequestValidator : AbstractValidator<SaveVariantsRequest>
{
    public SaveVariantsRequestValidator()
    {
        RuleFor(x => x.AttributeIds).Must(a => a is null || a.Count <= ProductVariantService.MaxAttributes)
            .WithMessage($"A product can use at most {ProductVariantService.MaxAttributes} attributes.");
        RuleFor(x => x.Variants).Must(v => v is null || v.Count <= ProductVariantService.MaxVariants)
            .WithMessage($"A product can have at most {ProductVariantService.MaxVariants} variants.");
        RuleForEach(x => x.Variants).ChildRules(v =>
        {
            v.RuleFor(x => x.Sku).MaximumLength(40);
            v.RuleFor(x => x.WeightPerPieceG).GreaterThan(0).LessThan(100_000_000m).When(x => x.WeightPerPieceG is not null);
            v.RuleFor(x => x.CostRate).GreaterThanOrEqualTo(0).LessThan(100_000_000_000m).When(x => x.CostRate is not null);
            v.RuleFor(x => x.RetailPrice).GreaterThanOrEqualTo(0).LessThan(100_000_000_000m).When(x => x.RetailPrice is not null);
            v.RuleFor(x => x.WholesalePrice).GreaterThanOrEqualTo(0).LessThan(100_000_000_000m).When(x => x.WholesalePrice is not null);
            v.RuleFor(x => x.DealerPrice).GreaterThanOrEqualTo(0).LessThan(100_000_000_000m).When(x => x.DealerPrice is not null);
        });
    }
}

public sealed class SaveProductRequestValidator : AbstractValidator<SaveProductRequest>
{
    public SaveProductRequestValidator()
    {
        RuleFor(x => x.Sku).MaximumLength(40);   // empty on a new product = the next product code
        RuleFor(x => x.Brand).MaximumLength(80);
        RuleFor(x => x.HsCode).MaximumLength(20);
        RuleFor(x => x.ExternalQr).MaximumLength(500);
        RuleFor(x => x.MinimumLevel).GreaterThanOrEqualTo(0).LessThan(1_000_000_000m).When(x => x.MinimumLevel is not null);
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the product name.").MaximumLength(200);
        RuleFor(x => x.NameUr).MaximumLength(200);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Type).IsInEnum().WithMessage("Choose the product type.");
        RuleFor(x => x.BaseUnitId).NotEmpty().WithMessage("Choose the base (stock) unit.");
        RuleFor(x => x.WeightPerPieceG).GreaterThan(0).LessThan(100_000_000m).When(x => x.WeightPerPieceG is not null);
        RuleFor(x => x.ReorderLevel).GreaterThanOrEqualTo(0).LessThan(1_000_000_000m).When(x => x.ReorderLevel is not null);
        RuleFor(x => x.CostRate).GreaterThanOrEqualTo(0).LessThan(100_000_000_000m).When(x => x.CostRate is not null);
        RuleFor(x => x.Attributes).Must(a => a is null || a.Count <= 30).WithMessage("At most 30 attributes.");
        RuleForEach(x => x.Attributes).ChildRules(a =>
        {
            a.RuleFor(x => x.Name).MaximumLength(60);
            a.RuleFor(x => x.Value).MaximumLength(200);
        });
        RuleFor(x => x.Units).Must(u => u is null || u.Count <= 40).WithMessage("At most 40 units.");
        RuleForEach(x => x.Units).ChildRules(u =>
        {
            u.RuleFor(x => x.Kind).IsInEnum();
            u.RuleFor(x => x.PackName).MaximumLength(60);
            u.RuleFor(x => x.DefRef).MaximumLength(80);
            u.RuleFor(x => x.DefQty).GreaterThan(0).LessThan(1_000_000_000m).When(x => x.DefQty is not null);
            u.RuleFor(x => x.Retail).GreaterThanOrEqualTo(0).When(x => x.Retail is not null);
            u.RuleFor(x => x.Wholesale).GreaterThanOrEqualTo(0).When(x => x.Wholesale is not null);
            u.RuleFor(x => x.Dealer).GreaterThanOrEqualTo(0).When(x => x.Dealer is not null);
        });
    }
}

/// <summary>ERP module 06 — products and variants, with their unit grid, prices and the base-unit conversion.</summary>
[ApiController]
[Route("api/products")]
[RequireModule(ErpModules.Products)]
public sealed class ProductsController(ProductService products) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<ProductListItem>> List(
        [FromQuery] ProductType? type, [FromQuery] Guid? categoryId, [FromQuery] Guid? familyId, [FromQuery] string? search,
        [FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        products.ListAsync(type, categoryId, familyId, search, includeInactive, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Products.View)]
    public Task<ProductDetail> Get(Guid id, CancellationToken ct) => products.GetAsync(id, ct);

    /// <summary>A quantity in one of the product's units, in its base unit: "2 Gross (288 Pcs)". With a variant: its weight and prices.</summary>
    [HttpGet("{id:guid}/convert")]
    [HasPermission(Permissions.Products.View)]
    public Task<Conversion> Convert(Guid id, [FromQuery] Guid unitId, [FromQuery] decimal qty, [FromQuery] Guid? variantId, CancellationToken ct) =>
        products.ConvertToBaseAsync(id, unitId, qty, variantId, ct);

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Create(SaveProductRequest body, [FromServices] BarcodeSettingsService barcodeRules,
        [FromServices] BarcodeService barcodes, CancellationToken ct)
    {
        var id = await products.CreateAsync(body.ToCommand(), ct);
        if ((await barcodeRules.GetAsync(ct)).AutoOnCreate) await barcodes.GenerateAsync(id, ct);   // module 06b: a code for every new item
        return StatusCode(201, await products.GetAsync(id, ct));
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<ProductDetail> Update(Guid id, SaveProductRequest body, CancellationToken ct)
    {
        await products.UpdateAsync(id, body.ToCommand(), ct);
        return await products.GetAsync(id, ct);
    }

    /// <summary>Saves the product's colours and sizes (the whole list); returns the product.</summary>
    [HttpPut("{id:guid}/variants")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<ProductDetail> SaveVariants(Guid id, SaveVariantsRequest body, [FromServices] ProductVariantService variants,
        [FromServices] BarcodeSettingsService barcodeRules, [FromServices] BarcodeService barcodes, CancellationToken ct)
    {
        await variants.SaveAsync(id, body.ToCommand(), ct);
        if ((await barcodeRules.GetAsync(ct)).AutoOnCreate) await barcodes.GenerateAsync(id, ct);
        return await products.GetAsync(id, ct);
    }

    /// <summary>
    /// Combines other products (usually its family's) into this one as colours or sizes, moving their stock and documents;
    /// returns the product.
    /// </summary>
    [HttpPost("{id:guid}/combine")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<ProductDetail> Combine(Guid id, CombineProductsRequest body, [FromServices] ProductCombineService combine, CancellationToken ct)
    {
        await combine.CombineAsync(id, body.ToCommand(), ct);
        return await products.GetAsync(id, ct);
    }

    /// <summary>The product's codes, every variant and pack (module 06b).</summary>
    [HttpGet("{id:guid}/barcodes")]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<BarcodeItem>> Barcodes(Guid id, [FromServices] BarcodeService barcodes, CancellationToken ct) => barcodes.ListAsync(id, ct);

    /// <summary>Adds a code to a variant (or one of its packs): typed, or made by the number rule when the code is empty.</summary>
    [HttpPost("{id:guid}/barcodes")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<IActionResult> AddBarcode(Guid id, AddBarcodeRequest body, [FromServices] BarcodeService barcodes, CancellationToken ct) =>
        StatusCode(201, await barcodes.AddAsync(id, body.ToCommand(), ct));

    /// <summary>The product and variant a scanned or typed SKU points at (exact match), or 404.</summary>
    [HttpGet("lookup")]
    [HasPermission(Permissions.Products.View)]
    public Task<ProductLookup> Lookup([FromQuery] string code, CancellationToken ct) => products.LookupAsync(code, ct);

    /// <summary>The product's picture as a data URL, or 204 when it has none.</summary>
    [HttpGet("{id:guid}/image")]
    [HasPermission(Permissions.Products.View)]
    public async Task<IActionResult> Image(Guid id, CancellationToken ct) =>
        await products.GetImageAsync(id, ct) is { } img ? Ok(img) : NoContent();

    [HttpPost("{id:guid}/image")]
    [HasPermission(Permissions.Products.Manage)]
    [RequestSizeLimit(600 * 1024)]
    public async Task<IActionResult> SaveImage(Guid id, IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) throw ProblemException.BadRequest(ProductErrors.ProductInvalid, "Choose the picture.");
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        await products.SaveImageAsync(id, buffer.ToArray(), ct);
        return await Image(id, ct);
    }

    [HttpDelete("{id:guid}/image")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> DeleteImage(Guid id, CancellationToken ct)
    {
        await products.SaveImageAsync(id, null, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await products.DeleteAsync(id, ct);
        return NoContent();
    }
}
