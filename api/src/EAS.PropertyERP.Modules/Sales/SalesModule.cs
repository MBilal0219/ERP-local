using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Sales;

/// <summary>ERP module 10 — sales invoices out of stock, customers' bills and receivables. Stock moves only through the stock ledger writer.</summary>
public static class SalesModule
{
    public static IServiceCollection AddSalesModule(this IServiceCollection services)
    {
        services.AddScoped<SaleService>();
        services.AddScoped<ReceivablesService>();
        services.AddScoped<SalesSettingsService>();
        services.AddScoped<SalesDashboardService>();
        services.AddScoped<PricePolicy.PricePolicyService>();
        return services;
    }
}
