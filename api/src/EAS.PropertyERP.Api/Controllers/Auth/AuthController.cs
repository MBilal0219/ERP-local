using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Api.Controllers.Auth;

/// <summary>M02 §9. Thin: all rules live in the Infrastructure auth services.</summary>
[ApiController]
[Route("api/auth")]
[EnableRateLimiting(RateLimits.AuthSession)]
public sealed class AuthController(
    AuthService auth,
    SessionService sessions,
    AccountSessionService accountSessions,
    PasswordService passwords,
    InviteService invites,
    ICurrentUser current,
    IOptions<AppOptions> app) : ControllerBase
{
    private RequestInfo Info => new(HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<LoginResponse> Login(LoginRequest body, CancellationToken ct) =>
        Respond(await auth.LoginAsync(body.Email.Trim(), body.Password, Info, ct));

    /// <summary>M02 §6.7a: the password was typed by an administrator; choose your own, then you are signed in.</summary>
    [HttpPost("password/first-change")]
    [Authorize(Policy = AuthPolicies.PasswordChange)]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<LoginResponse> FirstPasswordChange(FirstPasswordChangeRequest body, CancellationToken ct) =>
        Respond(await auth.FirstPasswordChangeAsync(current.RequireUserId(), current.TokenVersion ?? -1, body.NewPassword, Info, ct));

    private LoginResponse Respond(LoginResult result)
    {
        if (result.PasswordChange is { } change)
            return new LoginResponse(false, null, null, null, null, null, true, change.Token, change.ExpiresAt);
        if (result.RequiresTenantSelection)
            return new LoginResponse(true, null, null, result.Tenants, result.PreAuth!.Token, result.PreAuth.ExpiresAt);

        var tokens = Issue(result.Tokens!);
        return new LoginResponse(false, tokens.AccessToken, tokens.ExpiresAt, null, null, null);
    }

    [HttpPost("select-tenant")]
    [Authorize(Policy = AuthPolicies.PreAuth)]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<TokenResponse> SelectTenant(SelectTenantRequest body, CancellationToken ct) =>
        Issue(await auth.SelectTenantAsync(current.RequireUserId(), current.TokenVersion ?? -1, body.TenantId, Info, ct));

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<TokenResponse> Refresh(CancellationToken ct)
    {
        AuthCookies.EnsureSameOrigin(Request, app);
        if (!Request.Cookies.TryGetValue(AuthCookies.RefreshCookie, out var raw) || string.IsNullOrEmpty(raw))
            throw ProblemException.Unauthorized(AuthErrors.RefreshMissing, "Please log in.");

        try
        {
            return Issue(await sessions.RefreshAsync(raw, ct));
        }
        catch (ProblemException ex) when (ex.Code != AuthErrors.RefreshRace)
        {
            AuthCookies.Clear(Response);   // dead session: drop the cookie; on a race keep it (another tab owns the new one)
            throw;
        }
    }

    [HttpPost("switch-tenant")]
    public async Task<TokenResponse> SwitchTenant(SwitchTenantRequest body, CancellationToken ct) =>
        Issue(await auth.SwitchTenantAsync(current.RequireUserId(), current.RequireSessionId(), body.TenantId, Info, ct));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await auth.LogoutAsync(current.RequireUserId(), current.RequireSessionId(), current.TenantId, ct);
        AuthCookies.Clear(Response);
        return NoContent();
    }

    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        await auth.LogoutAllAsync(current.RequireUserId(), current.TenantId, ct);
        AuthCookies.Clear(Response);
        return NoContent();
    }

    /// <summary>M02 §6.5a: every device signed in to my account, the current one first.</summary>
    [HttpGet("sessions")]
    public Task<IReadOnlyList<AccountSession>> Sessions(CancellationToken ct) =>
        accountSessions.ListAsync(current.RequireUserId(), current.RequireSessionId(), ct);

    /// <summary>Signs one of my other devices out at once. 404 for the current device or a session that is not mine.</summary>
    [HttpDelete("sessions/{id:guid}")]
    public async Task<IActionResult> RevokeSession(Guid id, CancellationToken ct)
    {
        await accountSessions.RevokeAsync(current.RequireUserId(), current.RequireSessionId(), current.TenantId, id, ct);
        return NoContent();
    }

    /// <summary>Signs out every other device; this one stays signed in.</summary>
    [HttpPost("sessions/revoke-others")]
    public async Task<RevokeOthersResponse> RevokeOtherSessions(CancellationToken ct) =>
        new(await accountSessions.RevokeOthersAsync(current.RequireUserId(), current.RequireSessionId(), current.TenantId, ct));

    [HttpGet("me")]
    public Task<MeResult> Me(CancellationToken ct) => auth.GetMeAsync(current.RequireUserId(), current.RequireSessionId(), ct);

    [HttpGet("invite/{token}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public Task<InviteInfo> GetInvite(string token, CancellationToken ct) => invites.GetAsync(token, ct);

    [HttpPost("invite/accept")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<TokenResponse> AcceptInvite(AcceptInviteRequest body, CancellationToken ct) =>
        Issue(await invites.AcceptNewUserAsync(body.Token, body.FullName, body.Password, Info, ct));

    [HttpPost("invite/accept-existing")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<TokenResponse> AcceptExistingInvite(AcceptExistingInviteRequest body, CancellationToken ct) =>
        Issue(await invites.AcceptExistingUserAsync(body.Token, body.Password, Info, ct));

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest body, CancellationToken ct)
    {
        await passwords.ForgotPasswordAsync(body.Email.Trim(), ct);
        return Ok(new { message = "If an account exists for that email, a reset link has been sent." });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest body, CancellationToken ct)
    {
        await passwords.ResetPasswordAsync(body.Email.Trim(), body.Token, body.NewPassword, ct);
        AuthCookies.Clear(Response);
        return NoContent();
    }

    [HttpPost("change-password")]
    [EnableRateLimiting(RateLimits.AuthStrict)]
    public async Task<TokenResponse> ChangePassword(ChangePasswordRequest body, CancellationToken ct) =>
        Issue(await passwords.ChangePasswordAsync(current.RequireUserId(), current.TenantId, body.CurrentPassword, body.NewPassword, Info, ct));

    private TokenResponse Issue(SessionTokens tokens)
    {
        AuthCookies.SetRefresh(Response, tokens);
        return new TokenResponse(tokens.AccessToken, tokens.AccessTokenExpiresAt);
    }
}
