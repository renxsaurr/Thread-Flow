using Microsoft.EntityFrameworkCore;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.FinanceAndAccounting;

/// <summary>
/// Who is asking. Finance Officers on a branch tenant work only on their assigned branch; the
/// Tenant Admin reads every branch and the consolidated company but does not post.
/// </summary>
public sealed record FinanceActor(
    string Name,
    bool IsFinanceOfficer,
    bool IsTenantAdmin,
    bool BranchEnabled,
    Guid? AssignedBranchId);

/// <summary>
/// The records a request may read or write. <see cref="All"/> means the consolidated company
/// (every branch plus company-level records); otherwise only <see cref="BranchId"/>.
/// </summary>
public sealed record FinanceScope(bool All, Guid? BranchId, string Label)
{
    public bool Includes(Guid? branchId) => All || branchId == BranchId;
}

public static class FinanceScopes
{
    /// <summary>
    /// Resolves the requested branch against the actor's access. A tenant without branches
    /// always works company-wide and never needs a branch id.
    /// </summary>
    public static async Task<FinanceScope> ResolveAsync(
        TenantDbContext db, FinanceActor actor, Guid? requestedBranchId, CancellationToken cancellationToken)
    {
        if (!actor.BranchEnabled)
            return new FinanceScope(true, null, "Company");

        if (actor.IsFinanceOfficer && !actor.IsTenantAdmin)
        {
            if (actor.AssignedBranchId is not Guid assigned)
                throw new UnauthorizedAccessException(
                    "Your Finance Officer account has no branch yet. Ask the Tenant Admin to assign your branch in Users and Roles.");
            if (requestedBranchId is Guid requested && requested != assigned)
                throw new UnauthorizedAccessException("You can only work with the branch assigned to you.");

            var name = await BranchNameAsync(db, assigned, cancellationToken);
            return new FinanceScope(false, assigned, name);
        }

        if (requestedBranchId is not Guid branchId)
            return new FinanceScope(true, null, "All branches (consolidated)");

        if (!await db.Branches.AnyAsync(branch => branch.Id == branchId, cancellationToken))
            throw new ArgumentException("Choose a branch that exists in this company.");
        return new FinanceScope(false, branchId, await BranchNameAsync(db, branchId, cancellationToken));
    }

    private static async Task<string> BranchNameAsync(TenantDbContext db, Guid branchId, CancellationToken cancellationToken) =>
        await db.Branches.Where(branch => branch.Id == branchId)
            .Select(branch => branch.Name)
            .SingleOrDefaultAsync(cancellationToken)
        ?? "Assigned branch";
}

// ---- Setup ----------------------------------------------------------------------------------

public sealed record FinanceBranchDto(Guid Id, string Code, string Name);

public sealed record FinanceAccountDto(
    Guid Id,
    string Code,
    string Name,
    string Type,
    bool IsCash,
    string CashFlowSection,
    Guid? TaxCategoryId,
    string TaxCategoryName,
    bool IsActive);

public sealed record FinanceMappingDto(
    string Key,
    string Label,
    string Description,
    string ExpectedType,
    Guid? AccountId,
    string AccountName);

public sealed record TaxRateDto(Guid Id, decimal RatePercent, DateTime EffectiveFrom, string Note, string CreatedBy, DateTime CreatedAtUtc);

public sealed record TaxCategoryDto(
    Guid Id,
    string Code,
    string Name,
    string Direction,
    string PriceBasis,
    bool IsActive,
    IReadOnlyList<TaxRateDto> Rates);

public sealed record OpeningBalanceDto(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string AccountType,
    Guid? BranchId,
    string BranchName,
    decimal Debit,
    decimal Credit);

public sealed record FinanceSettingsDto(
    bool IsConfigured,
    int FiscalYearStartMonth,
    DateTime? BooksStartDate,
    DateTime? LockedThroughDate,
    string UpdatedBy,
    DateTime? UpdatedAtUtc);

public sealed record FinanceSetupDto(
    bool BranchEnabled,
    FinanceSettingsDto Settings,
    IReadOnlyList<FinanceAccountDto> Accounts,
    IReadOnlyList<FinanceMappingDto> Mappings,
    IReadOnlyList<TaxCategoryDto> TaxCategories,
    IReadOnlyList<OpeningBalanceDto> OpeningBalances,
    IReadOnlyList<FinanceBranchDto> Branches,
    bool JournalHasPostings);

public sealed record SaveFinanceSettingsCommand(int FiscalYearStartMonth, DateTime? BooksStartDate, DateTime? LockedThroughDate);

public sealed record SaveFinanceAccountCommand(
    Guid? Id,
    string? Code,
    string? Name,
    string? Type,
    bool IsCash,
    string? CashFlowSection,
    Guid? TaxCategoryId,
    bool IsActive);

public sealed record SaveFinanceMappingsCommand(IReadOnlyList<FinanceMappingChange> Mappings);

public sealed record FinanceMappingChange(string Key, Guid AccountId);

public sealed record SaveTaxCategoryCommand(Guid? Id, string? Code, string? Name, string? Direction, string? PriceBasis, bool IsActive);

public sealed record AddTaxRateCommand(decimal RatePercent, DateTime? EffectiveFrom, string? Note);

public sealed record SaveOpeningBalancesCommand(IReadOnlyList<OpeningBalanceChange> Balances);

