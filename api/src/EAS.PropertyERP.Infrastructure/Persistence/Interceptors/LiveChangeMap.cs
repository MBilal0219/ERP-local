using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EAS.PropertyERP.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Which live topics a written row raises, and for whom. Tenant rows go to their tenant's group (plus
/// dashboard.changed), account rows to the user's own group, platform rows to the platform group (plus its
/// dashboard.changed). A tenant-owned table not listed here still raises "{kebab-type-name}.changed", so every
/// new module is live from its first write. Ids only — receivers re-fetch through the API.
/// </summary>
public static partial class LiveChangeMap
{
    public static void Add(LiveChangeSet set, EntityEntry entry)
    {
        switch (entry.Entity)
        {
            case TenantMembership m:
                set.Tenant(m.TenantId, LiveTopics.UsersChanged, m.UserId);
                set.User(m.UserId, LiveTopics.MeChanged);
                set.Platform(LiveTopics.TenantsChanged, m.TenantId);
                break;
            case UserRole ur:
                set.Tenant(ur.TenantId, LiveTopics.UsersChanged, ur.UserId);
                set.Tenant(ur.TenantId, LiveTopics.RolesChanged, ur.RoleId);
                set.User(ur.UserId, LiveTopics.MeChanged);
                break;
            case Role r:
                set.Tenant(r.TenantId, LiveTopics.RolesChanged, r.Id);
                set.Tenant(r.TenantId, LiveTopics.PermissionsChanged);
                set.Tenant(r.TenantId, LiveTopics.UsersChanged);   // the users list shows role names
                set.Platform(LiveTopics.TenantsChanged, r.TenantId);
                break;
            case RolePermission rp:
                set.Tenant(rp.TenantId, LiveTopics.RolesChanged, rp.RoleId);
                set.Tenant(rp.TenantId, LiveTopics.PermissionsChanged);
                break;
            case UserPermissionOverride o:
                set.Tenant(o.TenantId, LiveTopics.UsersChanged, o.UserId);
                set.User(o.UserId, LiveTopics.MeChanged);   // their menu, buttons and guards follow at once
                break;
            case Core.Navigation.UserMenuSettings ums:
                set.Tenant(ums.TenantId, LiveTopics.UsersChanged, ums.UserId);
                set.User(ums.UserId, LiveTopics.MeChanged);   // their sidebar follows at once
                break;
            case Core.Navigation.MenuLayoutRecord ml:
                set.Tenant(ml.TenantId, LiveTopics.MenuChanged, ml.Id);
                // Only a publish (or removing a role's sidebar) changes what users see; a draft autosave must not make every
                // member re-read /me each second.
                if (entry.State is EntityState.Deleted || entry.Property(nameof(ml.PublishedJson)).IsModified
                    || (entry.State is EntityState.Added && ml.PublishedJson is not null))
                    set.Tenant(ml.TenantId, LiveTopics.PermissionsChanged);
                break;
            case UserInvite i:
                set.Tenant(i.TenantId, LiveTopics.UsersChanged, i.UserId);
                break;
            case Branch b:
                set.Tenant(b.TenantId, LiveTopics.BranchesChanged, b.Id);
                set.Tenant(b.TenantId, LiveTopics.PermissionsChanged);   // every member re-reads the branches it may use
                break;
            case UserBranch ub:
                set.Tenant(ub.TenantId, LiveTopics.UsersChanged, ub.UserId);
                set.Tenant(ub.TenantId, LiveTopics.BranchesChanged, ub.BranchId);
                set.User(ub.UserId, LiveTopics.MeChanged);
                break;
            case TenantModule tm:
                set.Tenant(tm.TenantId, LiveTopics.PermissionsChanged);   // menu, guards and buttons follow the switch at once
                set.Platform(LiveTopics.TenantsChanged, tm.TenantId);
                break;
            case AccountNode n:
                set.Tenant(n.TenantId, LiveTopics.AccountsChanged, n.Id);
                break;
            case AccountMapping m:
                set.Tenant(m.TenantId, LiveTopics.AccountsChanged);
                break;
            case TaxSettings or TaxRate:
                set.Tenant(((ITenantOwned)entry.Entity).TenantId, LiveTopics.AccountsChanged);
                break;
            case Party p:
                set.Tenant(p.TenantId, LiveTopics.PartiesChanged, p.Id);
                break;
            case JournalEntry e:
                set.Tenant(e.TenantId, LiveTopics.VouchersChanged, e.Id);
                if (entry.State != EntityState.Added) set.LedgerAll(e.TenantId);
                break;
            case FiscalYear or FiscalPeriod:
                set.Tenant(((ITenantOwned)entry.Entity).TenantId, LiveTopics.FiscalChanged);
                break;
            case Cheque c:
                set.Tenant(c.TenantId, LiveTopics.ChequesChanged, c.Id);
                break;
            case ChequeEvent:
                break;   // always written together with its Cheque
            case DocumentSeries ds:
                set.Tenant(ds.TenantId, LiveTopics.SeriesChanged, ds.Id);
                break;
            case MeasureUnit mu:
                set.Tenant(mu.TenantId, LiveTopics.UnitsChanged, mu.Id);
                break;
            case Product p:
                set.Tenant(p.TenantId, LiveTopics.ProductsChanged, p.Id);
                break;
            case ProductCategory or ProductFamily or ProductAttribute or ProductBranch or ProductUnit or ProductUnitPrice
                or ProductBom or ProductBomLine or ProductBomLabour or ProductBomOverhead
                or VariantAttribute or VariantAttributeValue or ProductVariant or ProductVariantValue
                or MeasureCombination or MeasureCombinationLevel or InventorySettings or Core.Company.FormFieldSetting:
                set.Tenant(((ITenantOwned)entry.Entity).TenantId, LiveTopics.ProductsChanged);
                break;
            case CompanyProfile cp:
                set.Tenant(cp.TenantId, LiveTopics.BarcodesChanged);
                set.Tenant(cp.TenantId, LiveTopics.PrintChanged);
                break;
            case Core.Printing.PrintDocumentSetting ps:
                set.Tenant(ps.TenantId, LiveTopics.PrintChanged);
                break;
            case Core.Printing.PrintReport pt:
                set.Tenant(pt.TenantId, LiveTopics.PrintChanged, pt.Id);
                break;
            case Barcode or BarcodeSettings or LabelTemplate or PrinterProfile or LabelPrintLog:
                set.Tenant(((ITenantOwned)entry.Entity).TenantId, LiveTopics.BarcodesChanged);
                break;
            case Store st:
                set.Tenant(st.TenantId, LiveTopics.StoresChanged, st.Id);
                break;
            case StoreUser su:
                set.Tenant(su.TenantId, LiveTopics.StoresChanged, su.StoreId);
                break;
            case StockDocument sd:
                set.Tenant(sd.TenantId, LiveTopics.StockChanged, sd.Id);
                break;
            case StockBatch or StockLedgerEntry or StockDocumentLine:
                set.Tenant(((ITenantOwned)entry.Entity).TenantId, LiveTopics.StockChanged);
                break;
            case Purchase pu:
                set.Tenant(pu.TenantId, LiveTopics.PurchasesChanged, pu.Id);
                break;
            case PurchaseLine pl:
                set.Tenant(pl.TenantId, LiveTopics.PurchasesChanged, pl.PurchaseId);
                break;
            case SaleInvoice si:
                set.Tenant(si.TenantId, LiveTopics.SalesChanged, si.Id);
                break;
            case Core.Production.ProductionOrder po:
                set.Tenant(po.TenantId, LiveTopics.ProductionChanged, po.Id);
                break;
            case Core.Production.ProductionMaterial or Core.Production.ProductionIssue or Core.Production.ProductionScrap:
                set.Tenant(((ITenantOwned)entry.Entity).TenantId, LiveTopics.ProductionChanged);
                break;
            case SaleLine sl:
                set.Tenant(sl.TenantId, LiveTopics.SalesChanged, sl.SaleInvoiceId);
                break;
            case SaleLineBatch or SalesSettings or PricePolicyVersion or PricePolicyRate:
                set.Tenant(((ITenantOwned)entry.Entity).TenantId, LiveTopics.SalesChanged);
                break;
            case DocumentSeriesCounter:
                break;   // changes with every document; that document's own topic is enough
            case JournalLine l:
                set.Ledger(l.TenantId, l.AccountId);   // its topic comes with its JournalEntry; lines are never updated
                break;
            case VoucherSequence:
                break;   // always written together with their JournalEntry
            case AuditLog a:
                set.Tenant(a.TenantId, LiveTopics.AuditChanged, a.Id);
                break;
            case PlatformAuditLog a:
                set.Platform(LiveTopics.AuditChanged, a.Id);
                break;
            case Tenant t:
                set.Platform(LiveTopics.TenantsChanged, t.Id);
                set.Platform(LiveTopics.OrganizationsChanged, t.OrganizationId);   // organizations show their tenants
                set.Tenant(t.Id, LiveTopics.TenantChanged, t.Id);
                break;
            case Organization o:
                set.Platform(LiveTopics.OrganizationsChanged, o.Id);
                break;
            case AuthSession s:
                set.User(s.UserId, LiveTopics.SessionsChanged, s.Id);
                break;
            case AppUser u:
                set.User(u.Id, LiveTopics.MeChanged);
                break;
            case Core.Notifications.Notification n:
                set.User(n.UserId, LiveTopics.NotificationsChanged, n.Id);
                break;
            case RefreshToken or Permission:
                break;   // token rotation (sessions.changed covers it) and the startup permission catalog sync
            case ITenantOwned owned:
                set.Tenant(owned.TenantId, $"{Kebab(entry.Metadata.ClrType.Name)}.changed", IdOf(entry));
                break;
        }
    }

