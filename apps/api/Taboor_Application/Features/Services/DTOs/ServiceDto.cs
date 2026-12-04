namespace Taboor_Application.Features.Services.DTOs;

public record ServiceBranchAssignmentDto(
    Guid BranchId,
    string BranchName,
    bool BranchIsActive,
    bool IsActive);

public record ServiceDto(
    Guid Id,
    Guid TenantId,
    string Name,
    string? Description,
    string TicketPrefix,
    int EstimatedDurationMinutes,
    decimal? Price,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyList<ServiceBranchAssignmentDto> Branches);
