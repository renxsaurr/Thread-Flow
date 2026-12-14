using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Finance;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.FinanceAndAccounting;

/// <summary>
/// The posting rules each source module uses. The key is fixed by the rule; the account it
/// points to is the tenant's choice in Company Settings.
/// </summary>
public static class FinanceMappingKeys
{
    public const string SalesReceipts = "Sales.Receipts";
    public const string SalesRevenue = "Sales.Revenue";
    public const string RefundsReturns = "Refunds.Returns";
    public const string RefundsPaidFrom = "Refunds.PaidFrom";
    public const string PurchasingDebit = "Purchasing.Debit";
    public const string PurchasingPayable = "Purchasing.Payable";
    public const string MaterialsDebit = "Materials.Debit";
    public const string MaterialsPayable = "Materials.Payable";
    public const string PayrollExpense = "Payroll.Expense";
    public const string PayrollEmployerExpense = "Payroll.EmployerExpense";
    public const string PayrollNetPayable = "Payroll.NetPayable";
    public const string PayrollWithholdingsPayable = "Payroll.WithholdingsPayable";
    public const string PayrollEmployerPayable = "Payroll.EmployerPayable";
    public const string PayrollPaidFrom = "Payroll.PaidFrom";

    public sealed record Definition(string Key, string Label, string Description, string ExpectedType, string PresetCode);

    public static readonly IReadOnlyList<Definition> All =
    [
        new(SalesReceipts, "Sales: money received", "Debited with the payments taken on a completed sale.", FinanceAccountTypes.Asset, "1000"),
        new(SalesRevenue, "Sales: revenue", "Credited with the value of a completed sale.", FinanceAccountTypes.Revenue, "4000"),
        new(RefundsReturns, "Refunds: returns and allowances", "Debited when a refund or post-sale discount is recorded.", FinanceAccountTypes.Revenue, "4100"),
        new(RefundsPaidFrom, "Refunds: money paid back", "Credited with the refund paid to the customer.", FinanceAccountTypes.Asset, "1000"),
        new(PurchasingDebit, "Purchase orders: goods received", "Debited when a purchase order is fully received.", FinanceAccountTypes.Expense, "5000"),
        new(PurchasingPayable, "Purchase orders: owed to supplier", "Credited with what the received order costs.", FinanceAccountTypes.Liability, "2000"),
        new(MaterialsDebit, "Material orders: materials received", "Debited when a raw-material order is fully received.", FinanceAccountTypes.Expense, "5010"),
        new(MaterialsPayable, "Material orders: owed to supplier", "Credited with what the received material order costs.", FinanceAccountTypes.Liability, "2000"),
        new(PayrollExpense, "Payroll: gross pay expense", "Debited once with gross pay when a run is finalized.", FinanceAccountTypes.Expense, "6000"),
        new(PayrollEmployerExpense, "Payroll: employer contributions expense", "Debited with the employer's share when a run is finalized.", FinanceAccountTypes.Expense, "6010"),
        new(PayrollNetPayable, "Payroll: net pay owed", "Credited with net pay at finalizing; settled when payment is recorded.", FinanceAccountTypes.Liability, "2100"),
        new(PayrollWithholdingsPayable, "Payroll: withholdings owed", "Credited with employee deductions withheld from pay.", FinanceAccountTypes.Liability, "2110"),
        new(PayrollEmployerPayable, "Payroll: employer contributions owed", "Credited with the employer's contributions.", FinanceAccountTypes.Liability, "2120"),
        new(PayrollPaidFrom, "Payroll: paid from", "Credited with net pay when the run's payment is recorded.", FinanceAccountTypes.Asset, "1000")
    ];

    public static Definition? Find(string key) =>
        All.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
}

/// <summary>
/// One-time finance setup, kept by the Tenant Admin in Company Settings: fiscal year and
/// accounting periods, a small preset chart of accounts with mappings for the existing
/// modules, effective-dated tax categories and opening balances.
/// </summary>
public sealed class FinanceSetupService(TenantDbContext db)
{
    private sealed record PresetAccount(string Code, string Name, string Type, bool IsCash = false, string Section = CashFlowSections.Operating);

