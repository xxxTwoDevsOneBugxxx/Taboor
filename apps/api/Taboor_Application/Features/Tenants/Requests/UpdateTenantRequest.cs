using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Requests;

/// <summary>
/// HTTP request body payload for updating a tenant's commercial profile.
/// Slug remains immutable after creation to protect public URLs and QR codes.
/// </summary>
public record UpdateTenantRequest(
    string Name,
    string ContactEmail,
    string ContactPhone,
    string? LogoUrl = null,
    BusinessCategory? Category = null,
    string? Description = null,
    string? HeadquartersAddress = null,
    string? WebsiteUrl = null,
    string? ConcurrencyStamp = null
);
