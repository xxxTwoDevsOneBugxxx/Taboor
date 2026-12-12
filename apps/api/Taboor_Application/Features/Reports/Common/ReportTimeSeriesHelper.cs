namespace Taboor_Application.Features.Reports.Common;

public static class ReportTimeSeriesHelper
{
    public sealed record TimeBucket(string Key, string Label, DateOnly StartCairo, DateOnly EndCairo);

    public static IReadOnlyList<TimeBucket> BuildBuckets(
        ResolvedReportPeriod period,
        DateOnly? earliestDataCairo,
        bool isArabic)
    {
        var start = period.StartDateCairo ?? earliestDataCairo ?? period.EndDateCairo.AddDays(-29);
        var end = period.EndDateCairo;
        if (start > end) start = end;

        var culture = new System.Globalization.CultureInfo(isArabic ? "ar-EG" : "en-US");
        var buckets = new List<TimeBucket>();

        switch (period.Granularity)
        {
            case ReportGranularity.Daily:
                for (var d = start; d <= end; d = d.AddDays(1))
                {
                    buckets.Add(new TimeBucket(
                        d.ToString("yyyy-MM-dd"),
                        d.ToString("MMM d", culture),
                        d,
                        d));
                }
                break;

            case ReportGranularity.Weekly:
                var cursor = start;
                while (cursor <= end)
                {
                    var bucketEnd = cursor.AddDays(6);
                    if (bucketEnd > end) bucketEnd = end;
                    buckets.Add(new TimeBucket(
                        $"{cursor:yyyy-MM-dd}",
                        $"{cursor.ToString("MMM d", culture)}–{bucketEnd.ToString("d", culture)}",
                        cursor,
                        bucketEnd));
                    cursor = bucketEnd.AddDays(1);
                }
                break;

            case ReportGranularity.Monthly:
            default:
                var monthCursor = new DateOnly(start.Year, start.Month, 1);
                var endMonth = new DateOnly(end.Year, end.Month, 1);
                while (monthCursor <= endMonth)
                {
                    var mStart = monthCursor < start ? start : monthCursor;
                    var mEnd = monthCursor.AddMonths(1).AddDays(-1);
                    if (mEnd > end) mEnd = end;
                    buckets.Add(new TimeBucket(
                        $"{monthCursor:yyyy-MM}",
                        monthCursor.ToString("MMM yyyy", culture),
                        mStart,
                        mEnd));
                    monthCursor = monthCursor.AddMonths(1);
                }
                break;
        }

        return buckets;
    }

    public static int FindBucketIndex(IReadOnlyList<TimeBucket> buckets, DateOnly cairoDate)
    {
        for (var i = 0; i < buckets.Count; i++)
        {
            if (cairoDate >= buckets[i].StartCairo && cairoDate <= buckets[i].EndCairo)
            {
                return i;
            }
        }
        return -1;
    }
}
