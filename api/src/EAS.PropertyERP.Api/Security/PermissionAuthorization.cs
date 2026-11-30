using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Api.Security;

/// <summary>
/// [HasPermission(Permissions.Users.Manage)] → policy "perm:Users.Manage" (M03 §5.1). Several codes = any of them;
/// several attributes = all of them. Never check role names.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(params string[] anyOf) : AuthorizeAttribute(PolicyPrefix + string.Join('|', anyOf))
{
    public const string PolicyPrefix = "perm:";
    public IReadOnlyList<string> AnyOf { get; } = anyOf;
}

public sealed record PermissionRequirement(IReadOnlyList<string> AnyOf) : IAuthorizationRequirement;

/// <summary>Builds "perm:*" policies on the fly: a session token + the permission requirement.</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
            return await base.GetPolicyAsync(policyName);

        var codes = policyName[HasPermissionAttribute.PolicyPrefix.Length..].Split('|');
        if (codes.FirstOrDefault(c => !Permissions.Exists(c)) is { } unknown)
            throw new InvalidOperationException($"Unknown permission '{unknown}' — add it to the Permissions catalog.");

        return new AuthorizationPolicyBuilder()
            .Combine(AuthPolicies.Session)
            .AddRequirements(new PermissionRequirement(codes))
            .Build();
    }
}

/// <summary>Resolves permissions server-side via IPermissionService (cached). Requires a tenant context.</summary>
public sealed class PermissionHandler(ITenantContext tenant, IPermissionService permissions) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (tenant.TenantId is not { } tenantId || tenant.UserId is not { } userId) return;
        var granted = await permissions.GetAsync(tenantId, userId);
        if (requirement.AnyOf.Any(granted.Contains))
            context.Succeed(requirement);
    }
}
