using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Navigation;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Navigation;

public sealed record MenuTemplateItem(Guid Id, string Name, int UsedBy, DateTimeOffset UpdatedAt);

/// <summary>A tenant's sidebar as the platform sees it: its state and the live sidebar as someone who may open every page.</summary>
/// <param name="FromTemplate">The template the company sidebar was last copied from, if any.</param>
public sealed record TenantMenuSummary(MenuLayoutState Company, string? FromTemplate, IReadOnlyList<MenuSectionView> Live);

public static class MenuTemplateErrors
{
    public const string NotFound = "menu_template_not_found";
    public const string NameTaken = "menu_template_name_taken";
    public const string InUse = "menu_template_in_use";
    public const string TenantNotFound = "tenant_not_found";
}

/// <summary>
/// ERP module 02b step 5, platform only: sidebar templates (global) and each tenant's company sidebar. Template screens use
/// the designer's contract (catalog, layout, draft, preview), so the same designer edits a template, with every catalog
/// page and no publish step. Tenant work runs in that tenant's context, so RLS, the live hub and the audit log treat it
/// like the tenant's own admin did it.
/// </summary>
public sealed class MenuTemplateService(AppDbContext db, ITenantContext context, IServiceScopeFactory scopes, IAuditLogger audit, IClock clock)
{
    private Guid ActorId => context.UserId ?? Guid.Empty;

    // ── templates ────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<MenuTemplateItem>> ListAsync(CancellationToken ct = default)
    {
        var used = await db.MenuLayouts.IgnoreQueryFilters([AppDbContext.TenantFilter]).AsNoTracking()
            .Where(l => l.RoleId == null && l.FromTemplateId != null)
            .GroupBy(l => l.FromTemplateId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var rows = await db.MenuTemplates.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        return rows.Select(t => new MenuTemplateItem(t.Id, t.Name, used.GetValueOrDefault(t.Id), t.UpdatedAt)).ToList();
    }

    /// <summary>A new template: a copy of <paramref name="copyOf"/>, else the built-in default sidebar.</summary>
    public async Task<MenuTemplateItem> CreateAsync(string name, Guid? copyOf, CancellationToken ct = default)
    {
        var clean = await CheckNameAsync(name, null, ct);
        var layout = copyOf is { } id ? Layout(await FindAsync(id, ct)) : MenuCatalog.DefaultLayout;
        var now = clock.UtcNow;
        var row = new MenuTemplate
        {
            Id = Uuid.New(), Name = clean, LayoutJson = MenuLayoutRules.Serialize(layout), CreatedAt = now, UpdatedAt = now,
            UpdatedBy = ActorId, Version = 1,
        };
        db.MenuTemplates.Add(row);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.MenuTemplateSaved, row.Id, new { row.Name, copyOf }, ct);
        return new MenuTemplateItem(row.Id, row.Name, 0, row.UpdatedAt);
    }

    public async Task<MenuTemplateItem> RenameAsync(Guid id, string name, CancellationToken ct = default)
    {
        var row = await FindAsync(id, ct);
        var clean = await CheckNameAsync(name, id, ct);
        if (row.Name != clean)
        {
            var before = row.Name;
            row.Name = clean;
            row.UpdatedAt = clock.UtcNow;
            row.UpdatedBy = ActorId;
            await db.SaveChangesAsync(ct);
            await Audit(AuditActions.MenuTemplateSaved, id, new { before, after = clean }, ct);
        }
        return (await ListAsync(ct)).Single(t => t.Id == id);
    }

