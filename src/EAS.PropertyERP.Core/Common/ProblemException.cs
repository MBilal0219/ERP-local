namespace EAS.PropertyERP.Core.Common;

/// <summary>
/// Expected failure with a safe message. Converted to RFC 7807 ProblemDetails
/// (status, title, extension "code") by the API exception middleware.
/// Never put secrets, tokens or internal details in it.
/// </summary>
public class ProblemException(int status, string code, string title) : Exception(title)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string Title { get; } = title;

    public static ProblemException BadRequest(string code, string title) => new(400, code, title);
    public static ProblemException Unauthorized(string code, string title) => new(401, code, title);
    public static ProblemException Forbidden(string code, string title) => new(403, code, title);
    public static ProblemException NotFound(string code, string title) => new(404, code, title);
    public static ProblemException TooManyRequests(string code, string title) => new(429, code, title);
}
