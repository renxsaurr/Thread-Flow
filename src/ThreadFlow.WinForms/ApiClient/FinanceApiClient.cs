using System.Globalization;
using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>Finance workspace and finance setup calls. The API enforces branch scope.</summary>
public sealed class FinanceApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    // ---- Workspace -----------------------------------------------------------------------

    public Task<FinanceContextDto> GetContextAsync(CancellationToken cancellationToken = default) =>
        GetAsync<FinanceContextDto>("api/finance/context", cancellationToken);

    public Task<FinanceOverviewDto> GetOverviewAsync(Guid? branchId, DateTime from, DateTime to, CancellationToken cancellationToken = default) =>
        GetAsync<FinanceOverviewDto>("api/finance/overview" + Query(branchId, from, to), cancellationToken);

    public async Task<List<JournalEntryRowDto>> GetEntriesAsync(
        Guid? branchId, DateTime from, DateTime to, string? status, string? module, CancellationToken cancellationToken = default)
    {
        var url = "api/finance/entries" + Query(branchId, from, to);
        if (!string.IsNullOrWhiteSpace(status))
            url += "&status=" + Uri.EscapeDataString(status);
        if (!string.IsNullOrWhiteSpace(module))
            url += "&module=" + Uri.EscapeDataString(module);
        return await GetAsync<List<JournalEntryRowDto>>(url, cancellationToken);
    }

    public Task<JournalEntryDetailDto> GetEntryAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<JournalEntryDetailDto>($"api/finance/entries/{id}", cancellationToken);

    public Task<SyncResultDto> SyncAsync(Guid? branchId, CancellationToken cancellationToken = default) =>
        PostAsync<SyncResultDto>("api/finance/sync" + Query(branchId, null, null), new { }, cancellationToken);

    public Task<PostEntriesResultDto> PostEntriesAsync(Guid? branchId, PostEntriesCommandDto command, CancellationToken cancellationToken = default) =>
        PostAsync<PostEntriesResultDto>("api/finance/entries/post" + Query(branchId, null, null), command, cancellationToken);

    public Task<JournalEntryDetailDto> RecordManualAsync(RecordManualEntryDto command, CancellationToken cancellationToken = default) =>
        PostAsync<JournalEntryDetailDto>("api/finance/entries", command, cancellationToken);

    public Task<JournalEntryDetailDto> ReverseAsync(Guid id, DateTime date, string reason, CancellationToken cancellationToken = default) =>
        PostAsync<JournalEntryDetailDto>($"api/finance/entries/{id}/reverse", new { reversalDate = date, reason }, cancellationToken);

    public Task DiscardAsync(Guid id, string reason, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"api/finance/entries/{id}/discard", new { reason }, cancellationToken);

    public Task<List<BudgetRowDto>> GetBudgetsAsync(Guid? branchId, int year, int month, CancellationToken cancellationToken = default) =>
        GetAsync<List<BudgetRowDto>>($"api/finance/budgets{Query(branchId, null, null)}&year={year}&month={month}", cancellationToken);

    public Task<List<BudgetRevisionDto>> GetBudgetHistoryAsync(
        Guid? branchId, int year, int month, Guid accountId, CancellationToken cancellationToken = default) =>
        GetAsync<List<BudgetRevisionDto>>(
            $"api/finance/budgets/history{Query(branchId, null, null)}&year={year}&month={month}&accountId={accountId}", cancellationToken);

    public Task SaveBudgetAsync(SaveBudgetDto command, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, "api/finance/budgets", command, cancellationToken);

    public Task<TaxSummaryDto> GetTaxSummaryAsync(Guid? branchId, DateTime from, DateTime to, CancellationToken cancellationToken = default) =>
        GetAsync<TaxSummaryDto>("api/finance/taxes" + Query(branchId, from, to), cancellationToken);

    public Task<FinancialStatementsDto> GetStatementsAsync(Guid? branchId, DateTime from, DateTime to, CancellationToken cancellationToken = default) =>
        GetAsync<FinancialStatementsDto>("api/finance/statements" + Query(branchId, from, to), cancellationToken);

    // ---- Setup (Tenant Admin) ------------------------------------------------------------

    public Task<FinanceSetupDto> GetSetupAsync(CancellationToken cancellationToken = default) =>
        GetAsync<FinanceSetupDto>("api/finance/setup", cancellationToken);

    public Task SaveSettingsAsync(int fiscalYearStartMonth, DateTime booksStart, DateTime? lockedThrough, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, "api/finance/setup/settings",
            new { fiscalYearStartMonth, booksStartDate = booksStart, lockedThroughDate = lockedThrough }, cancellationToken);

    public Task ApplyPresetAsync(CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, "api/finance/setup/preset", new { }, cancellationToken);

    public Task SaveAccountAsync(SaveFinanceAccountDto command, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, "api/finance/setup/accounts", command, cancellationToken);

    public Task SaveMappingsAsync(IReadOnlyList<FinanceMappingChangeDto> mappings, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, "api/finance/setup/mappings", new { mappings }, cancellationToken);

    public Task SaveTaxCategoryAsync(SaveTaxCategoryDto command, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, "api/finance/setup/tax-categories", command, cancellationToken);

    public Task AddTaxRateAsync(Guid categoryId, decimal ratePercent, DateTime effectiveFrom, string note, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"api/finance/setup/tax-categories/{categoryId}/rates",
            new { ratePercent, effectiveFrom, note }, cancellationToken);

    public Task SaveOpeningBalancesAsync(IReadOnlyList<OpeningBalanceChangeDto> balances, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, "api/finance/setup/opening-balances", new { balances }, cancellationToken);

    // ---- Plumbing ------------------------------------------------------------------------

    private static string Query(Guid? branchId, DateTime? from, DateTime? to)
    {
        var parts = new List<string> { "v=1" };
        if (branchId is Guid id)
            parts.Add("branchId=" + id);
        if (from is DateTime start)
            parts.Add("from=" + start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (to is DateTime end)
            parts.Add("to=" + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return "?" + string.Join("&", parts);
    }

    private static async Task<T> GetAsync<T>(string url, CancellationToken cancellationToken)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<T>(await Http.GetAsync(url, cancellationToken), cancellationToken);
    }

    private static async Task<T> PostAsync<T>(string url, object body, CancellationToken cancellationToken)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<T>(await Http.PostAsJsonAsync(url, body, cancellationToken), cancellationToken);
    }

    private static async Task SendAsync(HttpMethod method, string url, object body, CancellationToken cancellationToken)
    {
        ApiSession.ApplyAuthorization(Http);
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        await EnsureSuccessAsync(await Http.SendAsync(request, cancellationToken), cancellationToken);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("The server returned an empty response. Try again.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException(ApiErrorText.Extract(body, (int)response.StatusCode), null, response.StatusCode);
    }
}