    // Names only: no amounts and no tax rates are preset. The tenant enters both.
    private static readonly PresetAccount[] PresetAccounts =
    [
        new("1000", "Cash on hand and in bank", FinanceAccountTypes.Asset, IsCash: true),
        new("1200", "Inventory", FinanceAccountTypes.Asset),
        new("1500", "Equipment", FinanceAccountTypes.Asset, Section: CashFlowSections.Investing),
        new("2000", "Accounts payable", FinanceAccountTypes.Liability),
        new("2100", "Salaries payable", FinanceAccountTypes.Liability),
        new("2110", "Payroll withholdings payable", FinanceAccountTypes.Liability),
        new("2120", "Employer contributions payable", FinanceAccountTypes.Liability),
        new("2200", "Taxes payable", FinanceAccountTypes.Liability),
        new("2500", "Loans payable", FinanceAccountTypes.Liability, Section: CashFlowSections.Financing),
        new("3000", "Owner's capital", FinanceAccountTypes.Equity, Section: CashFlowSections.Financing),
        new("3100", "Retained earnings", FinanceAccountTypes.Equity),
        new("4000", "Sales revenue", FinanceAccountTypes.Revenue),
        new("4100", "Sales returns and refunds", FinanceAccountTypes.Revenue),
        new("5000", "Purchases - merchandise", FinanceAccountTypes.Expense),
        new("5010", "Purchases - raw materials", FinanceAccountTypes.Expense),
        new("6000", "Salaries and wages", FinanceAccountTypes.Expense),
        new("6010", "Employer contributions", FinanceAccountTypes.Expense),
        new("6100", "Rent", FinanceAccountTypes.Expense),
        new("6200", "Utilities", FinanceAccountTypes.Expense),
        new("6900", "Other operating expenses", FinanceAccountTypes.Expense)
    ];

    public async Task<FinanceSetupDto> GetSetupAsync(bool branchEnabled, CancellationToken cancellationToken)
    {
        var settings = await db.FinanceSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var categories = await db.TaxCategories.AsNoTracking().OrderBy(item => item.Code).ToListAsync(cancellationToken);
        var rates = await db.TaxRates.AsNoTracking().OrderByDescending(item => item.EffectiveFrom).ToListAsync(cancellationToken);
        var accounts = await AccountsAsync(cancellationToken);
        var accountById = accounts.ToDictionary(item => item.Id);
        var mappings = await db.FinanceAccountMappings.AsNoTracking().ToListAsync(cancellationToken);
        var branches = branchEnabled
            ? await db.Branches.AsNoTracking().Where(branch => branch.IsActive).OrderBy(branch => branch.Name)
                .Select(branch => new FinanceBranchDto(branch.Id, branch.Code, branch.Name)).ToListAsync(cancellationToken)
            : [];
        var branchNames = branches.ToDictionary(branch => branch.Id, branch => branch.Name);

        var openings = await db.FinanceOpeningBalances.AsNoTracking().ToListAsync(cancellationToken);
        var openingRows = openings
            .Where(item => accountById.ContainsKey(item.AccountId))
            .Select(item =>
            {
                var account = accountById[item.AccountId];
                return new OpeningBalanceDto(
                    item.AccountId, account.Code, account.Name, account.Type, item.BranchId,
                    item.BranchId is Guid id ? branchNames.GetValueOrDefault(id, "Inactive branch") : "Company",
                    item.Debit, item.Credit);
            })
            .OrderBy(item => item.AccountCode).ThenBy(item => item.BranchName)
            .ToList();

        return new FinanceSetupDto(
            branchEnabled,
            ToSettingsDto(settings),
            accounts,
            FinanceMappingKeys.All.Select(definition =>
            {
                var mapping = mappings.FirstOrDefault(item => item.Key == definition.Key);
                var account = mapping is not null ? accountById.GetValueOrDefault(mapping.AccountId) : null;
                return new FinanceMappingDto(
                    definition.Key, definition.Label, definition.Description, definition.ExpectedType,
                    account?.Id, account is null ? "Not mapped" : $"{account.Code} {account.Name}");
            }).ToList(),
            categories.Select(category => new TaxCategoryDto(
                category.Id, category.Code, category.Name, category.Direction, category.PriceBasis, category.IsActive,
                rates.Where(rate => rate.TaxCategoryId == category.Id)
                    .Select(rate => new TaxRateDto(rate.Id, rate.RatePercent, rate.EffectiveFrom, rate.Note, rate.CreatedBy, rate.CreatedAtUtc))
                    .ToList())).ToList(),
            openingRows,
            branches,
            await db.JournalEntries.AnyAsync(entry => entry.Status == JournalEntryStatuses.Posted, cancellationToken));
    }

