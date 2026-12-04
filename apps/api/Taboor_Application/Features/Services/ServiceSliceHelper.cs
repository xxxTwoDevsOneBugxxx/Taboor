using System.Linq.Expressions;
using System.Text.RegularExpressions;
using FluentValidation;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Services;

internal static partial class ServiceSliceHelper
{
    public static readonly TenantRole[] ServiceManagerRoles = [TenantRole.Owner, TenantRole.Admin];

    public static string NormalizePrefix(string prefix)
        => prefix.Trim().ToUpperInvariant();

    public static bool IsValidTicketPrefix(string? prefix)
        => !string.IsNullOrWhiteSpace(prefix) && TicketPrefixRegex().IsMatch(prefix.Trim());

    [GeneratedRegex(@"^[A-Za-z]{1,4}$")]
    private static partial Regex TicketPrefixRegex();

    public static void AddServiceDetailsRules<T>(
        AbstractValidator<T> validator,
        Expression<Func<T, string>> nameExpr,
        Expression<Func<T, string?>> descriptionExpr,
        Expression<Func<T, string>> ticketPrefixExpr,
        Expression<Func<T, int>> durationExpr,
        Expression<Func<T, decimal?>> priceExpr,
        Func<T, string?> getDescription,
        Func<T, decimal?> getPrice)
    {
        validator.RuleFor(nameExpr)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(120);

        validator.RuleFor(descriptionExpr)
            .MaximumLength(500)
            .When(x => !string.IsNullOrWhiteSpace(getDescription(x)));

        validator.RuleFor(ticketPrefixExpr)
            .NotEmpty()
            .Must(IsValidTicketPrefix)
            .WithMessage("Ticket prefix must be 1 to 4 English letters (e.g., A, VIP, LAB).");

        validator.RuleFor(durationExpr)
            .InclusiveBetween(1, 480);

        validator.RuleFor(priceExpr)
            .GreaterThanOrEqualTo(0)
            .When(x => getPrice(x).HasValue);
    }

    public static ServiceDto ToDto(
        Service service,
        IReadOnlyDictionary<Guid, (string Name, bool IsActive)>? branchesById = null)
    {
        var branches = service.BranchServices
            .Select(bs =>
            {
                if (branchesById is not null && branchesById.TryGetValue(bs.BranchId, out var branchInfo))
                {
                    return new ServiceBranchAssignmentDto(
                        bs.BranchId,
                        branchInfo.Name,
                        branchInfo.IsActive,
                        bs.IsActive);
                }

                return new ServiceBranchAssignmentDto(
                    bs.BranchId,
                    bs.Branch?.Name ?? string.Empty,
                    bs.Branch?.IsActive ?? false,
                    bs.IsActive);
            })
            .OrderBy(b => b.BranchName)
            .ToList();

        return new ServiceDto(
            service.Id,
            service.TenantId,
            service.Name,
            service.Description,
            service.TicketPrefix,
            service.EstimatedDurationMinutes,
            service.Price,
            service.IsActive,
            service.CreatedAt,
            service.UpdatedAt,
            branches);
    }
}
