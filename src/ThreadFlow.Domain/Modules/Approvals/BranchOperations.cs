namespace ThreadFlow.Domain.Modules.Approvals;

/// <summary>
/// A branch-scoped operational request that a staff member raises and the branch's manager
/// decides. The request itself never changes stock or orders; an approval runs the real
/// operation through the approval service, and the event rows record every status change.
/// </summary>
public sealed class BranchOperationalRequest
{
    public const string PendingStatus = "Pending";
    public const string ApprovedStatus = "Approved";
    public const string RejectedStatus = "Rejected";
    public const string CancelledStatus = "Cancelled";

    public const string PurchaseOrderApprovalType = "PurchaseOrderApproval";
    public const string MaterialOrderApprovalType = "MaterialOrderApproval";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public Guid BranchId { get; set; }
    public string RequestType { get; set; } = string.Empty;
    public string Status { get; set; } = PendingStatus;
    public string Reason { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;

    /// <summary>The product a stock request changes, and the signed quantity for an adjustment.</summary>
    public Guid? ProductId { get; set; }
    public int Quantity { get; set; }
    public Guid? DestinationBranchId { get; set; }

    /// <summary>The record the request acts on, such as a draft purchase order.</summary>
    public Guid? RelatedRecordId { get; set; }
    public string? RelatedRecordLabel { get; set; }

    public Guid RequestedByUserId { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionNote { get; set; }

    /// <summary>
    /// The order revision the manager approved. An order edit increments its revision, so an
    /// approval of older contents can never authorise placement of the changed draft.
    /// </summary>
    public int? ApprovedRevision { get; set; }

    /// <summary>The record the approval produced, such as the approved purchase order.</summary>
    public Guid? ResultRecordId { get; set; }
}

/// <summary>Append-only audit row for one operational request status change.</summary>
public sealed class BranchOperationalRequestEvent
{
    public const string SubmittedEvent = "Submitted";
    public const string ApprovedEvent = "Approved";
    public const string RejectedEvent = "Rejected";
    public const string CancelledEvent = "Cancelled";
    public const string InvalidatedEvent = "Invalidated";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RequestId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public string? Note { get; set; }
}
