using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Infrastructure.Access;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Auditing;
using EAS.PropertyERP.Infrastructure.Email;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Jobs;
using EAS.PropertyERP.Infrastructure.Modules;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Infrastructure.Persistence.Interceptors;
using EAS.PropertyERP.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        // ---- Options + startup validation (the app refuses to start on missing secrets) ----
        services.AddOptions<DatabaseOptions>()
            .Configure(o => o.ConnectionString = config.GetConnectionString("Default") ?? string.Empty)
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "ConnectionStrings:Default is missing.")
            .ValidateOnStart();
        services.AddOptions<AuthOptions>()
            .Bind(config.GetSection(AuthOptions.SectionName))
            .Validate(o => o.HasValidSigningKey(), $"Jwt:SigningKey is missing or shorter than {AuthOptions.MinSigningKeyBytes} bytes.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Issuer/Audience missing.")
            .ValidateOnStart();
        services.AddOptions<AppOptions>().Bind(config.GetSection(AppOptions.SectionName));
        services.AddOptions<SmtpOptions>()
            .Bind(config.GetSection(SmtpOptions.SectionName))
            .Validate(o => env.IsDevelopment() || env.IsEnvironment("Testing") || !string.IsNullOrWhiteSpace(o.Host),
                "Smtp:Host is required outside Development.")
            .ValidateOnStart();

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<Core.Printing.IPdfRenderer, Printing.ChromiumPdfRenderer>();   // module 01d: one headless browser for the app
        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        // ---- Tenancy + persistence ----
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantContextSetter>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantSessionContextInterceptor>();
        services.TryAddSingleton<ILiveNotifier, NullLiveNotifier>();   // the API host replaces it with the SignalR notifier
        services.AddScoped<LiveChangesInterceptor>();
        services.AddDbContext<AppDbContext>((sp, o) =>
        {
            o.UseSqlServer(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString,
                sql => sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
            o.AddInterceptors(sp.GetRequiredService<TenantSessionContextInterceptor>(), sp.GetRequiredService<LiveChangesInterceptor>());
        });

        // ---- Identity: users only (no roles), password + lockout policy (M02 §7) ----
        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 10;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 4;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddPasswordValidator<PasswordPolicyValidator>();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));

        services.AddSingleton<AuthStateCache>();
        services.AddScoped<TokenService>();
        services.AddScoped<CredentialVerifier>();
        services.AddScoped<SessionService>();
        services.AddScoped<AccountSessionService>();
        services.AddScoped<AuthService>();
        services.AddScoped<PasswordService>();
        services.AddScoped<InviteService>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<Core.Notifications.IFailureNotifier, Notifications.FailureNotifier>();

        // ---- Modules per tenant (ERP module 02) ----
        services.AddSingleton<ITenantModules, TenantModules>();
        services.AddScoped<ModuleActivator>();

        // ---- Authorization (M03) ----
        services.AddSingleton<PermissionCache>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddHostedService<PermissionCatalogSync>();

        // ---- Background jobs (Hangfire, SQL Server storage) + email through a job ----
        services.AddJobs(config);
        services.AddScoped<IEmailQueue, HangfireEmailQueue>();
        if (!string.IsNullOrWhiteSpace(config[$"{SmtpOptions.SectionName}:Host"]))
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        else
            services.AddSingleton<IEmailSender, DevFileEmailSender>();

        return services;
    }
}
