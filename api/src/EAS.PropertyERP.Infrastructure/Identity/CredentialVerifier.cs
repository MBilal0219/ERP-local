using EAS.PropertyERP.Core.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>
/// Email + password check shared by login and existing-user invite acceptance.
/// Identity lockout (5 → 15 min), per-email attempt limit, uniform error, and a dummy
/// hash for unknown emails so response time does not reveal whether an account exists.
/// </summary>
public sealed class CredentialVerifier(
    UserManager<AppUser> users,
    IPasswordHasher<AppUser> hasher,
    IMemoryCache cache,
    IOptions<AuthOptions> options)
{
    private static readonly AppUser DummyUser = new() { FullName = "dummy" };
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(DummyUser, SecureToken.Generate(16)));

    /// <summary>Returns the user when the password is correct; otherwise throws 401 invalid_credentials.</summary>
    public async Task<AppUser> VerifyAsync(string email, string password)
    {
        EnforceEmailRateLimit(email);

        var user = await users.FindByEmailAsync(email);
        if (user is null || !user.IsActive || user.PasswordHash is null || await users.IsLockedOutAsync(user))
        {
            BurnHash(password);
            throw InvalidCredentials();
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            throw InvalidCredentials();
        }

        if (await users.GetAccessFailedCountAsync(user) > 0)
            await users.ResetAccessFailedCountAsync(user);

        return user;
    }

    private void BurnHash(string password) => hasher.VerifyHashedPassword(DummyUser, DummyHash.Value, password);

    private void EnforceEmailRateLimit(string email)
    {
        var key = $"auth:login-attempts:{email.Trim().ToUpperInvariant()}";
        var counter = cache.GetOrCreate(key, e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return new AttemptCounter();
        })!;
        if (Interlocked.Increment(ref counter.Count) > options.Value.LoginAttemptsPerEmailPerMinute)
            throw ProblemException.TooManyRequests(AuthErrors.TooManyAttempts, "Too many attempts. Try again in a minute.");
    }

    private static ProblemException InvalidCredentials() =>
        ProblemException.Unauthorized(AuthErrors.InvalidCredentials, "Invalid email or password.");

    private sealed class AttemptCounter
    {
        public int Count;
    }
}