// ---- DTOs -----------------------------------------------------------------------------------

public sealed record FinanceBranchDto(Guid Id, string Code, string Name)
{
    public override string ToString() => Name;
}

public sealed record FinanceAccountDto(
    Guid Id, string Code, string Name, string Type, bool IsCash, string CashFlowSection,
    Guid? TaxCategoryId, string TaxCategoryName, bool IsActive)
{
    public override string ToString() => $"{Code} {Name}";
}

public sealed record FinanceMappingDto(string Key, string Label, string Description, string ExpectedType, Guid? AccountId, string AccountName);

public sealed record TaxRateDto(Guid Id, decimal RatePercent, DateTime EffectiveFrom, string Note, string CreatedBy, DateTime CreatedAtUtc);

public sealed record TaxCategoryDto(
    Guid Id, string Code, string Name, string Direction, string PriceBasis, bool IsActive, List<TaxRateDto> Rates)
{
    public override string ToString() => Name;
}

public sealed record OpeningBalanceDto(
    Guid AccountId, string AccountCode, string AccountName, string AccountType, Guid? BranchId, string BranchName,
    decimal Debit, decimal Credit);

public sealed record FinanceSettingsDto(
    bool IsConfigured, int FiscalYearStartMonth, DateTime? BooksStartDate, DateTime? LockedThroughDate,
    string UpdatedBy, DateTime? UpdatedAtUtc);

