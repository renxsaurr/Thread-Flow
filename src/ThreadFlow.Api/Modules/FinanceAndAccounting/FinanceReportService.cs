using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Finance;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.FinanceAndAccounting;

/// <summary>
/// Read-side of Finance: overview, budgets, tax summary and statements. Every figure comes
/// from posted entries plus opening balances inside the caller's authorized scope.
/// </summary>
public sealed class FinanceReportService(TenantDbContext db, FinanceSetupService setup)
{
    private const string WhereSetup = FinancePostingService.WhereSetup;

    /// <summary>Source data Finance deliberately does not post, and why.</summary>
    public static readonly IReadOnlyList<string> NotConnected =
    [
        "Cost of goods sold: products carry a selling price but no cost, so sales post at selling price and purchases are expensed when received (periodic method).",
        "Inventory adjustments, counts, transfers and supplier returns: stock movements record quantities but no cost.",
        "Manufacturing costs: production orders record material quantities but no cost.",
        "Supplier payments: purchasing records no payment to suppliers. Amounts owed stay in accounts payable until settled with an adjustment entry.",
        "Payroll remittances: Payroll does not record when withholdings and employer contributions are remitted. Settle them with an adjustment entry.",
        "Sales tax: sales records hold no tax amount. The tax summary applies the configured tax categories and rates to posted amounts.",
        "Customer service cases: only cases that end in an approved refund reach Finance, through that refund."
    ];

    private sealed record PostedLine(Guid EntryId, string EntryNumber, DateTime EntryDate, Guid? BranchId,
        string SourceModule, string SourceReference, Guid AccountId, decimal Debit, decimal Credit);

    private async Task<List<PostedLine>> PostedLinesAsync(FinanceScope scope, DateTime? from, DateTime to, CancellationToken cancellationToken)
    {
        var query = from line in db.JournalLines.AsNoTracking()
                    join entry in db.JournalEntries.AsNoTracking() on line.EntryId equals entry.Id
                    where entry.Status == JournalEntryStatuses.Posted && entry.EntryDate <= to
                    select new { line, entry };
        if (from is DateTime start)
            query = query.Where(item => item.entry.EntryDate >= start);
        if (!scope.All)
            query = query.Where(item => item.entry.BranchId == scope.BranchId);

        return await query
            .Select(item => new PostedLine(item.entry.Id, item.entry.Number, item.entry.EntryDate, item.entry.BranchId,
                item.entry.SourceModule, item.entry.SourceReference, item.line.AccountId, item.line.Debit, item.line.Credit))
            .ToListAsync(cancellationToken);
    }

    private async Task<List<FinanceOpeningBalance>> OpeningAsync(FinanceScope scope, CancellationToken cancellationToken)
    {
        var query = db.FinanceOpeningBalances.AsNoTracking();
        if (!scope.All)
            query = query.Where(item => item.BranchId == scope.BranchId);
        return await query.ToListAsync(cancellationToken);
    }

    /// <summary>Balance in the account's normal direction (debit for assets and expenses).</summary>
    private static decimal Natural(FinanceAccount account, decimal debit, decimal credit) =>
        FinanceAccountTypes.IsDebitNormal(account.Type) ? debit - credit : credit - debit;

