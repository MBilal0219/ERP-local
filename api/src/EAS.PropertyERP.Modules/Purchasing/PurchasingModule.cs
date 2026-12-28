using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Purchasing;

/// <summary>ERP module 08 — purchases into stock, vendor bills and payables. Stock moves only through the stock ledger writer.</summary>
public static class PurchasingModule
{
    public static IServiceCollection AddPurchasingModule(this IServiceCollection services)
    {
        services.AddScoped<PurchaseService>();
        services.AddScoped<PurchaseOrderService>();
        services.AddScoped<PayablesService>();
        services.AddScoped<PurchasingDashboardService>();
        return services;
    }
}
