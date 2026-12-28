using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Stock.Stores;

/// <summary>
/// Stores of each branch (ERP module 07 step 1). A store with movements cannot be deleted or moved to another branch;
/// close it instead. Lists show the stores of the branches the caller works in.
/// </summary>
public sealed class StoreService(AppDbContext db, ITenantContext tenant, IBranchScope branches, IAuditLogger audit, IClock clock, IPermissionService permissions)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<StoreItem>> ListAsync(CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var used = (await db.StockLedger.Select(l => l.StoreId).Distinct().ToListAsync(ct)).ToHashSet();
        var rows = await (
                from s in db.Stores.AsNoTracking()
                join b in db.Branches on s.BranchId equals b.Id
                where visible.Contains(s.BranchId)
                orderby b.IsHeadOffice descending, b.Name, s.SortOrder, s.Name
                select new { s, BranchName = b.Name })
            .ToListAsync(ct);
        var users = (await db.StoreUsers.AsNoTracking().ToListAsync(ct)).ToLookup(u => u.StoreId, u => u.UserId);
        var manager = await IsManagerAsync(ct);
        return rows
            .Where(r => manager || !users[r.s.Id].Any() || users[r.s.Id].Contains(ActorId))   // others see only the stores they may work
            .Select(r => new StoreItem(r.s.Id, r.s.BranchId, r.BranchName, r.s.Name, r.s.Kind, r.s.SortOrder, r.s.IsActive, used.Contains(r.s.Id),
                users[r.s.Id].ToList()))
            .ToList();
    }

    /// <summary>Active members, for choosing who may work a store.</summary>
    public async Task<IReadOnlyList<StoreUserOption>> UserOptionsAsync(CancellationToken ct = default) =>
        await (from m in db.TenantMemberships.AsNoTracking()
               join u in db.Users on m.UserId equals u.Id
               where m.TenantId == TenantId && m.IsActive
               orderby u.FullName
               select new StoreUserOption(u.Id, u.FullName)).ToListAsync(ct);

    public async Task<StoreItem> GetAsync(Guid id, CancellationToken ct = default) =>
        (await ListAsync(ct)).FirstOrDefault(s => s.Id == id) ?? throw NotFound();

    public Task<Guid> CreateAsync(SaveStoreCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = new Store { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await ApplyAsync(store, c, inUse: false, ct);
        db.Stores.Add(store);
        await db.SaveChangesAsync(ct);
        await SetUsersAsync(store.Id, c.UserIds, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.StoreCreated, TenantId, ActorId, "Store", store.Id, Snapshot(store)), ct);
        return store.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveStoreCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await FindVisibleAsync(id, ct);
        var before = Snapshot(store);
        await ApplyAsync(store, c, await db.StockLedger.AnyAsync(l => l.StoreId == id, ct), ct);
        await db.SaveChangesAsync(ct);
        await SetUsersAsync(id, c.UserIds, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.StoreUpdated, TenantId, ActorId, "Store", id, new { before, after = Snapshot(store) }), ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await FindVisibleAsync(id, ct);
        await branches.ResolveForWriteAsync(store.BranchId, ct);
        if (await db.StockLedger.AnyAsync(l => l.StoreId == id, ct) || await db.StockDocuments.AnyAsync(d => d.StoreId == id || d.ToStoreId == id, ct)
            || await db.Purchases.AnyAsync(p => p.StoreId == id, ct) || await db.PurchaseOrders.AnyAsync(o => o.StoreId == id, ct) || await db.SaleInvoices.AnyAsync(s => s.StoreId == id, ct))
            throw new ProblemException(409, StockErrors.StoreInUse, "This store has stock movements. Close it instead of deleting it.");
        db.Stores.Remove(store);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.StoreDeleted, TenantId, ActorId, "Store", id, Snapshot(store)), ct);
    }, ct);

    /// <summary>
    /// A store a document may move stock in or out of: visible, active, in an active branch the caller may write to, and one
    /// the caller may work (Store users). worked: false = only receiving it (a transfer's destination).
    /// </summary>
    public async Task<Store> ForWriteAsync(Guid id, CancellationToken ct = default, bool worked = true)
    {
        var store = await db.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw NotFound();
        await branches.ResolveForWriteAsync(store.BranchId, ct);
        if (!store.IsActive) throw ProblemException.BadRequest(StockErrors.StoreInactive, $"{store.Name} is closed. Choose another store.");
        if (worked && await db.StoreUsers.AnyAsync(u => u.StoreId == id, ct) && !await db.StoreUsers.AnyAsync(u => u.StoreId == id && u.UserId == ActorId, ct)
            && !await IsManagerAsync(ct))
            throw new ProblemException(403, StockErrors.StoreInvalid, $"You are not one of {store.Name}'s users. Ask a stock manager to add you in Stores.");
        return store;
    }

    private Task<bool> IsManagerAsync(CancellationToken ct) => permissions.HasAsync(TenantId, ActorId, Permissions.Stock.Manage, ct);

    private async Task SetUsersAsync(Guid storeId, IReadOnlyList<Guid>? userIds, CancellationToken ct)
    {
        if (userIds is null) return;
        var wanted = userIds.Distinct().ToList();
        var members = await db.TenantMemberships.AsNoTracking().Where(m => m.TenantId == TenantId && m.IsActive && wanted.Contains(m.UserId)).CountAsync(ct);
        if (members != wanted.Count) throw Invalid("Choose the store's users from the active users of this company.");
        db.StoreUsers.RemoveRange(await db.StoreUsers.Where(u => u.StoreId == storeId).ToListAsync(ct));
        db.StoreUsers.AddRange(wanted.Select(u => new StoreUser { TenantId = TenantId, StoreId = storeId, UserId = u }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The four usual stores, for a branch that has none. Idempotent.</summary>
    public static async Task EnsureDefaultsAsync(AppDbContext db, Guid branchId, Guid actorUserId, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.Stores.AnyAsync(s => s.BranchId == branchId, ct)) return;
        (string Name, StoreKind Kind)[] defaults =
            [("Raw store", StoreKind.Raw), ("Factory floor", StoreKind.Floor), ("Finished store", StoreKind.Finished), ("Scrap yard", StoreKind.Scrap)];
        var order = 0;
        foreach (var (name, kind) in defaults)
            db.Stores.Add(new Store
            {
                Id = Uuid.New(), BranchId = branchId, Name = name, Kind = kind, SortOrder = ++order * 10, CreatedAt = now, CreatedByUserId = actorUserId,
            });
        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyAsync(Store store, SaveStoreCommand c, bool inUse, CancellationToken ct)
    {
        var name = c.Name.Trim();
        if (name.Length == 0) throw Invalid("Enter the store name.");
        if (!Enum.IsDefined(c.Kind)) throw Invalid("Choose what the store holds.");
        var branchId = await branches.ResolveForWriteAsync(c.BranchId ?? (store.BranchId == Guid.Empty ? null : store.BranchId), ct);
        if (inUse && branchId != store.BranchId)
            throw new ProblemException(409, StockErrors.StoreInUse, "This store has stock movements; it cannot move to another branch.");
        if (await db.Stores.AnyAsync(s => s.Id != store.Id && s.BranchId == branchId && s.Name == name, ct))
            throw new ProblemException(409, StockErrors.StoreNameTaken, "This branch already has a store with this name.");
        store.BranchId = branchId;
        store.Name = name;
        store.Kind = c.Kind;
        store.SortOrder = c.SortOrder ?? (store.SortOrder == 0 ? (await db.Stores.Where(s => s.BranchId == branchId).MaxAsync(s => (int?)s.SortOrder, ct) ?? 0) + 10 : store.SortOrder);
        store.IsActive = c.IsActive;
    }

    private async Task<Store> FindVisibleAsync(Guid id, CancellationToken ct)
    {
        var store = await db.Stores.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw NotFound();
        if (!(await branches.GetAsync(ct)).Allows(store.BranchId)) throw NotFound();
        return store;
    }

    private static object Snapshot(Store s) => new { s.BranchId, s.Name, s.Kind, s.SortOrder, s.IsActive };
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(StockErrors.StoreInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(StockErrors.StoreNotFound, "Store not found.");
}
