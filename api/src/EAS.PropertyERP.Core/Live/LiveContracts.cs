namespace EAS.PropertyERP.Core.Live;

/// <summary>
/// Real-time change notifications (ERP module 01 §3). Payloads carry topics and ids only — never data the receiver
/// could not read through the API; clients re-fetch. Publishing never throws: a lost event only delays a refresh.
/// Most events are raised automatically by the persistence layer after every committed write (LiveChangesInterceptor),
/// so new modules are live without extra code; call the notifier directly only for changes that are not database writes.
/// </summary>
public interface ILiveNotifier
{
    /// <summary>Every live connection of one tenant (group "tenant:{id}").</summary>
    Task PublishAsync(Guid tenantId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default);

    /// <summary>Every live connection of one user, in any tenant or the platform (group "user:{id}").</summary>
    Task PublishToUserAsync(Guid userId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default);

    /// <summary>Every live connection of an EAS platform admin (group "platform").</summary>
    Task PublishToPlatformAsync(string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default);
}

/// <summary>Topic names. "*.changed" = re-fetch whatever shows this kind of data.</summary>
public static class LiveTopics
{
    // Tenant group
    public const string UsersChanged = "users.changed";
    public const string RolesChanged = "roles.changed";
    public const string BranchesChanged = "branches.changed";
    public const string AccountsChanged = "accounts.changed";
    public const string PartiesChanged = "parties.changed";
    public const string VouchersChanged = "vouchers.changed";
    public const string ChequesChanged = "cheques.changed";
    public const string SeriesChanged = "series.changed";
    public const string UnitsChanged = "units.changed";
    public const string ProductsChanged = "products.changed";
    /// <summary>A code, the barcode rules or the company logo changed (module 06b).</summary>
    public const string BarcodesChanged = "barcodes.changed";
    /// <summary>Letterhead or a document's print settings (module 01d).</summary>
    public const string PrintChanged = "print.changed";
    public const string StoresChanged = "stores.changed";
    /// <summary>Stock moved: a stock document, batch or ledger row was written.</summary>
    public const string StockChanged = "stock.changed";
    /// <summary>A purchase was saved, posted or cancelled.</summary>
    public const string PurchasesChanged = "purchases.changed";
    /// <summary>A sales invoice was saved, posted or cancelled, or the sales rules changed.</summary>
    public const string SalesChanged = "sales.changed";
    /// <summary>A production order was planned, changed, issued, finished or cancelled.</summary>
    public const string ProductionChanged = "production.changed";
    /// <summary>A sidebar layout was saved (draft) or published; a publish also raises permissions.changed so every member re-reads /me.</summary>
    public const string MenuChanged = "menu.changed";
    public const string FiscalChanged = "fiscal.changed";
    public const string AuditChanged = "audit.changed";
    /// <summary>A role's permissions or the tenant's roles changed: every member re-reads its own permissions.</summary>
    public const string PermissionsChanged = "permissions.changed";
    /// <summary>The tenant itself changed (name, status, limits): members re-read their session (a suspension signs them out).</summary>
    public const string TenantChanged = "tenant.changed";
    public const string DashboardChanged = "dashboard.changed";

    // User group
    /// <summary>The user's account, memberships or roles changed: re-read /me (deactivation signs the user out).</summary>
    public const string MeChanged = "me.changed";
    /// <summary>The user's bell: a notification arrived or was read (ids = notification ids).</summary>
    public const string NotificationsChanged = "notifications.changed";
    /// <summary>One of the user's sign-in sessions started, refreshed or ended; ids = session ids.</summary>
    public const string SessionsChanged = "sessions.changed";

    // Platform group
    public const string OrganizationsChanged = "organizations.changed";
    public const string TenantsChanged = "tenants.changed";
    /// <summary>A database backup started, finished or failed, or one was deleted; ids = backup run ids.</summary>
    public const string BackupsChanged = "backups.changed";
}

/// <summary>What a client receives (hub method "live").</summary>
public sealed record LiveEvent(string Topic, IReadOnlyList<Guid> Ids, DateTimeOffset At);
