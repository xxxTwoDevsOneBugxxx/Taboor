using MediatR;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;

namespace Taboor_Application.Features.Billing.ManualBilling.Commands.ActivateSubscriptionOverride;

public sealed record ActivateSubscriptionOverrideCommand(
    Guid SubscriptionId,
    string Reason) : IRequest<ActivationOverrideResultDto>;
