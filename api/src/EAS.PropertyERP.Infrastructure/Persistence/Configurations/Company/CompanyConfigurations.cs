using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Company;

internal sealed class TenantModuleConfiguration : IEntityTypeConfiguration<TenantModule>
{
    public void Configure(EntityTypeBuilder<TenantModule> b)
    {
        b.ToTable("TenantModules");
        b.HasKey(m => new { m.TenantId, m.ModuleCode });
        b.Property(m => m.ModuleCode).HasMaxLength(30);
        b.HasOne<Tenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.ToTable("Branches");
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.Phone).HasMaxLength(50);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasIndex(x => x.TenantId, "UX_Branches_OneHeadOffice").IsUnique().HasFilter("[IsHeadOffice] = 1");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.DefaultCashAccountId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserBranchConfiguration : IEntityTypeConfiguration<UserBranch>
{
    public void Configure(EntityTypeBuilder<UserBranch> b)
    {
        b.ToTable("UserBranches");
        b.HasKey(x => new { x.TenantId, x.UserId, x.BranchId });
        b.HasIndex(x => new { x.TenantId, x.BranchId });
        b.HasIndex(x => new { x.TenantId, x.UserId }, "UX_UserBranches_OneDefault").IsUnique().HasFilter("[IsDefault] = 1");
        b.HasOne<Branch>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.BranchId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        // Only members of the tenant can be tied to its branches.
        b.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.UserId })
            .HasPrincipalKey(m => new { m.TenantId, m.UserId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
