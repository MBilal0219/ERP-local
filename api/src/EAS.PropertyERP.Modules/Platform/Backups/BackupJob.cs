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
/// ".work" subfolder, the app zips it (AES-256, opens in 7-Zip or WinRAR), deletes the .bak, uploads the zip to Google
/// Drive when it is connected, and applies retention (locally and in Drive).
/// shortcut: SQL Server must run on this computer (it writes the .bak to a local path the app reads); for a separate
/// database server, back up to a shared folder both can reach.
/// </summary>
public sealed partial class BackupJob(
    AppDbContext db, IOptions<DatabaseOptions> database, IDataProtectionProvider protection, BackupProgress progress,
    GoogleDrive drive, IClock clock, ILiveNotifier live, ILogger<BackupJob> logger)
{
    public const string RecurringId = "database-backup";
    public const string WorkFolder = ".work";
    public const string PasswordPurpose = "EAS.Backups.Password";
    public const string DrivePurpose = "EAS.Backups.GoogleDrive";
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
            var toDrive = drive.Configured && settings.DriveRefreshCipher is not null;
            if (toDrive) progress.SetSteps(4);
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

            progress.Step(1, run.DataBytes.Value, run.DataBytes.Value * (toDrive ? 3 : 2));
            await BackupDatabaseAsync(sql, bak, run.DataBytes.Value, ct);

            var bakBytes = new FileInfo(bak).Length;
            progress.Step(2, bakBytes, run.DataBytes.Value + bakBytes * (toDrive ? 2 : 1));
            partial = Path.Combine(settings.Folder, name + ".zip.partial");
            await ZipAsync(bak, partial, pw, ct);

            var zipBytes = new FileInfo(partial).Length;
            progress.Step(3, 0, run.DataBytes.Value + bakBytes + (toDrive ? zipBytes : 0));
            run.FileName = name + ".zip";
            var zip = Path.Combine(settings.Folder, run.FileName);
            File.Move(partial, zip);
            partial = null;
            run.SizeBytes = zipBytes;
            (run.Status, run.FinishedAt) = (BackupStatus.Done, clock.UtcNow);
            await db.SaveChangesAsync(ct);

            string? access = null;
            if (toDrive)
            {
                progress.Step(4, zipBytes, run.DataBytes.Value + bakBytes + zipBytes);
                access = await UploadAsync(run, settings, zip, ct);
                run.FinishedAt = clock.UtcNow;
                await db.SaveChangesAsync(ct);
            }
            try { await PruneAsync(toDrive, access, ct); }
            catch (Exception ex) { logger.LogWarning(ex, "Backup {RunId} is saved; removing old backups failed", run.Id); }   // the new backup stays good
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

    /// <summary>
    /// The zip into Drive's "EAS Backups" folder. A failure is written on the run (DriveError), never fails the backup:
    /// the local zip is good. Returns the access token for the Drive part of retention, or null.
    /// </summary>
    private async Task<string?> UploadAsync(BackupRun run, BackupSettings settings, string zip, CancellationToken ct)
    {
        try
        {
            var refresh = protection.CreateProtector(DrivePurpose).Unprotect(settings.DriveRefreshCipher!);
            var access = await drive.AccessTokenAsync(refresh, ct);
            var folderId = await drive.EnsureFolderAsync(access, settings.DriveFolderId, ct);
            if (folderId != settings.DriveFolderId)
            {
                await db.BackupSettings.Where(s => s.Id == settings.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.DriveFolderId, folderId), ct);
                settings.DriveFolderId = folderId;
            }
            run.DriveFileId = await drive.UploadAsync(access, folderId, zip, progress.Advance, ct);
            return access;
        }
        catch (Exception ex) when (ex is GoogleDriveException or HttpRequestException or TaskCanceledException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogWarning(ex, "Backup {RunId}: the Google Drive upload failed", run.Id);
            run.DriveError = Truncate(ex switch
            {
                GoogleDriveException => ex.Message,
                System.Security.Cryptography.CryptographicException => "The saved Google Drive sign-in can't be read on this computer. Connect Google Drive again.",
                _ => "Could not reach Google Drive (no internet?).",
            }, 1000);
            return null;
        }
    }

    private async Task PruneAsync(bool driveOn, string? driveAccess, CancellationToken ct)
    {
        var runs = await db.BackupRuns.Where(r => r.Status != BackupStatus.Running).ToListAsync(ct);
        var expired = BackupRetention.Expired(runs, clock.UtcNow)
            .Where(r => !(driveOn && driveAccess is null && r.DriveFileId is not null))   // Drive unreachable now: prune its copies next time
            .ToList();
        foreach (var r in expired)
        {
            if (r.Folder is not null && r.FileName is not null) TryDelete(Path.Combine(r.Folder, r.FileName));
            if (driveAccess is not null && r.DriveFileId is not null)
            {
                try { await drive.DeleteAsync(driveAccess, r.DriveFileId, ct); }
                catch (Exception ex) when (ex is GoogleDriveException or HttpRequestException) { logger.LogWarning(ex, "Could not delete {File} from Google Drive", r.DriveFileId); }
            }
        }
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