    private static Guid? IdOf(EntityEntry entry) =>
        entry.Metadata.FindProperty("Id") is { } id && entry.Property(id.Name).CurrentValue is Guid value ? value : null;

    private static string Kebab(string name) => KebabBoundary().Replace(name, "-$1").ToLowerInvariant();

    [GeneratedRegex("(?<!^)([A-Z])")]
    private static partial Regex KebabBoundary();
}

/// <summary>Topics collected from one or more saves, de-duplicated, with the ids each one touched.</summary>
public sealed class LiveChangeSet
{
    private enum Scope { Tenant, User, Platform }

    private readonly Dictionary<(Scope Scope, Guid Key, string Topic), HashSet<Guid>> topics = [];
    private readonly HashSet<(Guid Tenant, Guid Account)> ledger = [];
    private readonly HashSet<Guid> ledgerTenants = [];

    public bool IsEmpty => topics.Count == 0;

    public void Tenant(Guid tenantId, string topic, Guid? id = null)
    {
        if (tenantId == Guid.Empty) return;
        Add(Scope.Tenant, tenantId, topic, id);
        Add(Scope.Tenant, tenantId, LiveTopics.DashboardChanged, null);
    }

    public void User(Guid userId, string topic, Guid? id = null)
    {
        if (userId != Guid.Empty) Add(Scope.User, userId, topic, id);
    }

