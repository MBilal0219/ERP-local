using EAS.PropertyERP.Modules.Products.Units;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Products;

/// <summary>ERP modules 05–06 — units of measure now; products, variants and packings next.</summary>
public static class ProductsModule
{
    public static IServiceCollection AddProductsModule(this IServiceCollection services)
    {
        services.AddScoped<UnitService>();
        return services;
    }
}
