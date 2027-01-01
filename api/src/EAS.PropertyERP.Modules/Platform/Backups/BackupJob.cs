using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Backups;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using Hangfire;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Modules.Platform.Backups;

/// <summary>
/// Backs up the whole database into a password zip in the backup folder: SQL Server writes a .bak into the folder's
/// ".work" subfolder, the app zips it (AES-256, opens in 7-Zip or WinRAR), deletes the .bak and applies retention.
/// shortcut: SQL Server must run on this computer (it writes the .bak to a local path the app reads); for a separate
/// database server, back up to a shared folder both can reach.
/// </summary>
public sealed partial class BackupJob(
    AppDbContext db, IOptions<DatabaseOptions> database, IDataProtectionProvider protection, BackupProgress progress,
    IClock clock, ILiveNotifier live, ILogger<BackupJob> logger)
{
    public const string RecurringId = "database-backup";
    public const string WorkFolder = ".work";
    public const string PasswordPurpose = "EAS.Backups.Password";
    private static readonly TimeSpan Pakistan = TimeSpan.FromHours(5);

    /// <summary>The daily run (Hangfire recurring job). Does nothing when automatic backups are off.</summary>
    [AutomaticRetry(Attempts = 0)]
    public async Task RunScheduledAsync(CancellationToken ct)
    {
        if (await db.BackupSettings.AsNoTracking().AnyAsync(s => s.Enabled, ct))
            await RunAsync(BackupTrigger.Auto, null, ct);
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(string trigger, Guid? startedBy, CancellationToken ct)
    {
        var run = new BackupRun { Id = Uuid.New(), Trigger = trigger, StartedAt = clock.UtcNow, StartedBy = startedBy };
        if (!progress.TryBegin(run.Id, run.StartedAt)) return;   // one backup at a time
        string? bak = null, partial = null;
        try
        {
            var settings = await db.BackupSettings.AsNoTracking().FirstOrDefaultAsync(ct)
                ?? throw new BackupFailed("Backup settings are not saved yet.");
            var pw = ZipPassword(settings);
            run.Folder = settings.Folder;
            // Only one backup runs at a time, so a "running" row now is one the app stopped in the middle of.
            await db.BackupRuns.Where(r => r.Status == BackupStatus.Running).ExecuteUpdateAsync(u => u
                .SetProperty(r => r.Status, BackupStatus.Failed).SetProperty(r => r.Error, "The app stopped during this backup."), ct);
            db.BackupRuns.Add(run);
            await db.SaveChangesAsync(ct);
            await live.PublishToPlatformAsync(LiveTopics.BackupsChanged, [run.Id], ct);

            var work = Directory.CreateDirectory(Path.Combine(settings.Folder, WorkFolder)).FullName;
            foreach (var left in Directory.EnumerateFiles(work, "*.bak").Concat(Directory.EnumerateFiles(settings.Folder, "*.zip.partial")).ToList())
                TryDelete(left);   // what a stopped backup left behind
            await using var sql = new SqlConnection(database.Value.ConnectionString);
            await sql.OpenAsync(ct);
            if (OperatingSystem.IsWindows()) await LetSqlServerWriteAsync(sql, work, ct);

            run.DataBytes = await ScalarAsync<long>(sql,
                "SELECT CAST(SUM(CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint)) * 8192 AS bigint) FROM sys.database_files WHERE type = 0", ct);
            var name = $"EAS-backup-{run.StartedAt.ToOffset(Pakistan):yyyy-MM-dd_HH-mm-ss}";
            bak = Path.Combine(work, name + ".bak");

            progress.Step(1, run.DataBytes.Value, run.DataBytes.Value * 2);
            await BackupDatabaseAsync(sql, bak, run.DataBytes.Value, ct);

            var bakBytes = new FileInfo(bak).Length;
            progress.Step(2, bakBytes, run.DataBytes.Value + bakBytes);
            partial = Path.Combine(settings.Folder, name + ".zip.partial");
            await ZipAsync(bak, partial, pw, ct);

            progress.Step(3, 0, run.DataBytes.Value + bakBytes);
            run.FileName = name + ".zip";
            File.Move(partial, Path.Combine(settings.Folder, run.FileName));
            partial = null;
            run.SizeBytes = new FileInfo(Path.Combine(settings.Folder, run.FileName)).Length;
            (run.Status, run.FinishedAt) = (BackupStatus.Done, clock.UtcNow);
            await db.SaveChangesAsync(ct);
            await PruneAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Database backup {RunId} failed", run.Id);
            run.Status = BackupStatus.Failed;
            run.FinishedAt = clock.UtcNow;
            run.Error = Truncate(ex is BackupFailed or SqlException or IOException or UnauthorizedAccessException ? ex.Message : "The backup failed. See the server log.", 1000);
            await SaveFailureAsync(run);
        }
        finally
        {
            TryDelete(bak);
            TryDelete(partial);
            progress.End();
            await live.PublishToPlatformAsync(LiveTopics.BackupsChanged, [run.Id], CancellationToken.None);
        }
    }

    private string ZipPassword(BackupSettings settings)
    {
        if (settings.PasswordCipher is null) throw new BackupFailed("Set a backup password first.");
        try { return protection.CreateProtector(PasswordPurpose).Unprotect(settings.PasswordCipher); }
        catch (System.Security.Cryptography.CryptographicException)
        {
            throw new BackupFailed("The saved backup password can't be read on this computer any more. Enter it again in Backup settings.");
        }
    }

    /// <summary>SQL Server runs as its own Windows account; give it write access to the .work folder (the app owns it).</summary>
    [SupportedOSPlatform("windows")]
    private async Task LetSqlServerWriteAsync(SqlConnection sql, string work, CancellationToken ct)
    {
        var instance = await ScalarAsync<string?>(sql, "SELECT CAST(SERVERPROPERTY('InstanceName') AS nvarchar(128))", ct);
        var account = instance is null ? @"NT Service\MSSQLSERVER" : $@"NT Service\MSSQL${instance}";
        try
        {
            var dir = new DirectoryInfo(work);
            var acl = dir.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(new NTAccount(account), FileSystemRights.Modify,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            dir.SetAccessControl(acl);
        }
        catch (Exception ex) when (ex is IdentityNotMappedException or UnauthorizedAccessException or InvalidOperationException)
        {
            // SQL Server runs under another account: it may already be allowed; BACKUP says so clearly if not.
            logger.LogWarning(ex, "Could not give {Account} write access to {Folder}", account, work);
        }
    }

    private async Task BackupDatabaseAsync(SqlConnection sql, string bak, long dataBytes, CancellationToken ct)
    {
        void OnMessage(object? _, SqlInfoMessageEventArgs e)
        {
            var m = PercentMessage().Match(e.Message);
            if (m.Success) progress.Advance(dataBytes * int.Parse(m.Groups[1].Value) / 100);
        }
        sql.InfoMessage += OnMessage;
        try
        {
            await using var cmd = sql.CreateCommand();
            cmd.CommandTimeout = 0;   // a big database takes as long as it takes
            cmd.CommandText = "DECLARE @db sysname = DB_NAME(); BACKUP DATABASE @db TO DISK = @path WITH COPY_ONLY, INIT, CHECKSUM, STATS = 1";
            cmd.Parameters.AddWithValue("@path", bak);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally { sql.InfoMessage -= OnMessage; }
    }

    private async Task ZipAsync(string bak, string zipPath, string pw, CancellationToken ct)
    {
        await using var input = File.OpenRead(bak);
        await using (var zip = new ZipOutputStream(File.Create(zipPath)) { Password = pw })
        {
            zip.SetLevel(6);
            zip.PutNextEntry(new ZipEntry(Path.GetFileName(bak)) { AESKeySize = 256, DateTime = DateTime.Now, Size = input.Length });
            var buffer = new byte[1 << 20];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await zip.WriteAsync(buffer.AsMemory(0, read), ct);
                progress.Advance(done += read);
            }
            zip.CloseEntry();
        }
    }

    private async Task PruneAsync(CancellationToken ct)
    {
        var runs = await db.BackupRuns.Where(r => r.Status != BackupStatus.Running).ToListAsync(ct);
        var expired = BackupRetention.Expired(runs, clock.UtcNow);
        foreach (var r in expired)
            if (r.Folder is not null && r.FileName is not null) TryDelete(Path.Combine(r.Folder, r.FileName));
        db.BackupRuns.RemoveRange(expired);
        await db.SaveChangesAsync(ct);
    }

    private async Task SaveFailureAsync(BackupRun run)
    {
        try
        {
            if (db.Entry(run).State == EntityState.Detached) db.BackupRuns.Add(run);
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex) { logger.LogError(ex, "Could not record the failed backup {RunId}", run.Id); }
    }

    private static async Task<T> ScalarAsync<T>(SqlConnection sql, string text, CancellationToken ct)
    {
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = text;
        var value = await cmd.ExecuteScalarAsync(ct);
        return value is null or DBNull ? default! : (T)value;
    }

    private void TryDelete(string? path)
    {
        if (path is null) return;
        try { File.Delete(path); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not delete {Path}", path); }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    [GeneratedRegex(@"(\d+) percent processed")]
    private static partial Regex PercentMessage();

    private sealed class BackupFailed(string message) : Exception(message);
}
