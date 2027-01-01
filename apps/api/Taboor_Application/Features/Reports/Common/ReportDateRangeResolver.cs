using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Options;

namespace Taboor_Application.Features.Reports.Common;

public enum ReportPeriodPreset
{
    Today = 1,
    Last7Days = 2,
    Last30Days = 3,
    Last90Days = 4,
    ThisMonth = 5,
    LastMonth = 6,
    ThisYear = 7,
    AllTime = 8,
    Custom = 9
}

public enum ReportGranularity
{
    Daily = 1,
    Weekly = 2,
    Monthly = 3
}

public sealed record ResolvedReportPeriod(
    ReportPeriodPreset Preset,
    DateTime? StartUtc,
    DateTime EndUtc,
    DateOnly? StartDateCairo,
    DateOnly EndDateCairo,
    DateTime? PreviousStartUtc,
    DateTime? PreviousEndUtc,
    bool CanCompare,
    ReportGranularity Granularity,
    string TimeZoneId);

public static class ReportDateRangeResolver
{
    public const int MaxCustomSpanDays = 1825; // 5 years bounded query range

    public static TimeZoneInfo GetCairoTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time");
        }
    }

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
        => !string.IsNullOrWhiteSpace(timeZoneId) &&
           TenantDefaultsOptions.TryResolveTimeZone(timeZoneId, out var resolved) &&
           resolved is not null
            ? resolved
            : GetCairoTimeZone();

    public static DateOnly ToZoneDate(DateTime utcDateTime, TimeZoneInfo tz)
    {
        var utc = utcDateTime.Kind == DateTimeKind.Utc
            ? utcDateTime
            : DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        return DateOnly.FromDateTime(local);
    }

    public static DateOnly ToCairoDate(DateTime utcDateTime)
        => ToZoneDate(utcDateTime, GetCairoTimeZone());

    public static DateTime CairoStartOfDayToUtc(DateOnly date, TimeZoneInfo tz)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (tz.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }
        return TimeZoneInfo.ConvertTimeToUtc(local, tz);
    }

    public static ResolvedReportPeriod Resolve(
        ReportPeriodPreset preset,
        DateOnly? customStart,
        DateOnly? customEnd,
        DateTime? utcNowOverride = null,
        string? timeZoneId = null)
    {
        var tz = ResolveTimeZone(timeZoneId);
        var utcNow = utcNowOverride ?? DateTime.UtcNow;
        var todayCairo = ToZoneDate(utcNow, tz);

        DateOnly? startCairo;
        DateOnly endCairo = todayCairo;
        bool canCompare = true;

        switch (preset)
        {
            case ReportPeriodPreset.Today:
                startCairo = todayCairo;
                break;
            case ReportPeriodPreset.Last7Days:
                startCairo = todayCairo.AddDays(-6);
                break;
            case ReportPeriodPreset.Last30Days:
                startCairo = todayCairo.AddDays(-29);
                break;
            case ReportPeriodPreset.Last90Days:
                startCairo = todayCairo.AddDays(-89);
                break;
            case ReportPeriodPreset.ThisMonth:
                startCairo = new DateOnly(todayCairo.Year, todayCairo.Month, 1);
                break;
            case ReportPeriodPreset.LastMonth:
                var firstOfThisMonth = new DateOnly(todayCairo.Year, todayCairo.Month, 1);
                endCairo = firstOfThisMonth.AddDays(-1);
                startCairo = new DateOnly(endCairo.Year, endCairo.Month, 1);
                break;
            case ReportPeriodPreset.ThisYear:
                startCairo = new DateOnly(todayCairo.Year, 1, 1);
                break;
            case ReportPeriodPreset.AllTime:
                startCairo = null;
                canCompare = false;
                break;
            case ReportPeriodPreset.Custom:
                if (!customStart.HasValue || !customEnd.HasValue)
                {
                    throw AppException.Validation("Custom date range requires both start and end dates.");
                }
                if (customEnd.Value < customStart.Value)
                {
                    throw AppException.Validation("End date must be on or after start date.");
                }
                if (customEnd.Value.DayNumber - customStart.Value.DayNumber > MaxCustomSpanDays)
                {
                    throw AppException.Validation($"Custom date range cannot exceed {MaxCustomSpanDays} days.");
                }
                startCairo = customStart.Value;
                endCairo = customEnd.Value;
                break;
            default:
                startCairo = todayCairo.AddDays(-29);
                preset = ReportPeriodPreset.Last30Days;
                break;
        }

        var endUtc = CairoStartOfDayToUtc(endCairo.AddDays(1), tz);
        DateTime? startUtc = startCairo.HasValue ? CairoStartOfDayToUtc(startCairo.Value, tz) : null;

        DateTime? prevStartUtc = null;
        DateTime? prevEndUtc = null;
        if (canCompare && startCairo.HasValue)
        {
            var spanDays = endCairo.DayNumber - startCairo.Value.DayNumber + 1;
            var prevEndCairo = startCairo.Value.AddDays(-1);
            var prevStartCairo = prevEndCairo.AddDays(-(spanDays - 1));
            prevStartUtc = CairoStartOfDayToUtc(prevStartCairo, tz);
            prevEndUtc = CairoStartOfDayToUtc(prevEndCairo.AddDays(1), tz);
        }

        var totalDays = startCairo.HasValue ? endCairo.DayNumber - startCairo.Value.DayNumber + 1 : 365;
        var granularity = totalDays <= 35
            ? ReportGranularity.Daily
            : totalDays <= 180
                ? ReportGranularity.Weekly
                : ReportGranularity.Monthly;

        return new ResolvedReportPeriod(
            preset,
            startUtc,
            endUtc,
            startCairo,
            endCairo,
            prevStartUtc,
            prevEndUtc,
            canCompare,
            granularity,
            tz.Id);
    }

    public static decimal? ComputeGrowthPercent(decimal current, decimal previous)
    {
        if (previous == 0m) return null;
        return Math.Round((current - previous) / Math.Abs(previous) * 100m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal? ComputeRatePercent(int numerator, int denominator)
    {
        if (denominator <= 0) return null;
        return Math.Round(numerator * 100m / denominator, 2, MidpointRounding.AwayFromZero);
    }
}
