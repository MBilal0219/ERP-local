using System.Text;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EAS.PropertyERP.Infrastructure.Identity;

public sealed record IssuedToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Issues the JWT variants (M02 §5): tenant (tid), platform (plt=1), pre-auth (pre=1), password change (pwc=1).
/// Claims: sub, name, tv, sid, jti + variant claim. No roles, no permissions.
/// </summary>
public sealed class TokenService(IOptions<AuthOptions> options, IClock clock)
{
    private readonly AuthOptions _options = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public static SymmetricSecurityKey CreateKey(string signingKey) => new(Encoding.UTF8.GetBytes(signingKey));

    public IssuedToken CreateSessionToken(AppUser user, Guid sessionId, Guid? tenantId)
    {
        var claims = BaseClaims(user);
        claims[AuthClaims.SessionId] = sessionId.ToString();
        if (tenantId is { } tid) claims[AuthClaims.TenantId] = tid.ToString();
        else if (user.IsPlatformAdmin) claims[AuthClaims.Platform] = "1";
        else throw new InvalidOperationException("A non-platform session requires a tenant.");

        return Create(claims, TimeSpan.FromMinutes(_options.AccessTokenMinutes));
    }

    public IssuedToken CreatePreAuthToken(AppUser user)
    {
        var claims = BaseClaims(user);
        claims[AuthClaims.PreAuth] = "1";
        return Create(claims, TimeSpan.FromMinutes(_options.PreAuthTokenMinutes));
    }

    /// <summary>Accepted by POST /api/auth/password/first-change only.</summary>
    public IssuedToken CreatePasswordChangeToken(AppUser user)
    {
        var claims = BaseClaims(user);
        claims[AuthClaims.PasswordChange] = "1";
        return Create(claims, TimeSpan.FromMinutes(_options.PasswordChangeTokenMinutes));
    }

    private static Dictionary<string, object> BaseClaims(AppUser user) => new()
    {
        [AuthClaims.Subject] = user.Id.ToString(),
        [AuthClaims.Name] = user.FullName,
        [AuthClaims.TokenVersion] = user.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [JwtRegisteredClaimNames.Jti] = Uuid.New().ToString(),
    };

    private IssuedToken Create(Dictionary<string, object> claims, TimeSpan lifetime)
    {
        var now = clock.UtcNow;
        var expires = now.Add(lifetime);
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Claims = claims,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(CreateKey(_options.SigningKey), SecurityAlgorithms.HmacSha256),
        });
        return new IssuedToken(token, expires);
    }
}
