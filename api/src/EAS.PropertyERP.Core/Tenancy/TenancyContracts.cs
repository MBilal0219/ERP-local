namespace EAS.PropertyERP.Core.Tenancy;

public enum TenantStatus { Active = 1, Suspended = 2, Closed = 3 }

/// <summary>
/// Marks a tenant-owned table: TenantId NOT NULL, named query filter "Tenant",
/// SQL RLS predicates, composite FKs (TenantId, XId). TenantId is stamped by
/// SaveChanges from ITenantContext and is immutable after insert.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

/// <summary>Where the current request or job runs. TenantId comes ONLY from the validated JWT "tid" claim.</summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
    Guid? UserId { get; }
    bool IsPlatform { get; }
    Guid? ImpersonatorUserId { get; }   // M01-D1, deferred
    bool HasTenant => TenantId.HasValue;
}

public interface ITenantContextSetter
{
    void SetTenant(Guid tenantId, Guid userId);
    void SetPlatform(Guid userId);
}

/// <summary>A tenant-owned row was written without a tenant context (fail closed).</summary>
public sealed class TenantContextMissingException()
    : InvalidOperationException("No tenant context: tenant-owned data cannot be written.");

/// <summary>A write tried to target another tenant or to change TenantId.</summary>
public sealed class CrossTenantWriteException()
    : InvalidOperationException("Cross-tenant write rejected.");
