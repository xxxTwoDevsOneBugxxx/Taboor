namespace Taboor_Application.Features.Services.Requests;

/// <summary>
/// HTTP request body payload for toggling a service assignment on a branch.
/// Separate from <see cref="Commands.SetServiceBranchAssignment.SetServiceBranchAssignmentCommand"/>
/// because ServiceId and BranchId come from route parameters.
/// </summary>
public record SetServiceBranchAssignmentRequest(bool IsActive);
