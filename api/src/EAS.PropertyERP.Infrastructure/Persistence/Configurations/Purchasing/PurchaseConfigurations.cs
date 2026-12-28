using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> b)
    {
        b.ToTable("Purchases", t => t.HasCheckConstraint("CK_Purchases_Money",
            "[Subtotal] >= 0 AND [Discount] >= 0 AND [Freight] >= 0 AND [OtherCharges] >= 0 AND [Total] >= 0 AND [PaidAmount] >= 0"));
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.Kind).HasConversion<int>().HasDefaultValue(PurchaseKind.Direct).HasSentinel((PurchaseKind)0);   // old rows: direct
        b.Property(x => x.LandedBasis).HasConversion<int>();
        b.Property(x => x.PurchaseNo).HasMaxLength(40);
        b.Property(x => x.VendorBillNo).HasMaxLength(60);
        b.Property(x => x.BiltyNo).HasMaxLength(60);
        b.Property(x => x.VehicleNo).HasMaxLength(30);
        b.Property(x => x.GatePassNo).HasMaxLength(40);
        b.Property(x => x.DriverName).HasMaxLength(80);
        b.Property(x => x.Transporter).HasMaxLength(80);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        foreach (var p in new[] { nameof(Purchase.Subtotal), nameof(Purchase.Discount), nameof(Purchase.Freight), nameof(Purchase.OtherCharges),
                     nameof(Purchase.Total), nameof(Purchase.PaidAmount), nameof(Purchase.TaxTotal) })
            b.Property(p).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.PurchaseNo }, "UX_Purchases_No").IsUnique().HasFilter("[PurchaseNo] IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.VendorPartyId, x.Date });
        b.HasIndex(x => new { x.TenantId, x.Status, x.Date });
        b.HasIndex(x => new { x.TenantId, x.Kind, x.Status });
        b.HasMany(x => x.Lines).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.PurchaseId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.StoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VendorPartyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.PaidFromAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.JournalEntryId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.PaymentEntryId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseLineConfiguration : IEntityTypeConfiguration<PurchaseLine>
{
    public void Configure(EntityTypeBuilder<PurchaseLine> b)
    {
        b.ToTable("PurchaseLines", t => t.HasCheckConstraint("CK_PurchaseLines_Qty", "[Qty] > 0 AND [BaseQty] > 0 AND [Rate] >= 0 AND [Amount] >= 0"));
        b.Property(x => x.Qty).HasPrecision(18, 3);
        b.Property(x => x.Factor).HasPrecision(18, 6);
        b.Property(x => x.BaseQty).HasPrecision(18, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        b.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.LandedShare).HasPrecision(18, 2);
        b.Property(x => x.TaxPercent).HasPrecision(9, 4);
        b.Property(x => x.TaxAmount).HasPrecision(18, 2);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.BatchNo).HasMaxLength(60);
        b.Property(x => x.WeightSlipNo).HasMaxLength(60);
        b.Property(x => x.Notes).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.PurchaseId, x.LineNo }).IsUnique();
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductVariant>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VariantId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductUnitId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockBatch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BatchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PurchaseOrderLine>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.OrderLineId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PurchaseLine>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.GrnLineId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PurchaseLine>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ReturnOfLineId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.ToTable("PurchaseOrders", t => t.HasCheckConstraint("CK_PurchaseOrders_Total", "[Total] >= 0"));
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.OrderNo).HasMaxLength(40);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.OrderNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.VendorPartyId, x.Status });
        b.HasMany(x => x.Lines).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.OrderId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.StoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VendorPartyId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> b)
    {
        b.ToTable("PurchaseOrderLines", t => t.HasCheckConstraint("CK_PurchaseOrderLines_Qty", "[Qty] > 0 AND [BaseQty] > 0 AND [Rate] >= 0 AND [Amount] >= 0"));
        b.Property(x => x.Qty).HasPrecision(18, 3);
        b.Property(x => x.Factor).HasPrecision(18, 6);
        b.Property(x => x.BaseQty).HasPrecision(18, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.OrderId, x.LineNo }).IsUnique();
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductVariant>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VariantId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductUnitId }).OnDelete(DeleteBehavior.Restrict);
    }
}
