using EAS.PropertyERP.Api.Http;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Api.Middleware;

/// <summary>
/// Converts exceptions to ProblemDetails. Expected failures (ProblemException) keep their safe message;
/// everything else becomes a generic 500 with a trace id. Never leaks stack traces, SQL or secrets.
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
    }
}