    private static (DateTime From, DateTime To) Period(DateTime? from, DateTime? to)
    {
        var start = (from ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)).Date;
        var end = (to ?? start.AddMonths(1).AddDays(-1)).Date;
        if (end < start)
            throw new ArgumentException("The period's end date is before its start date.");
        if ((end - start).TotalDays > 400)
            throw new ArgumentException("Choose a period of at most one year (about 13 months).");
        return (start, end);
    }

    // ---- Context and overview --------------------------------------------------------------

    public async Task<FinanceContextDto> GetContextAsync(FinanceActor actor, CancellationToken cancellationToken)
    {
        var settings = await db.FinanceSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var accounts = await setup.AccountsAsync(cancellationToken);
        IReadOnlyList<FinanceBranchDto> branches = [];
        if (actor.BranchEnabled)
        {
            var query = db.Branches.AsNoTracking().AsQueryable();
            if (!actor.IsTenantAdmin)
            {
                var assigned = actor.AssignedBranchId;
                query = query.Where(branch => branch.Id == assigned);
            }

            branches = await query.OrderBy(branch => branch.Name)
                .Select(branch => new FinanceBranchDto(branch.Id, branch.Code, branch.Name))
                .ToListAsync(cancellationToken);
        }

        var message = settings is null
            ? $"Finance has not been set up yet. The Tenant Admin sets the fiscal year, accounts and opening balances in {WhereSetup}."
            : accounts.Count == 0
                ? $"There are no accounts yet. The Tenant Admin can add the preset accounts in {WhereSetup}."
                : actor.BranchEnabled && actor.IsFinanceOfficer && !actor.IsTenantAdmin && actor.AssignedBranchId is null
                    ? "Your Finance Officer account has no branch yet. Ask the Tenant Admin to assign your branch in Users and Roles."
                    : string.Empty;

        return new FinanceContextDto(
            actor.BranchEnabled,
            actor.IsFinanceOfficer,
            settings is not null && accounts.Count > 0,
            message,
            settings?.FiscalYearStartMonth ?? 1,
            settings?.BooksStartDate,
            settings?.LockedThroughDate,
            branches,
            actor.BranchEnabled && actor.IsTenantAdmin,
            accounts);
    }

    public async Task<FinanceOverviewDto> GetOverviewAsync(
        FinanceActor actor, Guid? branchId, DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var (start, end) = Period(from, to);
        var accounts = await db.FinanceAccounts.AsNoTracking().ToDictionaryAsync(item => item.Id, cancellationToken);
        var lines = await PostedLinesAsync(scope, null, end, cancellationToken);
        var opening = await OpeningAsync(scope, cancellationToken);

        decimal Sum(IEnumerable<PostedLine> source, string type) => source
            .Where(line => accounts.TryGetValue(line.AccountId, out var account) && account.Type == type)
            .Sum(line => Natural(accounts[line.AccountId], line.Debit, line.Credit));

        var inPeriod = lines.Where(line => line.EntryDate >= start).ToList();
        var revenue = Sum(inPeriod, FinanceAccountTypes.Revenue);
        var expenses = Sum(inPeriod, FinanceAccountTypes.Expense);
        var cash = opening.Where(item => accounts.TryGetValue(item.AccountId, out var account) && account.IsCash)
                       .Sum(item => item.Debit - item.Credit) +
                   lines.Where(line => accounts.TryGetValue(line.AccountId, out var account) && account.IsCash)
                       .Sum(line => line.Debit - line.Credit);

        var pendingQuery = db.JournalEntries.AsNoTracking()
            .Where(entry => entry.Status == JournalEntryStatuses.PendingReview);
        if (!scope.All)
            pendingQuery = pendingQuery.Where(entry => entry.BranchId == scope.BranchId);
        var pending = await pendingQuery.CountAsync(cancellationToken);

        var budgetRows = new List<BudgetRowDto>();
        for (var month = new DateTime(start.Year, start.Month, 1); month <= end; month = month.AddMonths(1))
            budgetRows.AddRange(await GetBudgetsAsync(actor, scope.BranchId, month.Year, month.Month, cancellationToken));
        var budgeted = budgetRows.Where(row => row.Budget is not null && row.AccountType == FinanceAccountTypes.Expense).ToList();

        var issues = new List<FinanceIssueDto>();
        if (pending > 0)
            issues.Add(new FinanceIssueDto("Warning", "Accounting", $"{pending} entr{(pending == 1 ? "y" : "ies")}", scope.Label,
                "Entries are waiting for review. They are not in the totals until they are posted.",
                "Accounting > review and post."));
        issues.AddRange(await SetupIssuesAsync(cancellationToken));
        issues.AddRange(await UnbalancedEntriesAsync(scope, cancellationToken));
        foreach (var row in budgetRows.Where(row => row.Status == "Over budget"))
            issues.Add(new FinanceIssueDto("Warning", "Budgets", $"{row.AccountCode} {row.AccountName}", row.BranchName,
                $"Spending is over budget by {Math.Abs(row.Remaining ?? 0):N2}.", "Budgets: review the account or revise the budget."));

        return new FinanceOverviewDto(
            scope.Label, start, end, revenue, expenses, revenue - expenses, cash,
            inPeriod.Select(line => line.EntryId).Distinct().Count(), pending,
            budgeted.Sum(row => row.Budget ?? 0), budgeted.Sum(row => row.Actual),
            budgetRows.Count(row => row.Status == "Over budget"),
            issues, NotConnected);
    }

    private async Task<List<FinanceIssueDto>> SetupIssuesAsync(CancellationToken cancellationToken)
    {
        var issues = new List<FinanceIssueDto>();
        if (!await db.FinanceSettings.AnyAsync(cancellationToken))
        {
            issues.Add(new FinanceIssueDto("Error", "Setup", "Fiscal year", string.Empty,
                "Finance has not been set up yet.", WhereSetup));
            return issues;
        }

        var mapped = await (from mapping in db.FinanceAccountMappings.AsNoTracking()
                            join account in db.FinanceAccounts.AsNoTracking() on mapping.AccountId equals account.Id
                            where account.IsActive
                            select mapping.Key).ToListAsync(cancellationToken);
        foreach (var definition in FinanceMappingKeys.All.Where(item => !mapped.Contains(item.Key)))
            issues.Add(new FinanceIssueDto("Error", "Setup", definition.Label, string.Empty,
                "No active account is mapped for this posting rule, so matching transactions cannot be brought in.", WhereSetup));

        var categoriesWithoutRates = await db.TaxCategories.AsNoTracking()
            .Where(category => category.IsActive && !db.TaxRates.Any(rate => rate.TaxCategoryId == category.Id))
            .Select(category => category.Name).ToListAsync(cancellationToken);
        foreach (var name in categoriesWithoutRates)
            issues.Add(new FinanceIssueDto("Warning", "Setup", name, string.Empty,
                "This tax category has no rate yet, so the tax summary cannot calculate it.", WhereSetup));
        return issues;
    }

    private async Task<List<FinanceIssueDto>> UnbalancedEntriesAsync(FinanceScope scope, CancellationToken cancellationToken)
    {
        var query = db.JournalEntries.AsNoTracking().Where(entry => entry.Status == JournalEntryStatuses.Posted);
        if (!scope.All)
            query = query.Where(entry => entry.BranchId == scope.BranchId);
        // One grouped pass over the lines. Summing per entry in correlated subqueries made SQL
        // Server read the lines several times per entry and ask for a large memory grant, which
        // timed out the overview once the books held a few thousand entries.
        var totals = await (from line in db.JournalLines.AsNoTracking()
                            join entry in query on line.EntryId equals entry.Id
                            group line by line.EntryId into lines
                            select new { EntryId = lines.Key, Debits = lines.Sum(line => line.Debit), Credits = lines.Sum(line => line.Credit) })
            .Where(item => item.Debits != item.Credits)
            .ToListAsync(cancellationToken);
        if (totals.Count == 0)
            return [];

        var ids = totals.Select(item => item.EntryId).ToList();
        var labels = await db.JournalEntries.AsNoTracking().Where(entry => ids.Contains(entry.Id))
            .Select(entry => new { entry.Id, entry.Number, entry.SourceReference })
            .ToDictionaryAsync(entry => entry.Id, cancellationToken);
        var unbalanced = totals.Select(item => new
        {
            labels[item.EntryId].Number,
            labels[item.EntryId].SourceReference,
            item.Debits,
            item.Credits
        }).ToList();
        return unbalanced.Select(item => new FinanceIssueDto("Error", "Accounting", $"{item.Number} · {item.SourceReference}",
                scope.Label, $"Posted entry does not balance: debits {item.Debits:N2}, credits {item.Credits:N2}.",
                "Accounting: reverse the entry and record it again correctly."))
            .ToList();
    }

    // ---- Budgets ---------------------------------------------------------------------------

    public async Task<IReadOnlyList<BudgetRowDto>> GetBudgetsAsync(
        FinanceActor actor, Guid? branchId, int year, int month, CancellationToken cancellationToken)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2200)
            throw new ArgumentException("Choose a valid budget month.");
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var start = new DateTime(year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);

        var accounts = await db.FinanceAccounts.AsNoTracking()
            .Where(account => account.Type == FinanceAccountTypes.Expense || account.Type == FinanceAccountTypes.Revenue)
            .OrderBy(account => account.Code).ToListAsync(cancellationToken);
        var accountIds = accounts.Select(account => account.Id).ToList();

        var budgetQuery = db.FinanceBudgets.AsNoTracking()
            .Where(budget => budget.Year == year && budget.Month == month && budget.IsCurrent);
        if (!scope.All)
            budgetQuery = budgetQuery.Where(budget => budget.BranchId == scope.BranchId);
        var budgets = await budgetQuery.ToListAsync(cancellationToken);

        var lines = (await PostedLinesAsync(scope, start, end, cancellationToken))
            .Where(line => accountIds.Contains(line.AccountId)).ToList();
        var branches = await db.Branches.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        string BranchName(Guid? id) => !actor.BranchEnabled ? "Company"
            : id is Guid value ? branches.GetValueOrDefault(value, "Unknown branch") : "Company-level";

        // One row per account and branch. A single-branch or company scope lists every account so
        // a budget can be entered; the consolidated view lists what has a budget or activity.
        var keys = new HashSet<(Guid AccountId, Guid? BranchId)>();
        if (!scope.All || !actor.BranchEnabled)
            foreach (var account in accounts.Where(item => item.IsActive))
                keys.Add((account.Id, actor.BranchEnabled ? scope.BranchId : null));
        foreach (var budget in budgets)
            keys.Add((budget.AccountId, budget.BranchId));
        foreach (var line in lines)
            keys.Add((line.AccountId, actor.BranchEnabled ? line.BranchId : null));

        var accountById = accounts.ToDictionary(account => account.Id);
        return keys
            .Select(key =>
            {
                var account = accountById[key.AccountId];
                var budget = budgets.FirstOrDefault(item => item.AccountId == key.AccountId && item.BranchId == key.BranchId);
                var actual = lines.Where(line => line.AccountId == key.AccountId && (!actor.BranchEnabled || line.BranchId == key.BranchId))
                    .Sum(line => Natural(account, line.Debit, line.Credit));
                decimal? remaining = budget is null ? null : budget.Amount - actual;
                var status = budget is null
                    ? "No budget"
                    : account.Type == FinanceAccountTypes.Expense
                        ? actual > budget.Amount ? "Over budget" : "Within budget"
                        : actual >= budget.Amount ? "Target met" : "Below target";
                return new BudgetRowDto(
                    account.Id, account.Code, account.Name, account.Type, key.BranchId, BranchName(key.BranchId),
                    budget?.Amount, actual, remaining, status, budget?.Revision ?? 0,
                    budget?.CreatedBy ?? string.Empty, budget?.CreatedAtUtc, budget?.Note ?? string.Empty);
            })
            .OrderBy(row => row.BranchName).ThenBy(row => row.AccountCode)
            .ToList();
    }

    public async Task<IReadOnlyList<BudgetRevisionDto>> GetBudgetHistoryAsync(
        FinanceActor actor, int year, int month, Guid accountId, Guid? branchId, CancellationToken cancellationToken)
    {
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var target = actor.BranchEnabled ? scope.BranchId : null;
        return await db.FinanceBudgets.AsNoTracking()
            .Where(budget => budget.Year == year && budget.Month == month && budget.AccountId == accountId && budget.BranchId == target)
            .OrderByDescending(budget => budget.Revision)
            .Select(budget => new BudgetRevisionDto(budget.Revision, budget.Amount, budget.IsCurrent, budget.Note, budget.CreatedBy, budget.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Sets a month's budget. A change adds a revision; earlier revisions are kept.</summary>
    public async Task SaveBudgetAsync(FinanceActor actor, SaveBudgetCommand command, CancellationToken cancellationToken)
    {
        if (!actor.IsFinanceOfficer)
            throw new UnauthorizedAccessException("Only a Finance Officer can set budgets.");
        if (command.Month is < 1 or > 12 || command.Year is < 2000 or > 2200)
            throw new ArgumentException("Choose a valid budget month.");
        if (command.Amount < 0)
            throw new ArgumentException("A budget cannot be negative.");
        var note = command.Note?.Trim() ?? string.Empty;
        if (note.Length > 500)
            throw new ArgumentException("Keep the note to 500 characters.");

        var account = await db.FinanceAccounts.AsNoTracking().SingleOrDefaultAsync(item => item.Id == command.AccountId, cancellationToken)
            ?? throw new ArgumentException("The account no longer exists.");
        if (!account.IsActive || account.Type is not (FinanceAccountTypes.Expense or FinanceAccountTypes.Revenue))
            throw new ArgumentException("Budgets are set for active revenue and expense accounts.");

        Guid? branch = null;
        if (actor.BranchEnabled)
        {
            var scope = await FinanceScopes.ResolveAsync(db, actor, command.BranchId, cancellationToken);
            if (scope.All)
                throw new ArgumentException("Choose the branch this budget is for.");
            branch = scope.BranchId;
        }

        var current = await db.FinanceBudgets.SingleOrDefaultAsync(budget => budget.Year == command.Year &&
            budget.Month == command.Month && budget.AccountId == command.AccountId && budget.BranchId == branch && budget.IsCurrent,
            cancellationToken);
        var amount = FinancePostingService.Round(command.Amount);
        if (current is not null)
        {
            if (current.Amount == amount)
                throw new ArgumentException("The budget already has this amount.");
            if (note.Length == 0)
                throw new ArgumentException("Explain why the budget is being revised. The earlier amount is kept in its history.");
            current.IsCurrent = false;
            // Save first so the filtered unique index (one current revision) is never violated.
            await db.SaveChangesAsync(cancellationToken);
        }

        db.FinanceBudgets.Add(new FinanceBudget
        {
            Year = command.Year,
            Month = command.Month,
            AccountId = command.AccountId,
            BranchId = branch,
            Amount = amount,
            Revision = (current?.Revision ?? 0) + 1,
            IsCurrent = true,
            Note = note,
            CreatedBy = actor.Name
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Someone else changed this budget at the same time. Refresh and try again.");
        }
    }

    // ---- Taxes -----------------------------------------------------------------------------

    public async Task<TaxSummaryDto> GetTaxSummaryAsync(
        FinanceActor actor, Guid? branchId, DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var (start, end) = Period(from, to);
        var accounts = await db.FinanceAccounts.AsNoTracking().ToDictionaryAsync(item => item.Id, cancellationToken);
        var categories = await db.TaxCategories.AsNoTracking().ToDictionaryAsync(item => item.Id, cancellationToken);
        var rates = await db.TaxRates.AsNoTracking().OrderByDescending(rate => rate.EffectiveFrom).ToListAsync(cancellationToken);
        var branches = await db.Branches.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        string BranchName(Guid? id) => !actor.BranchEnabled ? "Company"
            : id is Guid value ? branches.GetValueOrDefault(value, "Unknown branch") : "Company-level";

        var issues = new List<FinanceIssueDto>();
        var taxed = accounts.Values.Where(account => account.TaxCategoryId is Guid id && categories.ContainsKey(id)).ToList();
        if (categories.Count == 0)
            issues.Add(new FinanceIssueDto("Warning", "Setup", "Tax categories", scope.Label,
                "No tax categories are set up, so there is no tax to summarize.", WhereSetup));
        else if (taxed.Count == 0)
            issues.Add(new FinanceIssueDto("Warning", "Setup", "Tax categories", scope.Label,
                "No account is linked to a tax category, so no posted amount is taxed.",
                $"{WhereSetup}: link revenue and expense accounts to their tax category."));

        var lines = (await PostedLinesAsync(scope, start, end, cancellationToken))
            .Where(line => taxed.Any(account => account.Id == line.AccountId))
            .OrderBy(line => line.EntryDate).ThenBy(line => line.EntryNumber)
            .ToList();

        var details = new List<TaxDetailDto>();
        var missingRates = new HashSet<(Guid, DateTime)>();
        foreach (var line in lines)
        {
            var account = accounts[line.AccountId];
            var category = categories[account.TaxCategoryId!.Value];
            var taxBase = Natural(account, line.Debit, line.Credit);
            var rate = rates.FirstOrDefault(item => item.TaxCategoryId == category.Id && item.EffectiveFrom <= line.EntryDate);
            decimal tax = 0;
            if (rate is null)
            {
                if (missingRates.Add((category.Id, line.EntryDate)))
                    issues.Add(new FinanceIssueDto("Error", line.SourceModule, $"{line.EntryNumber} · {line.SourceReference}",
                        BranchName(line.BranchId),
                        $"No {category.Name} rate is in effect on {line.EntryDate:MMM d, yyyy}, so its tax was not calculated.",
                        $"{WhereSetup}: add a rate effective on or before that date."));
            }
            else
            {
                tax = category.PriceBasis == TaxPriceBases.Included
                    ? FinancePostingService.Round(taxBase * rate.RatePercent / (100m + rate.RatePercent))
                    : FinancePostingService.Round(taxBase * rate.RatePercent / 100m);
            }

            details.Add(new TaxDetailDto(line.EntryDate, line.EntryNumber, line.SourceModule, line.SourceReference,
                BranchName(line.BranchId), $"{account.Code} {account.Name}", category.Name, taxBase, rate?.RatePercent, tax));
        }

        var pendingQuery = db.JournalEntries.AsNoTracking().Where(entry => entry.Status == JournalEntryStatuses.PendingReview &&
            entry.EntryDate >= start && entry.EntryDate <= end);
        if (!scope.All)
            pendingQuery = pendingQuery.Where(entry => entry.BranchId == scope.BranchId);
        var pending = await pendingQuery.CountAsync(cancellationToken);
        if (pending > 0)
            issues.Add(new FinanceIssueDto("Warning", "Accounting", $"{pending} pending entr{(pending == 1 ? "y" : "ies")}", scope.Label,
                "Entries in this period are not posted yet, so they are left out of the tax summary.", "Accounting > review and post."));

        var summary = details.GroupBy(detail => detail.CategoryName)
            .Select(group =>
            {
                var category = categories.Values.First(item => item.Name == group.Key);
                var used = string.Join(", ", group.Where(item => item.RatePercent is not null)
                    .Select(item => item.RatePercent!.Value).Distinct().OrderBy(value => value).Select(value => $"{value:0.####}%"));
                return new TaxSummaryLineDto(group.Key, category.Direction, category.PriceBasis,
                    group.Sum(item => item.TaxBase), group.Sum(item => item.Tax), used.Length == 0 ? "No rate" : used);
            })
            .OrderBy(line => line.Direction).ThenBy(line => line.CategoryName)
            .ToList();
        var output = summary.Where(line => line.Direction == TaxDirections.Output).Sum(line => line.Tax);
        var input = summary.Where(line => line.Direction == TaxDirections.Input).Sum(line => line.Tax);

        return new TaxSummaryDto(scope.Label, start, end, summary, output, input, output - input, details, issues);
    }

    // ---- Statements ------------------------------------------------------------------------

    public async Task<FinancialStatementsDto> GetStatementsAsync(
        FinanceActor actor, Guid? branchId, DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var (start, end) = Period(from, to);
        var accounts = await db.FinanceAccounts.AsNoTracking().OrderBy(item => item.Code).ToListAsync(cancellationToken);
        var byId = accounts.ToDictionary(item => item.Id);
        var lines = await PostedLinesAsync(scope, null, end, cancellationToken);
        var opening = await OpeningAsync(scope, cancellationToken);
        var checks = new List<FinanceIssueDto>();

        // Balances as of the period end (opening plus everything posted through the end).
        var debits = accounts.ToDictionary(item => item.Id, _ => 0m);
        var credits = accounts.ToDictionary(item => item.Id, _ => 0m);
        foreach (var item in opening.Where(item => byId.ContainsKey(item.AccountId)))
        {
            debits[item.AccountId] += item.Debit;
            credits[item.AccountId] += item.Credit;
        }

        foreach (var line in lines.Where(line => byId.ContainsKey(line.AccountId)))
        {
            debits[line.AccountId] += line.Debit;
            credits[line.AccountId] += line.Credit;
        }

        decimal Balance(FinanceAccount account) => Natural(account, debits[account.Id], credits[account.Id]);

        // Income statement for the period.
        var periodLines = lines.Where(line => line.EntryDate >= start).ToList();
        decimal PeriodAmount(FinanceAccount account) => periodLines.Where(line => line.AccountId == account.Id)
            .Sum(line => Natural(account, line.Debit, line.Credit));
        var income = new List<StatementLineDto>();
        var revenueAccounts = accounts.Where(account => account.Type == FinanceAccountTypes.Revenue).ToList();
        var expenseAccounts = accounts.Where(account => account.Type == FinanceAccountTypes.Expense).ToList();
        foreach (var account in revenueAccounts)
        {
            var amount = PeriodAmount(account);
            if (amount != 0)
                income.Add(new StatementLineDto("Revenue", account.Code, account.Name, amount, false));
        }

        var totalRevenue = revenueAccounts.Sum(PeriodAmount);
        income.Add(new StatementLineDto("Revenue", string.Empty, "Net revenue", totalRevenue, true));
        foreach (var account in expenseAccounts)
        {
            var amount = PeriodAmount(account);
            if (amount != 0)
                income.Add(new StatementLineDto("Expenses", account.Code, account.Name, amount, false));
        }

        var totalExpenses = expenseAccounts.Sum(PeriodAmount);
        income.Add(new StatementLineDto("Expenses", string.Empty, "Total expenses", totalExpenses, true));
        var netIncome = totalRevenue - totalExpenses;
        income.Add(new StatementLineDto("Result", string.Empty, netIncome >= 0 ? "Net income" : "Net loss", netIncome, true));

        // Balance sheet as of the period end. Earnings are not closed into equity by entries, so
        // all revenue less expense to date is shown as its own equity line.
        var balance = new List<StatementLineDto>();
        decimal Section(string type, string label)
        {
            var total = 0m;
            foreach (var account in accounts.Where(account => account.Type == type))
            {
                var amount = Balance(account);
                total += amount;
                if (amount != 0)
                    balance.Add(new StatementLineDto(label, account.Code, account.Name, amount, false));
            }

            return total;
        }

        var assets = Section(FinanceAccountTypes.Asset, "Assets");
        balance.Add(new StatementLineDto("Assets", string.Empty, "Total assets", assets, true));
        var liabilities = Section(FinanceAccountTypes.Liability, "Liabilities");
        balance.Add(new StatementLineDto("Liabilities", string.Empty, "Total liabilities", liabilities, true));
        var equity = Section(FinanceAccountTypes.Equity, "Equity");
        var earnings = revenueAccounts.Sum(Balance) - expenseAccounts.Sum(Balance);
        balance.Add(new StatementLineDto("Equity", string.Empty, "Earnings to date (not yet closed)", earnings, false));
        balance.Add(new StatementLineDto("Equity", string.Empty, "Total equity", equity + earnings, true));
        var liabilitiesAndEquity = liabilities + equity + earnings;
        balance.Add(new StatementLineDto("Total", string.Empty, "Total liabilities and equity", liabilitiesAndEquity, true));
        if (assets != liabilitiesAndEquity)
            checks.Add(new FinanceIssueDto("Error", "Balance sheet", end.ToString("MMM d, yyyy"), scope.Label,
                $"Assets ({assets:N2}) do not equal liabilities and equity ({liabilitiesAndEquity:N2}). See the trial balance and the checks below.",
                "Check the opening balances and any unbalanced entries."));

        // Cash flow: every posted entry in the period that moves a cash account, classified by
        // the accounts on the other side of the entry.
        var cashIds = accounts.Where(account => account.IsCash).Select(account => account.Id).ToHashSet();
        var openingCash = opening.Where(item => cashIds.Contains(item.AccountId)).Sum(item => item.Debit - item.Credit) +
                          lines.Where(line => line.EntryDate < start && cashIds.Contains(line.AccountId)).Sum(line => line.Debit - line.Credit);
        var flows = new Dictionary<(string Section, Guid AccountId), decimal>();
        foreach (var entry in periodLines.GroupBy(line => line.EntryId))
        {
            if (!entry.Any(line => cashIds.Contains(line.AccountId)))
                continue;
            foreach (var line in entry.Where(line => !cashIds.Contains(line.AccountId) && byId.ContainsKey(line.AccountId)))
            {
                var account = byId[line.AccountId];
                var section = account.Type is FinanceAccountTypes.Revenue or FinanceAccountTypes.Expense
                    ? CashFlowSections.Operating
                    : account.CashFlowSection;
                var key = (section, account.Id);
                flows[key] = flows.GetValueOrDefault(key) + line.Credit - line.Debit;
            }
        }

        var cashFlow = new List<StatementLineDto>();
        var netChange = 0m;
        foreach (var section in CashFlowSections.All)
        {
            var sectionTotal = 0m;
            foreach (var flow in flows.Where(item => item.Key.Section == section && item.Value != 0)
                         .OrderBy(item => byId[item.Key.AccountId].Code))
            {
                var account = byId[flow.Key.AccountId];
                cashFlow.Add(new StatementLineDto(section, account.Code, account.Name, flow.Value, false));
                sectionTotal += flow.Value;
            }

            cashFlow.Add(new StatementLineDto(section, string.Empty, $"Net cash from {section.ToLowerInvariant()} activities", sectionTotal, true));
            netChange += sectionTotal;
        }

        var closingCash = openingCash + netChange;
        cashFlow.Add(new StatementLineDto("Summary", string.Empty, "Cash at start of period", openingCash, false));
        cashFlow.Add(new StatementLineDto("Summary", string.Empty, "Net change in cash", netChange, false));
        cashFlow.Add(new StatementLineDto("Summary", string.Empty, "Cash at end of period", closingCash, true));
        var cashOnBooks = accounts.Where(account => account.IsCash).Sum(Balance);
        if (closingCash != cashOnBooks)
            checks.Add(new FinanceIssueDto("Error", "Cash flow", end.ToString("MMM d, yyyy"), scope.Label,
                $"Cash at end of period ({closingCash:N2}) does not match the cash accounts ({cashOnBooks:N2}).",
                "Check for unbalanced entries."));
        if (cashIds.Count == 0)
            checks.Add(new FinanceIssueDto("Warning", "Cash flow", "Accounts", scope.Label,
                "No account is marked as cash, so the cash flow statement is empty.", $"{WhereSetup}: mark the cash accounts."));

        // Trial balance as of the period end.
        var trial = accounts
            .Select(account =>
            {
                var net = debits[account.Id] - credits[account.Id];
                return new TrialBalanceLineDto(account.Code, account.Name, account.Type, net > 0 ? net : 0, net < 0 ? -net : 0);
            })
            .Where(line => line.Debit != 0 || line.Credit != 0)
            .ToList();
        var trialDebits = trial.Sum(line => line.Debit);
        var trialCredits = trial.Sum(line => line.Credit);
        if (trialDebits != trialCredits)
            checks.Add(new FinanceIssueDto("Error", "Trial balance", end.ToString("MMM d, yyyy"), scope.Label,
                $"Debits ({trialDebits:N2}) and credits ({trialCredits:N2}) differ by {Math.Abs(trialDebits - trialCredits):N2}.",
                "See the unbalanced entries and opening balances listed here."));

        var openingDebits = opening.Sum(item => item.Debit);
        var openingCredits = opening.Sum(item => item.Credit);
        if (openingDebits != openingCredits)
            checks.Add(new FinanceIssueDto(scope.All ? "Error" : "Warning", "Opening balances", "Opening", scope.Label,
                scope.All
                    ? $"Opening balances do not balance (debits {openingDebits:N2}, credits {openingCredits:N2})."
                    : $"This branch's opening balances do not balance on their own (debits {openingDebits:N2}, credits {openingCredits:N2}); the company total may still balance.",
                WhereSetup));
        checks.AddRange(await UnbalancedEntriesAsync(scope, cancellationToken));

        var pendingQuery = db.JournalEntries.AsNoTracking().Where(entry => entry.Status == JournalEntryStatuses.PendingReview &&
            entry.EntryDate <= end);
        if (!scope.All)
            pendingQuery = pendingQuery.Where(entry => entry.BranchId == scope.BranchId);
        var pending = await pendingQuery.CountAsync(cancellationToken);
        if (pending > 0)
            checks.Add(new FinanceIssueDto("Warning", "Accounting", $"{pending} pending entr{(pending == 1 ? "y" : "ies")}", scope.Label,
                "Entries dated in or before this period are not posted yet and are left out of these statements.",
                "Accounting > review and post."));

        return new FinancialStatementsDto(scope.Label, start, end, income, netIncome, balance, assets, liabilitiesAndEquity,
            cashFlow, openingCash, closingCash, trial, trialDebits, trialCredits, checks);
    }
}
