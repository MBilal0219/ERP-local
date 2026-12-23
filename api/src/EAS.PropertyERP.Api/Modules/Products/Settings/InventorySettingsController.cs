using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Settings;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Settings;

/// <summary>Inventory control: the company's item master and batch switches.</summary>
[ApiController]
[Route("api/products/settings")]
[RequireModule(ErpModules.Products)]
public sealed class InventorySettingsController(InventorySettingsService settings) : ControllerBase
{
    /// <summary>Every products user reads them: the item form shows its parts by them.</summary>
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<InventorySettingsItem> Get(CancellationToken ct) => settings.GetAsync(ct);

    /// <summary>Changing them is an organization setting, as the sales rules.</summary>
    [HttpPut]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<InventorySettingsItem> Save(InventorySettingsItem body, CancellationToken ct) => settings.SaveAsync(body, ct);
}
