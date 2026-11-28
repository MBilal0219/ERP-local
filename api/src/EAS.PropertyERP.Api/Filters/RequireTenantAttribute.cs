using EAS.PropertyERP.Api.Http;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EAS.PropertyERP.Api.Filters;

/// <summary>Tenant endpoints: 403 unless the request resolved to a tenant (platform / pre-auth tokens are rejected).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class RequireTenantAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var tenant = context.HttpContext.RequestServices.GetRequiredService<ITenantContext>();
        if (tenant.HasTenant) return;

        context.Result = new ObjectResult(Problems.Create(context.HttpContext, 403, "tenant_required",
            "This endpoint requires an organization session."))
        {
            StatusCode = 403,
            ContentTypes = { "application/problem+json" },
        };
    }
}

/// <summary>
/// Explicit opt-out of permission checks for a tenant endpoint (e.g. data every member may see).
/// Still requires a tenant session. Every tenant action must carry this or [HasPermission] (M03 §5.1 default deny).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowAnyTenantUserAttribute : RequireTenantAttribute;
