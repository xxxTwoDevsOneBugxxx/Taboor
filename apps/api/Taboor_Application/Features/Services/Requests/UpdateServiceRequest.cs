namespace Taboor_Application.Features.Services.Requests;

/// <summary>
/// HTTP request body payload for updating a service.
/// Separate from <see cref="Commands.UpdateService.UpdateServiceCommand"/> because Id comes from the route.
/// </summary>
public record UpdateServiceRequest(
    string Name,
    string? Description,
    string TicketPrefix,
    int EstimatedDurationMinutes,
    decimal? Price = null,
    IReadOnlyList<Guid>? BranchIds = null);
