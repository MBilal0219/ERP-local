namespace EAS.PropertyERP.Core.Common;

/// <summary>
/// A dashboard period and the one it is compared with (dashboard rule: every headline number answers "compared to what?").
/// A period that starts on the 1st steps back by whole months, so 1–17 Dec compares with 1–17 Nov, a quarter so far with
/// the last quarter to the same day, a year so far with last year to the same day, and a whole month with the whole
/// month before. Any other period compares with the same number of days just before it.
/// </summary>
public readonly record struct ReportPeriod(DateOnly From, DateOnly To)
{
    public DateOnly PreviousFrom => Previous.From;
    public DateOnly PreviousTo => Previous.To;

    private (DateOnly From, DateOnly To) Previous
    {
        get
        {
            if (From.Day != 1)
            {
                var days = To.DayNumber - From.DayNumber;
                var to = From.AddDays(-1);
                return (to.AddDays(-days), to);
            }
            var months = (To.Year * 12 + To.Month) - (From.Year * 12 + From.Month) + 1;
            var from = From.AddMonths(-months);
            var shifted = To.AddMonths(-months);
            var toIsMonthEnd = To.Day == DateTime.DaysInMonth(To.Year, To.Month);
            var end = toIsMonthEnd ? new DateOnly(shifted.Year, shifted.Month, DateTime.DaysInMonth(shifted.Year, shifted.Month)) : shifted;
            return (from, end);
        }
    }

    /// <summary>First days of the months shown in a trend: <paramref name="count"/> months ending with the month of <see cref="To"/>.</summary>
    public IReadOnlyList<DateOnly> TrendMonths(int count)
    {
        var last = new DateOnly(To.Year, To.Month, 1);
        return Enumerable.Range(0, count).Select(i => last.AddMonths(i - count + 1)).ToList();
    }
}
