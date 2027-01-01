using System.Globalization;
using EAS.PropertyERP.Core.Backups;

namespace EAS.PropertyERP.Modules.Platform.Backups;

/// <summary>
/// Which finished backups to delete. Kept: every one marked Keep, the newest backup of each of the last 7 days,
/// of each of the last 4 weeks and of each of the last 12 months (days in Pakistan time), manual backups for 90 days,
/// and always the newest one. Failed runs are only history rows: they go after 30 days.
/// </summary>
public static class BackupRetention
{
    private static readonly TimeSpan Pakistan = TimeSpan.FromHours(5);

    public static IReadOnlyList<BackupRun> Expired(IReadOnlyCollection<BackupRun> runs, DateTimeOffset now)
    {
        var today = Day(now);
        var done = runs.Where(r => r.Status == BackupStatus.Done).OrderByDescending(r => r.StartedAt).ToList();
        var keep = new HashSet<Guid>();
        if (done.Count > 0) keep.Add(done[0].Id);

        foreach (var r in done)
            if (r.Keep || (r.Trigger == BackupTrigger.Manual && now - r.StartedAt < TimeSpan.FromDays(90))) keep.Add(r.Id);

        var auto = done.Where(r => r.Trigger == BackupTrigger.Auto).ToList();   // newest first, so First() per group is the newest
        KeepNewest(auto.Where(r => Day(r.StartedAt) > today.AddDays(-7)), r => Day(r.StartedAt), keep);
        KeepNewest(auto.Where(r => Day(r.StartedAt) > today.AddDays(-28)), r => Week(Day(r.StartedAt)), keep);
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);   // this month and the 11 before it
        KeepNewest(auto.Where(r => Day(r.StartedAt) >= firstMonth), r => (Day(r.StartedAt).Year, Day(r.StartedAt).Month), keep);

        var expired = done.Where(r => !keep.Contains(r.Id)).ToList();
        expired.AddRange(runs.Where(r => r.Status == BackupStatus.Failed && now - r.StartedAt > TimeSpan.FromDays(30)));
        return expired;
    }

    private static void KeepNewest<TKey>(IEnumerable<BackupRun> runs, Func<BackupRun, TKey> key, HashSet<Guid> keep)
    {
        foreach (var group in runs.GroupBy(key)) keep.Add(group.First().Id);
    }

    private static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(Pakistan).DateTime);

    private static (int, int) Week(DateOnly day)
    {
        var d = day.ToDateTime(TimeOnly.MinValue);
        return (ISOWeek.GetYear(d), ISOWeek.GetWeekOfYear(d));
    }
}
