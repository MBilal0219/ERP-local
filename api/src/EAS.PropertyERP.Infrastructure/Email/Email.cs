using System.Text.Json;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;

namespace EAS.PropertyERP.Infrastructure.Email;

public sealed record EmailMessage(string To, string Subject, string Html, string Text);

/// <summary>Transport (SMTP in production, dev-mailbox files in Development).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

/// <summary>
/// Emails are sent by a background job, so request timing never depends on SMTP (no account-existence leak
/// through forgot-password latency) and a mail failure never fails the request (Hangfire retries).
/// </summary>
public interface IEmailQueue
{
    void Enqueue(EmailMessage message);
}

/// <summary>
/// Hangfire-backed queue. The message (which can contain one-time invite/reset links) is encrypted with
/// ASP.NET Data Protection before it is stored as a job argument — no raw token is persisted in plain text.
/// </summary>
public sealed class HangfireEmailQueue(IBackgroundJobClient jobs, IDataProtectionProvider protection) : IEmailQueue
{
    internal const string Purpose = "EAS.Email.v1";

    public void Enqueue(EmailMessage message)
    {
        var payload = protection.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(message));
        jobs.Enqueue<EmailJob>(job => job.SendAsync(payload, CancellationToken.None));
    }
}

/// <summary>Hangfire job: decrypts and sends one email. Retried automatically on failure.</summary>
public sealed class EmailJob(IEmailSender sender, IDataProtectionProvider protection)
{
    [AutomaticRetry(Attempts = 5)]
    public async Task SendAsync(string protectedPayload, CancellationToken ct)
    {
        var json = protection.CreateProtector(HangfireEmailQueue.Purpose).Unprotect(protectedPayload);
        var message = JsonSerializer.Deserialize<EmailMessage>(json) ?? throw new InvalidOperationException("Empty email payload.");
        await sender.SendAsync(message, ct);
    }
}

/// <summary>Bound from "Smtp". Host/User/Password only from user-secrets (dev) or server-only config (prod).</summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = "EAS Property ERP";
}
