using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Modules.Company.Branches;
using EAS.PropertyERP.Modules.Company.ModuleSwitches;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Company;

/// <summary>ERP module 02 — company setup: module switches per tenant, branches, users tied to branches.</summary>
public static class CompanyModule
{
    public static IServiceCollection AddCompanyModule(this IServiceCollection services)
    {
        services.AddScoped<IBranchScope, BranchScope>();
        services.AddScoped<BranchService>();
        services.AddScoped<UserBranchService>();
        services.AddScoped<ModuleSwitchService>();
        services.AddHostedService<NewModulesSync>();
        return services;
    }
}
