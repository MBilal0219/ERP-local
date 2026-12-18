using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Access;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Tenant;

/// <summary>M03 §7 — roles, the permission catalog and the audit log of the current organization.</summary>
[ApiController]
[Route("api")]
public sealed class RolesController(RoleService roles, UserAccessService access, AuditQueryService audit) : ControllerBase
{
    [HttpGet("roles")]
    [HasPermission(Permissions.Roles.View)]
    public Task<IReadOnlyList<RoleDetails>> List(CancellationToken ct) => roles.ListAsync(ct);

    [HttpGet("roles/{id:guid}")]
    [HasPermission(Permissions.Roles.View)]
    public Task<RoleDetails> Get(Guid id, CancellationToken ct) => roles.GetAsync(id, ct);

    [HttpPost("roles")]
    [HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> Create(SaveRoleRequest body, CancellationToken ct)
    {
        var role = await roles.CreateAsync(ToCommand(body), ct);
        return StatusCode(201, role);
    }

    [HttpPut("roles/{id:guid}")]
    [HasPermission(Permissions.Roles.Manage)]
    public Task<RoleDetails> Update(Guid id, SaveRoleRequest body, CancellationToken ct) => roles.UpdateAsync(id, ToCommand(body), ct);

    [HttpDelete("roles/{id:guid}")]
    [HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await roles.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Catalog of the enabled modules, grouped by module (for the role editor's permission matrix).</summary>
    [HttpGet("permissions")]
    [HasPermission(Permissions.Roles.View)]
    public Task<IReadOnlyList<PermissionGroup>> Catalog(CancellationToken ct) => roles.CatalogAsync(ct);

    /// <summary>ERP module 02b: the same catalog drawn as module → page → permissions, for the access matrices.</summary>
    [HttpGet("access/catalog")]
    [HasPermission(Permissions.Roles.View)]
    public Task<IReadOnlyList<AccessModule>> AccessCatalog(CancellationToken ct) => access.CatalogAsync(ct);

    [HttpGet("audit")]
    [HasPermission(Permissions.Audit.View)]
    public Task<PagedResult<AuditItem>> Audit([FromQuery] AuditQuery query, CancellationToken ct) => audit.ListAsync(query, ct);

    private static SaveRoleCommand ToCommand(SaveRoleRequest body) => new(body.Name, body.Description, body.Permissions ?? []);
}
