using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Http;

/// <summary>RFC 7807 responses with a stable machine "code" extension (M02 §6.9).</summary>
public static class Problems
{
    public static ProblemDetails Create(HttpContext context, int status, string code, string title)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Type = $"https://httpstatuses.io/{status}",
            Instance = context.Request.Path,
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = context.TraceIdentifier;
        return problem;
    }

    public static async Task WriteAsync(HttpContext context, int status, string code, string title)
    {
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(Create(context, status, code, title), (System.Text.Json.JsonSerializerOptions?)null,
            "application/problem+json");
    }
}
