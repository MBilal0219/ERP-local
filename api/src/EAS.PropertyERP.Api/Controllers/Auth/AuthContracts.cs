using EAS.PropertyERP.Infrastructure.Identity;
using FluentValidation;

namespace EAS.PropertyERP.Api.Controllers.Auth;

public sealed record LoginRequest(string Email, string Password);
public sealed record SelectTenantRequest(Guid TenantId);
public sealed record SwitchTenantRequest(Guid TenantId);
public sealed record RevokeOthersResponse(int Revoked);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record FirstPasswordChangeRequest(string NewPassword);
public sealed record AcceptInviteRequest(string Token, string FullName, string Password);
public sealed record AcceptExistingInviteRequest(string Token, string Password);

/// <summary>Access token for the in-memory store. The refresh token is only ever set as a cookie.</summary>
public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

public sealed record LoginResponse(
    bool RequiresTenantSelection,
    string? AccessToken,
    DateTimeOffset? ExpiresAt,
    IReadOnlyList<TenantOption>? Tenants,
    string? PreAuthToken,
    DateTimeOffset? PreAuthExpiresAt,
    bool RequiresPasswordChange = false,
    string? ChangeToken = null,
    DateTimeOffset? ChangeExpiresAt = null);

internal static class Rules
{
    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Enter your email.").MaximumLength(256).EmailAddress().WithMessage("Enter a valid email.");

    public static IRuleBuilderOptions<T, string> PasswordInput<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Enter your password.").MaximumLength(200);

    /// <summary>Only shape checks here; the full policy (length 10, 3 classes, common list) is enforced by Identity.</summary>
    public static IRuleBuilderOptions<T, string> NewPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Choose a password.").MinimumLength(10).WithMessage("Use at least 10 characters.").MaximumLength(200);

    public static IRuleBuilderOptions<T, string> OpaqueToken<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(2048);
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Password).PasswordInput();
    }
}

public sealed class SelectTenantRequestValidator : AbstractValidator<SelectTenantRequest>
{
    public SelectTenantRequestValidator() => RuleFor(x => x.TenantId).NotEmpty();
}

public sealed class SwitchTenantRequestValidator : AbstractValidator<SwitchTenantRequest>
{
    public SwitchTenantRequestValidator() => RuleFor(x => x.TenantId).NotEmpty();
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator() => RuleFor(x => x.Email).ValidEmail();
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Token).OpaqueToken();
        RuleFor(x => x.NewPassword).NewPassword();
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).PasswordInput();
        RuleFor(x => x.NewPassword).NewPassword()
            .NotEqual(x => x.CurrentPassword).WithMessage("The new password must be different.");
    }
}

public sealed class FirstPasswordChangeRequestValidator : AbstractValidator<FirstPasswordChangeRequest>
{
    public FirstPasswordChangeRequestValidator() => RuleFor(x => x.NewPassword).NewPassword();
}

public sealed class AcceptInviteRequestValidator : AbstractValidator<AcceptInviteRequest>
{
    public AcceptInviteRequestValidator()
    {
        RuleFor(x => x.Token).OpaqueToken();
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Enter your full name.").MaximumLength(200);
        RuleFor(x => x.Password).NewPassword();
    }
}

public sealed class AcceptExistingInviteRequestValidator : AbstractValidator<AcceptExistingInviteRequest>
{
    public AcceptExistingInviteRequestValidator()
    {
        RuleFor(x => x.Token).OpaqueToken();
        RuleFor(x => x.Password).PasswordInput();
    }
}
