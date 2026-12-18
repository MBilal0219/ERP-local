using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Navigation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Tenant;

public sealed record SaveMenuDraftRequest(MenuLayout Layout, int Version);
public sealed record MenuVersionRequest(int Version);
public sealed record MenuPreviewRequest(MenuLayout Layout, Guid? RoleId, Guid? UserId);

/// <summary>
/// ERP module 02b — the sidebar designer. <c>{scope}</c> is <c>company</c> or a role id. Drafts autosave; publish makes a
/// sidebar live for everyone it applies to.
/// </summary>
[ApiController]
[Route("api/menu")]
[RequireModule(ErpModules.SidebarDesign)]
[HasPermission(Permissions.Menu.Design)]
public sealed class MenuController(MenuDesignService menus) : ControllerBase
{
    [HttpGet("catalog")]
    public Task<MenuDesignCatalog> Catalog(CancellationToken ct) => menus.CatalogAsync(ct);

    [HttpGet("layouts/{scope}")]
    public Task<MenuLayoutState> Get(string scope, CancellationToken ct) => menus.GetAsync(Role(scope), ct);

    [HttpPut("layouts/{scope}/draft")]
    public Task<MenuLayoutState> SaveDraft(string scope, SaveMenuDraftRequest body, CancellationToken ct) =>
        menus.SaveDraftAsync(Role(scope), body.Layout, body.Version, ct);

    [HttpPost("layouts/{scope}/publish")]
    public Task<MenuLayoutState> Publish(string scope, MenuVersionRequest body, CancellationToken ct) =>
        menus.PublishAsync(Role(scope), body.Version, ct);

    [HttpPost("layouts/{scope}/discard")]
    public Task<MenuLayoutState> Discard(string scope, MenuVersionRequest body, CancellationToken ct) =>
        menus.DiscardDraftAsync(Role(scope), body.Version, ct);

    /// <summary>The role uses the company sidebar again.</summary>
    [HttpDelete("layouts/{roleId:guid}")]
    public Task<MenuLayoutState> RemoveRoleLayout(Guid roleId, CancellationToken ct) => menus.RemoveRoleLayoutAsync(roleId, ct);

    [HttpPost("preview")]
    public Task<IReadOnlyList<MenuSectionView>> Preview(MenuPreviewRequest body, CancellationToken ct) =>
        menus.PreviewAsync(body.Layout, body.RoleId, body.UserId, ct);

    private static Guid? Role(string scope) =>
        scope == "company" ? null
        : Guid.TryParse(scope, out var id) ? id
        : throw ProblemException.NotFound("menu_scope_unknown", "Use 'company' or a role id.");
}
