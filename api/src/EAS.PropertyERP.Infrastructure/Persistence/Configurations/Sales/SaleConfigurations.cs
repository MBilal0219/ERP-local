using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Core.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class SaleInvoiceConfiguration : IEntityTypeConfiguration<SaleInvoice>
{
    public void Configure(EntityTypeBuilder<SaleInvoice> b)
    {
        b.ToTable("SaleInvoices", t => t.HasCheckConstraint("CK_SaleInvoices_Money",
            "[Discount] >= 0 AND [Freight] >= 0 AND (([Total] >= 0 AND [ReceivedAmount] >= 0 AND [ReceivedAmount] <= [Total]) OR ([Total] < 0 AND [ReceivedAmount] <= 0 AND [ReceivedAmount] >= [Total]))"));
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.Kind).HasConversion<int>();
        b.Property(x => x.PriceList).HasConversion<int>();
        b.Property(x => x.InvoiceNo).HasMaxLength(40);
        b.Property(x => x.WalkInName).HasMaxLength(150);
        b.Property(x => x.WalkInPhone).HasMaxLength(30);
        b.Property(x => x.CustomerRef).HasMaxLength(60);
        b.Property(x => x.BiltyNo).HasMaxLength(60);
        b.Property(x => x.VehicleNo).HasMaxLength(30);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        foreach (var p in new[] { nameof(SaleInvoice.Subtotal), nameof(SaleInvoice.Discount), nameof(SaleInvoice.Freight), nameof(SaleInvoice.Total),
                     nameof(SaleInvoice.ReceivedAmount), nameof(SaleInvoice.CostTotal), nameof(SaleInvoice.TaxTotal) })
            b.Property(p).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.InvoiceNo }, "UX_SaleInvoices_No").IsUnique().HasFilter("[InvoiceNo] IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.CustomerPartyId, x.Date });
        b.HasIndex(x => new { x.TenantId, x.Status, x.Date });
        b.HasMany(x => x.Lines).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.SaleInvoiceId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.StoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.CustomerPartyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ReceivedAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.JournalEntryId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ReceiptEntryId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SaleLineConfiguration : IEntityTypeConfiguration<SaleLine>
{
    public void Configure(EntityTypeBuilder<SaleLine> b)
    {
        b.ToTable("SaleLines", t => t.HasCheckConstraint("CK_SaleLines_Qty", "[Qty] > 0 AND [BaseQty] > 0 AND [Rate] >= 0 AND [Amount] >= 0"));
        b.Property(x => x.Qty).HasPrecision(18, 3);
        b.Property(x => x.Factor).HasPrecision(18, 6);
        b.Property(x => x.BaseQty).HasPrecision(18, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        b.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.TaxPercent).HasPrecision(9, 4);
        b.Property(x => x.TaxAmount).HasPrecision(18, 2);
        b.Property(x => x.CostAmount).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.SaleInvoiceId, x.LineNo }).IsUnique();
        b.HasMany(x => x.Batches).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.SaleLineId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductVariant>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VariantId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductUnitId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockBatch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BatchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SaleLine>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ReturnOfLineId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SaleLineBatchConfiguration : IEntityTypeConfiguration<SaleLineBatch>
{
    public void Configure(EntityTypeBuilder<SaleLineBatch> b)
    {
        b.ToTable("SaleLineBatches", t => t.HasCheckConstraint("CK_SaleLineBatches_Qty", "[BaseQty] > 0 AND [Value] >= 0"));
        b.Property(x => x.BaseQty).HasPrecision(18, 3);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.BatchId });
        b.HasOne<StockBatch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BatchId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PricePolicyVersionConfiguration : IEntityTypeConfiguration<PricePolicyVersion>
{
    public void Configure(EntityTypeBuilder<PricePolicyVersion> b)
    {
        b.ToTable("PricePolicyVersions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Remarks).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.PartyId, x.VersionNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.PartyId, x.EffectiveDate }).IsUnique();
        b.HasOne<Core.Accounts.Party>().WithMany().HasForeignKey(x => x.PartyId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Rates).WithOne().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PricePolicyRateConfiguration : IEntityTypeConfiguration<PricePolicyRate>
{
    public void Configure(EntityTypeBuilder<PricePolicyRate> b)
    {
        b.ToTable("PricePolicyRates", t => t.HasCheckConstraint("CK_PricePolicyRates_Rate", "[Rate] >= 0"));
        b.HasKey(x => new { x.VersionId, x.ProductId });
        b.Property(x => x.Rate).HasPrecision(18, 4);
        b.HasOne<Core.Products.Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SalesSettingsConfiguration : IEntityTypeConfiguration<SalesSettings>
{
    public void Configure(EntityTypeBuilder<SalesSettings> b)
    {
        b.ToTable("SalesSettings");
        b.HasKey(x => x.TenantId);
        b.Property(x => x.CreditLimit).HasConversion<int>();
        b.Property(x => x.BelowCost).HasConversion<int>();
        b.Property(x => x.DefaultPriceList).HasConversion<int>();
    }
}
