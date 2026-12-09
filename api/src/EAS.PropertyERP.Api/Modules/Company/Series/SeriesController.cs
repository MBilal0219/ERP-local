using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Company.Series;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Company.Series;

public sealed record SaveSeriesRequest(
    Guid? BranchId, string DocumentType, string Name, string Prefix, string? Suffix, int Digits, SeriesReset Reset, bool IsActive = true, string? Remarks = null)
{
    public SaveSeriesCommand ToCommand() => new(BranchId, DocumentType, Name, Prefix, Suffix, Digits, Reset, IsActive, Remarks);
}

public sealed class SaveSeriesRequestValidator : AbstractValidator<SaveSeriesRequest>
{
    public SaveSeriesRequestValidator()
    {
        RuleFor(x => x.DocumentType).NotEmpty().WithMessage("Choose a document type.").MaximumLength(10);
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter a name.").MaximumLength(100);
        RuleFor(x => x.Prefix).MaximumLength(30);
        RuleFor(x => x.Suffix).MaximumLength(20);
        RuleFor(x => x.Digits).InclusiveBetween(3, 8).WithMessage("Digits are 3 to 8.");
        RuleFor(x => x.Reset).IsInEnum();
        RuleFor(x => x.Remarks).MaximumLength(300);
    }
}

/// <summary>Document numbering: one series engine for vouchers now, invoices and every other document later.</summary>
[ApiController]
[Route("api/series")]
public sealed class SeriesController(SeriesService series) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<SeriesSetup> List(CancellationToken ct) => series.ListAsync(ct);

    /// <summary>What the next document will be numbered; not reserved (the save takes the real number). Every document form shows it.</summary>
    [HttpGet("next")]
    [AllowAnyTenantUser]
    public Task<SeriesPreview> Next([FromQuery] string type, [FromQuery] Guid? branchId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        series.PeekAsync(type, branchId, date ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)), ct);

    [HttpPost]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> Create(SaveSeriesRequest body, CancellationToken ct) =>
        StatusCode(201, await series.GetAsync(await series.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<SeriesItem> Update(Guid id, SaveSeriesRequest body, CancellationToken ct)
    {
        await series.UpdateAsync(id, body.ToCommand(), ct);
        return await series.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await series.DeleteAsync(id, ct);
        return NoContent();
    }
}
