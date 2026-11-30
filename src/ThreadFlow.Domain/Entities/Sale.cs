namespace ThreadFlow.Domain.Modules.Sales;

public sealed class Sale
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string SaleNumber { get; set; } = string.Empty;
    public Guid BranchId { get; set; }
    public Guid? CashierShiftId { get; set; }
    public Guid? CashierUserId { get; set; }
    public Guid? CustomerId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "Completed";
    public decimal DiscountAmount { get; set; }
    public string DiscountReason { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    /// <summary>The first reward claim applied to this sale, if any. Retained for receipts and lookups.</summary>
    public Guid? RewardClaimId { get; set; }
    public decimal RewardDiscountAmount { get; set; }
    /// <summary>Every reward applied to the sale, joined for display.</summary>
    public string? RewardName { get; set; }
    /// <summary>Total discount applied by active company or branch promotions at checkout.</summary>
    public decimal PromotionDiscountAmount { get; set; }
    public string? VoidReason { get; set; }
    public Guid? VoidedByUserId { get; set; }
    public DateTime? VoidedAtUtc { get; set; }
    public List<SaleLine> Lines { get; set; } = [];
    public List<SalePayment> Payments { get; set; } = [];
}

public sealed class SaleLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SaleId { get; set; }
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    /// <summary>Promotion snapshot captured when the sale was completed.</summary>
    public Guid? PromotionId { get; set; }
    public string? PromotionName { get; set; }
    public decimal PromotionDiscountPerUnit { get; set; }
    public decimal PromotionDiscountAmount { get; set; }
    public decimal LineTotal { get; set; }
}