    public async Task<IReadOnlyList<FinanceAccountDto>> AccountsAsync(CancellationToken cancellationToken)
    {
        var categories = await db.TaxCategories.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        return (await db.FinanceAccounts.AsNoTracking().OrderBy(item => item.Code).ToListAsync(cancellationToken))
            .Select(account => new FinanceAccountDto(
                account.Id, account.Code, account.Name, account.Type, account.IsCash, account.CashFlowSection,
                account.TaxCategoryId,
                account.TaxCategoryId is Guid id ? categories.GetValueOrDefault(id, string.Empty) : string.Empty,
                account.IsActive))
            .ToList();
    }

    internal static FinanceSettingsDto ToSettingsDto(FinanceSettings? settings) => settings is null
        ? new FinanceSettingsDto(false, 1, null, null, string.Empty, null)
        : new FinanceSettingsDto(true, settings.FiscalYearStartMonth, settings.BooksStartDate,
            settings.LockedThroughDate, settings.UpdatedBy, settings.UpdatedAtUtc);

    public async Task SaveSettingsAsync(SaveFinanceSettingsCommand command, string actor, CancellationToken cancellationToken)
    {
        if (command.FiscalYearStartMonth is < 1 or > 12)
            throw new ArgumentException("Choose the month the fiscal year starts in (January to December).");
        if (command.BooksStartDate is not DateTime booksStart)
            throw new ArgumentException("Enter the date the books start. Opening balances are stated as of that date.");
        booksStart = booksStart.Date;
        var locked = command.LockedThroughDate?.Date;
        if (locked is DateTime lockDate && lockDate < booksStart.AddDays(-1))
            throw new ArgumentException("The locked-through date cannot be before the books start date.");

        var settings = await db.FinanceSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new FinanceSettings();
            db.FinanceSettings.Add(settings);
        }
        else if (settings.BooksStartDate != booksStart &&
                 await db.JournalEntries.AnyAsync(entry => entry.Status == JournalEntryStatuses.Posted, cancellationToken))
        {
            throw new InvalidOperationException(
                "The books start date cannot change after entries have been posted. Correct the books with adjustment entries instead.");
        }

        // Moving the lock earlier reopens a period; the change is recorded by who saved it and when.
        settings.FiscalYearStartMonth = command.FiscalYearStartMonth;
        settings.BooksStartDate = booksStart;
        settings.LockedThroughDate = locked;
        settings.UpdatedBy = actor;
        settings.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Adds any preset account that does not exist yet and maps every unmapped posting rule to
    /// its preset account. Existing accounts and mappings are never changed.
    /// </summary>
    public async Task<int> ApplyPresetAsync(CancellationToken cancellationToken)
    {
        var existing = await db.FinanceAccounts.ToListAsync(cancellationToken);
        var added = 0;
        var order = 10;
        foreach (var preset in PresetAccounts)
        {
            if (existing.Any(account => account.Code == preset.Code))
                continue;
            var account = new FinanceAccount
            {
                Code = preset.Code,
                Name = preset.Name,
                Type = preset.Type,
                IsCash = preset.IsCash,
                CashFlowSection = preset.Section,
                SortOrder = order
            };
            order += 10;
            db.FinanceAccounts.Add(account);
            existing.Add(account);
            added++;
        }

        var mappings = await db.FinanceAccountMappings.ToListAsync(cancellationToken);
        foreach (var definition in FinanceMappingKeys.All)
        {
            if (mappings.Any(item => item.Key == definition.Key))
                continue;
            var account = existing.FirstOrDefault(item => item.Code == definition.PresetCode);
            if (account is not null)
                db.FinanceAccountMappings.Add(new FinanceAccountMapping { Key = definition.Key, AccountId = account.Id });
        }

        await db.SaveChangesAsync(cancellationToken);
        return added;
    }

