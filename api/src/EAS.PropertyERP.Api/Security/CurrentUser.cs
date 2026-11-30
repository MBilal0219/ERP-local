using System.Globalization;
using System.Security.Claims;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;

namespace EAS.PropertyERP.Api.Security;

/// <summary>Reads the validated JWT claims of the current request.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public Guid? UserId => ReadGuid(AuthClaims.Subject);
    public Guid? SessionId => ReadGuid(AuthClaims.SessionId);
    public Guid? TenantId => ReadGuid(AuthClaims.TenantId);
    public bool IsPlatform => Principal?.FindFirstValue(AuthClaims.Platform) == "1";
    public bool IsPasswordChange => Principal?.FindFirstValue(AuthClaims.PasswordChange) == "1";
    public bool IsPreAuth => Principal?.FindFirstValue(AuthClaims.PreAuth) == "1";

    public int? TokenVersion =>
        int.TryParse(Principal?.FindFirstValue(AuthClaims.TokenVersion), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tv)
            ? tv
            : null;

    public Guid RequireUserId() => UserId ?? throw Unauthorized();
    public Guid RequireSessionId() => SessionId ?? throw Unauthorized();

    private Guid? ReadGuid(string claim) =>
        Guid.TryParse(Principal?.FindFirstValue(claim), out var value) ? value : null;

    private static ProblemException Unauthorized() => ProblemException.Unauthorized("unauthorized", "Please log in.");
}
