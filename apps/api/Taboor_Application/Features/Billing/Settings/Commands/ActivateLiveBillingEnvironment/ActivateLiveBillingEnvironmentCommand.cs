using MediatR;
using Taboor_Application.Features.Billing.Settings.DTOs;

namespace Taboor_Application.Features.Billing.Settings.Commands.ActivateLiveBillingEnvironment;

public sealed record ActivateLiveBillingEnvironmentCommand(
    string ConfirmationReason,
    string ConcurrencyStamp) : IRequest<BillingSettingsDto>;
