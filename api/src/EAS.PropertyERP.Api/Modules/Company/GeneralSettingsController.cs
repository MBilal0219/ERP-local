using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Company;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Company;

/// <summary>Settings → General. Every user reads it (the app formats dates by it); changing it is an organization setting.</summary>
[ApiController]
[Route("api/settings/general")]
public sealed class GeneralSettingsController(GeneralSettingsService settings) : ControllerBase
{
    [HttpGet]
    [AllowAnyTenantUser]
    public Task<GeneralSettings> Get(CancellationToken ct) => settings.GetAsync(ct);

    [HttpPut]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<GeneralSettings> Save(GeneralSettings body, CancellationToken ct) => settings.SaveAsync(body, ct);
}
