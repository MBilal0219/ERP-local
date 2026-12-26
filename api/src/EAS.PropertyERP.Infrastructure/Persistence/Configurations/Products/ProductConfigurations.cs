using EAS.PropertyERP.Core.Accounts;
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

internal sealed class MeasureCombinationConfiguration : IEntityTypeConfiguration<MeasureCombination>
{
    public void Configure(EntityTypeBuilder<MeasureCombination> b)
    {
        b.ToTable("MeasureCombinations");
        b.Property(x => x.Mode).HasConversion<int>();
        b.Property(x => x.Name).HasMaxLength(80).IsRequired();
        b.Property(x => x.Key).HasMaxLength(40).IsRequired();
        b.Property(x => x.Description).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_MeasureCombinations_Name").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Key }, "UX_MeasureCombinations_Key").IsUnique();
        b.HasIndex(x => x.TenantId, "UX_MeasureCombinations_Default").IsUnique().HasFilter("[IsDefault] = 1");
    }
}

internal sealed class InventorySettingsConfiguration : IEntityTypeConfiguration<InventorySettings>
{
    public void Configure(EntityTypeBuilder<InventorySettings> b)
    {
        b.ToTable("InventorySettings");
        b.HasKey(x => x.TenantId);
    }
}

internal sealed class FormFieldSettingConfiguration : IEntityTypeConfiguration<Core.Company.FormFieldSetting>
{
    public void Configure(EntityTypeBuilder<Core.Company.FormFieldSetting> b)
    {
        b.ToTable("FormFieldSettings");
        b.HasKey(x => new { x.TenantId, x.FormKey, x.FieldKey });
        b.Property(x => x.FormKey).HasMaxLength(Core.Company.FormFieldSetting.MaxKey);
        b.Property(x => x.FieldKey).HasMaxLength(Core.Company.FormFieldSetting.MaxKey);
        b.Property(x => x.Caption).HasMaxLength(60);
    }
}

internal sealed class MeasureCombinationLevelConfiguration : IEntityTypeConfiguration<MeasureCombinationLevel>
{
    public void Configure(EntityTypeBuilder<MeasureCombinationLevel> b)
    {
        b.ToTable("MeasureCombinationLevels", t => t.HasCheckConstraint("CK_MeasureCombinationLevels_Qty", "[Qty] IS NULL OR [Qty] > 0"));
        b.Property(x => x.Caption).HasMaxLength(60).IsRequired();
        b.Property(x => x.Qty).HasPrecision(28, 10);
        b.HasIndex(x => new { x.TenantId, x.CombinationId, x.SortOrder });
        b.HasOne<MeasureCombination>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.CombinationId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<MeasureUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.UnitId }).OnDelete(DeleteBehavior.Restrict);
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
            t.HasCheckConstraint("CK_Products_CostRate", "[CostRate] IS NULL OR [CostRate] >= 0");
            t.HasCheckConstraint("CK_Products_TaxPercent", "[TaxPercent] IS NULL OR ([TaxPercent] >= 0 AND [TaxPercent] <= 100)");
        });
        b.Property(x => x.Type).HasConversion<int>();
        b.Property(x => x.TaxCategory).HasConversion<int>();
        b.Property(x => x.LevelUnitCode).HasMaxLength(40);
        b.Property(x => x.Sku).HasMaxLength(40).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.NameUr).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.WeightPerPieceG).HasPrecision(18, 4);
        b.Property(x => x.ReorderLevel).HasPrecision(18, 3);
        b.Property(x => x.CostRate).HasPrecision(18, 4);
        b.Property(x => x.TaxPercent).HasPrecision(9, 4);
        b.Property(x => x.Brand).HasMaxLength(80);
        b.Property(x => x.HsCode).HasMaxLength(20);
        b.Property(x => x.MinimumLevel).HasPrecision(18, 3);
        b.Property(x => x.ExternalQr).HasMaxLength(500);
        b.HasOne<Party>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.PreferredVendorId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.Sku }, "UX_Products_Sku").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_Products_Name").IsUnique();
        b.HasOne<ProductCategory>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.CategoryId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductFamily>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.FamilyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MeasureUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BaseUnitId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MeasureCombination>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.MeasureCombinationId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> b)
    {
        b.ToTable("ProductImages");
        b.HasKey(x => new { x.TenantId, x.ProductId });
        b.Property(x => x.ContentType).HasMaxLength(40).IsRequired();
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Cascade);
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

