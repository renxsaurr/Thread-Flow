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
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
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
