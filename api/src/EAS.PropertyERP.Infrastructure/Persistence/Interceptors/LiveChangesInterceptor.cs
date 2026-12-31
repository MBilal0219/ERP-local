using System.Data.Common;
using EAS.PropertyERP.Core.Live;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EAS.PropertyERP.Infrastructure.Persistence.Interceptors;

/// <summary>
/// "Anything changes, the UI updates" (ERP module 01 §3): collects what each SaveChanges writes and publishes the
/// matching live topics only AFTER the data is committed — right after SaveChanges, or, inside an explicit
/// transaction, after the commit (nothing on rollback or failure). Mapping: <see cref="LiveChangeMap"/>.
/// One instance per DbContext (scoped). Publishing never throws.
/// </summary>
public sealed class LiveChangesInterceptor(ILiveNotifier live, LedgerCache ledger) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private LiveChangeSet current = new();   // the SaveChanges in progress
    private LiveChangeSet pending = new();   // saved inside a transaction that has not committed yet

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        _ = AfterSaveAsync(eventData.Context);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await AfterSaveAsync(eventData.Context);
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => current = new();

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        current = new();
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        _ = FlushPendingAsync();

    Task IDbTransactionInterceptor.TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken) => FlushPendingAsync();

    void IDbTransactionInterceptor.TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        pending = new();

    Task IDbTransactionInterceptor.TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        pending = new();
        return Task.CompletedTask;
    }

    private void Collect(DbContext? context)
    {
        if (context is null) return;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                LiveChangeMap.Add(current, entry);
        }
    }

    private Task AfterSaveAsync(DbContext? context)
    {
        var saved = current;
        current = new();
        if (context?.Database.CurrentTransaction is not null)
        {
            pending.Merge(saved);   // wait for the commit
            return Task.CompletedTask;
        }
        saved.ForgetLedger(ledger);
        return saved.PublishAsync(live);
    }

    private Task FlushPendingAsync()
    {
        var committed = pending;
        pending = new();
        committed.ForgetLedger(ledger);
        return committed.PublishAsync(live);
    }
}