    public async Task SaveAccountAsync(SaveFinanceAccountCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code?.Trim() ?? string.Empty;
        var name = command.Name?.Trim() ?? string.Empty;
        if (code.Length is 0 or > 20)
            throw new ArgumentException("Enter an account code of up to 20 characters.");
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter an account name of up to 120 characters.");
        if (!FinanceAccountTypes.All.Contains(command.Type ?? string.Empty))
            throw new ArgumentException("Choose the account type: Asset, Liability, Equity, Revenue or Expense.");
        var section = command.CashFlowSection ?? CashFlowSections.Operating;
        if (!CashFlowSections.All.Contains(section))
            throw new ArgumentException("Choose the cash flow section: Operating, Investing or Financing.");
        if (command.IsCash && command.Type != FinanceAccountTypes.Asset)
            throw new ArgumentException("Only an asset account can hold cash.");
        if (command.TaxCategoryId is Guid categoryId && !await db.TaxCategories.AnyAsync(item => item.Id == categoryId, cancellationToken))
            throw new ArgumentException("Choose a tax category that exists.");
        if (await db.FinanceAccounts.AnyAsync(item => item.Code == code && item.Id != command.Id, cancellationToken))
            throw new ArgumentException($"Another account already uses code {code}.");

        FinanceAccount account;
        if (command.Id is Guid id)
        {
            account = await db.FinanceAccounts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                ?? throw new ArgumentException("The account no longer exists.");
            var used = await db.JournalLines.AnyAsync(line => line.AccountId == id, cancellationToken) ||
                await db.FinanceOpeningBalances.AnyAsync(item => item.AccountId == id, cancellationToken);
            if (used && account.Type != command.Type)
                throw new InvalidOperationException(
                    "This account already has entries or an opening balance, so its type cannot change. Add a new account instead.");
            if (!command.IsActive && await db.FinanceAccountMappings.AnyAsync(item => item.AccountId == id, cancellationToken))
                throw new InvalidOperationException(
                    "This account is used by a posting rule. Map that rule to another account before deactivating it.");
        }
        else
        {
            account = new FinanceAccount { SortOrder = await db.FinanceAccounts.CountAsync(cancellationToken) * 10 + 10 };
            db.FinanceAccounts.Add(account);
        }

        account.Code = code;
        account.Name = name;
        account.Type = command.Type!;
        account.IsCash = command.IsCash;
        account.CashFlowSection = section;
        account.TaxCategoryId = command.TaxCategoryId;
        account.IsActive = command.IsActive;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveMappingsAsync(SaveFinanceMappingsCommand command, CancellationToken cancellationToken)
    {
        var accounts = await db.FinanceAccounts.AsNoTracking().ToDictionaryAsync(item => item.Id, cancellationToken);
        var mappings = await db.FinanceAccountMappings.ToListAsync(cancellationToken);
        foreach (var change in command.Mappings ?? [])
        {
            var definition = FinanceMappingKeys.Find(change.Key)
                ?? throw new ArgumentException($"Unknown posting rule {change.Key}.");
            if (!accounts.TryGetValue(change.AccountId, out var account) || !account.IsActive)
                throw new ArgumentException($"Choose an active account for {definition.Label}.");
            if (account.Type != definition.ExpectedType)
                throw new ArgumentException(
                    $"{definition.Label} needs a {definition.ExpectedType.ToLowerInvariant()} account; {account.Code} {account.Name} is {account.Type.ToLowerInvariant()}.");
            if (definition.Key is FinanceMappingKeys.SalesReceipts or FinanceMappingKeys.RefundsPaidFrom or FinanceMappingKeys.PayrollPaidFrom
                && !account.IsCash)
                throw new ArgumentException($"{definition.Label} needs a cash account (an asset marked as cash).");

            var mapping = mappings.FirstOrDefault(item => item.Key == change.Key);
            if (mapping is null)
                db.FinanceAccountMappings.Add(new FinanceAccountMapping { Key = change.Key, AccountId = change.AccountId });
            else
                mapping.AccountId = change.AccountId;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveTaxCategoryAsync(SaveTaxCategoryCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code?.Trim() ?? string.Empty;
        var name = command.Name?.Trim() ?? string.Empty;
        if (code.Length is 0 or > 20)
            throw new ArgumentException("Enter a tax category code of up to 20 characters.");
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a tax category name of up to 120 characters.");
        if (command.Direction is not (TaxDirections.Output or TaxDirections.Input))
            throw new ArgumentException("Choose whether the tax is collected on sales (output) or paid on purchases (input).");
        if (command.PriceBasis is not (TaxPriceBases.Included or TaxPriceBases.Added))
            throw new ArgumentException("Choose whether amounts already include the tax or the tax is added on top.");
        if (await db.TaxCategories.AnyAsync(item => item.Code == code && item.Id != command.Id, cancellationToken))
            throw new ArgumentException($"Another tax category already uses code {code}.");

        TaxCategory category;
        if (command.Id is Guid id)
        {
            category = await db.TaxCategories.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                ?? throw new ArgumentException("The tax category no longer exists.");
        }
        else
        {
            category = new TaxCategory();
            db.TaxCategories.Add(category);
        }

        category.Code = code;
        category.Name = name;
        category.Direction = command.Direction;
        category.PriceBasis = command.PriceBasis;
        category.IsActive = command.IsActive;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Adds a rate from a date. Earlier rates stay, so past periods keep their rate.</summary>
    public async Task AddTaxRateAsync(Guid categoryId, AddTaxRateCommand command, string actor, CancellationToken cancellationToken)
    {
        if (!await db.TaxCategories.AnyAsync(item => item.Id == categoryId, cancellationToken))
            throw new ArgumentException("The tax category no longer exists.");
        if (command.RatePercent is < 0 or > 100)
            throw new ArgumentException("Enter a rate between 0 and 100 percent.");
        if (command.EffectiveFrom is not DateTime from)
            throw new ArgumentException("Enter the date the rate takes effect.");
        from = from.Date;
        if (await db.TaxRates.AnyAsync(item => item.TaxCategoryId == categoryId && item.EffectiveFrom == from, cancellationToken))
            throw new ArgumentException(
                $"This category already has a rate from {from:MMM d, yyyy}. Add the new rate from a different date.");
        var note = command.Note?.Trim() ?? string.Empty;
        if (note.Length > 500)
            throw new ArgumentException("Keep the note to 500 characters.");

        db.TaxRates.Add(new TaxRate
        {
            TaxCategoryId = categoryId,
            RatePercent = decimal.Round(command.RatePercent, 4),
            EffectiveFrom = from,
            Note = note,
            CreatedBy = actor
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Replaces the opening balances. They must balance (total debits equal total credits)
    /// across the company, and they are locked once entries have been posted.
    /// </summary>
    public async Task SaveOpeningBalancesAsync(
        SaveOpeningBalancesCommand command, bool branchEnabled, string actor, CancellationToken cancellationToken)
    {
        if (await db.JournalEntries.AnyAsync(entry => entry.Status == JournalEntryStatuses.Posted, cancellationToken))
            throw new InvalidOperationException(
                "Opening balances are locked because entries have been posted. Correct them with an adjustment entry in Accounting.");

        var balances = (command.Balances ?? [])
            .Where(item => item.Debit != 0 || item.Credit != 0)
            .ToList();
        if (balances.Any(item => item.Debit < 0 || item.Credit < 0 || item.Debit > 0 && item.Credit > 0))
            throw new ArgumentException("Enter each opening balance as either a debit or a credit, not both, and not negative.");
        if (balances.GroupBy(item => (item.AccountId, item.BranchId)).Any(group => group.Count() > 1))
            throw new ArgumentException("Each account can have one opening balance per branch.");

        var accounts = await db.FinanceAccounts.AsNoTracking().Select(item => item.Id).ToListAsync(cancellationToken);
        if (balances.Any(item => !accounts.Contains(item.AccountId)))
            throw new ArgumentException("An opening balance names an account that no longer exists.");
        if (!branchEnabled && balances.Any(item => item.BranchId is not null))
            throw new ArgumentException("This company has no branches; enter company-level opening balances only.");
        if (branchEnabled)
        {
            var branchIds = await db.Branches.AsNoTracking().Select(item => item.Id).ToListAsync(cancellationToken);
            if (balances.Any(item => item.BranchId is Guid id && !branchIds.Contains(id)))
                throw new ArgumentException("An opening balance names a branch that no longer exists.");
        }

        var debits = balances.Sum(item => decimal.Round(item.Debit, 2));
        var credits = balances.Sum(item => decimal.Round(item.Credit, 2));
        if (debits != credits)
            throw new ArgumentException(
                $"Opening balances must balance. Debits total {debits:N2} and credits total {credits:N2}; the difference is {Math.Abs(debits - credits):N2}.");

        db.FinanceOpeningBalances.RemoveRange(await db.FinanceOpeningBalances.ToListAsync(cancellationToken));
        foreach (var item in balances)
        {
            db.FinanceOpeningBalances.Add(new FinanceOpeningBalance
            {
                AccountId = item.AccountId,
                BranchId = item.BranchId,
                Debit = decimal.Round(item.Debit, 2),
                Credit = decimal.Round(item.Credit, 2),
                UpdatedBy = actor
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
