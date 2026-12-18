using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations;

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> b)
    {
        b.ToTable("Permissions");
        b.HasKey(p => p.Code);
        b.Property(p => p.Code).HasMaxLength(100);
        b.Property(p => p.Module).HasMaxLength(50).IsRequired();
        b.Property(p => p.Description).HasMaxLength(300).IsRequired();
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.ToTable("Roles");
        b.Property(r => r.Name).HasMaxLength(100).IsRequired();
        b.Property(r => r.NormalizedName).HasMaxLength(100).IsRequired();
        b.Property(r => r.Description).HasMaxLength(300);
        b.HasIndex(r => new { r.TenantId, r.NormalizedName }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> b)
    {
        b.ToTable("RolePermissions");
        b.HasKey(rp => new { rp.TenantId, rp.RoleId, rp.PermissionCode });
        b.Property(rp => rp.PermissionCode).HasMaxLength(100);
        // Composite FK (M01 §3.3): a role permission can only point at a role of the same tenant.
        b.HasOne<Role>().WithMany()
            .HasForeignKey(rp => new { rp.TenantId, rp.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Permission>().WithMany().HasForeignKey(rp => rp.PermissionCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.ToTable("UserRoles");
        b.HasKey(ur => new { ur.TenantId, ur.UserId, ur.RoleId });
        b.HasIndex(ur => new { ur.TenantId, ur.RoleId });
        b.HasOne<Role>().WithMany()
            .HasForeignKey(ur => new { ur.TenantId, ur.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Restrict);
        // Only members of the tenant can hold its roles: (TenantId, UserId) → TenantMemberships(TenantId, UserId).
        b.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(ur => new { ur.TenantId, ur.UserId })
            .HasPrincipalKey(m => new { m.TenantId, m.UserId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserPlazaAccessConfiguration : IEntityTypeConfiguration<UserPlazaAccess>
{
    public void Configure(EntityTypeBuilder<UserPlazaAccess> b)
    {
        b.ToTable("UserPlazaAccess");
        b.HasKey(a => new { a.TenantId, a.UserId, a.PlazaId });
        b.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.UserId })
            .HasPrincipalKey(m => new { m.TenantId, m.UserId })
            .OnDelete(DeleteBehavior.Restrict);
        // PlazaId FK is added by M04 when the Plazas table exists.
    }
}

internal sealed class UserPermissionOverrideConfiguration : IEntityTypeConfiguration<UserPermissionOverride>
{
    public void Configure(EntityTypeBuilder<UserPermissionOverride> b)
    {
        b.ToTable("UserPermissionOverrides");
        b.HasKey(x => new { x.TenantId, x.UserId, x.PermissionCode });
        b.Property(x => x.PermissionCode).HasMaxLength(100);
        b.Property(x => x.Effect).HasConversion<int>();
        b.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.UserId })
            .HasPrincipalKey(m => new { m.TenantId, m.UserId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserMenuSettingsConfiguration : IEntityTypeConfiguration<EAS.PropertyERP.Core.Navigation.UserMenuSettings>
{
    public void Configure(EntityTypeBuilder<EAS.PropertyERP.Core.Navigation.UserMenuSettings> b)
    {
        b.ToTable("UserMenuSettings");
        b.HasKey(x => new { x.TenantId, x.UserId });
        b.Property(x => x.ChangesJson).HasMaxLength(20000);
        // MenuRoleId has no foreign key: a role the person no longer has is ignored when the sidebar is read.
        b.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.UserId })
            .HasPrincipalKey(m => new { m.TenantId, m.UserId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MenuTemplateConfiguration : IEntityTypeConfiguration<EAS.PropertyERP.Core.Navigation.MenuTemplate>
{
    public void Configure(EntityTypeBuilder<EAS.PropertyERP.Core.Navigation.MenuTemplate> b)
    {
        b.ToTable("MenuTemplates");   // global (platform only), like TenantModules: no TenantId, no RLS
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(80);
        b.HasIndex(x => x.Name).IsUnique();
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}

internal sealed class MenuLayoutRecordConfiguration : IEntityTypeConfiguration<EAS.PropertyERP.Core.Navigation.MenuLayoutRecord>
{
    public void Configure(EntityTypeBuilder<EAS.PropertyERP.Core.Navigation.MenuLayoutRecord> b)
    {
        b.ToTable("MenuLayouts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        // One company layout (RoleId null) and at most one per role.
        b.HasIndex(x => new { x.TenantId, x.RoleId }).IsUnique().HasFilter("[RoleId] IS NOT NULL");
        b.HasIndex(x => x.TenantId).IsUnique().HasFilter("[RoleId] IS NULL").HasDatabaseName("IX_MenuLayouts_Company");
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<Role>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
