using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Catalog;

/// <summary>
/// Product categories (a tree) and families (one shape in many sizes, ERP module 06). A category or family that is used
/// cannot be deleted; switch it off instead. A family's category is its products' category.
/// </summary>
public sealed class CatalogService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    public const string PathSeparator = " › ";

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // ------------------------------------------------------------------ categories

    public async Task<IReadOnlyList<CategoryItem>> ListCategoriesAsync(CancellationToken ct = default)
    {
        var rows = await db.ProductCategories.AsNoTracking().ToListAsync(ct);
        var counts = await db.Products.Where(p => p.CategoryId != null).GroupBy(p => p.CategoryId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var withFamilies = (await db.ProductFamilies.Where(f => f.CategoryId != null).Select(f => f.CategoryId!.Value).Distinct().ToListAsync(ct)).ToHashSet();
        var parents = rows.Where(c => c.ParentId != null).Select(c => c.ParentId!.Value).ToHashSet();

        var result = new List<CategoryItem>();
        void Walk(Guid? parentId, string prefix, int depth)
        {
            foreach (var c in rows.Where(c => c.ParentId == parentId).OrderBy(c => c.SortOrder).ThenBy(c => c.Name))
            {
                var path = prefix.Length == 0 ? c.Name : prefix + PathSeparator + c.Name;
                var count = counts.GetValueOrDefault(c.Id);
                result.Add(new CategoryItem(c.Id, c.ParentId, c.Name, path, depth, c.SortOrder, c.IsActive, count,
                    count > 0 || parents.Contains(c.Id) || withFamilies.Contains(c.Id)));
                Walk(c.Id, path, depth + 1);
            }
        }
        Walk(null, "", 0);
        return result;
    }

    public async Task<CategoryItem> GetCategoryAsync(Guid id, CancellationToken ct = default) =>
        (await ListCategoriesAsync(ct)).FirstOrDefault(c => c.Id == id) ?? throw CategoryNotFound();

    public Task<Guid> CreateCategoryAsync(SaveCategoryCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var category = new ProductCategory { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await ApplyAsync(category, c, ct);
        db.ProductCategories.Add(category);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductCategoryCreated, TenantId, ActorId, "ProductCategory", category.Id, Snapshot(category)), ct);
        return category.Id;
    }, ct);

    public Task UpdateCategoryAsync(Guid id, SaveCategoryCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var category = await db.ProductCategories.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw CategoryNotFound();
        var before = Snapshot(category);
        await ApplyAsync(category, c, ct);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductCategoryUpdated, TenantId, ActorId, "ProductCategory", id, new { before, after = Snapshot(category) }), ct);
    }, ct);

    public Task DeleteCategoryAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var category = await db.ProductCategories.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw CategoryNotFound();
        if (await db.ProductCategories.AnyAsync(x => x.ParentId == id, ct) || await db.ProductFamilies.AnyAsync(f => f.CategoryId == id, ct)
            || await db.Products.AnyAsync(p => p.CategoryId == id, ct))
            throw new ProblemException(409, ProductErrors.CategoryInUse, "This category has sub-categories, families or products. Switch it off instead of deleting it.");
        db.ProductCategories.Remove(category);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductCategoryDeleted, TenantId, ActorId, "ProductCategory", id, Snapshot(category)), ct);
    }, ct);

    private async Task ApplyAsync(ProductCategory category, SaveCategoryCommand c, CancellationToken ct)
    {
        var name = c.Name.Trim();
        if (name.Length == 0) throw CategoryInvalid("Enter the category name.");
        if (c.ParentId is { } parentId)
        {
            if (!await db.ProductCategories.AnyAsync(x => x.Id == parentId, ct)) throw CategoryInvalid("Choose a parent category of this company.");
            // The parent may not be the category itself or one of its own sub-categories.
            var parentOf = await db.ProductCategories.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.ParentId, ct);
            for (Guid? at = parentId; at is { } cur; at = parentOf.GetValueOrDefault(cur))
                if (cur == category.Id) throw CategoryInvalid("A category cannot be placed under itself or one of its sub-categories.");
        }
        if (await db.ProductCategories.AnyAsync(x => x.Id != category.Id && x.ParentId == c.ParentId && x.Name == name, ct))
            throw new ProblemException(409, ProductErrors.CategoryNameTaken, "A category with this name already exists here.");
        category.ParentId = c.ParentId;
        category.Name = name;
        category.SortOrder = c.SortOrder ?? category.SortOrder;
        category.IsActive = c.IsActive;
    }

    // ------------------------------------------------------------------ families

    public async Task<IReadOnlyList<FamilyItem>> ListFamiliesAsync(CancellationToken ct = default)
    {
        var paths = (await ListCategoriesAsync(ct)).ToDictionary(c => c.Id, c => c.Path);
        var counts = await db.Products.Where(p => p.FamilyId != null).GroupBy(p => p.FamilyId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var rows = await db.ProductFamilies.AsNoTracking().OrderBy(f => f.Name).ToListAsync(ct);
        return rows.Select(f => new FamilyItem(f.Id, f.CategoryId, f.CategoryId is { } cid ? paths.GetValueOrDefault(cid) : null, f.Name, f.Description,
            f.IsActive, counts.GetValueOrDefault(f.Id))).ToList();
    }

    public async Task<FamilyItem> GetFamilyAsync(Guid id, CancellationToken ct = default) =>
        (await ListFamiliesAsync(ct)).FirstOrDefault(f => f.Id == id) ?? throw FamilyNotFound();

    public Task<Guid> CreateFamilyAsync(SaveFamilyCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var family = new ProductFamily { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await ApplyAsync(family, c, ct);
        db.ProductFamilies.Add(family);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductFamilyCreated, TenantId, ActorId, "ProductFamily", family.Id, Snapshot(family)), ct);
        return family.Id;
    }, ct);

    public Task UpdateFamilyAsync(Guid id, SaveFamilyCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var family = await db.ProductFamilies.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw FamilyNotFound();
        var before = Snapshot(family);
        await ApplyAsync(family, c, ct);
        // The family's category is its products' category.
        if (before.CategoryId != family.CategoryId)
            await db.Products.Where(p => p.FamilyId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.CategoryId, family.CategoryId), ct);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductFamilyUpdated, TenantId, ActorId, "ProductFamily", id, new { before, after = Snapshot(family) }), ct);
    }, ct);

    public Task DeleteFamilyAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var family = await db.ProductFamilies.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw FamilyNotFound();
        if (await db.Products.AnyAsync(p => p.FamilyId == id, ct))
            throw new ProblemException(409, ProductErrors.FamilyInUse, "This family has products. Switch it off instead of deleting it.");
        db.ProductFamilies.Remove(family);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductFamilyDeleted, TenantId, ActorId, "ProductFamily", id, Snapshot(family)), ct);
    }, ct);

    private async Task ApplyAsync(ProductFamily family, SaveFamilyCommand c, CancellationToken ct)
    {
        var name = c.Name.Trim();
        if (name.Length == 0) throw ProblemException.BadRequest(ProductErrors.FamilyInvalid, "Enter the family name.");
        if (c.CategoryId is { } cid && !await db.ProductCategories.AnyAsync(x => x.Id == cid, ct))
            throw ProblemException.BadRequest(ProductErrors.FamilyInvalid, "Choose a category of this company.");
        if (await db.ProductFamilies.AnyAsync(x => x.Id != family.Id && x.Name == name, ct))
            throw new ProblemException(409, ProductErrors.FamilyNameTaken, "A family with this name already exists.");
        family.CategoryId = c.CategoryId;
        family.Name = name;
        family.Description = string.IsNullOrWhiteSpace(c.Description) ? null : c.Description.Trim();
        family.IsActive = c.IsActive;
    }

    private static CategorySnapshot Snapshot(ProductCategory c) => new(c.ParentId, c.Name, c.SortOrder, c.IsActive);
    private sealed record CategorySnapshot(Guid? ParentId, string Name, int SortOrder, bool IsActive);
    private static FamilySnapshot Snapshot(ProductFamily f) => new(f.CategoryId, f.Name, f.Description, f.IsActive);
    private sealed record FamilySnapshot(Guid? CategoryId, string Name, string? Description, bool IsActive);

    private static ProblemException CategoryInvalid(string message) => ProblemException.BadRequest(ProductErrors.CategoryInvalid, message);
    private static ProblemException CategoryNotFound() => ProblemException.NotFound(ProductErrors.CategoryNotFound, "Category not found.");
    private static ProblemException FamilyNotFound() => ProblemException.NotFound(ProductErrors.FamilyNotFound, "Family not found.");
}