    /// <summary>Only a template no company uses can be deleted (companies keep their copies either way; this keeps "used by" honest).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var row = await FindAsync(id, ct);
        var used = await db.MenuLayouts.IgnoreQueryFilters([AppDbContext.TenantFilter]).CountAsync(l => l.FromTemplateId == id, ct);
        if (used > 0) throw new ProblemException(409, MenuTemplateErrors.InUse, $"{used} compan{(used == 1 ? "y uses" : "ies use")} this template.");
        db.MenuTemplates.Remove(row);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.MenuTemplateDeleted, id, new { row.Name }, ct);
    }

    /// <summary>The designer's catalog for a template: every page, whatever a company has switched on.</summary>
    public async Task<MenuDesignCatalog> TemplateCatalogAsync(Guid id, CancellationToken ct = default)
    {
        var row = await FindAsync(id, ct);
        var pages = MenuCatalog.Pages
            .Select(p => new MenuCatalogPage(p.Key, p.Label, p.Icon, p.Route, p.Permission, MenuDesignService.ModuleName(p)))
            .ToList();
        return new MenuDesignCatalog(pages, MenuCatalog.DefaultLayout, MenuCatalog.MaxMenuDepth, MenuLayoutRules.MaxLabelLength,
            new MenuRoleSummary(Guid.Empty, row.Name, true, false), []);
    }

    /// <summary>A template in the designer's shape: always "live" (no draft step), so saving is all there is.</summary>
    public async Task<MenuLayoutState> TemplateStateAsync(Guid id, CancellationToken ct = default) => State(await FindAsync(id, ct));

    public async Task<MenuLayoutState> SaveTemplateAsync(Guid id, MenuLayout layout, int version, CancellationToken ct = default)
    {
        MenuDesignService.ThrowIfInvalid(layout);
        var row = await FindAsync(id, ct);
        if (row.Version != version)
            throw new ProblemException(409, MenuErrors.Changed, "Someone else changed this template. Reload to see their version.");
        row.LayoutJson = MenuLayoutRules.Serialize(layout);
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = ActorId;
        row.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ProblemException(409, MenuErrors.Changed, "Someone else changed this template. Reload to see their version.");
        }
        return State(row);
    }

    // ── a tenant's company sidebar ───────────────────────────────────────────

    public Task<TenantMenuSummary> TenantSummaryAsync(Guid tenantId, CancellationToken ct = default) =>
        InTenantAsync(tenantId, async (menus, tdb) =>
        {
            var state = await menus.GetAsync(null, ct);
            var fromId = await tdb.MenuLayouts.Where(l => l.RoleId == null).Select(l => l.FromTemplateId).FirstOrDefaultAsync(ct);
            var from = fromId is null ? null : await tdb.MenuTemplates.Where(t => t.Id == fromId).Select(t => t.Name).FirstOrDefaultAsync(ct);
            var live = await MenuLayouts.CompanyAsync(tdb, ct);
            return new TenantMenuSummary(state, from, await menus.PreviewAsync(live, null, null, ct));
        }, ct);

    /// <summary>Copies a template into the company's draft (the tenant, or EAS staff, then publishes it).</summary>
    public Task<MenuLayoutState> ApplyTemplateAsync(Guid tenantId, Guid templateId, CancellationToken ct = default) =>
        InTenantAsync(tenantId, async (menus, tdb) =>
        {
            var template = await tdb.MenuTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == templateId, ct)
                           ?? throw ProblemException.NotFound(MenuTemplateErrors.NotFound, "Template not found.");
            var current = await menus.GetAsync(null, ct);
            await menus.SaveDraftAsync(null, Layout(template), current.Version, ct);
            var row = await tdb.MenuLayouts.FirstAsync(l => l.RoleId == null, ct);
            row.FromTemplateId = templateId;
            await tdb.SaveChangesAsync(ct);
            await Audit(AuditActions.MenuTemplateApplied, templateId, new { tenantId, template.Name }, ct, tenantId);
            return await menus.GetAsync(null, ct);
        }, ct);

    /// <summary>Runs the designer for one tenant's company sidebar in that tenant's context.</summary>
    public async Task<T> InTenantAsync<T>(Guid tenantId, Func<MenuDesignService, AppDbContext, Task<T>> work, CancellationToken ct = default)
    {
        if (!await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId && t.DeletedAt == null, ct))
            throw ProblemException.NotFound(MenuTemplateErrors.TenantNotFound, "Tenant not found.");
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, ActorId);
        return await work(scope.ServiceProvider.GetRequiredService<MenuDesignService>(), scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static MenuLayout Layout(MenuTemplate t) => MenuLayoutRules.Deserialize(t.LayoutJson) ?? MenuCatalog.DefaultLayout;

    private static MenuLayoutState State(MenuTemplate t) =>
        new(null, true, Layout(t), false, true, t.Version, t.UpdatedAt, null);

    private async Task<MenuTemplate> FindAsync(Guid id, CancellationToken ct) =>
        await db.MenuTemplates.FirstOrDefaultAsync(t => t.Id == id, ct)
        ?? throw ProblemException.NotFound(MenuTemplateErrors.NotFound, "Template not found.");

    private async Task<string> CheckNameAsync(string name, Guid? id, CancellationToken ct)
    {
        var clean = (name ?? "").Trim();
        if (clean.Length is < 1 or > 80) throw ProblemException.BadRequest(MenuErrors.Invalid, "A template needs a name of 1–80 characters.");
        if (await db.MenuTemplates.AnyAsync(t => t.Name == clean && t.Id != id, ct))
            throw new ProblemException(409, MenuTemplateErrors.NameTaken, "Another template has this name.");
        return clean;
    }

    private Task Audit(string action, Guid templateId, object? changes, CancellationToken ct, Guid? subjectTenant = null) =>
        audit.WriteAsync(new AuditEntry(action, null, ActorId, "MenuTemplate", templateId, changes, SubjectTenantId: subjectTenant), ct);
}
