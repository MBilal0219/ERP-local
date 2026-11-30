using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Email;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>
/// Tenant invitations (M02 §6.5). Creating an invite adds an inactive membership; accepting
/// activates it and logs the user in. Existing users must prove their password (decision Q6).
/// </summary>
public sealed class InviteService(
    AppDbContext db,
    UserManager<AppUser> users,
    CredentialVerifier credentials,
    AuthService auth,
    AuthStateCache authCache,
    IEmailQueue emails,
    IAuditLogger audit,
    IClock clock,
    IOptions<AuthOptions> authOptions,
    IOptions<AppOptions> app)
{
    /// <summary>
    /// Used by provisioning, user management and the dev seeder (the raw token is never returned over HTTP).
    /// <paramref name="sendEmail"/> = false lets a transactional caller send the email only after commit
    /// (<see cref="SendInviteEmail"/>).
    /// </summary>
    public async Task<CreatedInvite> CreateAsync(
        Guid tenantId, string email, string? fullName, Guid invitedByUserId,
        bool asOwner = false, bool sendEmail = true, CancellationToken ct = default)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct)
            ?? throw ProblemException.NotFound("tenant_not_found", "Organization not found.");
        var now = clock.UtcNow;

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser
            {
                Id = Uuid.New(),
                UserName = email,
                Email = email,
                FullName = string.IsNullOrWhiteSpace(fullName) ? email : fullName.Trim(),
                EmailConfirmed = false,
                CreatedAt = now,
            };
            var created = await users.CreateAsync(user);
            if (!created.Succeeded) throw PasswordService.PasswordRejected(created);
        }
        else if (user.IsPlatformAdmin)
        {
            throw ProblemException.BadRequest(AuthErrors.PlatformAdminNoMembership, "Platform administrators cannot join an organization.");
        }

        var membership = await db.TenantMemberships.FirstOrDefaultAsync(m => m.TenantId == tenantId && m.UserId == user.Id, ct);
        if (membership is { IsActive: true })
            throw new ProblemException(409, AuthErrors.AlreadyMember, "This person is already a member.");
        if (membership is null)
        {
            db.TenantMemberships.Add(new TenantMembership
            {
                Id = Uuid.New(), TenantId = tenantId, UserId = user.Id, IsOwner = asOwner, IsActive = false, JoinedAt = now,
            });
        }
        else
        {
            membership.DeactivatedAt = null;   // re-invited: back to "Invited"
        }

        await db.UserInvites
            .Where(i => i.TenantId == tenantId && i.UserId == user.Id && i.AcceptedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now), ct);

        var raw = SecureToken.Generate(32);
        var invite = new UserInvite
        {
            Id = Uuid.New(),
            TenantId = tenantId,
            UserId = user.Id,
            TokenHash = SecureToken.Hash(raw),
            CreatedAt = now,
            ExpiresAt = now.AddHours(authOptions.Value.InviteLifetimeHours),
            InvitedByUserId = invitedByUserId,
        };
        db.UserInvites.Add(invite);
        await db.SaveChangesAsync(ct);

        var result = new CreatedInvite(invite.Id, user.Id, raw, email, tenant.Name);
        if (sendEmail) SendInviteEmail(result);
        return result;
    }

    /// <summary>
    /// D11: creates a NEW login with a password typed by an administrator, active at once, with a forced change at first
    /// sign-in. An existing person's password is never overwritten. No email is sent; the password is never stored or audited.
    /// </summary>
    public async Task<Guid> CreateWithPasswordAsync(Guid tenantId, string email, string fullName, string password, bool asOwner = false, CancellationToken ct = default)
    {
        if (await users.FindByEmailAsync(email) is not null)
            throw new ProblemException(409, AuthErrors.PasswordSetNotAllowed, "This email already has a login. Send an invitation instead.");
        var now = clock.UtcNow;
        var user = new AppUser
        {
            Id = Uuid.New(), UserName = email, Email = email, FullName = fullName.Trim(), EmailConfirmed = false, MustChangePassword = true, CreatedAt = now,
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded) throw PasswordService.PasswordRejected(created);
        db.TenantMemberships.Add(new TenantMembership { Id = Uuid.New(), TenantId = tenantId, UserId = user.Id, IsOwner = asOwner, IsActive = true, JoinedAt = now });
        await db.SaveChangesAsync(ct);
        return user.Id;
    }

    public void SendInviteEmail(CreatedInvite invite)
    {
        var link = $"{app.Value.PublicBaseUrl.TrimEnd('/')}/accept-invite?token={invite.RawToken}";
        emails.Enqueue(EmailTemplates.Invite(invite.Email, invite.TenantName, link, authOptions.Value.InviteLifetimeHours));
    }

    public async Task<InviteInfo> GetAsync(string rawToken, CancellationToken ct = default)
    {
        var (invite, user, tenant) = await LoadValidAsync(rawToken, ct);
        return new InviteInfo(user.Email!, tenant.Name, user.PasswordHash is not null);
    }

    public async Task<SessionTokens> AcceptNewUserAsync(string rawToken, string fullName, string password, RequestInfo request, CancellationToken ct = default)
    {
        var (invite, user, tenant) = await LoadValidAsync(rawToken, ct);
        if (user.PasswordHash is not null)
            throw ProblemException.BadRequest(AuthErrors.InviteRequiresLogin, "You already have an account. Log in to accept.");

        user.FullName = fullName.Trim();
        user.EmailConfirmed = true;
        var added = await users.AddPasswordAsync(user, password);
        if (!added.Succeeded) throw PasswordService.PasswordRejected(added);

        return await CompleteAsync(invite, user, tenant, request, ct);
    }

    public async Task<SessionTokens> AcceptExistingUserAsync(string rawToken, string password, RequestInfo request, CancellationToken ct = default)
    {
        var (invite, user, tenant) = await LoadValidAsync(rawToken, ct);
        if (user.PasswordHash is null)
            throw ProblemException.BadRequest(AuthErrors.InviteNewUserOnly, "Set your name and password to accept.");

        var verified = await credentials.VerifyAsync(user.Email!, password);
        if (verified.MustChangePassword)
            throw ProblemException.Forbidden(AuthErrors.PasswordChangeRequired, "Sign in once and choose your own password, then open this invitation again.");
        return await CompleteAsync(invite, verified, tenant, request, ct);
    }

    private async Task<SessionTokens> CompleteAsync(UserInvite invite, AppUser user, Tenant tenant, RequestInfo request, CancellationToken ct)
    {
        if (tenant.Status != TenantStatus.Active)
            throw ProblemException.Forbidden(AuthErrors.TenantNotAvailable, "This organization is not available.");

        var now = clock.UtcNow;
        var membership = await db.TenantMemberships.FirstAsync(m => m.TenantId == invite.TenantId && m.UserId == user.Id, ct);
        membership.IsActive = true;
        membership.DeactivatedAt = null;
        membership.JoinedAt = now;
        db.UserInvites.Attach(invite);
        invite.AcceptedAt = now;
        await db.SaveChangesAsync(ct);
        authCache.InvalidateMembership(invite.TenantId, user.Id);

        await audit.WriteAsync(new AuditEntry(AuditActions.InviteAccepted, invite.TenantId, user.Id, "UserInvite", invite.Id), ct);
        return await auth.StartLoggedInSessionAsync(user, invite.TenantId, request, ct);
    }

    private async Task<(UserInvite Invite, AppUser User, Tenant Tenant)> LoadValidAsync(string rawToken, CancellationToken ct)
    {
        var hash = SecureToken.Hash(rawToken);
        var invite = await db.UserInvites.AsNoTracking().FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
        if (invite is null || !invite.IsValid(clock.UtcNow)) throw InviteInvalid();

        var user = await users.FindByIdAsync(invite.UserId.ToString());
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == invite.TenantId, ct);
        if (user is null || !user.IsActive || tenant is null) throw InviteInvalid();
        return (invite, user, tenant);
    }

    private static ProblemException InviteInvalid() =>
        ProblemException.NotFound(AuthErrors.InviteInvalid, "This invitation is invalid or has expired.");
}
