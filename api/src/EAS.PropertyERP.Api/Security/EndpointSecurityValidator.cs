using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace EAS.PropertyERP.Api.Security;

/// <summary>
/// Default deny, enforced at startup (M03 §5.1). The app REFUSES TO START when:
/// - a tenant action (any route outside /api/auth and /api/platform) has neither [HasPermission] nor [AllowAnyTenantUser],
///   or is [AllowAnonymous];
/// - an action uses a permission of a switchable module without [RequireModule] for that module;
/// - a /api/platform action is not protected by the PlatformAdmin policy.
/// </summary>
public sealed class EndpointSecurityValidator(IActionDescriptorCollectionProvider actions) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        foreach (var action in actions.ActionDescriptors.Items.OfType<ControllerActionDescriptor>())
        {
            var route = "/" + (action.AttributeRouteInfo?.Template ?? string.Empty).TrimStart('/');
            var metadata = action.EndpointMetadata;
            var name = $"{action.ControllerTypeInfo.Name}.{action.ActionName} ({route})";

            if (route.StartsWith("/api/auth", StringComparison.OrdinalIgnoreCase)) continue;

            if (route.StartsWith("/api/platform", StringComparison.OrdinalIgnoreCase))
            {
                var platform = metadata.OfType<AuthorizeAttribute>().Any(a => a.Policy == AuthPolicies.PlatformAdmin);
                if (!platform || metadata.OfType<IAllowAnonymous>().Any())
                    problems.Add($"{name}: platform endpoints need [Authorize(Policy = AuthPolicies.PlatformAdmin)].");
                continue;
            }

            var hasPermission = metadata.OfType<HasPermissionAttribute>().Any();
            var anyTenantUser = metadata.OfType<AllowAnyTenantUserAttribute>().Any();
            if (!hasPermission && !anyTenantUser)
                problems.Add($"{name}: tenant endpoints need [HasPermission(...)] or [AllowAnyTenantUser].");
            var required = metadata.OfType<RequireModuleAttribute>().Select(m => m.Module).ToHashSet();
            foreach (var module in metadata.OfType<HasPermissionAttribute>().SelectMany(p => p.AnyOf).Select(c => Permissions.Find(c)?.ErpModule).OfType<string>().Distinct())
            {
                if (!required.Contains(module)) problems.Add($"{name}: permissions of {module} need [RequireModule(\"{module}\")].");
            }
            if (metadata.OfType<IAllowAnonymous>().Any())
                problems.Add($"{name}: tenant endpoints cannot be [AllowAnonymous].");
        }

        if (problems.Count > 0)
            throw new InvalidOperationException("Endpoint security check failed (default deny):\n" + string.Join("\n", problems));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
