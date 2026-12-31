using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Api.Http;
using EAS.PropertyERP.Api.Live;
using EAS.PropertyERP.Api.Middleware;
using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Infrastructure;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Seeding;
using EAS.PropertyERP.Modules;
using EAS.PropertyERP.Modules.Platform.UniversalTenant;
using FluentValidation;
using Hangfire;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var env = builder.Environment;

// ---------------------------------------------------------------------------------------------
// Secrets: Development → dotnet user-secrets; Production → server-only appsettings.Production.json
// (not in git, not in publish output). Options are validated on start (missing key → no start).
// ---------------------------------------------------------------------------------------------
builder.Services.AddInfrastructure(config, env);
builder.Services.AddModules();
if (env.IsDevelopment())
{
    builder.Services.AddHostedService<DevDataSeeder>();
    builder.Services.AddHostedService<DevUniversalTenantSeed>();   // after the dev seed: the platform admin exists
}

var dataProtection = builder.Services.AddDataProtection().SetApplicationName("EAS.PropertyERP");
if (config["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers(o => o.Filters.Add<ValidationFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()))   // enums as names ("Suspended"), never numbers
    .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = ctx =>
    {
        var problem = Problems.Create(ctx.HttpContext, 400, "bad_request", "The request body is invalid.");
        return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    });

// ---- Authentication: JWT from the Authorization header only (never a cookie) ----
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<AuthOptions>>((o, auth) =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = auth.Value.Issuer,
            ValidateAudience = true,
            ValidAudience = auth.Value.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = TokenService.CreateKey(auth.Value.SigningKey),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = AuthClaims.Name,
        };
        o.Events = new JwtBearerEvents
        {
            // WebSockets/SSE cannot send headers: SignalR passes the token as ?access_token=. Accepted ONLY on the hub path.
            OnMessageReceived = ctx =>
            {
                if (ctx.HttpContext.Request.Path.StartsWithSegments(LiveHub.Path)
                    && ctx.Request.Query["access_token"] is { Count: 1 } token && !string.IsNullOrEmpty(token[0]))
                    ctx.Token = token[0];
                return Task.CompletedTask;
            },
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();
                await Problems.WriteAsync(ctx.HttpContext, 401, "unauthorized", "Please log in.");
            },
            OnForbidden = ctx => Problems.WriteAsync(ctx.HttpContext, 403, "forbidden", "You don't have access to this."),
        };
    });
builder.Services.AddAuthorization(AuthPolicies.Configure);
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddHostedService<EndpointSecurityValidator>();   // default deny: refuses to start on an unprotected endpoint
builder.Services.AddAuthRateLimits(config);
builder.Services.AddOpenApi();
// Real-time updates (ERP module 01 §3): tenant/user/platform groups; LiveChangesInterceptor publishes after every commit.
builder.Services.AddSignalR(o => o.EnableDetailedErrors = env.IsDevelopment());

// Brotli / gzip for the app files and API answers: a 300 KB list goes as ~30 KB. Fastest level: the CPU cost of a
// higher level is more than the bytes it saves on a LAN or VPS.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Append("application/problem+json");
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.AddSingleton<ILiveNotifier, LiveNotifier>();
builder.Services.AddAntiforgery();   // used by the Hangfire dashboard for its POST actions

var app = builder.Build();

// CLI: `dotnet run -- seed-platform-admin` creates the first EAS platform admin and exits (no server started).
if (args is [PlatformAdminSeedCommand.Name, ..])
{
    Environment.ExitCode = await PlatformAdminSeedCommand.RunAsync(app.Services, Console.Out);
    return;
}
// CLI: `dotnet run -- seed-universal-tenant` creates EAS's own testing tenant (every module, new ones arrive there first).
if (args is [UniversalTenantSeeder.CommandName, ..])
{
    Environment.ExitCode = await UniversalTenantSeeder.RunCommandAsync(app.Services, Console.Out);
    return;
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (env.IsProduction())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Not /api/auth: its answers carry tokens next to what the user typed (BREACH, a size-based attack on compression).
app.UseWhen(c => !c.Request.Path.StartsWithSegments("/api/auth"), b => b.UseResponseCompression());

// Single site: the Angular build lives in wwwroot (see docs/DEPLOYMENT.md). Its file names carry a hash of their
// content, so they are cached for a year and never asked again; index.html and unhashed files are re-checked
// on every visit (a 304 when unchanged), so a deploy shows at once.
var appFiles = new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
        HashedFileName().IsMatch(c.File.Name) ? "public, max-age=31536000, immutable" : "no-cache",
};
app.UseDefaultFiles();
app.UseStaticFiles(appFiles);

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseMiddleware<OneConnectionMiddleware>();
app.UseMiddleware<ModuleGateMiddleware>();   // module off → 403 module_disabled, before any permission check
app.UseAuthorization();

app.MapControllers();
// Access tokens live 15 min: the server closes the connection when its token expires; the client reconnects with a fresh one.
app.MapHub<LiveHub>(LiveHub.Path, o => o.CloseOnAuthenticationExpiration = true);
app.MapGet("/api/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
if (env.IsDevelopment()) app.MapOpenApi("/api/openapi/{documentName}.json").AllowAnonymous();

// Hangfire dashboard — EAS platform admins only (cookie issued by POST /api/platform/jobs-session).
app.MapHangfireDashboard("/jobs", new DashboardOptions
{
    Authorization = [],
    AsyncAuthorization = [new PlatformJobsDashboardFilter()],
    DashboardTitle = "EAS ERP — Jobs",
    AppPath = "/platform",
}).AllowAnonymous();

// Unknown /api routes → JSON 404; everything else → the SPA.
app.Map("/api/{**rest}", (HttpContext ctx) => Problems.WriteAsync(ctx, 404, "not_found", "Not found.")).AllowAnonymous();
app.MapFallbackToFile("index.html", appFiles).AllowAnonymous();

app.Run();

public partial class Program
{
    /// <summary>"main-YVYKCADI.js", "chunk--ZxOvsyJ.js", "styles-X6TQRQPQ.css": Angular's content-hashed output (the hash may hold "-" or "_").</summary>
    [GeneratedRegex(@"-[A-Za-z0-9_-]{8}\.(js|css|woff2?|ttf|svg|png|jpe?g|webp)$")]
    private static partial Regex HashedFileName();
}
