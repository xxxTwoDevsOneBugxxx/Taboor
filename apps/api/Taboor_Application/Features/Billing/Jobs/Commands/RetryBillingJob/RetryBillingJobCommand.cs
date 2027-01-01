using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.Jobs.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Jobs.Commands.RetryBillingJob;

public sealed record RetryBillingJobCommand(Guid JobId) : IRequest<BillingScheduledJobDto>;

public sealed class RetryBillingJobCommandHandler(IApplicationDbContext context)
    : IRequestHandler<RetryBillingJobCommand, BillingScheduledJobDto>
{
    public async Task<BillingScheduledJobDto> Handle(RetryBillingJobCommand request, CancellationToken ct)
    {
        var job = await context.BillingScheduledJobs
            .FirstOrDefaultAsync(j => j.Id == request.JobId, ct)
            ?? throw AppException.NotFound("Billing scheduled job was not found.");

        if (job.Status is BillingJobStatus.Completed or BillingJobStatus.Running)
            throw AppException.Conflict($"Cannot retry a job in '{job.Status}' status.");

        job.RequeueForRetry(DateTime.UtcNow);
        await context.SaveChangesAsync(ct);

        return new BillingScheduledJobDto(
            job.Id, job.JobType, job.TargetEntityId, job.TenantId, job.Environment, job.Status,
            job.IdempotencyKey, job.ScheduledForUtc, job.AttemptCount, job.MaxAttempts,
            job.NextRetryAtUtc, job.LastErrorSafe, job.CompletedAtUtc, job.CreatedAtUtc);
    }
}
