using EAS.PropertyERP.Infrastructure.Identity;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Infrastructure.Jobs;

/// <summary>Bound from "Jobs".</summary>
public sealed class JobsOptions
{
    public const string SectionName = "Jobs";
    /// <summary>Run a Hangfire server in this process (the single IIS site does).</summary>
    public bool RunServer { get; set; } = true;
    /// <summary>Create/upgrade the [HangFire] schema on start (needs DDL rights — see DEPLOYMENT.md).</summary>
    public bool PrepareSchema { get; set; } = true;
    public int WorkerCount { get; set; } = 5;
}

public static class JobsSetup
{
    /// <summary>Hangfire on SQL Server storage (same database, schema [HangFire]); no Redis (Plesk friendly).</summary>
    public static IServiceCollection AddJobs(this IServiceCollection services, IConfiguration config)
    {
        var options = config.GetSection(JobsOptions.SectionName).Get<JobsOptions>() ?? new JobsOptions();
        services.Configure<JobsOptions>(config.GetSection(JobsOptions.SectionName));

        services.AddHangfire((sp, cfg) => cfg
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseSqlServerStorage(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString, new SqlServerStorageOptions
            {
                SchemaName = "HangFire",
                PrepareSchemaIfNecessary = options.PrepareSchema,
                QueuePollInterval = TimeSpan.Zero,          // SQL Server 2016+: long polling, near-instant pickup
                CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                UseRecommendedIsolationLevel = true,
                DisableGlobalLocks = true,
            }));

        if (options.RunServer)
            services.AddHangfireServer(o => o.WorkerCount = Math.Max(1, options.WorkerCount));

        return services;
    }
}
