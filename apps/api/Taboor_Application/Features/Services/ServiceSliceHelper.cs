using System.Text.RegularExpressions;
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
