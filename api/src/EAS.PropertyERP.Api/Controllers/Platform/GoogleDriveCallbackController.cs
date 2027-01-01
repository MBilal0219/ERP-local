using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Modules.Platform.Backups;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Platform;

/// <summary>
/// Google sends the browser back here after "Connect Google Drive". A browser navigation carries no Bearer token, so
/// this is anonymous (under /api/auth): the signed, 10-minute state from BackupService.ConnectUrl names the admin.
/// Always ends on the Backups page, with ?drive=connected or ?drive=error.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route(Path)]
public sealed class GoogleDriveCallbackController(BackupService backups, ILogger<GoogleDriveCallbackController> logger) : ControllerBase
{
    public const string Path = "/api/auth/google-drive/callback";
    private const string Page = "/platform/backups";

    [HttpGet]
    public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, [FromQuery] string? error, CancellationToken ct)
    {
        if (error is not null || string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state))
            return Back("error", error == "access_denied" ? "You did not allow access." : "Google did not finish the sign-in.");
        try
        {
            var email = await backups.CompleteConnectAsync(code, state, ct);
            return Back("connected", email);
        }
        catch (Exception ex) when (ex is ProblemException or GoogleDriveException or HttpRequestException)
        {
            logger.LogWarning(ex, "Google Drive connect failed");
            return Back("error", ex is HttpRequestException ? "Could not reach Google (no internet?)." : ex.Message);
        }
    }

    private RedirectResult Back(string result, string detail) =>
        Redirect($"{Page}?drive={result}&detail={Uri.EscapeDataString(detail)}");
}
