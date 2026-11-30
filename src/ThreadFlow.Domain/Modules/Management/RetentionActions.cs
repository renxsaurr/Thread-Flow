namespace ThreadFlow.Domain.Modules.Management;

/// <summary>
/// A saved retention plan built from one CRM insight. It never sends messages or grants rewards
/// by itself: Customer Service records the follow-ups and their outcome against the existing
/// interaction and loyalty workflows.
/// </summary>
public sealed class RetentionAction
{
    public const string PlannedStatus = "Planned";
    public const string InProgressStatus = "InProgress";
    public const string CompletedStatus = "Completed";
    public const string CancelledStatus = "Cancelled";

    public const string CompanyScope = "Company";
    public const string BranchScope = "Branch";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;

    /// <summary>The customer segment the plan targets, in the words of the insight.</summary>
    public string TargetSegment { get; set; } = string.Empty;
    public string TargetDescription { get; set; } = string.Empty;

    public string Scope { get; set; } = CompanyScope;
    public Guid? BranchId { get; set; }

    /// <summary>The insight or metric that produced this action.</summary>
    public string SourceInsight { get; set; } = string.Empty;
    public string PlannedAction { get; set; } = string.Empty;

    public DateTime StartDateUtc { get; set; } = DateTime.UtcNow.Date;
    public DateTime DueDateUtc { get; set; } = DateTime.UtcNow.Date.AddDays(14);

    /// <summary>The person or team responsible for carrying the plan out.</summary>
    public string ResponsibleTeam { get; set; } = string.Empty;

    public string Status { get; set; } = PlannedStatus;
    public string OutcomeNotes { get; set; } = string.Empty;

    public Guid? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }

    public List<RetentionActionCustomer> Customers { get; set; } = [];
    public List<RetentionActionEvent> Events { get; set; } = [];
}

/// <summary>One customer explicitly picked for a retention action.</summary>
public sealed class RetentionActionCustomer
{
    public Guid RetentionActionId { get; set; }
    public Guid CustomerId { get; set; }
}

/// <summary>Append-only audit row for a retention action status or detail change.</summary>
public sealed class RetentionActionEvent
{
    public const string CreatedEvent = "Created";
    public const string UpdatedEvent = "Updated";
    public const string StatusChangedEvent = "StatusChanged";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RetentionActionId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public string? Note { get; set; }
}
