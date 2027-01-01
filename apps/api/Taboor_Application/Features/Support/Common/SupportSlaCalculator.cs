using System.Text.Json;
using Taboor_Domain.Entities.Support;

namespace Taboor_Application.Features.Support.Common;

public sealed record SupportWorkingDaySchedule(bool Enabled, string Start, string End);

public sealed record SlaTargetMinutes(int FirstResponseMinutes, int ResolutionMinutes);

public static class SupportSlaCalculator
{
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    public static SlaTargetMinutes GetTargets(TicketPriority priority, string slaTargetsJson)
    {
        try
        {
            var dict = JsonSerializer.Deserialize<Dictionary<string, SlaTargetMinutes>>(
                slaTargetsJson,
                WebJsonOptions);
            if (dict != null && dict.TryGetValue(priority.ToString(), out var target))
            {
                return new SlaTargetMinutes(
                    Math.Max(1, target.FirstResponseMinutes),
                    Math.Max(1, target.ResolutionMinutes));
            }
        }
        catch
        {
            // Fallback to approved defaults
        }

        return priority switch
        {
            TicketPriority.Low => new(480, 4320),
            TicketPriority.Medium => new(120, 1440),
            TicketPriority.High => new(30, 480),
            TicketPriority.Urgent => new(10, 120),
            _ => new(120, 1440)
        };
    }

    public static DateTime CalculateDueDateUtc(
        DateTime startUtc,
        int targetMinutes,
        string timezoneId,
        string workingHoursJson,
        string holidaysJson)
    {
        if (targetMinutes <= 0) return startUtc;

        var tz = ResolveTimezone(timezoneId);
        var schedule = ParseSchedule(workingHoursJson);
        var holidays = ParseHolidays(holidaysJson);

        // If no working days are enabled at all, fallback to 24/7 wall-clock minutes
        if (schedule.Values.All(d => !d.Enabled))
        {
            return startUtc.AddMinutes(targetMinutes);
        }

        var remaining = (double)targetMinutes;
        var currentUtc = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
        var safetyDays = 0;

        while (remaining > 0 && safetyDays++ < 365)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(currentUtc, tz);
            var localDate = DateOnly.FromDateTime(local);

            if (holidays.Contains(localDate) || !TryGetDayWindow(schedule, local.DayOfWeek, out var startTod, out var endTod))
            {
                currentUtc = NextLocalMidnightUtc(localDate.AddDays(1), tz);
                continue;
            }

            if (endTod <= startTod)
            {
                // Overnight shift: treat [startTod..24:00) on localDate as today's portion and [00:00..endTod) as spillover
                endTod = new TimeSpan(23, 59, 59);
            }

            var currentTod = local.TimeOfDay;
            if (currentTod < startTod)
            {
                var windowStartUtc = LocalToUtcSafe(localDate.ToDateTime(TimeOnly.FromTimeSpan(startTod)), tz);
                currentUtc = windowStartUtc > currentUtc ? windowStartUtc : currentUtc;
                local = TimeZoneInfo.ConvertTimeFromUtc(currentUtc, tz);
                currentTod = local.TimeOfDay;
            }

            if (currentTod >= endTod)
            {
                currentUtc = NextLocalMidnightUtc(localDate.AddDays(1), tz);
                continue;
            }

            var windowEndUtc = LocalToUtcSafe(localDate.ToDateTime(TimeOnly.FromTimeSpan(endTod)), tz);
            var availableMinutes = Math.Max(0, (windowEndUtc - currentUtc).TotalMinutes);

            if (availableMinutes <= 0)
            {
                currentUtc = NextLocalMidnightUtc(localDate.AddDays(1), tz);
                continue;
            }

            if (remaining <= availableMinutes)
            {
                return currentUtc.AddMinutes(remaining);
            }

            remaining -= availableMinutes;
            currentUtc = NextLocalMidnightUtc(localDate.AddDays(1), tz);
        }

        return startUtc.AddMinutes(targetMinutes);
    }

    public static bool IsWithinWorkingHours(DateTime utcNow, string timezoneId, string workingHoursJson, string holidaysJson)
    {
        var tz = ResolveTimezone(timezoneId);
        var schedule = ParseSchedule(workingHoursJson);
        var holidays = ParseHolidays(holidaysJson);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), tz);
        var date = DateOnly.FromDateTime(local);
        if (holidays.Contains(date)) return false;
        if (!TryGetDayWindow(schedule, local.DayOfWeek, out var startTod, out var endTod)) return false;

        if (endTod > startTod)
        {
            return local.TimeOfDay >= startTod && local.TimeOfDay < endTod;
        }
        return local.TimeOfDay >= startTod || local.TimeOfDay < endTod;
    }

    private static TimeZoneInfo ResolveTimezone(string timezoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timezoneId);
        }
        catch
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time");
            }
            catch
            {
                return TimeZoneInfo.Utc;
            }
        }
    }

    private static Dictionary<string, SupportWorkingDaySchedule> ParseSchedule(string json)
    {
        try
        {
            var dict = JsonSerializer.Deserialize<Dictionary<string, SupportWorkingDaySchedule>>(
                json,
                WebJsonOptions);
            if (dict != null && dict.Count > 0)
            {
                return new Dictionary<string, SupportWorkingDaySchedule>(dict, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { }
        return new Dictionary<string, SupportWorkingDaySchedule>(StringComparer.OrdinalIgnoreCase);
    }

    private static HashSet<DateOnly> ParseHolidays(string json)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(json);
            if (list != null)
            {
                var set = new HashSet<DateOnly>();
                foreach (var item in list)
                {
                    if (DateOnly.TryParse(item, out var d)) set.Add(d);
                }
                return set;
            }
        }
        catch { }
        return [];
    }

    private static bool TryGetDayWindow(
        Dictionary<string, SupportWorkingDaySchedule> schedule,
        DayOfWeek day,
        out TimeSpan start,
        out TimeSpan end)
    {
        start = TimeSpan.FromHours(9);
        end = TimeSpan.FromHours(18);
        if (!schedule.TryGetValue(day.ToString().ToLowerInvariant(), out var cfg) || !cfg.Enabled)
        {
            return false;
        }
        if (TimeSpan.TryParse(cfg.Start, out var s)) start = s;
        if (TimeSpan.TryParse(cfg.End, out var e)) end = e;
        return true;
    }

    private static DateTime NextLocalMidnightUtc(DateOnly nextDate, TimeZoneInfo tz) =>
        LocalToUtcSafe(nextDate.ToDateTime(TimeOnly.MinValue), tz);

    private static DateTime LocalToUtcSafe(DateTime localUnspecified, TimeZoneInfo tz)
    {
        var dt = DateTime.SpecifyKind(localUnspecified, DateTimeKind.Unspecified);
        while (tz.IsInvalidTime(dt))
        {
            dt = dt.AddMinutes(30);
        }
        return TimeZoneInfo.ConvertTimeToUtc(dt, tz);
    }
}
