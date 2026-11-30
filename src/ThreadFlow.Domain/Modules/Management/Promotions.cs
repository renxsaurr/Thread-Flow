namespace ThreadFlow.Domain.Modules.Management;

/// <summary>
/// A company selling-price promotion. Price and SKU maintenance stay in Inventory/Purchasing;
/// this record only describes a discount that may be applied to the catalog, either across the
/// whole company or at one branch. It is deliberately separate from the post-sale discount
/// approval queue, which changes a sale that has already been completed.
/// </summary>
public sealed class Promotion
{
    public const string CompanyScope = "Company";
    public const string BranchScope = "Branch";

    public const string PercentDiscount = "Percent";
    public const string AmountDiscount = "Amount";

    public const string AllCustomers = "AllCustomers";
    public const string LoyaltyMembers = "LoyaltyMembers";

    public const string ScheduledStatus = "Scheduled";
    public const string ActiveStatus = "Active";
    public const string ExpiredStatus = "Expired";
    public const string InactiveStatus = "Inactive";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Company-wide or limited to one branch.</summary>
    public string Scope { get; set; } = CompanyScope;
    public Guid? BranchId { get; set; }

    /// <summary>The product the promotion applies to; null means every active product.</summary>
    public Guid? ProductId { get; set; }

    public string DiscountType { get; set; } = PercentDiscount;
    public decimal DiscountValue { get; set; }

    /// <summary>Who may use it: every customer, or loyalty members only.</summary>
    public string Eligibility { get; set; } = AllCustomers;

    public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
    public DateTime EffectiveToUtc { get; set; } = DateTime.UtcNow.AddDays(7);

    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// The status shown to people. Inactive wins over the dates, so switching a promotion off is
    /// unambiguous even while its date window is still open.
    /// </summary>
    public static string StatusFor(Promotion promotion, DateTime nowUtc)
    {
        if (!promotion.IsActive)
            return InactiveStatus;
        if (nowUtc < promotion.EffectiveFromUtc)
            return ScheduledStatus;
        if (nowUtc > promotion.EffectiveToUtc)
            return ExpiredStatus;
        return ActiveStatus;
    }
}
