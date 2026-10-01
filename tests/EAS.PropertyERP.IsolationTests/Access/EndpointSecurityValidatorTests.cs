using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;
using System.Reflection;

namespace EAS.PropertyERP.IsolationTests.Access;

/// <summary>Default deny (M03 §5.1): the app must refuse to start on an unprotected tenant/platform endpoint.</summary>
public sealed class EndpointSecurityValidatorTests
{
    private sealed class Provider(params ActionDescriptor[] actions) : IActionDescriptorCollectionProvider
    {
        public ActionDescriptorCollection ActionDescriptors { get; } = new(actions, 1);
    }

    private sealed class FakeController;

    private static ControllerActionDescriptor Action(string route, params object[] metadata) => new()
    {
        ActionName = "Act",
        ControllerTypeInfo = typeof(FakeController).GetTypeInfo(),
        AttributeRouteInfo = new AttributeRouteInfo { Template = route },
        EndpointMetadata = metadata.ToList(),
    };

    private static Task Validate(params ActionDescriptor[] actions) =>
        new EndpointSecurityValidator(new Provider(actions)).StartAsync(CancellationToken.None);

    [Fact(DisplayName = "Tenant action without [HasPermission]/[AllowAnyTenantUser] → startup fails")]
    public async Task UnprotectedTenantAction_Fails() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Validate(Action("api/units")));

    [Fact(DisplayName = "Anonymous tenant action → startup fails")]
    public async Task AnonymousTenantAction_Fails() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Validate(Action("api/units", new AllowAnyTenantUserAttribute(), new AllowAnonymousAttribute())));

    [Fact(DisplayName = "Platform action without the PlatformAdmin policy → startup fails")]
    public async Task UnprotectedPlatformAction_Fails() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Validate(Action("api/platform/tenants", new AuthorizeAttribute())));

    [Fact(DisplayName = "Protected actions pass; /api/auth is exempt")]
    public async Task ProtectedActions_Pass() =>
        await Validate(
            Action("api/units", new HasPermissionAttribute("Users.View")),
            Action("api/me/preferences", new AllowAnyTenantUserAttribute()),
            Action("api/platform/tenants", new AuthorizeAttribute { Policy = AuthPolicies.PlatformAdmin }),
            Action("api/auth/login", new AllowAnonymousAttribute()));
}
