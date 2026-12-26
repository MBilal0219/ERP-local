using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Production;

/// <summary>ERP module 09 — production orders: plan by BOM, issue material, finish at actual cost. Stock moves only through the stock ledger writer.</summary>
public static class ProductionModule
{
    public static IServiceCollection AddProductionModule(this IServiceCollection services) => services.AddScoped<ProductionService>();
}
