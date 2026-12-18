using EAS.PropertyERP.Core.Common;
using FluentValidation;

namespace EAS.PropertyERP.Api.Controllers.Tenant;

public sealed record InviteUserRequest(string Email, string? FullName, IReadOnlyList<Guid>? RoleIds, IReadOnlyList<Guid>? BranchIds = null);
public sealed record CreateUserRequest(string Email, string FullName, string Password, IReadOnlyList<Guid>? RoleIds, IReadOnlyList<Guid>? BranchIds = null);
public sealed record UpdateUserRolesRequest(IReadOnlyList<Guid> RoleIds);
public sealed record SaveRoleRequest(string Name, string? Description, IReadOnlyList<string>? Permissions);

public sealed class InviteUserRequestValidator : AbstractValidator<InviteUserRequest>
{
    public InviteUserRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("Enter an email.").MaximumLength(256).EmailAddress().WithMessage("Enter a valid email.");
        RuleFor(x => x.FullName).MaximumLength(200);
        RuleFor(x => x.RoleIds).Must(r => r is null || r.Count <= 50);
        RuleFor(x => x.BranchIds).Must(b => b is null || b.Count <= 200);
    }
}

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("Enter an email.").MaximumLength(256).EmailAddress().WithMessage("Enter a valid email.");
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Enter the full name.").MaximumLength(200);
        RuleFor(x => x.Password).NotEmpty().WithMessage("Choose a password.").MinimumLength(10).WithMessage("Use at least 10 characters.").MaximumLength(200);
        RuleFor(x => x.RoleIds).Must(r => r is null || r.Count <= 50);
        RuleFor(x => x.BranchIds).Must(b => b is null || b.Count <= 200);
    }
}

public sealed class UpdateUserRolesRequestValidator : AbstractValidator<UpdateUserRolesRequest>
{
    public UpdateUserRolesRequestValidator() => RuleFor(x => x.RoleIds).NotNull().Must(r => r.Count <= 50);
}

public sealed class SaveRoleRequestValidator : AbstractValidator<SaveRoleRequest>
{
    public SaveRoleRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter a role name.").MaximumLength(100);
        RuleFor(x => x.Description).MaximumLength(300);
        RuleFor(x => x.Permissions).Must(p => p is null || p.Count <= 500);
    }
}

public sealed class ListQuery
{
    public string? Search { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
    public PageRequest ToPage() => new(Page, PageSize);
}

public sealed class ListQueryValidator : AbstractValidator<ListQuery>
{
    public ListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, PageRequest.MaxPageSize);
        RuleFor(x => x.Search).MaximumLength(100);
    }
}

public sealed record SetUserAccessRequest(IReadOnlyList<string>? Grant, IReadOnlyList<string>? Deny);

/// <param name="MenuRoleId">"Sidebar from": one of the person's roles, or null for the usual rule.</param>
public sealed record SetUserMenuRequest(Guid? MenuRoleId, IReadOnlyList<string>? Hide, IReadOnlyList<EAS.PropertyERP.Core.Navigation.UserMenuAdd>? Add);
