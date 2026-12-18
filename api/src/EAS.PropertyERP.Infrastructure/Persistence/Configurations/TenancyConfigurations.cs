using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("Tenants");
        b.Property(t => t.Name).HasMaxLength(200).IsRequired();
        b.Property(t => t.Code).HasMaxLength(64).IsRequired();
        // A deleted tenant frees its code for reuse.
        b.HasIndex(t => t.Code).IsUnique().HasFilter("[DeletedAt] IS NULL");
        b.Property(t => t.Status).HasConversion<int>();
        b.Property(t => t.PlanCode).HasMaxLength(64);
        b.Property(t => t.SuspensionReason).HasMaxLength(500);
        b.HasOne<AppUser>().WithMany().HasForeignKey(t => t.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Organization>().WithMany().HasForeignKey(t => t.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> b)
    {
        b.ToTable("Organizations");
        b.Property(o => o.Name).HasMaxLength(200).IsRequired();
        b.HasIndex(o => o.Name).IsUnique().HasFilter("[DeletedAt] IS NULL");
        b.Property(o => o.LegalName).HasMaxLength(200);
        b.Property(o => o.ContactName).HasMaxLength(200);
        b.Property(o => o.Email).HasMaxLength(256);
        b.Property(o => o.Phone).HasMaxLength(50);
        b.Property(o => o.Address).HasMaxLength(500);
        b.Property(o => o.City).HasMaxLength(100);
        b.Property(o => o.Country).HasMaxLength(100);
        b.Property(o => o.TaxNumber).HasMaxLength(50);
        b.Property(o => o.Notes).HasMaxLength(2000);
        b.HasOne<AppUser>().WithMany().HasForeignKey(o => o.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TenantMembershipConfiguration : IEntityTypeConfiguration<TenantMembership>
{
    public void Configure(EntityTypeBuilder<TenantMembership> b)
    {
        b.ToTable("TenantMemberships");
        b.HasIndex(m => new { m.TenantId, m.UserId }).IsUnique();
        b.HasIndex(m => m.UserId);
        // Exactly one owner per tenant.
        b.HasIndex(m => m.TenantId).IsUnique().HasFilter("[IsOwner] = 1").HasDatabaseName("UX_TenantMemberships_Owner");
        b.HasOne<Tenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLog");
        b.Property(a => a.Action).HasMaxLength(100).IsRequired();
        b.Property(a => a.EntityType).HasMaxLength(100);
        b.Property(a => a.Ip).HasMaxLength(64);
        b.Property(a => a.UserAgent).HasMaxLength(512);
        b.HasIndex(a => new { a.TenantId, a.At });
    }
}

internal sealed class PlatformAuditLogConfiguration : IEntityTypeConfiguration<PlatformAuditLog>
{
    public void Configure(EntityTypeBuilder<PlatformAuditLog> b)
    {
        b.ToTable("PlatformAuditLog");
        b.Property(a => a.Action).HasMaxLength(100).IsRequired();
        b.Property(a => a.EntityType).HasMaxLength(100);
        b.Property(a => a.Ip).HasMaxLength(64);
        b.Property(a => a.UserAgent).HasMaxLength(512);
        b.HasIndex(a => a.At);
    }
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Core.Notifications.Notification>
{
    public void Configure(EntityTypeBuilder<Core.Notifications.Notification> b)
    {
        b.ToTable("Notifications");
        b.Property(x => x.Kind).HasConversion<int>();
        b.Property(x => x.Action).HasMaxLength(80).IsRequired();
        b.Property(x => x.Title).HasMaxLength(Core.Notifications.Notification.TitleMax).IsRequired();
        b.Property(x => x.Body).HasMaxLength(Core.Notifications.Notification.BodyMax);
        b.Property(x => x.Link).HasMaxLength(200);
        b.Property(x => x.EntityType).HasMaxLength(60);
        // The bell: a user's newest first, and their unread count.
        b.HasIndex(x => new { x.TenantId, x.UserId, x.CreatedAt });
        b.HasIndex(x => new { x.TenantId, x.UserId, x.ReadAt });
    }
}
