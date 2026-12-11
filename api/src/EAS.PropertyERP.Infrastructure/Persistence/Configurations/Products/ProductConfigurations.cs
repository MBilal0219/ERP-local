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

internal sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> b)
    {
        b.ToTable("ProductCategories");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        // One name per parent (SQL Server treats the NULL parent as one value: top-level names are unique too).
        b.HasIndex(x => new { x.TenantId, x.ParentId, x.Name }, "UX_ProductCategories_Name").IsUnique();
        b.HasOne<ProductCategory>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ParentId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductFamilyConfiguration : IEntityTypeConfiguration<ProductFamily>
{
    public void Configure(EntityTypeBuilder<ProductFamily> b)
    {
        b.ToTable("ProductFamilies");
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_ProductFamilies_Name").IsUnique();
        b.HasOne<ProductCategory>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.CategoryId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("Products", t =>
        {
            t.HasCheckConstraint("CK_Products_Weight", "[WeightPerPieceG] IS NULL OR [WeightPerPieceG] > 0");
            t.HasCheckConstraint("CK_Products_Reorder", "[ReorderLevel] IS NULL OR [ReorderLevel] >= 0");
        });
        b.Property(x => x.Type).HasConversion<int>();
        b.Property(x => x.Sku).HasMaxLength(40).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.NameUr).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.WeightPerPieceG).HasPrecision(18, 4);
        b.Property(x => x.ReorderLevel).HasPrecision(18, 3);
        b.HasIndex(x => new { x.TenantId, x.Sku }, "UX_Products_Sku").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_Products_Name").IsUnique();
        b.HasOne<ProductCategory>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.CategoryId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductFamily>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.FamilyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MeasureUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BaseUnitId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductAttributeConfiguration : IEntityTypeConfiguration<ProductAttribute>
{
    public void Configure(EntityTypeBuilder<ProductAttribute> b)
    {
        b.ToTable("ProductAttributes");
        b.HasKey(x => new { x.TenantId, x.ProductId, x.Name });
        b.Property(x => x.Name).HasMaxLength(60).IsRequired();
        b.Property(x => x.Value).HasMaxLength(200).IsRequired();
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProductBranchConfiguration : IEntityTypeConfiguration<ProductBranch>
{
    public void Configure(EntityTypeBuilder<ProductBranch> b)
    {
        b.ToTable("ProductBranches");
        b.HasKey(x => new { x.TenantId, x.ProductId, x.BranchId });
        b.HasIndex(x => new { x.TenantId, x.BranchId });
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Core.Company.Branch>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.BranchId }).HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductUnitConfiguration : IEntityTypeConfiguration<ProductUnit>
{
    public void Configure(EntityTypeBuilder<ProductUnit> b)
    {
        b.ToTable("ProductUnits", t =>
        {
            t.HasCheckConstraint("CK_ProductUnits_Kind",
                "([Kind] = 1 AND [UnitId] IS NOT NULL AND [PackName] IS NULL) OR ([Kind] = 2 AND [UnitId] IS NULL AND [PackName] IS NOT NULL AND [GroupFactor] IS NOT NULL)");
            t.HasCheckConstraint("CK_ProductUnits_Factor", "([DefQty] IS NULL OR [DefQty] > 0) AND ([GroupFactor] IS NULL OR [GroupFactor] > 0)");
        });
        b.Property(x => x.Kind).HasConversion<int>();
        b.Property(x => x.Group).HasConversion<int>();
        b.Property(x => x.PackName).HasMaxLength(60);
        b.Property(x => x.DefRef).HasMaxLength(80);
        b.Property(x => x.DefText).HasMaxLength(200);
        b.Property(x => x.DefQty).HasPrecision(28, 10);
        b.Property(x => x.GroupFactor).HasPrecision(28, 10);
        b.HasIndex(x => new { x.TenantId, x.ProductId, x.UnitId }, "UX_ProductUnits_Unit").IsUnique().HasFilter("[UnitId] IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.ProductId, x.PackName }, "UX_ProductUnits_Pack").IsUnique().HasFilter("[PackName] IS NOT NULL");
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<MeasureUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.UnitId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductUnitPriceConfiguration : IEntityTypeConfiguration<ProductUnitPrice>
{
    public void Configure(EntityTypeBuilder<ProductUnitPrice> b)
    {
        b.ToTable("ProductUnitPrices", t => t.HasCheckConstraint("CK_ProductUnitPrices_Price", "[Price] >= 0"));
        b.HasKey(x => new { x.TenantId, x.ProductUnitId, x.PriceList });
        b.Property(x => x.PriceList).HasConversion<int>();
        b.Property(x => x.Price).HasPrecision(18, 4);
        b.HasOne<ProductUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductUnitId }).OnDelete(DeleteBehavior.Cascade);
    }
}
