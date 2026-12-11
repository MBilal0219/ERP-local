using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Catalog;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Catalog;

public sealed record SaveCategoryRequest(Guid? ParentId, string Name, int? SortOrder = null, bool IsActive = true)
{
    public SaveCategoryCommand ToCommand() => new(ParentId, Name, SortOrder, IsActive);
}

public sealed class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    public SaveCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the category name.").MaximumLength(100);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 10_000).When(x => x.SortOrder is not null);
    }
}

public sealed record SaveFamilyRequest(Guid? CategoryId, string Name, string? Description = null, bool IsActive = true)
{
    public SaveFamilyCommand ToCommand() => new(CategoryId, Name, Description, IsActive);
}

public sealed class SaveFamilyRequestValidator : AbstractValidator<SaveFamilyRequest>
{
    public SaveFamilyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the family name.").MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(500);
    }
}

/// <summary>ERP module 06 — product categories (a tree).</summary>
[ApiController]
[Route("api/products/categories")]
[RequireModule(ErpModules.Products)]
public sealed class ProductCategoriesController(CatalogService catalog) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<CategoryItem>> List(CancellationToken ct) => catalog.ListCategoriesAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Create(SaveCategoryRequest body, CancellationToken ct) =>
        StatusCode(201, await catalog.GetCategoryAsync(await catalog.CreateCategoryAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<CategoryItem> Update(Guid id, SaveCategoryRequest body, CancellationToken ct)
    {
        await catalog.UpdateCategoryAsync(id, body.ToCommand(), ct);
        return await catalog.GetCategoryAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await catalog.DeleteCategoryAsync(id, ct);
        return NoContent();
    }
}

/// <summary>ERP module 06 — product families: one shape, many sizes (the products are its variants).</summary>
[ApiController]
[Route("api/products/families")]
[RequireModule(ErpModules.Products)]
public sealed class ProductFamiliesController(CatalogService catalog) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<FamilyItem>> List(CancellationToken ct) => catalog.ListFamiliesAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Create(SaveFamilyRequest body, CancellationToken ct) =>
        StatusCode(201, await catalog.GetFamilyAsync(await catalog.CreateFamilyAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<FamilyItem> Update(Guid id, SaveFamilyRequest body, CancellationToken ct)
    {
        await catalog.UpdateFamilyAsync(id, body.ToCommand(), ct);
        return await catalog.GetFamilyAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await catalog.DeleteFamilyAsync(id, ct);
        return NoContent();
    }
}
