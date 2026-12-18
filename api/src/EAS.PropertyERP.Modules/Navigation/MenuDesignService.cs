using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Navigation;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Navigation;

/// <param name="Module">Name of the ERP module the page belongs to ("Administration" for the organization's own pages, "General" for pages open to everyone).</param>
public sealed record MenuCatalogPage(string Key, string Label, string Icon, string Route, string? Permission, string Module);

public sealed record MenuRoleSummary(Guid Id, string Name, bool HasOwn, bool HasDraft);

public sealed record MenuDesignCatalog(
    IReadOnlyList<MenuCatalogPage> Pages, MenuLayout DefaultLayout, int MaxDepth, int MaxLabelLength, MenuRoleSummary CompanyState,
    IReadOnlyList<MenuRoleSummary> Roles);

/// <param name="HasOwn">The company has saved a sidebar, or the role has its own (else it uses the company's).</param>
/// <param name="Layout">What the designer edits: the draft, else what is live, else what it starts from.</param>
/// <param name="Version">Send back with the next save, publish or discard; 0 = nothing saved yet.</param>
public sealed record MenuLayoutState(
    Guid? RoleId, bool HasOwn, MenuLayout Layout, bool HasDraft, bool IsPublished, int Version, DateTimeOffset? PublishedAt,
    DateTimeOffset? DraftSavedAt);

public static class MenuErrors
{
    public const string Invalid = "menu_layout_invalid";
    public const string Changed = "menu_layout_changed";
    public const string NoDraft = "menu_no_draft";
}

