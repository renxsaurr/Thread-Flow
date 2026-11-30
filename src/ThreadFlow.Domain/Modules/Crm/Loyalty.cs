namespace ThreadFlow.Domain.Modules.Crm;

/// <summary>How a loyalty balance changed. Every change is one ledger row.</summary>
public enum LoyaltyTransactionType
{
    Earned,
    Redeemed,
    Adjusted
}

/// <summary>The one loyalty account a customer has. The balance is the result of its ledger.</summary>
public sealed class LoyaltyAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public int PointsBalance { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Append-only points ledger. A sale may earn points once: the unique filtered index on SaleId
/// is what makes awarding idempotent. Manual changes always carry a reason and an actor.
/// </summary>
public sealed class LoyaltyTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LoyaltyAccountId { get; set; }
    public Guid CustomerId { get; set; }
    public LoyaltyTransactionType Type { get; set; }
    public int Points { get; set; }
    public int BalanceAfter { get; set; }
    public string Source { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public Guid? SaleId { get; set; }
    public Guid? RewardId { get; set; }
    /// <summary>The claim this redemption created, so the ledger row and the claim stay linked.</summary>
    public Guid? RewardClaimId { get; set; }
    public Guid? PerformedByUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>A catalogue item a customer can spend points on.</summary>
public sealed class LoyaltyReward
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int PointsCost { get; set; }
    /// <summary>The money taken off a sale when this reward is claimed. Recorded by the company.</summary>
    public decimal DiscountAmount { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A reward a customer bought with points. It is created when Customer Service redeems the
/// reward, is available to exactly that customer, and is marked used by the sale that applies
/// it. While a cashier has it on an unfinished sale it is reserved, so it leaves every other
/// cashier's available list and comes back if that sale is cleared. The name, points cost and
/// discount are snapshots, so later catalogue changes do not alter a claim already paid for.
/// </summary>
public sealed class LoyaltyRewardClaim
{
    public const string AvailableStatus = "Available";
    public const string ReservedStatus = "Reserved";
    public const string UsedStatus = "Used";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public Guid RewardId { get; set; }
    public string RewardName { get; set; } = string.Empty;
    public int PointsCost { get; set; }
    public decimal DiscountAmount { get; set; }
    public string Status { get; set; } = AvailableStatus;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public DateTime? UsedAtUtc { get; set; }
    public Guid? UsedByUserId { get; set; }
    public Guid? SaleId { get; set; }

    /// <summary>
    /// The unfinished sale that holds this claim. A reservation id is made by the till for one
    /// open sale and is cleared when the sale completes or is discarded.
    /// </summary>
    public Guid? ReservationId { get; set; }
    public DateTime? ReservedAtUtc { get; set; }
    public Guid? ReservedByUserId { get; set; }
}

/// <summary>
/// The earning policy for this tenant. No rate is assumed: until an administrator or customer
/// service representative records one, earning stays switched off.
/// </summary>
public sealed class LoyaltyPolicy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public bool EarningEnabled { get; set; }
    public decimal PointsPerCurrencyUnit { get; set; }
    public decimal MinimumSaleAmount { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
