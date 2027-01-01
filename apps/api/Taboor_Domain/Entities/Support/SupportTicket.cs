namespace Taboor_Domain.Entities.Support;

public class SupportTicket
{
    public Guid Id { get; private set; }
    public string TicketNumber { get; private set; } = null!;
    public string Subject { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public string OwnerUserId { get; private set; } = null!;
    public string CreatedByUserId { get; private set; } = null!;
    public TicketSource Source { get; private set; }
    public Guid CategoryId { get; private set; }
    public TicketPriority Priority { get; private set; } = TicketPriority.Medium;
    public TicketStatus Status { get; private set; } = TicketStatus.Open;
    public string? AssignedAgentId { get; private set; }
    public Guid? AssignedTeamId { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? BranchId { get; private set; }
    public Guid? MergedIntoTicketId { get; private set; }
    public bool IsArchived { get; private set; }
    public DateTime? ArchivedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime LastActivityAtUtc { get; private set; }
    public DateTime? FirstResponseAtUtc { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public DateTime? AutoCloseAtUtc { get; private set; }
    public DateTime? ReopenedAtUtc { get; private set; }
    public int ReopenCount { get; private set; }
    public string? LastReopenReason { get; private set; }
    public DateTime? LastPublicCustomerMessageAtUtc { get; private set; }
    public DateTime? LastPublicAgentMessageAtUtc { get; private set; }
    public DateTime? FirstResponseDueAtUtc { get; private set; }
    public DateTime? ResolutionDueAtUtc { get; private set; }
    public DateTime? ResolutionPausedAtUtc { get; private set; }
    public long ResolutionPausedDurationSeconds { get; private set; }
    public bool FirstResponseBreached { get; private set; }
    public bool ResolutionBreached { get; private set; }
    public DateTime? SlaWarningSentAtUtc { get; private set; }
    public DateTime? AutoEscalatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    private SupportTicket() { }

    public static SupportTicket Create(
        string ticketNumber,
        string subject,
        string description,
        string ownerUserId,
        string createdByUserId,
        TicketSource source,
        Guid categoryId,
        TicketPriority priority = TicketPriority.Medium,
        Guid? tenantId = null,
        Guid? branchId = null,
        DateTime? firstResponseDueAtUtc = null,
        DateTime? resolutionDueAtUtc = null,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        return new SupportTicket
        {
            Id = Guid.NewGuid(),
            TicketNumber = ticketNumber.Trim(),
            Subject = subject.Trim(),
            Description = description.Trim(),
            OwnerUserId = ownerUserId,
            CreatedByUserId = createdByUserId,
            Source = source,
            CategoryId = categoryId,
            Priority = priority,
            Status = TicketStatus.Open,
            TenantId = tenantId,
            BranchId = branchId,
            CreatedAtUtc = now,
            LastActivityAtUtc = now,
            FirstResponseDueAtUtc = firstResponseDueAtUtc,
            ResolutionDueAtUtc = resolutionDueAtUtc,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public bool CanTransitionTo(TicketStatus nextStatus)
    {
        if (Status == nextStatus) return true;
        if (MergedIntoTicketId.HasValue) return false;

        return Status switch
        {
            TicketStatus.Open => nextStatus is TicketStatus.InProgress or TicketStatus.WaitingForCustomer or TicketStatus.WaitingForInternalTeam or TicketStatus.Resolved or TicketStatus.Closed,
            TicketStatus.InProgress => nextStatus is TicketStatus.WaitingForCustomer or TicketStatus.WaitingForInternalTeam or TicketStatus.Resolved or TicketStatus.Closed,
            TicketStatus.WaitingForCustomer => nextStatus is TicketStatus.InProgress or TicketStatus.WaitingForInternalTeam or TicketStatus.Resolved or TicketStatus.Closed,
            TicketStatus.WaitingForInternalTeam => nextStatus is TicketStatus.InProgress or TicketStatus.WaitingForCustomer or TicketStatus.Resolved or TicketStatus.Closed,
            TicketStatus.Resolved => nextStatus is TicketStatus.Closed or TicketStatus.Reopened or TicketStatus.InProgress,
            TicketStatus.Closed => nextStatus is TicketStatus.Reopened,
            TicketStatus.Reopened => nextStatus is TicketStatus.InProgress or TicketStatus.WaitingForCustomer or TicketStatus.WaitingForInternalTeam or TicketStatus.Resolved or TicketStatus.Closed,
            _ => false
        };
    }

    public void TransitionStatus(
        TicketStatus nextStatus,
        DateTime utcNow,
        int autoCloseHours = 48,
        string? reopenReason = null,
        DateTime? extendedResolutionDueAtUtc = null)
    {
        if (!CanTransitionTo(nextStatus))
        {
            throw new InvalidOperationException($"Invalid ticket status transition from {Status} to {nextStatus}.");
        }

        if (Status == nextStatus)
        {
            return;
        }

        var wasPaused = Status == TicketStatus.WaitingForCustomer;
        if (wasPaused && nextStatus != TicketStatus.WaitingForCustomer && ResolutionPausedAtUtc.HasValue)
        {
            var pausedSeconds = (long)Math.Max(0, (utcNow - ResolutionPausedAtUtc.Value).TotalSeconds);
            ResolutionPausedDurationSeconds += pausedSeconds;
            if (extendedResolutionDueAtUtc.HasValue)
            {
                ResolutionDueAtUtc = extendedResolutionDueAtUtc.Value;
            }
            else if (ResolutionDueAtUtc.HasValue)
            {
                ResolutionDueAtUtc = ResolutionDueAtUtc.Value.AddSeconds(pausedSeconds);
            }
            ResolutionPausedAtUtc = null;
        }

        if (nextStatus == TicketStatus.WaitingForCustomer && !ResolutionPausedAtUtc.HasValue)
        {
            ResolutionPausedAtUtc = utcNow;
        }

        if (nextStatus == TicketStatus.Resolved)
        {
            ResolvedAtUtc = utcNow;
            AutoCloseAtUtc = utcNow.AddHours(Math.Max(1, autoCloseHours));
            ClosedAtUtc = null;
        }
        else if (nextStatus == TicketStatus.Closed)
        {
            ClosedAtUtc = utcNow;
            AutoCloseAtUtc = null;
        }
        else if (nextStatus == TicketStatus.Reopened)
        {
            ReopenedAtUtc = utcNow;
            ReopenCount++;
            LastReopenReason = string.IsNullOrWhiteSpace(reopenReason) ? null : reopenReason.Trim();
            ResolvedAtUtc = null;
            ClosedAtUtc = null;
            AutoCloseAtUtc = null;
            IsArchived = false;
            ArchivedAtUtc = null;
            if (extendedResolutionDueAtUtc.HasValue)
            {
                ResolutionDueAtUtc = extendedResolutionDueAtUtc.Value;
            }
        }
        else
        {
            // Moving back to active state from Resolved clears auto-close
            if (Status == TicketStatus.Resolved)
            {
                AutoCloseAtUtc = null;
            }
        }

        Status = nextStatus;
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void ChangePriority(TicketPriority priority, DateTime utcNow, DateTime? newFirstResponseDueAtUtc = null, DateTime? newResolutionDueAtUtc = null)
    {
        Priority = priority;
        if (newFirstResponseDueAtUtc.HasValue && !FirstResponseAtUtc.HasValue)
        {
            FirstResponseDueAtUtc = newFirstResponseDueAtUtc.Value;
        }
        if (newResolutionDueAtUtc.HasValue && Status != TicketStatus.Closed)
        {
            ResolutionDueAtUtc = newResolutionDueAtUtc.Value;
        }
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void ChangeCategory(Guid categoryId, DateTime utcNow)
    {
        CategoryId = categoryId;
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void AssignAgent(string? agentUserId, Guid? teamId, DateTime utcNow)
    {
        AssignedAgentId = agentUserId;
        if (teamId.HasValue)
        {
            AssignedTeamId = teamId.Value;
        }
        if (Status == TicketStatus.Open && !string.IsNullOrWhiteSpace(agentUserId))
        {
            Status = TicketStatus.InProgress;
        }
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void AssignTeam(Guid? teamId, bool clearAgent, DateTime utcNow)
    {
        AssignedTeamId = teamId;
        if (clearAgent)
        {
            AssignedAgentId = null;
        }
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void Unassign(DateTime utcNow)
    {
        AssignedAgentId = null;
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void Escalate(Guid targetTeamId, string? targetAgentId, DateTime utcNow)
    {
        AssignedTeamId = targetTeamId;
        AssignedAgentId = targetAgentId;
        if (Status == TicketStatus.Open && !string.IsNullOrWhiteSpace(targetAgentId))
        {
            Status = TicketStatus.InProgress;
        }
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void RecordAgentPublicReply(DateTime utcNow)
    {
        if (!FirstResponseAtUtc.HasValue)
        {
            FirstResponseAtUtc = utcNow;
            if (FirstResponseDueAtUtc.HasValue && utcNow > FirstResponseDueAtUtc.Value)
            {
                FirstResponseBreached = true;
            }
        }
        LastPublicAgentMessageAtUtc = utcNow;
        LastActivityAtUtc = utcNow;
        if (Status == TicketStatus.Open)
        {
            Status = TicketStatus.InProgress;
        }
        TouchConcurrency();
    }

    public void RecordCustomerPublicReply(DateTime utcNow)
    {
        LastPublicCustomerMessageAtUtc = utcNow;
        LastActivityAtUtc = utcNow;

        if (Status == TicketStatus.WaitingForCustomer)
        {
            TransitionStatus(TicketStatus.InProgress, utcNow);
        }
        else if (Status == TicketStatus.Resolved)
        {
            TransitionStatus(TicketStatus.Reopened, utcNow, reopenReason: "Customer replied to resolved ticket.");
        }
        else
        {
            TouchConcurrency();
        }
    }

    public void RecordInternalNoteActivity(DateTime utcNow)
    {
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void MarkMergedInto(Guid primaryTicketId, DateTime utcNow)
    {
        MergedIntoTicketId = primaryTicketId;
        Status = TicketStatus.Closed;
        ClosedAtUtc = utcNow;
        AutoCloseAtUtc = null;
        LastActivityAtUtc = utcNow;
        TouchConcurrency();
    }

    public void Archive(DateTime utcNow)
    {
        if (!IsArchived)
        {
            IsArchived = true;
            ArchivedAtUtc = utcNow;
            TouchConcurrency();
        }
    }

    public void MarkFirstResponseBreached()
    {
        if (!FirstResponseBreached)
        {
            FirstResponseBreached = true;
            TouchConcurrency();
        }
    }

    public void MarkResolutionBreached()
    {
        if (!ResolutionBreached)
        {
            ResolutionBreached = true;
            TouchConcurrency();
        }
    }

    public void MarkSlaWarningSent(DateTime utcNow)
    {
        SlaWarningSentAtUtc ??= utcNow;
        TouchConcurrency();
    }

    public void MarkAutoEscalated(DateTime utcNow)
    {
        AutoEscalatedAtUtc ??= utcNow;
        TouchConcurrency();
    }

    private void TouchConcurrency() => ConcurrencyStamp = Guid.NewGuid().ToString("N");
}
