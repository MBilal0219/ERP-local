using System.Globalization;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Backups;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.Infrastructure.Persistence;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Platform.Backups;

public sealed record BackupSettingsView(bool Enabled, string Folder, string DailyAt, bool PasswordSet, DateTimeOffset? UpdatedAt);
/// <summary>Password null or empty keeps the saved one.</summary>
public sealed record SaveBackupSettings(bool Enabled, string Folder, string DailyAt, string? Password);
public sealed record BackupRunView(
    Guid Id, string Trigger, string Status, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, string? FileName,
    long? SizeBytes, long? DataBytes, string? Error, bool Keep, bool FileExists);
public sealed record BackupStatusView(BackupProgressView Progress, BackupRunView? LastRun);
public sealed record BackupFile(string Path, string FileName);

/// <summary>Platform → Backups: settings, the daily schedule, "Backup now", the list, keep, delete and download.</summary>
public sealed partial class BackupService(
    AppDbContext db, IDataProtectionProvider protection, IRecurringJobManager recurring, IBackgroundJobClient jobs,
    BackupProgress progress, IAuditLogger audit, ILiveNotifier live, IClock clock)
{
    public static readonly TimeOnly DefaultDailyAt = new(18, 0);   // the office is open: a computer that is off at night misses it
    public static string DefaultFolder => OperatingSystem.IsWindows() ? @"C:\EAS Backups" : "/var/opt/eas-backups";

    public async Task<BackupSettingsView> GetSettingsAsync(CancellationToken ct = default)
    {
        var s = await db.BackupSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return s is null
            ? new BackupSettingsView(false, DefaultFolder, DefaultDailyAt.ToString("HH:mm", CultureInfo.InvariantCulture), false, null)
            : new BackupSettingsView(s.Enabled, s.Folder, s.DailyAt.ToString("HH:mm", CultureInfo.InvariantCulture), s.PasswordCipher is not null, s.UpdatedAt);
    }

    public async Task<BackupSettingsView> SaveSettingsAsync(SaveBackupSettings input, Guid userId, CancellationToken ct = default)
    {
        var folder = (input.Folder ?? "").Trim();
        if (folder.Length is 0 or > 400 || !Path.IsPathFullyQualified(folder))
            throw ProblemException.BadRequest("backup_invalid", "Enter the full path of the backup folder, e.g. C:\\EAS Backups.");
        if (!TimeOnly.TryParseExact(input.DailyAt ?? "", "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            throw ProblemException.BadRequest("backup_invalid", "Choose the time of the daily backup.");
        var newPw = string.IsNullOrEmpty(input.Password) ? null : input.Password;
        if (newPw is { Length: < 8 or > 128 })
            throw ProblemException.BadRequest("backup_invalid", "The backup password needs 8 to 128 characters.");
        CheckWritable(folder);

        var s = await db.BackupSettings.FirstOrDefaultAsync(ct);
        if (s is null) db.BackupSettings.Add(s = new BackupSettings { Id = Uuid.New() });
        if (newPw is not null) s.PasswordCipher = protection.CreateProtector(BackupJob.PasswordPurpose).Protect(newPw);
        if (input.Enabled && s.PasswordCipher is null)
            throw ProblemException.BadRequest("backup_invalid", "Set a backup password to turn on daily backups.");
        (s.Enabled, s.Folder, s.DailyAt, s.UpdatedAt, s.UpdatedBy) = (input.Enabled, folder, at, clock.UtcNow, userId);
        await db.SaveChangesAsync(ct);

        if (s.Enabled)
            recurring.AddOrUpdate<BackupJob>(BackupJob.RecurringId, j => j.RunScheduledAsync(CancellationToken.None), Cron.Daily(at.Hour, at.Minute),
                new RecurringJobOptions { TimeZone = Pakistan() });
        else
            recurring.RemoveIfExists(BackupJob.RecurringId);

        await audit.WriteAsync(new AuditEntry(AuditActions.BackupSettingsChanged, null, userId, "BackupSettings", s.Id,
            new { s.Enabled, s.Folder, DailyAt = input.DailyAt, PasswordChanged = newPw is not null }), ct);
        return await GetSettingsAsync(ct);
    }

    public async Task<IReadOnlyList<BackupRunView>> ListAsync(CancellationToken ct = default)
    {
        var runs = await db.BackupRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Take(200).ToListAsync(ct);
        return runs.Select(View).ToList();
    }

    public async Task<BackupStatusView> StatusAsync(CancellationToken ct = default)
    {
        var last = await db.BackupRuns.AsNoTracking().Where(r => r.Status != BackupStatus.Running)
            .OrderByDescending(r => r.StartedAt).FirstOrDefaultAsync(ct);
        return new BackupStatusView(progress.View(clock.UtcNow), last is null ? null : View(last));
    }

    public async Task StartAsync(Guid userId, CancellationToken ct = default)
    {
        var s = await db.BackupSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (s?.PasswordCipher is null)
            throw ProblemException.BadRequest("backup_not_set_up", "Save the backup folder and password first.");
        if (!progress.TryQueue(clock.UtcNow))
            throw new ProblemException(409, "backup_running", "A backup is already running.");
        jobs.Enqueue<BackupJob>(j => j.RunAsync(BackupTrigger.Manual, userId, CancellationToken.None));
        await audit.WriteAsync(new AuditEntry(AuditActions.BackupStarted, null, userId, "BackupRun"), ct);
        await live.PublishToPlatformAsync(LiveTopics.BackupsChanged, [], ct);
    }

    public async Task<BackupRunView> SetKeepAsync(Guid id, bool keep, CancellationToken ct = default)
    {
        var run = await FindAsync(id, ct);
        run.Keep = keep;
        await db.SaveChangesAsync(ct);
        await live.PublishToPlatformAsync(LiveTopics.BackupsChanged, [id], ct);
        return View(run);
    }

    public async Task DeleteAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var run = await FindAsync(id, ct);
        if (run.Status == BackupStatus.Running)
            throw new ProblemException(409, "backup_running", "This backup is still running.");
        if (PathOf(run) is { } path && File.Exists(path)) File.Delete(path);
        db.BackupRuns.Remove(run);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.BackupDeleted, null, userId, "BackupRun", id, new { run.FileName }), ct);
        await live.PublishToPlatformAsync(LiveTopics.BackupsChanged, [id], ct);
    }

    public async Task<BackupFile> FileAsync(Guid id, CancellationToken ct = default)
    {
        var run = await FindAsync(id, ct);
        var path = PathOf(run);
        if (path is null || !File.Exists(path))
            throw ProblemException.NotFound("backup_file_missing", "The backup file is no longer in the backup folder.");
        return new BackupFile(path, run.FileName!);
    }

    private async Task<BackupRun> FindAsync(Guid id, CancellationToken ct) =>
        await db.BackupRuns.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw ProblemException.NotFound("backup_not_found", "Backup not found.");

    /// <summary>The zip's path, only for a name the job wrote (never a path from a request).</summary>
    private static string? PathOf(BackupRun run) =>
        run.Folder is not null && run.FileName is not null && FileName().IsMatch(run.FileName) ? Path.Combine(run.Folder, run.FileName) : null;

    private static BackupRunView View(BackupRun r) => new(r.Id, r.Trigger, r.Status, r.StartedAt, r.FinishedAt, r.FileName,
        r.SizeBytes, r.DataBytes, r.Error, r.Keep, PathOf(r) is { } p && File.Exists(p));

    private static void CheckWritable(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".eas-write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw ProblemException.BadRequest("backup_folder", $"The app can't write to this folder: {ex.Message}");
        }
    }

    private static TimeZoneInfo Pakistan()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.CreateCustomTimeZone("PKT", TimeSpan.FromHours(5), "Pakistan", "Pakistan"); }
    }

    [GeneratedRegex(@"^EAS-backup-[0-9_-]+\.zip$")]
    private static partial Regex FileName();
}
