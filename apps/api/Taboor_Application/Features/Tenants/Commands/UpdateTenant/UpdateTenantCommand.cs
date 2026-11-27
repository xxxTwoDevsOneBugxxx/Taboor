using MediatR;

namespace Taboor_Application.Features.Tenants.Commands.UpdateTenant;

/// <summary>
/// Command to update a tenant organization's commercial profile (Name, ContactEmail, ContactPhone, LogoUrl).
/// </summary>
public record UpdateTenantCommand(
    Guid Id,
    string Name,
    string ContactEmail,
    string ContactPhone,
    string? LogoUrl = null
) : IRequest;
