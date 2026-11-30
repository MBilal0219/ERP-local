using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Company.Branches;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Company.Branches;

public sealed record SaveBranchRequest(string Code, string Name, string? Address, string? City, string? Phone, bool IsActive = true)
{
    public SaveBranchCommand ToCommand() => new(Code, Name, Address, City, Phone, IsActive);
}

public sealed record SetUserBranchesRequest(IReadOnlyList<Guid> BranchIds, Guid? DefaultBranchId);

public sealed class SaveBranchRequestValidator : AbstractValidator<SaveBranchRequest>
{
    public SaveBranchRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Enter a short code.").Matches("^[A-Za-z0-9-]{1,20}$")
            .WithMessage("Up to 20 letters, digits or hyphens (e.g. LHR-1).");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the branch name.").MaximumLength(150);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(50);
    }
}

public sealed class SetUserBranchesRequestValidator : AbstractValidator<SetUserBranchesRequest>
{
    public SetUserBranchesRequestValidator() => RuleFor(x => x.BranchIds).NotNull().Must(b => b is null || b.Count <= 200);
}

/// <summary>ERP module 02 §3 — branches of the current tenant and the branches each user works in.</summary>
[ApiController]
[Route("api")]
public sealed class BranchesController(BranchService branches, UserBranchService userBranches) : ControllerBase
{
    [HttpGet("branches")]
    [HasPermission(Permissions.Branches.View)]
    public Task<IReadOnlyList<BranchItem>> List(CancellationToken ct) => branches.ListAsync(ct);

    [HttpGet("branches/{id:guid}")]
    [HasPermission(Permissions.Branches.View)]
    public Task<BranchItem> Get(Guid id, CancellationToken ct) => branches.GetAsync(id, ct);

    [HttpPost("branches")]
    [HasPermission(Permissions.Branches.Manage)]
    public async Task<IActionResult> Create(SaveBranchRequest body, CancellationToken ct) =>
        StatusCode(201, await branches.GetAsync(await branches.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("branches/{id:guid}")]
    [HasPermission(Permissions.Branches.Manage)]
    public async Task<BranchItem> Update(Guid id, SaveBranchRequest body, CancellationToken ct)
    {
        await branches.UpdateAsync(id, body.ToCommand(), ct);
        return await branches.GetAsync(id, ct);
    }

    [HttpDelete("branches/{id:guid}")]
    [HasPermission(Permissions.Branches.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await branches.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("users/{userId:guid}/branches")]
    [HasPermission(Permissions.Users.View)]
    public Task<UserBranches> UserBranches(Guid userId, CancellationToken ct) => userBranches.GetAsync(userId, ct);

    [HttpPut("users/{userId:guid}/branches")]
    [HasPermission(Permissions.Users.Manage)]
    public async Task<UserBranches> SetUserBranches(Guid userId, SetUserBranchesRequest body, CancellationToken ct)
    {
        await userBranches.SetAsync(userId, body.BranchIds, body.DefaultBranchId, ct);
        return await userBranches.GetAsync(userId, ct);
    }
}
