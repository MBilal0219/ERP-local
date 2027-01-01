using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Platform.Backups;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Platform;

public sealed record SetBackupKeepRequest(bool Keep);
public sealed record DriveConnectResponse(string Url);

/// <summary>Whole-database backups: EAS platform admins only (a backup holds every company).</summary>
[ApiController]
[Route("api/platform/backups")]
[Authorize(Policy = AuthPolicies.PlatformAdmin)]
public sealed class BackupsController(BackupService backups, ICurrentUser current) : ControllerBase
{
    [HttpGet("settings")]
    public Task<BackupSettingsView> Settings(CancellationToken ct) => backups.GetSettingsAsync(ct);

    [HttpPut("settings")]
    public Task<BackupSettingsView> SaveSettings(SaveBackupSettings body, CancellationToken ct) =>
        backups.SaveSettingsAsync(body, current.RequireUserId(), ct);

    [HttpGet("status")]
    public Task<BackupStatusView> Status(CancellationToken ct) => backups.StatusAsync(ct);

    [HttpGet]
    public Task<IReadOnlyList<BackupRunView>> List(CancellationToken ct) => backups.ListAsync(ct);

    [HttpPost]
    public async Task<IActionResult> Start(CancellationToken ct)
    {
        await backups.StartAsync(current.RequireUserId(), ct);
        return Accepted();
    }

    [HttpPut("{id:guid}/keep")]
    public Task<BackupRunView> Keep(Guid id, SetBackupKeepRequest body, CancellationToken ct) => backups.SetKeepAsync(id, body.Keep, ct);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await backups.DeleteAsync(id, current.RequireUserId(), ct);
        return NoContent();
    }

    /// <summary>The Google sign-in address; the browser goes there and comes back to /api/auth/google-drive/callback.</summary>
    [HttpPost("google/connect")]
    public DriveConnectResponse ConnectDrive() =>
        new(backups.ConnectUrl(current.RequireUserId(), $"{Request.Scheme}://{Request.Host}{GoogleDriveCallbackController.Path}"));

    [HttpPost("google/disconnect")]
    public Task<BackupSettingsView> DisconnectDrive(CancellationToken ct) => backups.DisconnectAsync(current.RequireUserId(), ct);

    [HttpGet("{id:guid}/file")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var file = await backups.FileAsync(id, ct);
        return PhysicalFile(file.Path, "application/zip", file.FileName, enableRangeProcessing: true);
    }
}
