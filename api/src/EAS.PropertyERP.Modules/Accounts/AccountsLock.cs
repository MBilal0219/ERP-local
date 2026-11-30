using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts;

/// <summary>
/// Serializes writers of one resource of one tenant until the current transaction ends (SQL Server application lock),
/// so codes and numbers are taken one at a time without gaps or duplicates.
/// </summary>
internal static class AccountsLock
{
    public static async Task AcquireAsync(AppDbContext db, Guid tenantId, string resource, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("An accounts lock needs a transaction.");
        var name = $"eas:{tenantId:N}:{resource}";
        await db.Database.ExecuteSqlAsync(
            $"DECLARE @r int; EXEC @r = sp_getapplock @Resource = {name}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; IF @r < 0 THROW 51002, 'Accounts are busy. Try again.', 1;", ct);
    }
}

/// <summary>Runs the work in the caller's transaction, or in its own when there is none.</summary>
internal static class TransactionScopeHelper
{
    public static async Task<T> InTransactionAsync<T>(this AppDbContext db, Func<Task<T>> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) return await work();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var result = await work();
        await tx.CommitAsync(ct);
        return result;
    }

    public static Task InTransactionAsync(this AppDbContext db, Func<Task> work, CancellationToken ct) =>
        db.InTransactionAsync(async () => { await work(); return true; }, ct);
}

/// <summary>The business day in Pakistan (entry dates have no time zone).</summary>
public static class BusinessDate
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(5);
    public static DateOnly Of(DateTimeOffset utc) => DateOnly.FromDateTime(utc.ToOffset(Offset).DateTime);
}
