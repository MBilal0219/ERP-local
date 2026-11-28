using System.Linq.Expressions;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence;

public static class TenantModelConventions
{
    /// <summary>
    /// For every ITenantOwned entity: named query filter "Tenant" (e => e.TenantId == ctx.CurrentTenantId),
    /// an index on TenantId, and an alternate key (TenantId, Id) so dependents can use composite FKs.
    /// </summary>
    public static void ApplyTenantConventions(this ModelBuilder builder, AppDbContext context)
    {
        var tenantOwned = builder.Model.GetEntityTypes()
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType) && t.BaseType is null)
            .ToList();

        foreach (var entityType in tenantOwned)
        {
            var clr = entityType.ClrType;
            var e = Expression.Parameter(clr, "e");
            // Constant of the context instance: EF replaces it with the executing context, so the
            // filter always reads the current request's tenant (not the one that built the model).
            var body = Expression.Equal(
                Expression.Property(e, nameof(ITenantOwned.TenantId)),
                Expression.Property(Expression.Constant(context), nameof(AppDbContext.CurrentTenantId)));

            var entity = builder.Entity(clr);
            entity.HasQueryFilter(AppDbContext.TenantFilter, Expression.Lambda(body, e));
            entity.HasIndex(nameof(ITenantOwned.TenantId));

            if (entityType.FindProperty("Id") is not null && entityType.FindPrimaryKey()?.Properties is [{ Name: "Id" }])
                entity.HasAlternateKey(nameof(ITenantOwned.TenantId), "Id");
        }
    }

    /// <summary>
    /// Composite FK convention (M01 §3.3): dependent (TenantId, XId) → principal (TenantId, Id).
    /// Makes cross-tenant references impossible at the database level.
    /// </summary>
    public static ReferenceCollectionBuilder<TPrincipal, TDependent> HasTenantForeignKey<TPrincipal, TDependent>(
        this ReferenceCollectionBuilder<TPrincipal, TDependent> relation,
        Expression<Func<TDependent, object?>> dependentKey)
        where TPrincipal : class, ITenantOwned
        where TDependent : class, ITenantOwned
        => relation.HasForeignKey(dependentKey).HasPrincipalKey("TenantId", "Id");
}
