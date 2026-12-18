using EAS.PropertyERP.Api.Http;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Notifications;
using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Api.Middleware;

/// <summary>
/// Converts exceptions to ProblemDetails. Expected failures (ProblemException) keep their safe message;
/// everything else becomes a generic 500 with a trace id. Never leaks stack traces, SQL or secrets.
/// A change request (POST/PUT/PATCH/DELETE) that ends in 4xx/5xx is also recorded in the user's notifications
/// (already read: the screen toasted it), so failures can be looked up later.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ProblemException ex)
        {
            await Problems.WriteAsync(context, ex.Status, ex.Code, ex.Title);
        }
        catch (Exception ex) when (ex is TenantContextMissingException or CrossTenantWriteException)
        {
            logger.LogError(ex, "Tenant isolation guard triggered. TraceId {TraceId}", context.TraceIdentifier);
            await Problems.WriteAsync(context, 403, "tenant_isolation", "This action is not allowed.");
        }
        catch (BadHttpRequestException ex)
        {
            await Problems.WriteAsync(context, ex.StatusCode, "bad_request", "The request is invalid.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // client went away — nothing to write
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception. TraceId {TraceId}", context.TraceIdentifier);
            await Problems.WriteAsync(context, 500, "server_error", "An unexpected error occurred.");
        }

        await RecordFailureAsync(context);
    }

    private async Task RecordFailureAsync(HttpContext context)
    {
        var status = context.Response.StatusCode;
        if (status < 400 || status == 401 || context.RequestAborted.IsCancellationRequested) return;
        if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method) || HttpMethods.IsOptions(context.Request.Method)) return;
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api") || path.StartsWithSegments("/api/auth") || path.StartsWithSegments("/api/notifications")) return;
        var tenant = context.RequestServices.GetService<ITenantContext>();
        if (tenant?.TenantId is not { } tenantId || tenant.UserId is not { } userId || userId == Guid.Empty) return;

        var title = context.Items[Problems.TitleKey] as string ?? status switch
        {
            403 => "You do not have permission for this.",
            404 => "That record was not found.",
            409 => "This conflicts with existing data.",
            >= 500 => "An unexpected error occurred.",
            _ => "The request could not be completed.",
        };
        try
        {
            await context.RequestServices.GetRequiredService<IFailureNotifier>()
                .RecordAsync(tenantId, userId, context.Request.Method, path.Value ?? "", status, title, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not record a failed-request notification. TraceId {TraceId}", context.TraceIdentifier);
        }
    }
}
