using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Production;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Production;

internal sealed class ProductionOrderConfiguration : IEntityTypeConfiguration<ProductionOrder>
{
    public void Configure(EntityTypeBuilder<ProductionOrder> b)
    {
        b.ToTable("ProductionOrders", t => t.HasCheckConstraint("CK_ProductionOrders_Qty",
            "[PlannedQty] > 0 AND [GoodQty] >= 0 AND [RejectedQty] >= 0 AND [LabourCost] >= 0 AND [ScrapValue] >= 0"));
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.OrderNo).HasMaxLength(40);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        foreach (var p in new[] { nameof(ProductionOrder.PlannedQty), nameof(ProductionOrder.GoodQty), nameof(ProductionOrder.RejectedQty) })
            b.Property(p).HasPrecision(18, 3);
        foreach (var p in new[] { nameof(ProductionOrder.MaterialCost), nameof(ProductionOrder.LabourCost), nameof(ProductionOrder.ScrapValue),
                     nameof(ProductionOrder.TotalCost) })
            b.Property(p).HasPrecision(18, 2);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.StandardUnitCost).HasPrecision(18, 4);
        b.HasIndex(x => new { x.TenantId, x.OrderNo }, "UX_ProductionOrders_No").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Status, x.Date });
        b.HasMany(x => x.Materials).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.OrderId }).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Issues).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.OrderId }).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Scrap).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.OrderId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductBom>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BomId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.RawStoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.FinishedStoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ContractorPartyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockBatch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.OutputBatchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.FinishEntryId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductionMaterialConfiguration : IEntityTypeConfiguration<ProductionMaterial>
{
    public void Configure(EntityTypeBuilder<ProductionMaterial> b)
    {
        b.ToTable("ProductionMaterials", t => t.HasCheckConstraint("CK_ProductionMaterials_Qty", "[PlannedQty] >= 0 AND [IssuedQty] >= 0 AND [IssuedValue] >= 0"));
        b.Property(x => x.PlannedQty).HasPrecision(18, 3);
        b.Property(x => x.IssuedQty).HasPrecision(18, 3);
        b.Property(x => x.IssuedValue).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.OrderId, x.LineNo }).IsUnique();
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductionIssueConfiguration : IEntityTypeConfiguration<ProductionIssue>
{
    public void Configure(EntityTypeBuilder<ProductionIssue> b)
    {
        b.ToTable("ProductionIssues", t => t.HasCheckConstraint("CK_ProductionIssues_Value", "[Value] >= 0"));
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.OrderId, x.Date });
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.JournalEntryId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductionScrapConfiguration : IEntityTypeConfiguration<ProductionScrap>
{
    public void Configure(EntityTypeBuilder<ProductionScrap> b)
    {
        b.ToTable("ProductionScrap", t => t.HasCheckConstraint("CK_ProductionScrap_Qty", "[Qty] > 0 AND [Rate] >= 0 AND [Value] >= 0"));
        b.Property(x => x.Qty).HasPrecision(18, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.OrderId });
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockBatch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BatchId }).OnDelete(DeleteBehavior.Restrict);
    }
}