/// <summary>
/// The sidebar designer (ERP module 02b): the company sidebar and each role's own. Drafts autosave; Publish makes them
/// live, and every member's sidebar follows at once (permissions.changed → /me).
/// </summary>
public sealed class MenuDesignService(
    AppDbContext db, ITenantContext tenant, ITenantModules modules, IPermissionService permissions, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<MenuDesignCatalog> CatalogAsync(CancellationToken ct = default)
    {
        var enabled = await modules.EnabledAsync(TenantId, ct);
        var pages = MenuCatalog.Pages
            .Where(p => p.Permission is null || Permissions.IsAvailable(p.Permission, enabled))
            .Select(p => new MenuCatalogPage(p.Key, p.Label, p.Icon, p.Route, p.Permission, ModuleName(p)))
            .ToList();

        var rows = await db.MenuLayouts.AsNoTracking().Select(l => new { l.RoleId, HasDraft = l.DraftJson != null }).ToListAsync(ct);
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.Name).Select(r => new { r.Id, r.Name, r.NormalizedName, r.IsSystem }).ToListAsync(ct);
        var company = rows.FirstOrDefault(r => r.RoleId == null);
        return new MenuDesignCatalog(
            pages, MenuCatalog.DefaultLayout, MenuCatalog.MaxMenuDepth, MenuLayoutRules.MaxLabelLength,
            new MenuRoleSummary(Guid.Empty, "Company sidebar", company is not null, company?.HasDraft ?? false),
            roles.Where(r => !(r.IsSystem && r.NormalizedName == Core.Access.SystemRoles.Normalize(Core.Access.SystemRoles.Owner)))
                .Select(r =>
                {
                    var row = rows.FirstOrDefault(x => x.RoleId == r.Id);
                    return new MenuRoleSummary(r.Id, r.Name, row is not null, row?.HasDraft ?? false);
                })
                .ToList());
    }

    public async Task<MenuLayoutState> GetAsync(Guid? roleId, CancellationToken ct = default)
    {
        await EnsureRoleAsync(roleId, ct);
        var row = await RowAsync(roleId, ct);
        return await StateAsync(roleId, row, ct);
    }

    /// <summary>Autosave. The first save of a role copies nothing on the server: the client sends the whole layout it started from.</summary>
    public async Task<MenuLayoutState> SaveDraftAsync(Guid? roleId, MenuLayout layout, int version, CancellationToken ct = default)
    {
        await EnsureRoleAsync(roleId, ct);
        ThrowIfInvalid(layout);
        var row = await RowAsync(roleId, ct);
        CheckVersion(row, version);
        if (row is null)
        {
            row = new MenuLayoutRecord { Id = Uuid.New(), RoleId = roleId };
            db.MenuLayouts.Add(row);
        }
        row.DraftJson = MenuLayoutRules.Serialize(layout);
        row.DraftSavedAt = clock.UtcNow;
        row.Version++;
        await db.SaveChangesAsync(ct);
        return await StateAsync(roleId, row, ct);
    }

    public async Task<MenuLayoutState> PublishAsync(Guid? roleId, int version, CancellationToken ct = default)
    {
        await EnsureRoleAsync(roleId, ct);
        var row = await RowAsync(roleId, ct);
        CheckVersion(row, version);
        if (row?.DraftJson is null) throw ProblemException.BadRequest(MenuErrors.NoDraft, "There are no changes to publish.");
        var layout = MenuLayoutRules.Deserialize(row.DraftJson)
            ?? throw ProblemException.BadRequest(MenuErrors.Invalid, "The draft could not be read. Discard it and start again.");
        ThrowIfInvalid(layout);

        var before = row.PublishedJson;
        row.PublishedJson = row.DraftJson;
        row.PublishedAt = clock.UtcNow;
        row.PublishedBy = ActorId;
        row.DraftJson = null;
        row.DraftSavedAt = null;
        row.Version++;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.MenuPublished, TenantId, ActorId, "MenuLayout", row.Id,
            new { role = await RoleNameAsync(roleId, ct), before = before is null ? null : "previous sidebar", after = Summary(layout) }), ct);
        return await StateAsync(roleId, row, ct);
    }

    /// <summary>Throws the draft away. A sidebar that was never published goes away with it (the role uses the company's again).</summary>
    public async Task<MenuLayoutState> DiscardDraftAsync(Guid? roleId, int version, CancellationToken ct = default)
    {
        await EnsureRoleAsync(roleId, ct);
        var row = await RowAsync(roleId, ct);
        CheckVersion(row, version);
        if (row is null) return await StateAsync(roleId, null, ct);
        if (row.PublishedJson is null)
        {
            db.MenuLayouts.Remove(row);
            await db.SaveChangesAsync(ct);
            return await StateAsync(roleId, null, ct);
        }
        row.DraftJson = null;
        row.DraftSavedAt = null;
        row.Version++;
        await db.SaveChangesAsync(ct);
        return await StateAsync(roleId, row, ct);
    }

    /// <summary>"Use the company sidebar again": the role's own sidebar (live and draft) is removed.</summary>
    public async Task<MenuLayoutState> RemoveRoleLayoutAsync(Guid roleId, CancellationToken ct = default)
    {
        await EnsureRoleAsync(roleId, ct);
        var row = await RowAsync(roleId, ct);
        if (row is not null)
        {
            db.MenuLayouts.Remove(row);
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(new AuditEntry(AuditActions.MenuRoleLayoutRemoved, TenantId, ActorId, "MenuLayout", row.Id,
                new { role = await RoleNameAsync(roleId, ct) }), ct);
        }
        return await StateAsync(roleId, null, ct);
    }

    /// <summary>
    /// The sidebar a layout gives one role or one user (or, with neither, someone who may open everything), for "Preview as".
    /// </summary>
    public async Task<IReadOnlyList<MenuSectionView>> PreviewAsync(MenuLayout layout, Guid? roleId, Guid? userId, CancellationToken ct = default)
    {
        ThrowIfInvalid(layout);
        var enabled = await modules.EnabledAsync(TenantId, ct);
        IReadOnlySet<string> granted;
        if (userId is { } uid)
        {
            if (!await db.TenantMemberships.AnyAsync(m => m.TenantId == TenantId && m.UserId == uid, ct))
                throw ProblemException.NotFound(Access.AccessErrors.UserNotFound, "User not found.");
            granted = await permissions.GetAsync(TenantId, uid, ct);
            // The person's own changes (step 4) apply on top, as they would after publishing.
            var changes = UserMenuChanges.Deserialize(
                await db.UserMenuSettings.AsNoTracking().Where(x => x.UserId == uid).Select(x => x.ChangesJson).FirstOrDefaultAsync(ct));
            layout = changes.ApplyTo(layout);
        }
        else if (roleId is { } rid)
        {
            await EnsureRoleAsync(rid, ct);
            granted = (await db.RolePermissions.Where(rp => rp.RoleId == rid).Select(rp => rp.PermissionCode).ToListAsync(ct))
                .Where(c => Permissions.IsAvailable(c, enabled)).ToHashSet();
        }
        else granted = Permissions.All.Select(p => p.Code).Where(c => Permissions.IsAvailable(c, enabled)).ToHashSet();
        return MenuResolver.Resolve(layout, p => p is null || granted.Contains(p));
    }

    private async Task<MenuLayoutState> StateAsync(Guid? roleId, MenuLayoutRecord? row, CancellationToken ct)
    {
        var draft = MenuLayoutRules.Deserialize(row?.DraftJson);
        var published = MenuLayoutRules.Deserialize(row?.PublishedJson);
        var layout = draft ?? published ?? (roleId is null ? MenuCatalog.DefaultLayout : await MenuLayouts.CompanyAsync(db, ct));
        return new MenuLayoutState(roleId, row is not null, layout, draft is not null, published is not null, row?.Version ?? 0,
            row?.PublishedAt, row?.DraftSavedAt);
    }

    private Task<MenuLayoutRecord?> RowAsync(Guid? roleId, CancellationToken ct) =>
        db.MenuLayouts.FirstOrDefaultAsync(l => l.RoleId == roleId, ct);

    private static void CheckVersion(MenuLayoutRecord? row, int version)
    {
        if ((row?.Version ?? 0) != version)
            throw new ProblemException(409, MenuErrors.Changed, "Someone else changed this sidebar. Reload to see their changes.");
    }

    private static void ThrowIfInvalid(MenuLayout layout)
    {
        var problems = MenuLayoutRules.Problems(layout);
        if (problems.Count > 0) throw ProblemException.BadRequest(MenuErrors.Invalid, problems[0]);
    }

    private async Task EnsureRoleAsync(Guid? roleId, CancellationToken ct)
    {
        if (roleId is { } id && !await db.Roles.AnyAsync(r => r.Id == id, ct))
            throw ProblemException.NotFound(Access.AccessErrors.RoleNotFound, "Role not found.");
    }

    private async Task<string?> RoleNameAsync(Guid? roleId, CancellationToken ct) =>
        roleId is null ? null : await db.Roles.Where(r => r.Id == roleId).Select(r => r.Name).FirstOrDefaultAsync(ct);

    private static object Summary(MenuLayout layout) =>
        layout.Sections.Select(s => new { s.Label, items = s.Items.Count }).ToList();

    internal static string ModuleName(MenuPage page)
    {
        if (page.Permission is null) return "General";   // open to everyone, e.g. the dashboard
        var code = Permissions.Find(page.Permission)?.ErpModule;
        return code is null ? "Administration" : ErpModules.Find(code)?.Name ?? code;
    }
}
