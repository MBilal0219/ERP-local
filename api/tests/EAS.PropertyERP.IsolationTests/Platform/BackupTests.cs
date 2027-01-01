using EAS.PropertyERP.Core.Backups;
using EAS.PropertyERP.IsolationTests.Harness;
using EAS.PropertyERP.Modules.Platform.Backups;
using ICSharpCode.SharpZipLib.Zip;

namespace EAS.PropertyERP.IsolationTests.Platform;

[Collection(ApiCollection.Name)]
public sealed class BackupTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);

    [Fact(DisplayName = "Backup now writes a password zip of the database; tenant users can't reach backups")]
    public async Task BackupNow()
    {
        var admin = await _data.UserAsync("backup-admin", platformAdmin: true);
        var platform = new AuthClient(factory.CreateApiClient());
        await platform.LoginAsync(admin.Email!);
        var folder = Path.Combine(Path.GetTempPath(), "eas-backup-tests", Guid.NewGuid().ToString("N"));
        const string password = "Backup-Pass#2026";

        Assert.Equal("backup_invalid", (await platform.PutAsync("/api/platform/backups/settings", new { enabled = true, folder, dailyAt = "18:00", password = "" })).Code);
        var saved = await platform.PutAsync("/api/platform/backups/settings", new { enabled = false, folder, dailyAt = "18:00", password });
        Assert.Equal(200, saved.Status);
        Assert.True(saved.Body.GetProperty("passwordSet").GetBoolean());
        Assert.False(saved.Body.TryGetProperty("password", out _));

        var stale = new BackupRun { Id = Guid.NewGuid(), Trigger = BackupTrigger.Auto, Status = BackupStatus.Running, StartedAt = DateTimeOffset.UtcNow.AddHours(-1) };
        await using (var db = TestDatabase.CreateContext(null, platform: true))
        {
            db.BackupRuns.Add(stale);   // a backup the app was stopped in the middle of
            await db.SaveChangesAsync();
        }

        Assert.Equal(202, (await platform.PostAsync("/api/platform/backups", new { })).Status);
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while ((await platform.GetAsync("/api/platform/backups/status")).Body.GetProperty("progress").GetProperty("running").GetBoolean())
        {
            Assert.True(DateTime.UtcNow < deadline, "the backup did not finish in 90 seconds");
            await Task.Delay(300);
        }

        var last = (await platform.GetAsync("/api/platform/backups/status")).Body.GetProperty("lastRun");
        Assert.Equal("done", last.GetProperty("status").GetString());
        Assert.True(last.GetProperty("fileExists").GetBoolean());
        var zipPath = Path.Combine(folder, last.GetProperty("fileName").GetString()!);
        await using (var db = TestDatabase.CreateContext(null, platform: true))
            Assert.Equal(BackupStatus.Failed, (await db.BackupRuns.FindAsync(stale.Id))!.Status);
        Assert.Empty(Directory.GetFiles(Path.Combine(folder, BackupJob.WorkFolder)));   // the .bak is gone

        using (var zip = new ZipFile(zipPath) { Password = password })
        {
            var entry = Assert.Single(zip.Cast<ZipEntry>());
            Assert.EndsWith(".bak", entry.Name);
            Assert.True(entry.AESKeySize == 256 && entry.Size > 1_000_000);
            using var s = zip.GetInputStream(entry);
            Assert.True(s.ReadByte() >= 0);
        }
        using (var zip = new ZipFile(zipPath) { Password = "wrong-password" })
            Assert.ThrowsAny<Exception>(() => zip.GetInputStream(zip[0]).ReadByte());

        var t = await _data.TwoTenantsAsync();
        var owner = new AuthClient(factory.CreateApiClient());
        await owner.LoginAsync(t.OwnerA.Email!);
        Assert.Equal(403, (await owner.GetAsync("/api/platform/backups/settings")).Status);
        Assert.Equal(403, (await owner.PostAsync("/api/platform/backups", new { })).Status);

        var id = last.GetProperty("id").GetGuid();
        var download = await platform.GetBytesAsync($"/api/platform/backups/{id}/file");
        Assert.Equal((200, new FileInfo(zipPath).Length), (download.Status, (long)download.Bytes.Length));
        Assert.Equal(204, (await platform.DeleteAsync($"/api/platform/backups/{id}")).Status);
        Assert.False(File.Exists(zipPath));
        Directory.Delete(folder, recursive: true);
    }

    [Fact(DisplayName = "Retention keeps 7 daily, 4 weekly, 12 monthly, kept and recent manual backups")]
    public void Retention()
    {
        var now = new DateTimeOffset(2027, 1, 1, 13, 0, 0, TimeSpan.Zero);   // 18:00 in Pakistan
        var runs = Enumerable.Range(0, 500).Select(d => Run(now.AddDays(-d), BackupTrigger.Auto)).ToList();
        var keptOld = Run(now.AddDays(-700), BackupTrigger.Auto, keep: true);
        var manualNew = Run(now.AddDays(-30), BackupTrigger.Manual);
        var manualOld = Run(now.AddDays(-100), BackupTrigger.Manual);
        var failedNew = Run(now.AddDays(-10), BackupTrigger.Auto, BackupStatus.Failed);
        var failedOld = Run(now.AddDays(-40), BackupTrigger.Auto, BackupStatus.Failed);
        runs.AddRange([keptOld, manualNew, manualOld, failedNew, failedOld]);

        var expired = BackupRetention.Expired(runs, now).Select(r => r.Id).ToHashSet();
        var kept = runs.Where(r => !expired.Contains(r.Id)).ToList();

        Assert.All(runs.Take(7), r => Assert.DoesNotContain(r.Id, expired));                 // the last 7 days
        Assert.Contains(keptOld.Id, kept.Select(r => r.Id));
        Assert.Contains(manualNew.Id, kept.Select(r => r.Id));
        Assert.Contains(manualOld.Id, expired);
        Assert.Contains(failedOld.Id, expired);
        Assert.DoesNotContain(failedNew.Id, expired);
        var keptAuto = kept.Where(r => r.Trigger == BackupTrigger.Auto && r.Status == BackupStatus.Done && !r.Keep).ToList();
        Assert.InRange(keptAuto.Count, 12, 7 + 4 + 12);
        Assert.All(keptAuto, r => Assert.True(now - r.StartedAt < TimeSpan.FromDays(366)));
        Assert.Equal(12, keptAuto.Select(r => (r.StartedAt.AddHours(5).Year, r.StartedAt.AddHours(5).Month)).Distinct().Count());
        Assert.Empty(BackupRetention.Expired([Run(now.AddYears(-3), BackupTrigger.Manual)], now));   // never the only backup
    }

    private static BackupRun Run(DateTimeOffset at, string trigger, string status = BackupStatus.Done, bool keep = false) =>
        new() { Id = Guid.NewGuid(), StartedAt = at, Trigger = trigger, Status = status, Keep = keep, FileName = "x.zip" };
}
