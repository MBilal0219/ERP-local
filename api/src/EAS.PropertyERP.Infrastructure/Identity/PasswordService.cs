using System.Text;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>Forgot / reset / change password (M02 §6.6–6.7). Every change bumps TokenVersion.</summary>
public sealed class PasswordService(
    UserManager<AppUser> users,
    AuthService auth,
    SessionService sessions,
    IEmailQueue emails,
    IAuditLogger audit,
    IOptions<AppOptions> app)
{
    /// <summary>Always succeeds from the caller's view; the email is queued so timing does not leak existence.</summary>
    public async Task ForgotPasswordAsync(string email, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null || !user.IsActive || user.PasswordHash is null) return;

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = $"{app.Value.PublicBaseUrl.TrimEnd('/')}/reset-password" +
                   $"?email={Uri.EscapeDataString(user.Email!)}&token={EncodeToken(token)}";
        emails.Enqueue(EmailTemplates.PasswordReset(user.Email!, link));
        await audit.WriteAsync(new AuditEntry(AuditActions.PasswordResetRequested, null, user.Id), ct);
    }

    public async Task ResetPasswordAsync(string email, string encodedToken, string newPassword, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(email);
        var token = DecodeToken(encodedToken);
        if (user is null || !user.IsActive || token is null) throw InvalidReset();

        var result = await users.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "InvalidToken")) throw InvalidReset();
            throw PasswordRejected(result);
        }

        await ClearForcedChangeAsync(user);
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await auth.BumpTokenVersionAsync(user.Id, ct);
        await sessions.RevokeAllForUserAsync(user.Id, "password_reset", ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PasswordReset, null, user.Id), ct);
    }

    /// <summary>Logs out every device (TokenVersion bump) and returns fresh tokens for the current one.</summary>
    public async Task<SessionTokens> ChangePasswordAsync(
        Guid userId, Guid? tenantId, string currentPassword, string newPassword, RequestInfo request, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString())
            ?? throw ProblemException.Unauthorized(AuthErrors.TokenRevoked, "Please log in again.");

        var result = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "PasswordMismatch"))
                throw ProblemException.BadRequest(AuthErrors.CurrentPasswordInvalid, "Current password is incorrect.");
            throw PasswordRejected(result);
        }

        await auth.BumpTokenVersionAsync(user.Id, ct);
        await sessions.RevokeAllForUserAsync(user.Id, "password_changed", ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PasswordChanged, tenantId, user.Id), ct);

        var fresh = await auth.ReloadUserAsync(user.Id, ct);
        return await sessions.StartAsync(fresh, tenantId, request, ct);
    }

    /// <summary>The user just chose their own password (email link).</summary>
    private async Task ClearForcedChangeAsync(AppUser user)
    {
        if (!user.MustChangePassword) return;
        user.MustChangePassword = false;
        await users.UpdateAsync(user);
    }

    public static ProblemException PasswordRejected(IdentityResult result) =>
        new(400, AuthErrors.PasswordInvalid, string.Join(" ", result.Errors.Select(e => e.Description)));

    private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string? DecodeToken(string encoded)
    {
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encoded)); }
        catch (FormatException) { return null; }
    }

    private static ProblemException InvalidReset() =>
        ProblemException.BadRequest(AuthErrors.InvalidReset, "This reset link is invalid or has expired.");
}
