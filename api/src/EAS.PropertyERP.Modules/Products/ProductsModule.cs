using EAS.PropertyERP.Modules.Products.Boms;
using EAS.PropertyERP.Modules.Products.Catalog;
using EAS.PropertyERP.Modules.Products.Import;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Units;
using EAS.PropertyERP.Modules.Products.Variants;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Products;

/// <summary>ERP modules 05–06 — units of measure, categories, families, products with their units and prices, bills of materials.</summary>
public static class ProductsModule
{
    public static IServiceCollection AddProductsModule(this IServiceCollection services)
    {
        services.AddScoped<UnitService>();
        services.AddScoped<Measurements.MeasureCombinationService>();
        services.AddScoped<Settings.InventorySettingsService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<ProductService>();
        services.AddScoped<BomService>();
        services.AddScoped<ProductImportService>();
        services.AddScoped<VariantAttributeService>();
        services.AddScoped<ProductVariantService>();
        services.AddScoped<ProductCombineService>();
        services.AddScoped<Barcodes.BarcodeService>();
        services.AddScoped<Barcodes.BarcodeSettingsService>();
        services.AddScoped<Barcodes.CompanyLogoService>();
        services.AddScoped<Labels.LabelTemplateService>();
        services.AddScoped<Labels.LabelDataService>();
        services.AddScoped<Labels.PrinterProfileService>();
        services.AddScoped<Labels.LabelPrintService>();
        return services;
    }
}
