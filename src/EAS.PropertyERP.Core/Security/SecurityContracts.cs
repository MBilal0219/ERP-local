namespace EAS.PropertyERP.Core.Security;

/// <summary>JWT claim names. Permissions are never in the token (resolved server-side, M03).</summary>
public static class AuthClaims
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string TenantId = "tid";
    public const string Platform = "plt";
    public const string PreAuth = "pre";
    public const string TokenVersion = "tv";
    public const string SessionId = "sid";
}

/// <summary>Claims of the authenticated caller. For tenant authority use ITenantContext (validated), not this.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    Guid? SessionId { get; }
    Guid? TenantId { get; }
    bool IsPlatform { get; }
    bool IsPreAuth { get; }
    int? TokenVersion { get; }

    Guid RequireUserId();
    Guid RequireSessionId();
}
