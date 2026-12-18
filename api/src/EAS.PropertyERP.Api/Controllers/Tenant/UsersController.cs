using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Access;
using EAS.PropertyERP.Modules.Navigation;
using EAS.PropertyERP.Core.Navigation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Tenant;

/// <summary>M03 §7 — users of the current organization.</summary>
[ApiController]
[Route("api/users")]
public sealed class UsersController(UserManagementService users, UserAccessService access, UserMenuService menus) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Users.View)]
    public Task<PagedResult<UserListItem>> List([FromQuery] ListQuery query, CancellationToken ct) =>
        users.ListAsync(query.Search, query.ToPage(), ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Users.View)]
    public Task<UserListItem> Get(Guid id, CancellationToken ct) => users.GetAsync(id, ct);

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        await users.RemoveAsync(id, ct);
        return NoContent();
    }

    [HttpPost("invite")]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<IActionResult> Invite(InviteUserRequest body, CancellationToken ct)
    {
        var userId = await users.InviteAsync(new InviteUserCommand(body.Email, body.FullName, body.RoleIds ?? [], body.BranchIds), ct);
        return StatusCode(201, new { userId });
    }

    [HttpPost]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<IActionResult> Create(CreateUserRequest body, CancellationToken ct)
    {
        var userId = await users.CreateWithPasswordAsync(new CreateUserCommand(body.Email, body.FullName, body.Password, body.RoleIds ?? [], body.BranchIds), ct);
        return StatusCode(201, new { userId });
    }

    [HttpPut("{id:guid}/roles")]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<IActionResult> UpdateRoles(Guid id, UpdateUserRolesRequest body, CancellationToken ct)
    {
        await users.UpdateRolesAsync(id, body.RoleIds, ct);
        return NoContent();
    }

    /// <summary>ERP module 02b: what the user's roles give, their own Grant / Deny, and the result.</summary>
    [HttpGet("{id:guid}/access")]
    [HasPermission(Permissions.Roles.View)]
    public Task<UserAccess> GetAccess(Guid id, CancellationToken ct) => access.GetAsync(id, ct);

    [HttpPut("{id:guid}/access")]
    [HasPermission(Permissions.Roles.Manage)]
    public Task<UserAccess> SetAccess(Guid id, SetUserAccessRequest body, CancellationToken ct) =>
        access.SetAsync(id, body.Grant ?? [], body.Deny ?? [], ct);

    /// <summary>This person's sidebar: which role's sidebar they get and pages hidden or added for them (ERP module 02b).</summary>
    [HttpGet("{id:guid}/menu")]
    [HasPermission(Permissions.Users.Manage)]
    public Task<UserMenu> GetMenu(Guid id, CancellationToken ct) => menus.GetAsync(id, ct);

    [HttpPut("{id:guid}/menu")]
    [HasPermission(Permissions.Users.Manage)]
    public Task<UserMenu> SetMenu(Guid id, SetUserMenuRequest body, CancellationToken ct) =>
        menus.SetAsync(id, body.MenuRoleId, new UserMenuChanges(body.Hide ?? [], body.Add ?? []), ct);

    [HttpPost("{id:guid}/deactivate")]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        await users.DeactivateAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/reactivate")]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<IActionResult> Reactivate(Guid id, CancellationToken ct)
    {
        await users.ReactivateAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/resend-invite")]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<IActionResult> ResendInvite(Guid id, CancellationToken ct)
    {
        await users.ResendInviteAsync(id, ct);
        return NoContent();
    }
}
