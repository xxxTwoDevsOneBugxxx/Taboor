using MediatR;
using Taboor_Application.Features.History.DTOs;

namespace Taboor_Application.Features.History.Queries.GetHistory;

public sealed record GetHistoryQuery(
    string? Search = null,
    string? ModuleKey = null,
    string? ActionKey = null,
    string? ActorUserId = null,
    string? DatePreset = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int TzOffsetMinutes = 0,
    bool? ViewsOnly = null,
    string SortBy = "createdAt",
    string SortDirection = "desc",
    int PageNumber = 1,
    int PageSize = 20
) : IRequest<HistoryPagedResponseDto>;
