using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Company.FormDesign;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Company;

public sealed record SaveFormDesignRequest(IReadOnlyList<FormFieldItem> Fields);

/// <summary>The Form Designer: field captions, show / hide, required, locked and order of the company's forms.</summary>
[ApiController]
[Route("api/form-design")]
public sealed class FormDesignController(FormDesignService design) : ControllerBase
{
    /// <summary>Every signed-in member reads them: the forms show by them.</summary>
    [HttpGet("{formKey}")]
    [AllowAnyTenantUser]
    public Task<IReadOnlyList<FormFieldItem>> Get(string formKey, CancellationToken ct) => design.GetAsync(formKey, ct);

    [HttpPut("{formKey}")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<IReadOnlyList<FormFieldItem>> Save(string formKey, SaveFormDesignRequest body, CancellationToken ct) =>
        design.SaveAsync(formKey, body.Fields ?? [], ct);
}