    public void Platform(string topic, Guid? id = null)
    {
        Add(Scope.Platform, Guid.Empty, topic, id);
        Add(Scope.Platform, Guid.Empty, LiveTopics.DashboardChanged, null);
    }

    public void Ledger(Guid tenantId, Guid accountId) => ledger.Add((tenantId, accountId));

    public void LedgerAll(Guid tenantId) => ledgerTenants.Add(tenantId);

    /// <summary>Drops the committed accounts from the ledger cache. Runs before publishing, so a client re-reading on the topic gets fresh numbers.</summary>
    public void ForgetLedger(LedgerCache cache)
    {
        foreach (var tenant in ledgerTenants) cache.ChangedAll(tenant);
        foreach (var group in ledger.GroupBy(k => k.Tenant)) cache.Changed(group.Key, group.Select(k => k.Account));
    }

    public void Merge(LiveChangeSet other)
    {
        ledger.UnionWith(other.ledger);
        ledgerTenants.UnionWith(other.ledgerTenants);
        foreach (var (key, ids) in other.topics)
        {
            if (topics.TryGetValue(key, out var existing)) existing.UnionWith(ids);
            else topics[key] = [.. ids];
        }
    }

    /// <summary>Module topics first, dashboard.changed last, so a dashboard never re-reads before a list does.</summary>
    public async Task PublishAsync(ILiveNotifier live)
    {
        foreach (var ((scope, key, topic), ids) in topics.OrderBy(t => t.Key.Topic == LiveTopics.DashboardChanged))
        {
            IReadOnlyList<Guid> list = [.. ids];
            await (scope switch
            {
                Scope.Tenant => live.PublishAsync(key, topic, list),
                Scope.User => live.PublishToUserAsync(key, topic, list),
                _ => live.PublishToPlatformAsync(topic, list),
            });
        }
    }

    private void Add(Scope scope, Guid key, string topic, Guid? id)
    {
        if (!topics.TryGetValue((scope, key, topic), out var ids)) topics[(scope, key, topic)] = ids = [];
        if (id is { } value && value != Guid.Empty) ids.Add(value);
    }
}
