using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Branches;

internal static partial class BranchWorkingHoursHelper
{
    public static readonly TenantRole[] BranchManagerRoles = [TenantRole.Owner, TenantRole.Admin];

    private static readonly string[] TimeFormats = ["HH:mm", "H:mm"];

    public static bool IsValidEgyptianPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return false;
        }

        var normalized = PhoneSeparatorsRegex().Replace(phone.Trim(), string.Empty);
        return EgyptianPhoneRegex().IsMatch(normalized);
    }

    [GeneratedRegex(@"[\s\-()]+")]
    private static partial Regex PhoneSeparatorsRegex();

    [GeneratedRegex(@"^(?:(?:\+20|0020|0)1[0125]\d{8}|(?:\+20|0020|0)(?:2\d{8}|[3-9]\d{7,8}))$")]
    private static partial Regex EgyptianPhoneRegex();

    public static bool TryParseTime(string? value, out TimeOnly result)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            result = default;
            return false;
        }

        return TimeOnly.TryParseExact(
            value.Trim(),
            TimeFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out result);
    }

    public static IReadOnlyList<(DayOfWeek DayOfWeek, bool IsOpen, TimeOnly? OpenTime, TimeOnly? CloseTime)> ToSchedule(
        IEnumerable<BranchWorkingHourDto> items)
    {
        return items
            .OrderBy(h => h.DayOfWeek)
            .Select(h =>
            {
                if (!h.IsOpen)
                {
                    return (h.DayOfWeek, false, (TimeOnly?)null, (TimeOnly?)null);
                }

                var hasOpen = TryParseTime(h.OpenTime, out var open);
                var hasClose = TryParseTime(h.CloseTime, out var close);
                return (h.DayOfWeek, true, hasOpen ? open : default(TimeOnly), hasClose ? close : default(TimeOnly));
            })
            .ToList();
    }

    public static BranchDto ToDto(Branch branch)
    {
        return new BranchDto(
            branch.Id,
            branch.TenantId,
            branch.Name,
            branch.Address,
            branch.City,
            branch.Phone,
            branch.Latitude,
            branch.Longitude,
            branch.GoogleMapsUrl,
            branch.IsActive,
            branch.CreatedAt,
            branch.UpdatedAt,
            branch.WorkingHours
                .OrderBy(h => h.DayOfWeek)
                .Select(h => new BranchWorkingHourDto(
                    h.DayOfWeek,
                    h.IsOpen,
                    h.OpenTime.HasValue ? h.OpenTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null,
                    h.CloseTime.HasValue ? h.CloseTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null))
                .ToList());
    }

    public static void AddLocationAndScheduleRules<T>(
        AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, double?>> latitudeExpr,
        System.Linq.Expressions.Expression<Func<T, double?>> longitudeExpr,
        System.Linq.Expressions.Expression<Func<T, string?>> googleMapsUrlExpr,
        System.Linq.Expressions.Expression<Func<T, IEnumerable<BranchWorkingHourDto>>> workingHoursExpr,
        Func<T, double?> getLatitude,
        Func<T, double?> getLongitude,
        Func<T, string?> getGoogleMapsUrl)
    {
        validator.RuleFor(latitudeExpr)
            .InclusiveBetween(-90, 90)
            .When(x => getLatitude(x).HasValue)
            .WithMessage("Latitude must be between -90 and 90.");

        validator.RuleFor(latitudeExpr)
            .NotNull()
            .When(x => getLongitude(x).HasValue)
            .WithMessage("Latitude is required when Longitude is provided.");

        validator.RuleFor(longitudeExpr)
            .InclusiveBetween(-180, 180)
            .When(x => getLongitude(x).HasValue)
            .WithMessage("Longitude must be between -180 and 180.");

        validator.RuleFor(longitudeExpr)
            .NotNull()
            .When(x => getLatitude(x).HasValue)
            .WithMessage("Longitude is required when Latitude is provided.");

        validator.RuleFor(googleMapsUrlExpr)
            .MaximumLength(500)
            .Must(BeValidHttpUrl)
            .When(x => !string.IsNullOrWhiteSpace(getGoogleMapsUrl(x)))
            .WithMessage("Google Maps URL must be a valid HTTP or HTTPS URL.");

        validator.RuleFor(workingHoursExpr)
            .NotNull()
            .Must(HasAllSevenUniqueDays)
            .WithMessage("Working hours must contain all 7 unique days of the week.");

        validator.RuleForEach(workingHoursExpr)
            .ChildRules(item =>
            {
                item.RuleFor(h => h.DayOfWeek).IsInEnum();

                item.RuleFor(h => h.OpenTime)
                    .Must(t => TryParseTime(t, out _))
                    .When(h => h.IsOpen)
                    .WithMessage("OpenTime must be in HH:mm format when the branch is open.");

                item.RuleFor(h => h.CloseTime)
                    .Must(t => TryParseTime(t, out _))
                    .When(h => h.IsOpen)
                    .WithMessage("CloseTime must be in HH:mm format when the branch is open.");

                item.RuleFor(h => h)
                    .Must(h =>
                        TryParseTime(h.OpenTime, out var open)
                        && TryParseTime(h.CloseTime, out var close)
                        && close > open)
                    .When(h => h.IsOpen)
                    .WithMessage("CloseTime must be after OpenTime.");
            });
    }

    private static bool HasAllSevenUniqueDays(IEnumerable<BranchWorkingHourDto>? items)
    {
        if (items is null)
        {
            return false;
        }

        var list = items as IReadOnlyCollection<BranchWorkingHourDto> ?? items.ToList();
        return list.Count == 7 && list.Select(h => h.DayOfWeek).Distinct().Count() == 7;
    }

    private static bool BeValidHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
