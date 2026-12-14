using MediatR;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_Application.Features.Settings.Queries.GetPublicPlatformConfig;

public sealed record GetPublicPlatformConfigQuery() : IRequest<PublicPlatformConfigDto>;

public sealed class GetPublicPlatformConfigQueryHandler(IPlatformSettingsService settingsService)
    : IRequestHandler<GetPublicPlatformConfigQuery, PublicPlatformConfigDto>
{
    public Task<PublicPlatformConfigDto> Handle(GetPublicPlatformConfigQuery request, CancellationToken ct)
        => settingsService.GetPublicConfigAsync(ct);
}
