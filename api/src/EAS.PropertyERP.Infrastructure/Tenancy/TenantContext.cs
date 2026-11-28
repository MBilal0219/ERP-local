using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Infrastructure.Tenancy;

/// <summary>
/// Scoped. Set once per request by TenantResolutionMiddleware (from the validated JWT),
/// or by a job/scope that runs work for a specific tenant. Starts empty = fail closed.
/// </summary>
public sealed class TenantContext : ITenantContext, ITenantContextSetter
{
    public Guid? TenantId { get; private set; }
    public Guid? UserId { get; private set; }
    public bool IsPlatform { get; private set; }
    public Guid? ImpersonatorUserId => null;

    public void SetTenant(Guid tenantId, Guid userId)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant id must not be empty.", nameof(tenantId));
        TenantId = tenantId;
        UserId = userId;
        IsPlatform = false;
    }

    public void SetPlatform(Guid userId)
    {
        TenantId = null;
        UserId = userId;
        IsPlatform = true;
    }
}
