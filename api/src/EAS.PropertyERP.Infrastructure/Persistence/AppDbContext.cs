using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Persistence;

/// <summary>
/// Users only from Identity (IdentityUserContext — no role tables).
/// Tenant-owned entities get the named query filter "Tenant" automatically and
/// are stamped/guarded in SaveChanges (M01 §4.3–4.4).
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
    : IdentityUserContext<AppUser, Guid>(options)
{
    public const string TenantFilter = "Tenant";

    /// <summary>Referenced by the "Tenant" query filter. Guid.Empty when there is no tenant → zero rows (fail closed).</summary>
    public Guid CurrentTenantId => tenantContext.TenantId ?? Guid.Empty;

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserInvite> UserInvites => Set<UserInvite>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Core.Notifications.Notification> Notifications => Set<Core.Notifications.Notification>();
    public DbSet<PlatformAuditLog> PlatformAuditLogs => Set<PlatformAuditLog>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<UserPermissionOverride> UserPermissionOverrides => Set<UserPermissionOverride>();
    public DbSet<Core.Navigation.MenuLayoutRecord> MenuLayouts => Set<Core.Navigation.MenuLayoutRecord>();
    public DbSet<Core.Navigation.UserMenuSettings> UserMenuSettings => Set<Core.Navigation.UserMenuSettings>();
    public DbSet<Core.Navigation.MenuTemplate> MenuTemplates => Set<Core.Navigation.MenuTemplate>();
    public DbSet<Core.Backups.BackupSettings> BackupSettings => Set<Core.Backups.BackupSettings>();
    public DbSet<Core.Backups.BackupRun> BackupRuns => Set<Core.Backups.BackupRun>();
    public DbSet<TenantModule> TenantModules => Set<TenantModule>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<UserBranch> UserBranches => Set<UserBranch>();
    public DbSet<AccountNode> AccountNodes => Set<AccountNode>();
    public DbSet<AccountMapping> AccountMappings => Set<AccountMapping>();
    public DbSet<TaxSettings> TaxSettings => Set<TaxSettings>();
    public DbSet<TaxRate> TaxRates => Set<TaxRate>();
    public DbSet<AccountControlSettings> AccountControlSettings => Set<AccountControlSettings>();
    public DbSet<AccountClass> AccountClasses => Set<AccountClass>();
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<AccountSalePerson> AccountSalePersons => Set<AccountSalePerson>();
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();
    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<VoucherSequence> VoucherSequences => Set<VoucherSequence>();
    public DbSet<DocumentSeries> DocumentSeries => Set<DocumentSeries>();
    public DbSet<DocumentSeriesCounter> DocumentSeriesCounters => Set<DocumentSeriesCounter>();
    public DbSet<MeasureUnit> MeasureUnits => Set<MeasureUnit>();
    public DbSet<MeasureCombination> MeasureCombinations => Set<MeasureCombination>();
    public DbSet<MeasureCombinationLevel> MeasureCombinationLevels => Set<MeasureCombinationLevel>();
    public DbSet<InventorySettings> InventorySettings => Set<InventorySettings>();
    public DbSet<Core.Company.FormFieldSetting> FormFieldSettings => Set<Core.Company.FormFieldSetting>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<ProductFamily> ProductFamilies => Set<ProductFamily>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductAttribute> ProductAttributes => Set<ProductAttribute>();
    public DbSet<ProductBranch> ProductBranches => Set<ProductBranch>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
    public DbSet<ProductUnitPrice> ProductUnitPrices => Set<ProductUnitPrice>();
    public DbSet<VariantAttribute> VariantAttributes => Set<VariantAttribute>();
    public DbSet<VariantAttributeValue> VariantAttributeValues => Set<VariantAttributeValue>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductVariantValue> ProductVariantValues => Set<ProductVariantValue>();
    public DbSet<Barcode> Barcodes => Set<Barcode>();
    public DbSet<BarcodeSettings> BarcodeSettings => Set<BarcodeSettings>();
    public DbSet<LabelTemplate> LabelTemplates => Set<LabelTemplate>();
    public DbSet<PrinterProfile> PrinterProfiles => Set<PrinterProfile>();
    public DbSet<LabelPrintLog> LabelPrintLogs => Set<LabelPrintLog>();
    public DbSet<Core.Company.CompanyProfile> CompanyProfiles => Set<Core.Company.CompanyProfile>();
    public DbSet<Core.Printing.PrintDocumentSetting> PrintDocumentSettings => Set<Core.Printing.PrintDocumentSetting>();
    public DbSet<Core.Printing.PrintReport> PrintReports => Set<Core.Printing.PrintReport>();
    public DbSet<ProductBom> ProductBoms => Set<ProductBom>();
    public DbSet<ProductBomLine> ProductBomLines => Set<ProductBomLine>();
    public DbSet<ProductBomLabour> ProductBomLabour => Set<ProductBomLabour>();
    public DbSet<ProductBomOverhead> ProductBomOverheads => Set<ProductBomOverhead>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<StoreUser> StoreUsers => Set<StoreUser>();
    public DbSet<StockBatch> StockBatches => Set<StockBatch>();
    public DbSet<StockLedgerEntry> StockLedger => Set<StockLedgerEntry>();
    public DbSet<StockDocument> StockDocuments => Set<StockDocument>();
    public DbSet<StockDocumentLine> StockDocumentLines => Set<StockDocumentLine>();
    public DbSet<Core.Purchasing.Purchase> Purchases => Set<Core.Purchasing.Purchase>();
    public DbSet<Core.Purchasing.PurchaseLine> PurchaseLines => Set<Core.Purchasing.PurchaseLine>();
    public DbSet<Core.Purchasing.PurchaseOrder> PurchaseOrders => Set<Core.Purchasing.PurchaseOrder>();
    public DbSet<Core.Purchasing.PurchaseOrderLine> PurchaseOrderLines => Set<Core.Purchasing.PurchaseOrderLine>();
    public DbSet<Core.Production.ProductionOrder> ProductionOrders => Set<Core.Production.ProductionOrder>();
    public DbSet<Core.Production.ProductionMaterial> ProductionMaterials => Set<Core.Production.ProductionMaterial>();
    public DbSet<Core.Production.ProductionIssue> ProductionIssues => Set<Core.Production.ProductionIssue>();
    public DbSet<Core.Production.ProductionScrap> ProductionScrap => Set<Core.Production.ProductionScrap>();
    public DbSet<Core.Sales.SaleInvoice> SaleInvoices => Set<Core.Sales.SaleInvoice>();
    public DbSet<Core.Sales.SaleLine> SaleLines => Set<Core.Sales.SaleLine>();
    public DbSet<Core.Sales.SaleLineBatch> SaleLineBatches => Set<Core.Sales.SaleLineBatch>();
    public DbSet<Core.Sales.SalesSettings> SalesSettings => Set<Core.Sales.SalesSettings>();
    public DbSet<Core.Sales.PricePolicyVersion> PricePolicyVersions => Set<Core.Sales.PricePolicyVersion>();
    public DbSet<Core.Sales.PricePolicyRate> PricePolicyRates => Set<Core.Sales.PricePolicyRate>();
    public DbSet<Cheque> Cheques => Set<Cheque>();
    public DbSet<ChequeEvent> ChequeEvents => Set<ChequeEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        builder.ApplyTenantConventions(this);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTenantRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyTenantRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ApplyTenantRules()
    {
        // Inspect BEFORE change detection: TenantId is part of the (TenantId, Id) alternate key, and
        // DetectChanges would otherwise fail with a generic EF error instead of our isolation error.
        var autoDetect = ChangeTracker.AutoDetectChangesEnabled;
        ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (tenantContext.TenantId is not { } tenantId) throw new TenantContextMissingException();
                    if (entry.Entity.TenantId != Guid.Empty && entry.Entity.TenantId != tenantId)
                        throw new CrossTenantWriteException();
                    entry.Entity.TenantId = tenantId;
                }
                else if (entry.State != EntityState.Detached &&
                         entry.Property(e => e.TenantId).OriginalValue != entry.Entity.TenantId)
                {
                    throw new CrossTenantWriteException();   // TenantId is immutable after insert
                }
            }
        }
        finally
        {
            ChangeTracker.AutoDetectChangesEnabled = autoDetect;
        }
    }
}
