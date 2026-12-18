using EAS.PropertyERP.Api.Controllers.Tenant;
using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Modules.Navigation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Platform;

public sealed record CreateMenuTemplateRequest(string Name, Guid? CopyOf);
public sealed record RenameMenuTemplateRequest(string Name);
public sealed record ApplyMenuTemplateRequest(Guid TemplateId);

/// <summary>
/// ERP module 02b step 5, EAS staff: sidebar templates and each tenant's company sidebar. The <c>…/menu-templates/{id}</c>
/// and <c>…/tenants/{id}/menu</c> routes repeat the designer's contract (<c>catalog</c>, <c>layouts/company</c>, <c>draft</c>,
/// <c>preview</c>), so one designer screen serves the company admin, EAS staff and templates. The SIDEBAR_DESIGN module
/// only limits the tenant's own admins: EAS staff can always edit.
/// </summary>
[ApiController]
[Route("api/platform")]
[Authorize(Policy = AuthPolicies.PlatformAdmin)]
public sealed class PlatformMenuController(MenuTemplateService templates) : ControllerBase
{
    // ── templates ────────────────────────────────────────────────────────────

    [HttpGet("menu-templates")]
    public Task<IReadOnlyList<MenuTemplateItem>> List(CancellationToken ct) => templates.ListAsync(ct);

    [HttpPost("menu-templates")]
    public Task<MenuTemplateItem> Create(CreateMenuTemplateRequest body, CancellationToken ct) => templates.CreateAsync(body.Name, body.CopyOf, ct);

    [HttpPut("menu-templates/{id:guid}")]
    public Task<MenuTemplateItem> Rename(Guid id, RenameMenuTemplateRequest body, CancellationToken ct) => templates.RenameAsync(id, body.Name, ct);

    [HttpDelete("menu-templates/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await templates.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("menu-templates/{id:guid}/catalog")]
    public Task<MenuDesignCatalog> TemplateCatalog(Guid id, CancellationToken ct) => templates.TemplateCatalogAsync(id, ct);

    [HttpGet("menu-templates/{id:guid}/layouts/company")]
    public Task<MenuLayoutState> TemplateLayout(Guid id, CancellationToken ct) => templates.TemplateStateAsync(id, ct);

    [HttpPut("menu-templates/{id:guid}/layouts/company/draft")]
    public Task<MenuLayoutState> SaveTemplate(Guid id, SaveMenuDraftRequest body, CancellationToken ct) =>
        templates.SaveTemplateAsync(id, body.Layout, body.Version, ct);

    /// <summary>A template shown as someone who may open every page.</summary>
    [HttpPost("menu-templates/{id:guid}/preview")]
    public IReadOnlyList<MenuSectionView> PreviewTemplate(Guid id, MenuPreviewRequest body)
    {
        MenuDesignService.ThrowIfInvalid(body.Layout);
        return MenuResolver.Resolve(body.Layout, _ => true);
    }

    // ── one tenant's company sidebar ─────────────────────────────────────────

    [HttpGet("tenants/{tenantId:guid}/menu")]
    public Task<TenantMenuSummary> TenantSummary(Guid tenantId, CancellationToken ct) => templates.TenantSummaryAsync(tenantId, ct);

    [HttpPost("tenants/{tenantId:guid}/menu/apply-template")]
    public Task<MenuLayoutState> ApplyTemplate(Guid tenantId, ApplyMenuTemplateRequest body, CancellationToken ct) =>
        templates.ApplyTemplateAsync(tenantId, body.TemplateId, ct);

    [HttpGet("tenants/{tenantId:guid}/menu/catalog")]
    public async Task<MenuDesignCatalog> TenantCatalog(Guid tenantId, CancellationToken ct)
    {
        var catalog = await templates.InTenantAsync(tenantId, (m, _) => m.CatalogAsync(ct), ct);
        return catalog with { Roles = [] };   // EAS staff design the company sidebar; role sidebars are the company's business
    }

    [HttpGet("tenants/{tenantId:guid}/menu/layouts/company")]
    public Task<MenuLayoutState> TenantLayout(Guid tenantId, CancellationToken ct) =>
        templates.InTenantAsync(tenantId, (m, _) => m.GetAsync(null, ct), ct);

    [HttpPut("tenants/{tenantId:guid}/menu/layouts/company/draft")]
    public Task<MenuLayoutState> TenantDraft(Guid tenantId, SaveMenuDraftRequest body, CancellationToken ct) =>
        templates.InTenantAsync(tenantId, (m, _) => m.SaveDraftAsync(null, body.Layout, body.Version, ct), ct);

    [HttpPost("tenants/{tenantId:guid}/menu/layouts/company/publish")]
    public Task<MenuLayoutState> TenantPublish(Guid tenantId, MenuVersionRequest body, CancellationToken ct) =>
        templates.InTenantAsync(tenantId, (m, _) => m.PublishAsync(null, body.Version, ct), ct);

    [HttpPost("tenants/{tenantId:guid}/menu/layouts/company/discard")]
    public Task<MenuLayoutState> TenantDiscard(Guid tenantId, MenuVersionRequest body, CancellationToken ct) =>
        templates.InTenantAsync(tenantId, (m, _) => m.DiscardDraftAsync(null, body.Version, ct), ct);

    [HttpPost("tenants/{tenantId:guid}/menu/preview")]
    public Task<IReadOnlyList<MenuSectionView>> TenantPreview(Guid tenantId, MenuPreviewRequest body, CancellationToken ct) =>
        templates.InTenantAsync(tenantId, (m, _) => m.PreviewAsync(body.Layout, null, null, ct), ct);
}
