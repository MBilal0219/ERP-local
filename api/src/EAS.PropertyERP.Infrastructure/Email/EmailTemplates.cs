using System.Net;

namespace EAS.PropertyERP.Infrastructure.Email;

/// <summary>Transactional auth emails: HTML (simple inline-styled layout) + plain-text fallback.</summary>
public static class EmailTemplates
{
    private const string Product = "EAS Property ERP";

    public static EmailMessage Invite(string to, string tenantName, string link, int expiresHours)
    {
        var subject = $"You're invited to {tenantName} on {Product}";
        var html = Layout(
            "You're invited",
            $"<p>You have been invited to join <strong>{WebUtility.HtmlEncode(tenantName)}</strong> on {Product}.</p>" +
            "<p>Click below to accept the invitation.</p>",
            link, "Accept invitation",
            $"This link expires in {expiresHours} hours and can be used once. If you weren't expecting it, ignore this email.");
        var text = $"You have been invited to join {tenantName} on {Product}.\n\nAccept: {link}\n\n" +
                   $"This link expires in {expiresHours} hours and can be used once.";
        return new EmailMessage(to, subject, html, text);
    }

    public static EmailMessage PasswordReset(string to, string link)
    {
        const string subject = "Reset your password";
        var html = Layout(
            "Reset your password",
            "<p>A password reset was requested for your account.</p>" +
            "<p>If this was you, choose a new password below. Otherwise you can ignore this email.</p>",
            link, "Reset password",
            "This link can be used once and expires soon. Resetting your password signs you out on all devices.");
        var text = $"A password reset was requested for your account.\n\nReset: {link}\n\n" +
                   "If you did not request this, ignore this email.";
        return new EmailMessage(to, subject, html, text);
    }

    // Email clients need inline styles; these hex values live only in email HTML, never in app components.
    private static string Layout(string heading, string bodyHtml, string link, string actionLabel, string footer) => $"""
        <!doctype html>
        <html><body style="margin:0;padding:24px;background:#f1f5f9;font-family:Segoe UI,Arial,sans-serif;color:#0f172a">
          <table role="presentation" width="100%" style="max-width:520px;margin:0 auto;background:#ffffff;border-radius:8px">
            <tr><td style="background:#0f766e;color:#f0fdfa;padding:16px 24px;font-weight:600">{Product}</td></tr>
            <tr><td style="padding:24px">
              <h1 style="font-size:20px;margin:0 0 16px">{WebUtility.HtmlEncode(heading)}</h1>
              {bodyHtml}
              <p style="margin:24px 0"><a href="{WebUtility.HtmlEncode(link)}"
                 style="background:#0f766e;color:#f0fdfa;padding:10px 18px;border-radius:6px;text-decoration:none;display:inline-block">{WebUtility.HtmlEncode(actionLabel)}</a></p>
              <p style="font-size:12px;color:#64748b">{WebUtility.HtmlEncode(footer)}</p>
            </td></tr>
          </table>
        </body></html>
        """;
}
