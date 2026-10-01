using EAS.PropertyERP.Core.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations;

internal sealed class PlazaConfiguration : IEntityTypeConfiguration<Plaza>
{
    public void Configure(EntityTypeBuilder<Plaza> b)
    {
        b.ToTable("Plazas");
        b.Property(p => p.Name).HasMaxLength(200).IsRequired();
        b.Property(p => p.Code).HasMaxLength(50);
        b.Property(p => p.Address).HasMaxLength(500);
        b.Property(p => p.City).HasMaxLength(100);
        b.Property(p => p.Notes).HasMaxLength(2000);
        b.HasIndex(p => new { p.TenantId, p.Name }).IsUnique().HasFilter("[DeletedAt] IS NULL");
    }
}

internal sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> b)
    {
        b.ToTable("Units");
        b.Property(u => u.UnitNo).HasMaxLength(50).IsRequired();
        b.Property(u => u.Floor).HasMaxLength(50);
        b.Property(u => u.Type).HasConversion<int>();
        b.Property(u => u.Status).HasConversion<int>();
        b.Property(u => u.AreaSqFt).HasPrecision(18, 2);
        b.Property(u => u.MonthlyRent).HasPrecision(18, 2);
        b.Property(u => u.SalePrice).HasPrecision(18, 2);
        b.Property(u => u.OccupantName).HasMaxLength(200);
        b.Property(u => u.Notes).HasMaxLength(2000);
        b.HasIndex(u => new { u.TenantId, u.PlazaId, u.UnitNo }).IsUnique().HasFilter("[DeletedAt] IS NULL");
        // Composite FK (M01 §3.3): a unit can only belong to a plaza of the same tenant.
        b.HasOne<Plaza>().WithMany().HasTenantForeignKey(u => new { u.TenantId, u.PlazaId }).OnDelete(DeleteBehavior.Restrict);
    }
}
