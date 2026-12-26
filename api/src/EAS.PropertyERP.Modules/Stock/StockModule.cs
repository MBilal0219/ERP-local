using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Stock.Documents;
using EAS.PropertyERP.Modules.Stock.Ledger;
using EAS.PropertyERP.Modules.Stock.Reports;
using EAS.PropertyERP.Modules.Stock.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Stock;

/// <summary>
/// ERP module 07 — stores, batches and the stock ledger. Other modules move stock only through <see cref="StockLedgerWriter"/>,
/// inside the transaction that posts their voucher.
/// </summary>
public static class StockModule
{
    public static IServiceCollection AddStockModule(this IServiceCollection services)
    {
        services.AddScoped<IModuleActivationHandler, StockActivation>();
        services.AddScoped<StoreService>();
        services.AddScoped<StockLedgerWriter>();
        services.AddScoped<StockDocumentService>();
        services.AddScoped<StockReportService>();
        services.AddScoped<ExpiryAlertService>();
        services.AddScoped<StockDashboardService>();
        return services;
    }
}

/// <summary>STOCK switched on: every branch without a store gets the four usual ones.</summary>
public sealed class StockActivation(AppDbContext db, IClock clock) : IModuleActivationHandler
{
    public string ModuleCode => ErpModules.Stock;

    public async Task OnEnabledAsync(Guid tenantId, Guid actorUserId, CancellationToken ct)
    {
        foreach (var branchId in await db.Branches.Select(b => b.Id).ToListAsync(ct))
            await StoreService.EnsureDefaultsAsync(db, branchId, actorUserId, clock.UtcNow, ct);
    }
}
