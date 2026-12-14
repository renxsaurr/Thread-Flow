namespace ThreadFlow.Domain.Modules.Finance;

/// <summary>
/// One-time finance setup for the tenant: the fiscal year, the first day the books cover and
/// the last day that is locked against new postings. Every tenant database holds one row.
/// </summary>
public sealed class FinanceSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The calendar month (1–12) the fiscal year starts in. Periods are calendar months.</summary>
    public int FiscalYearStartMonth { get; set; } = 1;

    /// <summary>
    /// The first day the books cover. Opening balances are stated as of this date and source
    /// transactions before it are not brought into the books.
    /// </summary>
    public DateTime BooksStartDate { get; set; }

    /// <summary>Entries dated on or before this day can no longer be posted or reversed into.</summary>
    public DateTime? LockedThroughDate { get; set; }

    public string UpdatedBy { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}

public static class FinanceAccountTypes
{
    public const string Asset = "Asset";
    public const string Liability = "Liability";
    public const string Equity = "Equity";
    public const string Revenue = "Revenue";
    public const string Expense = "Expense";

    public static readonly IReadOnlyList<string> All = [Asset, Liability, Equity, Revenue, Expense];

    /// <summary>Accounts whose balance grows with debits.</summary>
    public static bool IsDebitNormal(string type) => type is Asset or Expense;
}

/// <summary>Where cash moving through an account is shown on the cash flow statement.</summary>
public static class CashFlowSections
{
    public const string Operating = "Operating";
    public const string Investing = "Investing";
    public const string Financing = "Financing";

    public static readonly IReadOnlyList<string> All = [Operating, Investing, Financing];
}

/// <summary>
/// One account in the company's chart. Branch tenants use the same chart for every branch;
/// entries and budgets carry the branch instead.
/// </summary>
public sealed class FinanceAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = FinanceAccountTypes.Expense;

    /// <summary>Cash and cash-equivalent accounts; their movements make the cash flow statement.</summary>
    public bool IsCash { get; set; }

    public string CashFlowSection { get; set; } = CashFlowSections.Operating;

    /// <summary>When set, posted amounts on this account are the base for that tax category.</summary>
    public Guid? TaxCategoryId { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>
/// Which account a source event posts to, for example the revenue account a completed sale
/// credits. Keys are fixed by the posting rules; the account is the tenant's choice.
/// </summary>
public sealed class FinanceAccountMapping
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Key { get; set; } = string.Empty;
    public Guid AccountId { get; set; }
}

public static class TaxPriceBases
{
    /// <summary>The posted amount already contains the tax.</summary>
    public const string Included = "Included";

    /// <summary>The tax is charged on top of the posted amount.</summary>
    public const string Added = "Added";
}

public static class TaxDirections
{
    /// <summary>Tax collected on sales and owed to the tax authority.</summary>
    public const string Output = "Output";

    /// <summary>Tax paid on purchases that can be credited against output tax.</summary>
    public const string Input = "Input";
}

/// <summary>A tenant-level tax category. Its rates are effective-dated in <see cref="TaxRate"/>.</summary>
public sealed class TaxCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Direction { get; set; } = TaxDirections.Output;
    public string PriceBasis { get; set; } = TaxPriceBases.Included;
    public bool IsActive { get; set; } = true;
}

/// <summary>A rate for a tax category from a date. Rates are added, never edited.</summary>
public sealed class TaxRate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TaxCategoryId { get; set; }
    public decimal RatePercent { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public string Note { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// The balance an account had when the books started. For branch tenants a balance can belong
/// to a branch or to the company as a whole (no branch).
/// </summary>
public sealed class FinanceOpeningBalance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public Guid? BranchId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string UpdatedBy { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public static class JournalEntryStatuses
{
    /// <summary>Generated or recorded, not yet in the books.</summary>
    public const string PendingReview = "PendingReview";

    /// <summary>In the books. A posted entry is never edited; it is reversed instead.</summary>
    public const string Posted = "Posted";

    /// <summary>A pending manual entry withdrawn before posting. Kept for the audit trail.</summary>
    public const string Discarded = "Discarded";
}

public static class JournalSourceModules
{
    public const string Sales = "Sales";
    public const string Refunds = "Refunds";
    public const string Purchasing = "Purchasing";
    public const string Materials = "Materials";
    public const string Payroll = "Payroll";
    public const string Manual = "Manual";
    public const string Reversal = "Reversal";
}

/// <summary>
/// One accounting entry. Generated entries carry a <see cref="SourceKey"/> naming the source
/// record and event, which is unique, so the same source event can never post twice.
/// </summary>
public sealed class JournalEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public DateTime EntryDate { get; set; }
    public Guid? BranchId { get; set; }

    public string SourceModule { get; set; } = JournalSourceModules.Manual;
    public string SourceType { get; set; } = string.Empty;
    public Guid? SourceId { get; set; }
    public string SourceReference { get; set; } = string.Empty;
    public string? SourceKey { get; set; }

    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = JournalEntryStatuses.PendingReview;

    public Guid? ReversalOfEntryId { get; set; }
    public Guid? ReversedByEntryId { get; set; }
    public string Note { get; set; } = string.Empty;

    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string PostedBy { get; set; } = string.Empty;
    public DateTime? PostedAtUtc { get; set; }

    public byte[] RowVersion { get; set; } = [];
    public List<JournalLine> Lines { get; set; } = [];
}

public sealed class JournalLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EntryId { get; set; }
    public Guid AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string Memo { get; set; } = string.Empty;
    public int LineNumber { get; set; }
}

/// <summary>
/// A monthly budget for one account (and branch, for branch tenants). A change adds a new
/// revision and keeps the earlier one, so the original plan is never lost.
/// </summary>
public sealed class FinanceBudget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Year { get; set; }
    public int Month { get; set; }
    public Guid AccountId { get; set; }
    public Guid? BranchId { get; set; }
    public decimal Amount { get; set; }
    public int Revision { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public string Note { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
