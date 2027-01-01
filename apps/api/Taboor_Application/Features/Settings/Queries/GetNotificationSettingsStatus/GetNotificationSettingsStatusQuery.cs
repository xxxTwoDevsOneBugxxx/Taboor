using MediatR;
using Taboor_Application.Features.Settings.Notifications;

namespace Taboor_Application.Features.Settings.Queries.GetNotificationSettingsStatus;

public sealed record GetNotificationSettingsStatusQuery : IRequest<NotificationSettingsStatusDto>;

public sealed class GetNotificationSettingsStatusQueryHandler(
    INotificationPolicyService notificationPolicyService)
    : IRequestHandler<GetNotificationSettingsStatusQuery, NotificationSettingsStatusDto>
{
    public Task<NotificationSettingsStatusDto> Handle(GetNotificationSettingsStatusQuery request, CancellationToken ct) =>
        notificationPolicyService.GetAdminStatusAsync(ct);
}
