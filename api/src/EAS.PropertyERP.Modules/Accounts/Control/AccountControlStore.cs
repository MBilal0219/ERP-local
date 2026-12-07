using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Control;

public static class AccountControlStore
{
    /// <summary>The company's Account Control settings; the defaults (control OFF) when it never saved any.</summary>
    public static async Task<AccountControlSettings> LoadAsync(AppDbContext db, CancellationToken ct) =>
        await db.AccountControlSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AccountControlSettings();

    /// <summary>The chart as the structure rules see it, with the saved settings.</summary>
    public static async Task<AccountStructure> StructureAsync(AppDbContext db, CancellationToken ct, AccountControlSettings? settings = null)
    {
        var nodes = await db.AccountNodes.AsNoTracking().ToListAsync(ct);
        return new AccountStructure(nodes.Select(NodeShape.Of), settings ?? await LoadAsync(db, ct));
    }
}
