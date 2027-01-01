using MediatR;
using Taboor_Application.Features.Billing.Settings.DTOs;

namespace Taboor_Application.Features.Billing.Settings.Queries.GetBillingSettings;

public sealed record GetBillingSettingsQuery : IRequest<BillingSettingsDto>;
