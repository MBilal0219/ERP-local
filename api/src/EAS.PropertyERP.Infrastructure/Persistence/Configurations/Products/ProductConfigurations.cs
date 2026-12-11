using EAS.PropertyERP.Core.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Products;

internal sealed class MeasureUnitConfiguration : IEntityTypeConfiguration<MeasureUnit>
{
    public void Configure(EntityTypeBuilder<MeasureUnit> b)
    {
        b.ToTable("MeasureUnits", t =>
        {
            t.HasCheckConstraint("CK_MeasureUnits_Factor", "[DefQty] > 0 AND [GroupFactor] > 0");
            t.HasCheckConstraint("CK_MeasureUnits_Base", "([IsGroupBase] = 1 AND [DefUnitId] IS NULL AND [GroupFactor] = 1) OR ([IsGroupBase] = 0 AND [DefUnitId] IS NOT NULL)");
        });
        b.Property(x => x.Group).HasConversion<int>();
        b.Property(x => x.Name).HasMaxLength(60).IsRequired();
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.DefQty).HasPrecision(28, 10);
        b.Property(x => x.GroupFactor).HasPrecision(28, 10);
        b.HasIndex(x => new { x.TenantId, x.Code }, "UX_MeasureUnits_Code").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_MeasureUnits_Name").IsUnique();
        // One smallest unit per group.
        b.HasIndex(x => new { x.TenantId, x.Group }, "UX_MeasureUnits_GroupBase").IsUnique().HasFilter("[IsGroupBase] = 1");
        b.HasOne<MeasureUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.DefUnitId }).OnDelete(DeleteBehavior.Restrict);
    }
}
