using MediatR;
using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Queries.ResolveGoogleMapsUrl;

public record ResolveGoogleMapsUrlQuery(string Url) : IRequest<ResolvedMapLocationDto>;
