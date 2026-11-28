using EAS.PropertyERP.Modules.Access;
using EAS.PropertyERP.Modules.Platform;
using EAS.PropertyERP.Modules.Properties;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules;

public static class ModulesServiceCollection
{
    public static IServiceCollection AddModules(this IServiceCollection services)
    {
        services.AddScoped<UserRoleAssigner>();
        services.AddScoped<UserManagementService>();
        services.AddScoped<RoleService>();
        services.AddScoped<AuditQueryService>();
        services.AddScoped<ProvisioningService>();
        services.AddScoped<TenantAdminService>();
        services.AddScoped<OrganizationService>();
        services.AddScoped<PropertyService>();
        return services;
    }
}