internal sealed class ProductBomConfiguration : IEntityTypeConfiguration<ProductBom>
{
    public void Configure(EntityTypeBuilder<ProductBom> b)
    {
        b.ToTable("ProductBoms", t => t.HasCheckConstraint("CK_ProductBoms_Output", "[OutputQty] > 0 AND [Version] > 0"));
        b.Property(x => x.OutputQty).HasPrecision(18, 3);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasIndex(x => new { x.TenantId, x.ProductId, x.Version }, "UX_ProductBoms_Version").IsUnique();
        // One active version per product.
        b.HasIndex(x => new { x.TenantId, x.ProductId }, "UX_ProductBoms_Active").IsUnique().HasFilter("[IsActive] = 1");
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProductBomLineConfiguration : IEntityTypeConfiguration<ProductBomLine>
{
    public void Configure(EntityTypeBuilder<ProductBomLine> b)
    {
        b.ToTable("ProductBomLines", t =>
        {
            t.HasCheckConstraint("CK_ProductBomLines_Qty", "[Qty] > 0");
            t.HasCheckConstraint("CK_ProductBomLines_Scrap",
                "([ScrapProductId] IS NULL AND [ScrapQty] IS NULL) OR ([ScrapProductId] IS NOT NULL AND [ScrapQty] > 0)");
        });
        b.Property(x => x.Qty).HasPrecision(18, 4);
        b.Property(x => x.ScrapQty).HasPrecision(18, 4);
        b.HasIndex(x => new { x.TenantId, x.ComponentId });
        b.HasIndex(x => new { x.TenantId, x.ScrapProductId });
        b.HasOne<ProductBom>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BomId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ComponentId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductUnitId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ScrapProductId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductBomLabourConfiguration : IEntityTypeConfiguration<ProductBomLabour>
{
    public void Configure(EntityTypeBuilder<ProductBomLabour> b)
    {
        b.ToTable("ProductBomLabour", t => t.HasCheckConstraint("CK_ProductBomLabour_Rate",
            "[Rate] >= 0 AND (([RateType] = 1 AND [Hours] IS NULL) OR ([RateType] = 2 AND [Hours] > 0))"));
        b.Property(x => x.RateType).HasConversion<int>();
        b.Property(x => x.Operation).HasMaxLength(100).IsRequired();
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.Property(x => x.Hours).HasPrecision(18, 2);
        b.HasOne<ProductBom>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BomId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProductBomOverheadConfiguration : IEntityTypeConfiguration<ProductBomOverhead>
{
    public void Configure(EntityTypeBuilder<ProductBomOverhead> b)
    {
        b.ToTable("ProductBomOverheads", t => t.HasCheckConstraint("CK_ProductBomOverheads_Value", "[Value] >= 0"));
        b.Property(x => x.Basis).HasConversion<int>();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Value).HasPrecision(18, 4);
        b.HasOne<ProductBom>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BomId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class VariantAttributeConfiguration : IEntityTypeConfiguration<VariantAttribute>
{
    public void Configure(EntityTypeBuilder<VariantAttribute> b)
    {
        b.ToTable("VariantAttributes");
        b.Property(x => x.Name).HasMaxLength(60).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_VariantAttributes_Name").IsUnique();
    }
}

internal sealed class VariantAttributeValueConfiguration : IEntityTypeConfiguration<VariantAttributeValue>
{
    public void Configure(EntityTypeBuilder<VariantAttributeValue> b)
    {
        b.ToTable("VariantAttributeValues");
        b.Property(x => x.Value).HasMaxLength(60).IsRequired();
        b.Property(x => x.Code).HasMaxLength(10).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.AttributeId, x.Value }, "UX_VariantAttributeValues_Value").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.AttributeId, x.Code }, "UX_VariantAttributeValues_Code").IsUnique();
        b.HasOne<VariantAttribute>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.AttributeId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> b)
    {
        b.ToTable("ProductVariants", t =>
        {
            t.HasCheckConstraint("CK_ProductVariants_Weight", "[WeightPerPieceG] IS NULL OR [WeightPerPieceG] > 0");
            t.HasCheckConstraint("CK_ProductVariants_CostRate", "[CostRate] IS NULL OR [CostRate] >= 0");
            t.HasCheckConstraint("CK_ProductVariants_Prices",
                "([RetailPrice] IS NULL OR [RetailPrice] >= 0) AND ([WholesalePrice] IS NULL OR [WholesalePrice] >= 0) AND ([DealerPrice] IS NULL OR [DealerPrice] >= 0)");
        });
        b.Property(x => x.RetailPrice).HasPrecision(18, 4);
        b.Property(x => x.WholesalePrice).HasPrecision(18, 4);
        b.Property(x => x.DealerPrice).HasPrecision(18, 4);
        b.Property(x => x.Sku).HasMaxLength(40).IsRequired();
        b.Property(x => x.WeightPerPieceG).HasPrecision(18, 4);
        b.Property(x => x.CostRate).HasPrecision(18, 4);
        b.HasIndex(x => new { x.TenantId, x.Sku }, "UX_ProductVariants_Sku").IsUnique();
        // One default variant per product.
        b.HasIndex(x => new { x.TenantId, x.ProductId }, "UX_ProductVariants_Default").IsUnique().HasFilter("[IsDefault] = 1");
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProductVariantValueConfiguration : IEntityTypeConfiguration<ProductVariantValue>
{
    public void Configure(EntityTypeBuilder<ProductVariantValue> b)
    {
        b.ToTable("ProductVariantValues");
        b.HasKey(x => new { x.TenantId, x.VariantId, x.AttributeId });
        b.HasIndex(x => new { x.TenantId, x.ValueId });
        b.HasOne<ProductVariant>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VariantId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<VariantAttribute>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.AttributeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<VariantAttributeValue>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ValueId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BarcodeConfiguration : IEntityTypeConfiguration<Barcode>
{
    public void Configure(EntityTypeBuilder<Barcode> b)
    {
        b.ToTable("Barcodes", t => t.HasCheckConstraint("CK_Barcodes_Qty", "[Qty] > 0"));
        b.Property(x => x.Code).HasMaxLength(64).IsRequired();
        b.Property(x => x.Qty).HasPrecision(18, 6);
        b.Property(x => x.TargetType).HasConversion<int>();
        b.Property(x => x.Symbology).HasConversion<int>();
        b.Property(x => x.Source).HasConversion<int>();
        b.HasIndex(x => new { x.TenantId, x.Code }, "UX_Barcodes_Code").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.TargetType, x.TargetId });
        b.HasIndex(x => new { x.TenantId, x.ProductId });
        // Target ids are of several tables (variant, batch, store…), so no foreign key; a product's codes go with it.
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BarcodeSettingsConfiguration : IEntityTypeConfiguration<BarcodeSettings>
{
    public void Configure(EntityTypeBuilder<BarcodeSettings> b)
    {
        b.ToTable("BarcodeSettings");
        b.HasKey(x => x.TenantId);
        b.Property(x => x.ItemSymbology).HasConversion<int>();
        b.Property(x => x.ItemPattern).HasMaxLength(100).IsRequired();
        b.Property(x => x.Prefix).HasMaxLength(20);
        b.Property(x => x.Gs1Prefix).HasMaxLength(12);
    }
}

internal sealed class LabelTemplateConfiguration : IEntityTypeConfiguration<LabelTemplate>
{
    public void Configure(EntityTypeBuilder<LabelTemplate> b)
    {
        b.ToTable("LabelTemplates", t =>
        {
            t.HasCheckConstraint("CK_LabelTemplates_Width", "[WidthMm] > 0");
            t.HasCheckConstraint("CK_LabelTemplates_Height", "[HeightMm] > 0");
        });
        b.Property(x => x.Name).HasMaxLength(80).IsRequired();
        b.Property(x => x.TargetType).HasConversion<int>();
        b.Property(x => x.WidthMm).HasPrecision(7, 2);
        b.Property(x => x.HeightMm).HasPrecision(7, 2);
        b.Property(x => x.Design).IsRequired();
        b.Property(x => x.StarterKey).HasMaxLength(40);
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_LabelTemplates_Name").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.TargetType });
    }
}

internal sealed class PrinterProfileConfiguration : IEntityTypeConfiguration<PrinterProfile>
{
    public void Configure(EntityTypeBuilder<PrinterProfile> b)
    {
        b.ToTable("PrinterProfiles", t => t.HasCheckConstraint("CK_PrinterProfiles_Dpi", "[Dpi] IN (203, 300, 600)"));
        b.Property(x => x.Name).HasMaxLength(60).IsRequired();
        b.Property(x => x.Kind).HasConversion<int>();
        b.Property(x => x.OffsetXMm).HasPrecision(5, 2);
        b.Property(x => x.OffsetYMm).HasPrecision(5, 2);
        b.Property(x => x.Remarks).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.Name }, "UX_PrinterProfiles_Name").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.BranchId });
    }
}

internal sealed class LabelPrintLogConfiguration : IEntityTypeConfiguration<LabelPrintLog>
{
    public void Configure(EntityTypeBuilder<LabelPrintLog> b)
    {
        b.ToTable("LabelPrintLogs", t => t.HasCheckConstraint("CK_LabelPrintLogs_Labels", "[Labels] > 0"));
        b.Property(x => x.Source).HasMaxLength(20).IsRequired();
        b.Property(x => x.Summary).HasMaxLength(400);
        b.HasIndex(x => new { x.TenantId, x.TemplateId });
        b.HasIndex(x => new { x.TenantId, x.CreatedAt });
    }
}