public sealed record OpeningBalanceChange(Guid AccountId, Guid? BranchId, decimal Debit, decimal Credit);

// ---- Context and overview -------------------------------------------------------------------

public sealed record FinanceContextDto(
    bool BranchEnabled,
    bool CanPost,
    bool IsConfigured,
    string SetupMessage,
    int FiscalYearStartMonth,
    DateTime? BooksStartDate,
    DateTime? LockedThroughDate,
    IReadOnlyList<FinanceBranchDto> Branches,
    bool CanChooseConsolidated,
    IReadOnlyList<FinanceAccountDto> Accounts);

public sealed record FinanceIssueDto(
    string Severity,
    string Source,
    string Reference,
    string BranchName,
    string Message,
    string WhereToFix);

public sealed record FinanceOverviewDto(
    string ScopeLabel,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    decimal Revenue,
    decimal Expenses,
    decimal NetIncome,
    decimal CashBalance,
    int PostedEntries,
    int PendingEntries,
    decimal BudgetTotal,
    decimal BudgetActual,
    int OverBudgetLines,
    IReadOnlyList<FinanceIssueDto> Issues,
    IReadOnlyList<string> NotConnected);

// ---- Accounting -----------------------------------------------------------------------------

public sealed record JournalEntryRowDto(
    Guid Id,
    string Number,
    DateTime EntryDate,
    string SourceModule,
    string SourceType,
    string SourceReference,
    Guid? SourceId,
    string Description,
    string Accounts,
    decimal Amount,
    Guid? BranchId,
    string BranchName,
    string Status,
    string StatusLabel,
    string ReversalNumber,
    string ReversalOfNumber,
    bool IsBalanced);

public sealed record JournalLineDto(int LineNumber, string AccountCode, string AccountName, decimal Debit, decimal Credit, string Memo);

public sealed record JournalEntryDetailDto(
    JournalEntryRowDto Entry,
    string Note,
    string CreatedBy,
    DateTime CreatedAtUtc,
    string PostedBy,
    DateTime? PostedAtUtc,
    IReadOnlyList<JournalLineDto> Lines);

public sealed record SyncResultDto(int Created, int AlreadyRecorded, IReadOnlyList<FinanceIssueDto> Issues);

public sealed record PostEntriesCommand(IReadOnlyList<Guid>? EntryIds, bool AllPending);

public sealed record PostEntriesResultDto(int Posted, IReadOnlyList<FinanceIssueDto> Issues);

public sealed record RecordManualEntryCommand(
    string? Kind,
    DateTime? EntryDate,
    Guid DebitAccountId,
    Guid CreditAccountId,
    decimal Amount,
    string? Description,
    string? Reference,
    Guid? BranchId,
    bool PostNow);

public sealed record ReverseEntryCommand(DateTime? ReversalDate, string? Reason);

public sealed record DiscardEntryCommand(string? Reason);

// ---- Budgets --------------------------------------------------------------------------------

public sealed record BudgetRowDto(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string AccountType,
    Guid? BranchId,
    string BranchName,
    decimal? Budget,
    decimal Actual,
    decimal? Remaining,
    string Status,
    int Revision,
    string LastChangedBy,
    DateTime? LastChangedAtUtc,
    string Note);

public sealed record BudgetRevisionDto(int Revision, decimal Amount, bool IsCurrent, string Note, string CreatedBy, DateTime CreatedAtUtc);

public sealed record SaveBudgetCommand(int Year, int Month, Guid AccountId, Guid? BranchId, decimal Amount, string? Note);

// ---- Taxes and statements -------------------------------------------------------------------

public sealed record TaxSummaryLineDto(
    string CategoryName,
    string Direction,
    string PriceBasis,
    decimal TaxBase,
    decimal Tax,
    string RatesUsed);

public sealed record TaxDetailDto(
    DateTime EntryDate,
    string EntryNumber,
    string SourceModule,
    string SourceReference,
    string BranchName,
    string AccountName,
    string CategoryName,
    decimal TaxBase,
    decimal? RatePercent,
    decimal Tax);

public sealed record TaxSummaryDto(
    string ScopeLabel,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    IReadOnlyList<TaxSummaryLineDto> Categories,
    decimal OutputTax,
    decimal InputTax,
    decimal NetTaxPayable,
    IReadOnlyList<TaxDetailDto> Details,
    IReadOnlyList<FinanceIssueDto> Issues);

public sealed record StatementLineDto(string Section, string Code, string Name, decimal Amount, bool IsTotal);

public sealed record TrialBalanceLineDto(string Code, string Name, string Type, decimal Debit, decimal Credit);

public sealed record FinancialStatementsDto(
    string ScopeLabel,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    IReadOnlyList<StatementLineDto> IncomeStatement,
    decimal NetIncome,
    IReadOnlyList<StatementLineDto> BalanceSheet,
    decimal TotalAssets,
    decimal TotalLiabilitiesAndEquity,
    IReadOnlyList<StatementLineDto> CashFlow,
    decimal OpeningCash,
    decimal ClosingCash,
    IReadOnlyList<TrialBalanceLineDto> TrialBalance,
    decimal TrialDebits,
    decimal TrialCredits,
    IReadOnlyList<FinanceIssueDto> Checks);
