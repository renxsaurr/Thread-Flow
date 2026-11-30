namespace ThreadFlow.Domain.Modules.Approvals;

/// <summary>
/// A cashier's request to change a completed sale. The sale is only changed when the branch's
/// manager approves the request; the approval service applies the effect exactly once and
/// records the resulting return or void on the sale.
/// </summary>
public sealed class SaleApprovalRequest
{
    public const string PendingStatus = "Pending";
    public const string ApprovedStatus = "Approved";
    public const string RejectedStatus = "Rejected";
    public const string CancelledStatus = "Cancelled";

    public const string VoidType = "Void";
    public const string RefundType = "Refund";
    public const string DiscountType = "Discount";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public Guid SaleId { get; set; }
    public Guid BranchId { get; set; }
    public string RequestType { get; set; } = string.Empty;
    public string Status { get; set; } = PendingStatus;

    /// <summary>Which sale line a refund is for; null refunds every remaining unit.</summary>
    public Guid? SaleLineId { get; set; }
    public int Quantity { get; set; }

    /// <summary>The refund or discount the cashier is asking for, in the tenant currency.</summary>
    public decimal RequestedAmount { get; set; }
    public string Reason { get; set; } = string.Empty;

    public Guid RequestedByUserId { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionNote { get; set; }

    /// <summary>The return the approval recorded, if the decision produced one.</summary>
    public Guid? ResultSaleReturnId { get; set; }
    public DateTime? AppliedAtUtc { get; set; }
}

/// <summary>Append-only audit row for one sale approval status change.</summary>
public sealed class SaleApprovalRequestEvent
{
    public const string SubmittedEvent = "Submitted";
    public const string ApprovedEvent = "Approved";
    public const string RejectedEvent = "Rejected";
    public const string CancelledEvent = "Cancelled";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RequestId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public string? Note { get; set; }
}
