using EAS.PropertyERP.Modules.Printing;
using EAS.PropertyERP.Modules.Access;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Company;
using EAS.PropertyERP.Modules.Platform;
using EAS.PropertyERP.Modules.Products;
using EAS.PropertyERP.Modules.Purchasing;
using EAS.PropertyERP.Modules.Sales;
using EAS.PropertyERP.Modules.Stock;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules;

public static class ModulesServiceCollection
{
    /// <summary>One line per module: every module registers its own services in its folder ({Name}Module.cs).</summary>
    public static IServiceCollection AddModules(this IServiceCollection services)
    {
        services.AddScoped<UserRoleAssigner>();
        services.AddScoped<UserManagementService>();
        services.AddScoped<UserAccessService>();
        services.AddScoped<Navigation.MenuDesignService>();
        services.AddScoped<Navigation.UserMenuService>();
        services.AddScoped<Navigation.MenuTemplateService>();
        services.AddScoped<RoleService>();
        services.AddScoped<AuditQueryService>();
        services.AddScoped<Notifications.NotificationService>();
        services.AddScoped<Search.SearchService>();
        services.AddScoped<ProvisioningService>();
        services.AddScoped<TenantAdminService>();
        services.AddScoped<OrganizationService>();
        services.AddSingleton<Platform.Backups.BackupProgress>();
        services.AddScoped<Platform.Backups.BackupService>();
        services.AddScoped<Platform.Backups.BackupJob>();
        services.AddCompanyModule();
        services.AddAccountsModule();
        services.AddProductsModule();
        services.AddStockModule();
        services.AddPurchasingModule();
        Production.ProductionModule.AddProductionModule(services);
        services.AddSalesModule();
        services.AddPrintingModule();
        return services;
    }
}
