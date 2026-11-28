using System.Collections.Concurrent;
using EAS.PropertyERP.Infrastructure.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EAS.PropertyERP.IsolationTests.Harness;

/// <summary>Captures outgoing emails instead of sending them.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> Sent { get; } = new();

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        Sent.Enqueue(message);
        return Task.CompletedTask;
    }

    public async Task<EmailMessage> WaitForAsync(string to, string subjectContains)
    {
        for (var i = 0; i < 600; i++)   // up to 60 s: emails are sent by a Hangfire job
        {
            var match = Sent.LastOrDefault(m => m.To == to && m.Subject.Contains(subjectContains, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
            await Task.Delay(100);
        }
        throw new TimeoutException($"No email '{subjectContains}' to {to}.");
    }
}

/// <summary>System time plus an adjustable offset, so tests can "wait" without sleeping.</summary>
public sealed class OffsetClock : EAS.PropertyERP.Core.Common.IClock
{
    public TimeSpan Offset { get; set; }
    /// <summary>When set, time stands still (deterministic grace-window tests on a slow database).</summary>
    public DateTimeOffset? Frozen { get; set; }
    public DateTimeOffset UtcNow => Frozen ?? DateTimeOffset.UtcNow + Offset;
}

/// <summary>
/// Real API pipeline (Environment "Testing") against EASPropertyERP_Test. Secrets are generated per run;
/// rate limits are raised so tests are not throttled. Tests in the "api" collection run sequentially.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public CapturingEmailSender Emails { get; } = new();
    public OffsetClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", TestDatabase.ConnectionString);
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)));
        builder.UseSetting("Jwt:LoginAttemptsPerEmailPerMinute", "1000");
        builder.UseSetting("App:PublicBaseUrl", "https://localhost");
        builder.UseSetting("RateLimit:AuthStrictPerMinute", "100000");
        builder.UseSetting("RateLimit:AuthSessionPerMinute", "100000");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
            services.RemoveAll<EAS.PropertyERP.Core.Common.IClock>();
            services.AddSingleton<EAS.PropertyERP.Core.Common.IClock>(Clock);
            services.AddControllers().AddApplicationPart(typeof(ApiFactory).Assembly);
        });
    }

    public HttpClient CreateApiClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

    Task IAsyncLifetime.InitializeAsync() => TestDatabase.ResetAsync();
    Task IAsyncLifetime.DisposeAsync() => base.DisposeAsync().AsTask();
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