public sealed record FinanceSetupDto(
    bool BranchEnabled,
    FinanceSettingsDto Settings,
    List<FinanceAccountDto> Accounts,
    List<FinanceMappingDto> Mappings,
    List<TaxCategoryDto> TaxCategories,
    List<OpeningBalanceDto> OpeningBalances,
    List<FinanceBranchDto> Branches,
    bool JournalHasPostings);

public sealed record SaveFinanceAccountDto(
    Guid? Id, string Code, string Name, string Type, bool IsCash, string CashFlowSection, Guid? TaxCategoryId, bool IsActive);

public sealed record FinanceMappingChangeDto(string Key, Guid AccountId);

public sealed record SaveTaxCategoryDto(Guid? Id, string Code, string Name, string Direction, string PriceBasis, bool IsActive);

public sealed record OpeningBalanceChangeDto(Guid AccountId, Guid? BranchId, decimal Debit, decimal Credit);

public sealed record FinanceContextDto(
    bool BranchEnabled,
    bool CanPost,
    bool IsConfigured,
    string SetupMessage,
    int FiscalYearStartMonth,
    DateTime? BooksStartDate,
    DateTime? LockedThroughDate,
    List<FinanceBranchDto> Branches,
    bool CanChooseConsolidated,
    List<FinanceAccountDto> Accounts);

public sealed record FinanceIssueDto(string Severity, string Source, string Reference, string BranchName, string Message, string WhereToFix);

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
    List<FinanceIssueDto> Issues,
    List<string> NotConnected);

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
    JournalEntryRowDto Entry, string Note, string CreatedBy, DateTime CreatedAtUtc, string PostedBy, DateTime? PostedAtUtc,
    List<JournalLineDto> Lines);

public sealed record SyncResultDto(int Created, int AlreadyRecorded, List<FinanceIssueDto> Issues);

public sealed record PostEntriesCommandDto(List<Guid>? EntryIds, bool AllPending);

public sealed record PostEntriesResultDto(int Posted, List<FinanceIssueDto> Issues);

public sealed record RecordManualEntryDto(
    string Kind, DateTime EntryDate, Guid DebitAccountId, Guid CreditAccountId, decimal Amount,
    string Description, string Reference, Guid? BranchId, bool PostNow);

public sealed record BudgetRowDto(
    Guid AccountId, string AccountCode, string AccountName, string AccountType, Guid? BranchId, string BranchName,
    decimal? Budget, decimal Actual, decimal? Remaining, string Status, int Revision, string LastChangedBy,
    DateTime? LastChangedAtUtc, string Note);

public sealed record BudgetRevisionDto(int Revision, decimal Amount, bool IsCurrent, string Note, string CreatedBy, DateTime CreatedAtUtc);

public sealed record SaveBudgetDto(int Year, int Month, Guid AccountId, Guid? BranchId, decimal Amount, string Note);

public sealed record TaxSummaryLineDto(string CategoryName, string Direction, string PriceBasis, decimal TaxBase, decimal Tax, string RatesUsed);

public sealed record TaxDetailDto(
    DateTime EntryDate, string EntryNumber, string SourceModule, string SourceReference, string BranchName,
    string AccountName, string CategoryName, decimal TaxBase, decimal? RatePercent, decimal Tax);

public sealed record TaxSummaryDto(
    string ScopeLabel, DateTime PeriodStart, DateTime PeriodEnd, List<TaxSummaryLineDto> Categories,
    decimal OutputTax, decimal InputTax, decimal NetTaxPayable, List<TaxDetailDto> Details, List<FinanceIssueDto> Issues);

public sealed record StatementLineDto(string Section, string Code, string Name, decimal Amount, bool IsTotal);

public sealed record TrialBalanceLineDto(string Code, string Name, string Type, decimal Debit, decimal Credit);

public sealed record FinancialStatementsDto(
    string ScopeLabel,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    List<StatementLineDto> IncomeStatement,
    decimal NetIncome,
    List<StatementLineDto> BalanceSheet,
    decimal TotalAssets,
    decimal TotalLiabilitiesAndEquity,
    List<StatementLineDto> CashFlow,
    decimal OpeningCash,
    decimal ClosingCash,
    List<TrialBalanceLineDto> TrialBalance,
    decimal TrialDebits,
    decimal TrialCredits,
    List<FinanceIssueDto> Checks);
