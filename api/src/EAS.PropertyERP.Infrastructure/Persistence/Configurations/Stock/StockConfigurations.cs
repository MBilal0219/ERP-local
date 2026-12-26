using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Stock;

internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> b)
    {
        b.ToTable("Stores");
        b.Property(x => x.Kind).HasConversion<int>();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.BranchId, x.Name }, "UX_Stores_Name").IsUnique();
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StoreUserConfiguration : IEntityTypeConfiguration<StoreUser>
{
    public void Configure(EntityTypeBuilder<StoreUser> b)
    {
        b.ToTable("StoreUsers");
        b.HasKey(x => new { x.StoreId, x.UserId });
        b.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class StockBatchConfiguration : IEntityTypeConfiguration<StockBatch>
{
    public void Configure(EntityTypeBuilder<StockBatch> b)
    {
        b.ToTable("StockBatches", t => t.HasCheckConstraint("CK_StockBatches_Qty", "[QtyIn] > 0 AND [UnitCost] >= 0"));
        b.Property(x => x.BatchNo).HasMaxLength(60).IsRequired();
        b.Property(x => x.SourceType).HasMaxLength(20).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.LastPurchasePrice).HasPrecision(18, 4);
        b.Property(x => x.QtyIn).HasPrecision(18, 3);
        b.HasIndex(x => new { x.TenantId, x.ProductId, x.BatchNo }, "UX_StockBatches_No").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId });
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductVariant>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VariantId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockLedgerEntryConfiguration : IEntityTypeConfiguration<StockLedgerEntry>
{
    public void Configure(EntityTypeBuilder<StockLedgerEntry> b)
    {
        b.ToTable("StockLedger", t =>
        {
            t.HasCheckConstraint("CK_StockLedger_Qty", "([QtyIn] > 0 AND [QtyOut] = 0) OR ([QtyIn] = 0 AND [QtyOut] > 0)");
            t.HasCheckConstraint("CK_StockLedger_Value", "[ValueIn] >= 0 AND [ValueOut] >= 0 AND [UnitCost] >= 0");
        });
        b.Property(x => x.Seq).UseIdentityColumn();
        b.Property(x => x.Seq).Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
        b.Property(x => x.DocType).HasMaxLength(20).IsRequired();
        b.Property(x => x.DocNo).HasMaxLength(40);
        b.Property(x => x.QtyIn).HasPrecision(18, 3);
        b.Property(x => x.QtyOut).HasPrecision(18, 3);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.ValueIn).HasPrecision(18, 2);
        b.Property(x => x.ValueOut).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.ProductId, x.StoreId, x.BatchId });
        b.HasIndex(x => new { x.TenantId, x.StoreId, x.Date });
        b.HasIndex(x => new { x.TenantId, x.DocType, x.DocId });
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.StoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductVariant>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VariantId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockBatch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BatchId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockDocumentConfiguration : IEntityTypeConfiguration<StockDocument>
{
    public void Configure(EntityTypeBuilder<StockDocument> b)
    {
        b.ToTable("StockDocuments");
        b.Property(x => x.Kind).HasConversion<int>();
        b.Property(x => x.DocNo).HasMaxLength(40).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.DocNo }, "UX_StockDocuments_No").IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Kind, x.Date });
        b.HasMany(x => x.Lines).WithOne().HasTenantForeignKey(x => new { x.TenantId, x.DocumentId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.StoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ToStoreId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.JournalEntryId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockDocumentLineConfiguration : IEntityTypeConfiguration<StockDocumentLine>
{
    public void Configure(EntityTypeBuilder<StockDocumentLine> b)
    {
        b.ToTable("StockDocumentLines", t => t.HasCheckConstraint("CK_StockDocumentLines_Qty", "[Qty] >= 0 AND [BaseQty] >= 0 AND [Factor] > 0"));
        b.Property(x => x.Qty).HasPrecision(18, 3);
        b.Property(x => x.Factor).HasPrecision(28, 10);
        b.Property(x => x.BaseQty).HasPrecision(18, 3);
        b.Property(x => x.BookQty).HasPrecision(18, 3);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.Property(x => x.BatchNo).HasMaxLength(60);
        b.Property(x => x.Notes).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.DocumentId, x.LineNo }).IsUnique();
        b.HasOne<Product>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductVariant>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.VariantId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductUnit>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ProductUnitId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockBatch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BatchId }).OnDelete(DeleteBehavior.Restrict);
    }
}
