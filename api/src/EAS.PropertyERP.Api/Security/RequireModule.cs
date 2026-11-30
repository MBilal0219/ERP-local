using EAS.PropertyERP.Api.Http;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Modules.Company.Branches;

namespace EAS.PropertyERP.Api.Security;

/// <summary>
/// [RequireModule(ErpModules.Accounts)] on a controller or action: 403 module_disabled while the tenant does not have the
/// module (ERP module 02 §4). EndpointSecurityValidator makes it mandatory wherever a permission belongs to a module.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireModuleAttribute(string module) : Attribute
{
    public string Module { get; } = module;
}

/// <summary>
/// Between tenant resolution and authorization, so the answer is "this module is off", not a generic "forbidden"
/// (check order: tenant → module → permission → branch → record).
/// </summary>
public sealed class ModuleGateMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, ITenantModules modules)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RequireModuleAttribute>() is { } required
            && tenant.TenantId is { } tenantId
            && !await modules.IsEnabledAsync(tenantId, required.Module, context.RequestAborted))
        {
            var name = ErpModules.Find(required.Module)?.Name ?? required.Module;
            await Problems.WriteAsync(context, 403, CompanyErrors.ModuleDisabled, $"The {name} module is not switched on for your organization.");
            return;
        }
        await next(context);
    }
}
