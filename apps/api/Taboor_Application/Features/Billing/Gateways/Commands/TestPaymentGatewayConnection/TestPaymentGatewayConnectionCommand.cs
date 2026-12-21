using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;

namespace Taboor_Application.Features.Billing.Gateways.Commands.TestPaymentGatewayConnection;

public sealed record GatewayConnectionTestResultDto(
    Guid GatewayId,
    string GatewayKey,
    string Environment,
    bool Succeeded,
    string MessageSafe);

public sealed record TestPaymentGatewayConnectionCommand(Guid GatewayId) : IRequest<GatewayConnectionTestResultDto>;

public sealed class TestPaymentGatewayConnectionCommandHandler(
    IApplicationDbContext context,
    IEnumerable<IPaymentGatewayConnectionTester> testers)
    : IRequestHandler<TestPaymentGatewayConnectionCommand, GatewayConnectionTestResultDto>
{
    public async Task<GatewayConnectionTestResultDto> Handle(
        TestPaymentGatewayConnectionCommand request,
        CancellationToken ct)
    {
        var gateway = await context.PaymentGateways
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == request.GatewayId, ct)
            ?? throw AppException.NotFound("Payment gateway was not found.");

        var tester = testers.FirstOrDefault(t =>
            string.Equals(t.ProviderKey, gateway.Key, StringComparison.OrdinalIgnoreCase));

        if (tester is null)
        {
            return new GatewayConnectionTestResultDto(
                gateway.Id,
                gateway.Key,
                gateway.Environment.ToString(),
                false,
                $"No connection tester is registered for '{gateway.Key}'.");
        }

        var (succeeded, message) = await tester.TestConnectionAsync(gateway.Environment, ct);
        return new GatewayConnectionTestResultDto(
            gateway.Id,
            gateway.Key,
            gateway.Environment.ToString(),
            succeeded,
            message);
    }
}
