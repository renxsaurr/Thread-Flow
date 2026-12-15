using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Finance;
using ThreadFlow.Domain.Modules.Payroll;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.FinanceAndAccounting;

/// <summary>
/// Turns completed source transactions into accounting entries and keeps the journal honest:
/// each source event posts once (a unique source key), posted entries are never edited, and
/// corrections are reversals or adjustment entries. Amounts always come from the source record.
/// </summary>
public sealed class FinancePostingService(TenantDbContext db)
{
    internal const string WhereSetup = "Company Settings > Finance setup (Tenant Admin)";

    // Statuses each source module uses for a finished, money-bearing transaction.
    private static readonly string[] BookedSaleStatuses = ["Completed", "Discounted", "Refunded", "Voided"];
    private static readonly string[] AccruedPayrollStatuses =
        [PayrollRunStatuses.Approved, PayrollRunStatuses.Finalized, PayrollRunStatuses.Paid, PayrollRunStatuses.Closed];
    private static readonly string[] PaidPayrollStatuses = [PayrollRunStatuses.Paid, PayrollRunStatuses.Closed];

    internal static DateTime LocalDate(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().Date;

    internal static DateTime StartUtc(DateTime localDate) =>
        DateTime.SpecifyKind(localDate.Date, DateTimeKind.Local).ToUniversalTime();

    internal static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    internal static string NewNumber(DateTime date) =>
        $"JE-{date:yyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

    internal async Task<FinanceSettings> RequireSettingsAsync(CancellationToken cancellationToken) =>
        await db.FinanceSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken)
        ?? throw new InvalidOperationException(
            $"Finance has not been set up yet. The Tenant Admin sets the fiscal year, accounts and opening balances in {WhereSetup}.");

    private static void RequireOfficer(FinanceActor actor)
    {
        if (!actor.IsFinanceOfficer)
            throw new UnauthorizedAccessException("Only a Finance Officer can record or post accounting entries.");
    }

    // ---- Bring in completed transactions ------------------------------------------------------

    private sealed class SyncRun(FinanceActor actor, FinanceScope scope, FinanceSettings settings,
        IReadOnlyDictionary<Guid, string> branchNames)
    {
        public List<FinanceIssueDto> Issues { get; } = [];
        public List<JournalEntry> Created { get; } = [];
        public HashSet<string> Keys { get; } = [];
        public HashSet<string> MissingMappings { get; } = [];
        public int Already { get; set; }
        public FinanceActor Actor => actor;
        public FinanceScope Scope => scope;
        public FinanceSettings Settings => settings;

        public Guid? EntryBranch(Guid? sourceBranch) => actor.BranchEnabled ? sourceBranch : null;

        public string BranchName(Guid? branchId) =>
            !actor.BranchEnabled ? "Company" : branchId is Guid id ? branchNames.GetValueOrDefault(id, "Unknown branch") : "Company-level";

        public void Issue(string severity, string source, string reference, Guid? branch, string message, string where) =>
            Issues.Add(new FinanceIssueDto(severity, source, reference, BranchName(branch), message, where));

        /// <summary>A locked or pre-books date is reported instead of creating the entry.</summary>
        public bool DateAllowed(DateTime date, string source, string reference, Guid? branch)
        {
            if (date < settings.BooksStartDate)
                return false;
            if (settings.LockedThroughDate is DateTime locked && date <= locked)
            {
                Issue("Error", source, reference, branch,
                    $"Dated {date:MMM d, yyyy}, inside the period locked through {locked:MMM d, yyyy}, so it was not brought in.",
                    $"Reopen the period in {WhereSetup}, or record an adjustment entry dated after the lock.");
                return false;
            }

            return true;
        }
    }

    public async Task<SyncResultDto> SyncAsync(FinanceActor actor, Guid? branchId, CancellationToken cancellationToken)
    {
        RequireOfficer(actor);
        var settings = await RequireSettingsAsync(cancellationToken);
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var run = new SyncRun(actor, scope, settings, branchNames);

        var mappings = await (from mapping in db.FinanceAccountMappings.AsNoTracking()
                              join account in db.FinanceAccounts.AsNoTracking() on mapping.AccountId equals account.Id
                              where account.IsActive
                              select new { mapping.Key, account.Id })
            .ToDictionaryAsync(item => item.Key, item => item.Id, cancellationToken);

        foreach (var key in await db.JournalEntries.AsNoTracking().Where(entry => entry.SourceKey != null)
                     .Select(entry => entry.SourceKey!).ToListAsync(cancellationToken))
            run.Keys.Add(key);

        Guid? Account(string key, string source)
        {
            if (mappings.TryGetValue(key, out var id))
                return id;
            if (run.MissingMappings.Add(key))
            {
                var label = FinanceMappingKeys.Find(key)?.Label ?? key;
                run.Issue("Error", source, "All", null,
                    $"No active account is mapped for \"{label}\", so {source.ToLowerInvariant()} transactions were not brought in.",
                    $"Map the posting rule in {WhereSetup}.");
            }

            return null;
        }

        var booksStartUtc = StartUtc(settings.BooksStartDate);
        await BringInSalesAsync(run, Account, booksStartUtc, cancellationToken);
        await BringInRefundsAsync(run, Account, booksStartUtc, cancellationToken);
        await BringInPurchaseOrdersAsync(run, Account, cancellationToken);
        await BringInMaterialOrdersAsync(run, Account, cancellationToken);
        await BringInPayrollAsync(run, Account, cancellationToken);

        if (run.Created.Count > 0)
        {
            db.JournalEntries.AddRange(run.Created);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                throw new InvalidOperationException(
                    "Someone else brought in the same transactions at the same moment. Refresh, then try again; nothing was recorded twice.");
            }
        }

        return new SyncResultDto(run.Created.Count, run.Already, run.Issues);
    }

    private JournalEntry NewEntry(SyncRun run, string key, DateTime date, Guid? sourceBranch, string module,
        string sourceType, Guid sourceId, string reference, string description)
    {
        var entry = new JournalEntry
        {
            Number = NewNumber(date),
            EntryDate = date,
            BranchId = run.EntryBranch(sourceBranch),
            SourceModule = module,
            SourceType = sourceType,
            SourceId = sourceId,
            SourceReference = Truncate(reference, 120),
            SourceKey = key,
            Description = Truncate(description, 500),
            Status = JournalEntryStatuses.PendingReview,
            CreatedBy = run.Actor.Name
        };
        run.Created.Add(entry);
        run.Keys.Add(key);
        return entry;
    }

    private static void AddLine(JournalEntry entry, Guid accountId, decimal debit, decimal credit, string memo)
    {
        if (debit == 0 && credit == 0)
            return;
        entry.Lines.Add(new JournalLine
        {
            EntryId = entry.Id,
            AccountId = accountId,
            Debit = Round(debit),
            Credit = Round(credit),
            Memo = Truncate(memo, 300),
            LineNumber = entry.Lines.Count + 1
        });
    }

    private async Task BringInSalesAsync(
        SyncRun run, Func<string, string, Guid?> account, DateTime booksStartUtc, CancellationToken cancellationToken)
    {
        var scope = run.Scope;
        var sales = await db.Sales.AsNoTracking()
            .Where(sale => sale.OccurredAtUtc >= booksStartUtc && BookedSaleStatuses.Contains(sale.Status))
            .Where(sale => scope.All || sale.BranchId == scope.BranchId)
            .Select(sale => new { sale.Id, sale.SaleNumber, sale.BranchId, sale.OccurredAtUtc, sale.Status, sale.VoidedAtUtc })
            .ToListAsync(cancellationToken);
        if (sales.Count == 0)
            return;

        // The payments taken at checkout are the money the sale brought in. A later post-sale
        // discount lowers the sale total but is recorded as its own refund, so it is not netted here.
        var paid = await (from payment in db.SalePayments.AsNoTracking()
                          join sale in db.Sales.AsNoTracking() on payment.SaleId equals sale.Id
                          where sale.OccurredAtUtc >= booksStartUtc && BookedSaleStatuses.Contains(sale.Status)
                          group payment by payment.SaleId into grouped
                          select new { SaleId = grouped.Key, Amount = grouped.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.SaleId, item => item.Amount, cancellationToken);

        var receipts = account(FinanceMappingKeys.SalesReceipts, "Sales");
        var revenue = account(FinanceMappingKeys.SalesRevenue, "Sales");
        if (receipts is not Guid receiptsAccount || revenue is not Guid revenueAccount)
            return;

        foreach (var sale in sales)
        {
            var key = $"Sale:{sale.Id}";
            if (sale.Status == "Voided")
            {
                var voidKey = $"{key}:Void";
                if (!run.Keys.Contains(key) || run.Keys.Contains(voidKey))
                {
                    if (run.Keys.Contains(voidKey))
                        run.Already++;
                    continue; // Voided before it reached the books: nothing to undo.
                }

                var original = await db.JournalEntries.AsNoTracking().Include(entry => entry.Lines)
                    .SingleAsync(entry => entry.SourceKey == key, cancellationToken);
                if (original.Status != JournalEntryStatuses.Posted)
                {
                    // Still pending: nothing is in the books yet, so the fix is to withdraw it.
                    run.Issue("Warning", "Sales", sale.SaleNumber, sale.BranchId,
                        $"The sale was voided after it was brought in. Its entry {original.Number} is still pending.",
                        $"Accounting: open {original.Number} and discard it instead of posting it.");
                    continue;
                }

                var voidDate = LocalDate(sale.VoidedAtUtc ?? sale.OccurredAtUtc);
                if (voidDate < original.EntryDate)
                    voidDate = original.EntryDate;
                if (!run.DateAllowed(voidDate, "Sales", sale.SaleNumber, sale.BranchId))
                    continue;

                var reversal = NewEntry(run, voidKey, voidDate, sale.BranchId, JournalSourceModules.Sales, "SaleVoid",
                    sale.Id, sale.SaleNumber, $"Void of sale {sale.SaleNumber} (reverses {original.Number})");
                reversal.ReversalOfEntryId = null; // Linked by source; the sale entry itself stays in the books.
                foreach (var line in original.Lines.OrderBy(item => item.LineNumber))
                    AddLine(reversal, line.AccountId, line.Credit, line.Debit, $"Void: {line.Memo}");
                continue;
            }

            if (run.Keys.Contains(key))
            {
                run.Already++;
                continue;
            }

            var date = LocalDate(sale.OccurredAtUtc);
            if (!run.DateAllowed(date, "Sales", sale.SaleNumber, sale.BranchId))
                continue;

            var amount = Round(paid.GetValueOrDefault(sale.Id));
            if (amount <= 0)
            {
                run.Issue("Error", "Sales", sale.SaleNumber, sale.BranchId,
                    "The sale has no recorded payments, so there is no amount to post.",
                    "Check the sale in Sales history; Finance does not invent an amount.");
                continue;
            }

            var entry = NewEntry(run, key, date, sale.BranchId, JournalSourceModules.Sales, "Sale", sale.Id,
                sale.SaleNumber, $"Completed sale {sale.SaleNumber}");
            AddLine(entry, receiptsAccount, amount, 0, "Payments received");
            AddLine(entry, revenueAccount, 0, amount, "Sales revenue");
        }
    }

    private async Task BringInRefundsAsync(
        SyncRun run, Func<string, string, Guid?> account, DateTime booksStartUtc, CancellationToken cancellationToken)
    {
        var scope = run.Scope;
        var refunds = await (from saleReturn in db.SaleReturns.AsNoTracking()
                             join sale in db.Sales.AsNoTracking() on saleReturn.SaleId equals sale.Id
                             where saleReturn.OccurredAtUtc >= booksStartUtc
                             where scope.All || saleReturn.BranchId == scope.BranchId
                             select new
                             {
                                 saleReturn.Id,
                                 saleReturn.ReturnNumber,
                                 saleReturn.BranchId,
                                 saleReturn.OccurredAtUtc,
                                 saleReturn.RefundAmount,
                                 saleReturn.Reason,
                                 sale.SaleNumber
                             })
            .ToListAsync(cancellationToken);
        if (refunds.Count == 0)
            return;

        var returns = account(FinanceMappingKeys.RefundsReturns, "Refunds");
        var paidFrom = account(FinanceMappingKeys.RefundsPaidFrom, "Refunds");
        if (returns is not Guid returnsAccount || paidFrom is not Guid paidFromAccount)
            return;

        foreach (var refund in refunds)
        {
            var key = $"SaleReturn:{refund.Id}";
            if (run.Keys.Contains(key))
            {
                run.Already++;
                continue;
            }

            var reference = $"{refund.ReturnNumber} (sale {refund.SaleNumber})";
            var date = LocalDate(refund.OccurredAtUtc);
            if (!run.DateAllowed(date, "Refunds", reference, refund.BranchId))
                continue;

            var amount = Round(refund.RefundAmount);
            if (amount <= 0)
            {
                run.Issue("Error", "Refunds", reference, refund.BranchId,
                    "The refund record has no refund amount, so there is nothing to post.",
                    "Review the approved refund in Sales approvals.");
                continue;
            }

            var entry = NewEntry(run, key, date, refund.BranchId, JournalSourceModules.Refunds, "SaleReturn", refund.Id,
                reference, $"Refund against sale {refund.SaleNumber}: {refund.Reason}");
            AddLine(entry, returnsAccount, amount, 0, "Returns and allowances");
            AddLine(entry, paidFromAccount, 0, amount, "Refund paid to customer");
        }
    }

    private async Task BringInPurchaseOrdersAsync(
        SyncRun run, Func<string, string, Guid?> account, CancellationToken cancellationToken)
    {
        var scope = run.Scope;
        var orders = await (from order in db.PurchaseOrders.AsNoTracking().Include(item => item.Lines)
                            join supplier in db.Suppliers.AsNoTracking() on order.SupplierId equals supplier.Id into suppliers
                            from supplier in suppliers.DefaultIfEmpty()
                            where order.Status == "Received" || order.Status == "PartiallyReceived"
                            where scope.All || order.BranchId == scope.BranchId
                            select new { Order = order, SupplierName = supplier != null ? supplier.Name : "Unknown supplier" })
            .ToListAsync(cancellationToken);
        if (orders.Count == 0)
            return;

        Guid? debit = null, payable = null;
        foreach (var item in orders)
        {
            var order = item.Order;
            var key = $"PurchaseOrder:{order.Id}";
            if (run.Keys.Contains(key))
            {
                run.Already++;
                continue;
            }

            if (order.Status == "PartiallyReceived")
            {
                run.Issue("Info", "Purchasing", order.Number, order.BranchId,
                    "Only part of this purchase order has been received. It is brought in once every line is received.",
                    "Receive the remaining lines in Inventory & Purchasing.");
                continue;
            }

            var receivedAtUtc = await db.InventoryStockReceipts.AsNoTracking()
                .Where(receipt => receipt.BranchId == order.BranchId &&
                    (receipt.Reference == order.Number || receipt.Reference.StartsWith(order.Number + " ")))
                .MaxAsync(receipt => (DateTime?)receipt.ReceivedAtUtc, cancellationToken);
            if (receivedAtUtc is not DateTime received)
            {
                run.Issue("Error", "Purchasing", order.Number, order.BranchId,
                    "The order is marked received but no goods receipt was found for it, so its receiving date is unknown.",
                    "Check the order's receipts in Inventory & Purchasing.");
                continue;
            }

            var date = LocalDate(received);
            if (!run.DateAllowed(date, "Purchasing", order.Number, order.BranchId))
                continue;

            if (order.Lines.Count == 0 || order.Lines.Any(line => line.UnitCost <= 0))
            {
                run.Issue("Error", "Purchasing", order.Number, order.BranchId,
                    "One or more lines on this purchase order have no unit cost, so its value cannot be posted.",
                    "Correct the unit cost on the purchase order in Inventory & Purchasing.");
                continue;
            }

            debit ??= account(FinanceMappingKeys.PurchasingDebit, "Purchasing");
            payable ??= account(FinanceMappingKeys.PurchasingPayable, "Purchasing");
            if (debit is not Guid debitAccount || payable is not Guid payableAccount)
                return;

            var amount = Round(order.Lines.Sum(line => line.QuantityReceived * line.UnitCost));
            var entry = NewEntry(run, key, date, order.BranchId, JournalSourceModules.Purchasing, "PurchaseOrder", order.Id,
                order.Number, $"Purchase order {order.Number} received from {item.SupplierName}");
            AddLine(entry, debitAccount, amount, 0, $"Goods received: {order.Lines.Sum(line => line.QuantityReceived)} unit(s)");
            AddLine(entry, payableAccount, 0, amount, $"Owed to {item.SupplierName}");
        }
    }

    private async Task BringInMaterialOrdersAsync(
        SyncRun run, Func<string, string, Guid?> account, CancellationToken cancellationToken)
    {
        var scope = run.Scope;
        var orders = await (from order in db.MaterialPurchaseOrders.AsNoTracking().Include(item => item.Lines)
                            join supplier in db.Suppliers.AsNoTracking() on order.SupplierId equals supplier.Id into suppliers
                            from supplier in suppliers.DefaultIfEmpty()
                            where order.Status == "Received" || order.Status == "PartiallyReceived"
                            where scope.All || order.BranchId == scope.BranchId
                            select new { Order = order, SupplierName = supplier != null ? supplier.Name : "Unknown supplier" })
            .ToListAsync(cancellationToken);
        if (orders.Count == 0)
            return;

        Guid? debit = null, payable = null;
        foreach (var item in orders)
        {
            var order = item.Order;
            var key = $"MaterialPurchaseOrder:{order.Id}";
            if (run.Keys.Contains(key))
            {
                run.Already++;
                continue;
            }

            if (order.Status == "PartiallyReceived")
            {
                run.Issue("Info", "Materials", order.Number, order.BranchId,
                    "Only part of this material order has been received. It is brought in once every line is received.",
                    "Receive the remaining materials in Inventory & Purchasing.");
                continue;
            }

            var receivedAtUtc = await db.MaterialStockMovements.AsNoTracking()
                .Where(movement => movement.BranchId == order.BranchId && movement.Type == "Material purchase receipt" &&
                    (movement.Reference == order.Number || movement.Reference.StartsWith(order.Number + " ")))
                .MaxAsync(movement => (DateTime?)movement.OccurredAtUtc, cancellationToken);
            if (receivedAtUtc is not DateTime received)
            {
                run.Issue("Error", "Materials", order.Number, order.BranchId,
                    "The material order is marked received but no receipt movement was found, so its receiving date is unknown.",
                    "Check the order's receipts in Inventory & Purchasing.");
                continue;
            }

            var date = LocalDate(received);
            if (!run.DateAllowed(date, "Materials", order.Number, order.BranchId))
                continue;

            if (order.Lines.Count == 0 || order.Lines.Any(line => line.UnitCost <= 0))
            {
                run.Issue("Error", "Materials", order.Number, order.BranchId,
                    "One or more lines on this material order have no unit cost, so its value cannot be posted.",
                    "Correct the unit cost on the material order in Inventory & Purchasing.");
                continue;
            }

            debit ??= account(FinanceMappingKeys.MaterialsDebit, "Materials");
            payable ??= account(FinanceMappingKeys.MaterialsPayable, "Materials");
            if (debit is not Guid debitAccount || payable is not Guid payableAccount)
                return;

            var amount = Round(order.Lines.Sum(line => line.QuantityReceived * line.UnitCost));
            var entry = NewEntry(run, key, date, order.BranchId, JournalSourceModules.Materials, "MaterialPurchaseOrder",
                order.Id, order.Number, $"Material order {order.Number} received from {item.SupplierName}");
            AddLine(entry, debitAccount, amount, 0, "Raw materials received");
            AddLine(entry, payableAccount, 0, amount, $"Owed to {item.SupplierName}");
        }
    }

    /// <summary>
    /// A finalized run is recognized once: gross pay and the employer's share as expense, net pay,
    /// withholdings and contributions as amounts owed. Recording the run's payment later only
    /// settles net pay owed; it never records the expense again.
    /// </summary>
    private async Task BringInPayrollAsync(
        SyncRun run, Func<string, string, Guid?> account, CancellationToken cancellationToken)
    {
        var booksStart = run.Settings.BooksStartDate;
        var runs = await db.PayrollRuns.AsNoTracking()
            .Where(item => AccruedPayrollStatuses.Contains(item.Status) && item.PeriodEnd >= booksStart)
            .OrderBy(item => item.PeriodEnd)
            .ToListAsync(cancellationToken);
        if (runs.Count == 0)
            return;

        var runIds = runs.Select(item => item.Id).ToList();
        var employees = await db.PayrollRunEmployees.AsNoTracking()
            .Where(item => runIds.Contains(item.RunId) && item.Status != PayrollEmployeeStatuses.Error)
            .Select(item => new { item.RunId, item.BranchId, item.GrossPay, item.Deductions, item.AbsenceAdjustment, item.EmployerContributions, item.NetPay })
            .ToListAsync(cancellationToken);

        Guid? expense = null, employerExpense = null, netPayable = null, withholdings = null, employerPayable = null, paidFrom = null;
        var mapped = false;

        foreach (var payrollRun in runs)
        {
            var allGroups = employees
                .Where(item => item.RunId == payrollRun.Id)
                .GroupBy(item => run.Actor.BranchEnabled ? item.BranchId : null)
                .ToList();
            var groups = allGroups.Where(group => run.Scope.Includes(group.Key)).ToList();

            // On a branch tenant each officer posts their own branch's share. Pay for employees
            // with no branch belongs to no officer's scope, so say so instead of dropping it.
            if (run.Actor.BranchEnabled && !run.Scope.All &&
                allGroups.FirstOrDefault(group => group.Key is null) is { } unassigned &&
                !run.Keys.Contains($"PayrollRun:{payrollRun.Id}:Accrual:company"))
            {
                run.Issue("Warning", "Payroll", payrollRun.Number, null,
                    $"{unassigned.Count()} employee(s) in this run have no branch, so their pay ({unassigned.Sum(item => item.GrossPay):N2} gross) is not in any branch's books.",
                    "Assign each employee's branch in the HR employee directory before the next run; for this run, record an adjustment entry.");
            }

            if (groups.Count == 0)
            {
                if (run.Scope.All)
                    run.Issue("Error", "Payroll", payrollRun.Number, payrollRun.BranchId,
                        "The run has no calculated employees, so there is nothing to post.",
                        "Review the run in the Payroll workspace.");
                continue;
            }

            foreach (var group in groups)
            {
                var branchKey = group.Key?.ToString() ?? "company";
                var accrualKey = $"PayrollRun:{payrollRun.Id}:Accrual:{branchKey}";
                var reference = run.Actor.BranchEnabled
                    ? $"{payrollRun.Number} · {run.BranchName(group.Key)}"
                    : payrollRun.Number;

                if (!mapped)
                {
                    expense = account(FinanceMappingKeys.PayrollExpense, "Payroll");
                    employerExpense = account(FinanceMappingKeys.PayrollEmployerExpense, "Payroll");
                    netPayable = account(FinanceMappingKeys.PayrollNetPayable, "Payroll");
                    withholdings = account(FinanceMappingKeys.PayrollWithholdingsPayable, "Payroll");
                    employerPayable = account(FinanceMappingKeys.PayrollEmployerPayable, "Payroll");
                    paidFrom = account(FinanceMappingKeys.PayrollPaidFrom, "Payroll");
                    mapped = true;
                }

                if (expense is not Guid expenseAccount || employerExpense is not Guid employerExpenseAccount ||
                    netPayable is not Guid netPayableAccount || withholdings is not Guid withholdingsAccount ||
                    employerPayable is not Guid employerPayableAccount)
                    return;

                var gross = Round(group.Sum(item => item.GrossPay));
                var deductions = Round(group.Sum(item => item.Deductions));
                // Unpaid absence is pay the employee never earned, not money held for anyone, so it
                // reduces salary expense instead of sitting in withholdings payable.
                var absence = Math.Min(Round(group.Sum(item => item.AbsenceAdjustment)), deductions);
                var employer = Round(group.Sum(item => item.EmployerContributions));
                var net = Round(group.Sum(item => item.NetPay));

                if (run.Keys.Contains(accrualKey))
                {
                    run.Already++;
                }
                else
                {
                    var date = payrollRun.PeriodEnd.Date;
                    if (!run.DateAllowed(date, "Payroll", reference, group.Key))
                        continue;
                    if (gross <= 0)
                    {
                        run.Issue("Error", "Payroll", reference, group.Key,
                            "The finalized run has no gross pay for these employees, so there is nothing to post.",
                            "Review the run in the Payroll workspace.");
                        continue;
                    }

                    if (gross - deductions != net)
                    {
                        run.Issue("Error", "Payroll", reference, group.Key,
                            $"Gross pay less deductions ({gross - deductions:N2}) does not equal the run's net pay ({net:N2}).",
                            "Ask the Payroll Officer to review the run; Finance posts only balanced payroll.");
                        continue;
                    }

                    var entry = NewEntry(run, accrualKey, date, group.Key, JournalSourceModules.Payroll, "PayrollAccrual",
                        payrollRun.Id, reference,
                        $"Payroll {payrollRun.Number} for {payrollRun.PeriodStart:MMM d} – {payrollRun.PeriodEnd:MMM d, yyyy}");
                    AddLine(entry, expenseAccount, gross - absence, 0,
                        absence > 0 ? $"Gross pay less unpaid absence ({absence:N2})" : "Gross pay");
                    AddLine(entry, employerExpenseAccount, employer, 0, "Employer contributions");
                    AddLine(entry, netPayableAccount, 0, net, "Net pay owed to employees");
                    AddLine(entry, withholdingsAccount, 0, deductions - absence, "Deductions withheld");
                    AddLine(entry, employerPayableAccount, 0, employer, "Employer contributions owed");
                }

                if (payrollRun.PaidDate is not DateTime paidDate || !PaidPayrollStatuses.Contains(payrollRun.Status))
                    continue;

                var paymentKey = $"PayrollRun:{payrollRun.Id}:Payment:{branchKey}";
                if (run.Keys.Contains(paymentKey))
                {
                    run.Already++;
                    continue;
                }

                if (!run.Keys.Contains(accrualKey) || net <= 0)
                    continue;
                if (paidFrom is not Guid paidFromAccount)
                    continue;

                var paymentDate = paidDate.Date < payrollRun.PeriodEnd.Date ? payrollRun.PeriodEnd.Date : paidDate.Date;
                if (!run.DateAllowed(paymentDate, "Payroll", reference, group.Key))
                    continue;

                var payment = NewEntry(run, paymentKey, paymentDate, group.Key, JournalSourceModules.Payroll, "PayrollPayment",
                    payrollRun.Id, string.IsNullOrWhiteSpace(payrollRun.PaymentReference)
                        ? reference
                        : $"{reference} · {payrollRun.PaymentReference}",
                    $"Payment of payroll {payrollRun.Number}" +
                    (string.IsNullOrWhiteSpace(payrollRun.PaymentMethod) ? string.Empty : $" by {payrollRun.PaymentMethod}"));
                AddLine(payment, netPayableAccount, net, 0, "Net pay settled");
                AddLine(payment, paidFromAccount, 0, net, "Paid to employees");
            }
        }
    }

    // ---- Journal --------------------------------------------------------------------------------

    public async Task<IReadOnlyList<JournalEntryRowDto>> GetEntriesAsync(
        FinanceActor actor, Guid? branchId, DateTime? from, DateTime? to, string? status, string? module,
        CancellationToken cancellationToken)
    {
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var query = db.JournalEntries.AsNoTracking().AsQueryable();
        if (!scope.All)
            query = query.Where(entry => entry.BranchId == scope.BranchId);
        if (from is DateTime start)
            query = query.Where(entry => entry.EntryDate >= start.Date);
        if (to is DateTime end)
            query = query.Where(entry => entry.EntryDate <= end.Date);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(entry => entry.Status == status);
        if (!string.IsNullOrWhiteSpace(module))
            query = query.Where(entry => entry.SourceModule == module);

        // Pick the newest entries by their narrow key columns, then load those entries and their
        // lines separately. Sorting whole entry rows (or entries joined to lines) needs a large
        // memory grant, and on a busy SQL Server that wait made the list time out.
        var ids = await query.OrderByDescending(entry => entry.EntryDate).ThenByDescending(entry => entry.CreatedAtUtc)
            .Take(2000).Select(entry => entry.Id).ToListAsync(cancellationToken);
        var entries = ids.Count == 0
            ? []
            : (await db.JournalEntries.AsNoTracking().Include(entry => entry.Lines)
                    .Where(entry => ids.Contains(entry.Id)).AsSplitQuery().ToListAsync(cancellationToken))
                .OrderByDescending(entry => entry.EntryDate).ThenByDescending(entry => entry.CreatedAtUtc).ToList();
        return await ToRowsAsync(entries, actor, cancellationToken);
    }

    public async Task<JournalEntryDetailDto> GetEntryAsync(FinanceActor actor, Guid id, CancellationToken cancellationToken)
    {
        var entry = await db.JournalEntries.AsNoTracking().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The entry no longer exists.");
        await RequireInScopeAsync(actor, entry, cancellationToken);
        var accounts = await db.FinanceAccounts.AsNoTracking().ToDictionaryAsync(item => item.Id, cancellationToken);
        var row = (await ToRowsAsync([entry], actor, cancellationToken)).Single();
        return new JournalEntryDetailDto(
            row, entry.Note, entry.CreatedBy, entry.CreatedAtUtc, entry.PostedBy, entry.PostedAtUtc,
            entry.Lines.OrderBy(line => line.LineNumber).Select(line =>
            {
                var account = accounts.GetValueOrDefault(line.AccountId);
                return new JournalLineDto(line.LineNumber, account?.Code ?? "?", account?.Name ?? "Unknown account",
                    line.Debit, line.Credit, line.Memo);
            }).ToList());
    }

    private async Task RequireInScopeAsync(FinanceActor actor, JournalEntry entry, CancellationToken cancellationToken)
    {
        var scope = await FinanceScopes.ResolveAsync(db, actor, null, cancellationToken);
        if (!scope.Includes(entry.BranchId))
            throw new UnauthorizedAccessException("This entry belongs to a branch you are not assigned to.");
    }

    private async Task<IReadOnlyList<JournalEntryRowDto>> ToRowsAsync(
        IReadOnlyList<JournalEntry> entries, FinanceActor actor, CancellationToken cancellationToken)
    {
        var accounts = await db.FinanceAccounts.AsNoTracking().ToDictionaryAsync(item => item.Id, cancellationToken);
        var branches = await db.Branches.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var linkedIds = entries.SelectMany(entry => new[] { entry.ReversedByEntryId, entry.ReversalOfEntryId })
            .OfType<Guid>().Distinct().ToList();
        var numbers = linkedIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.JournalEntries.AsNoTracking().Where(entry => linkedIds.Contains(entry.Id))
                .ToDictionaryAsync(entry => entry.Id, entry => entry.Number, cancellationToken);

        return entries.Select(entry =>
        {
            var debits = entry.Lines.Sum(line => line.Debit);
            var credits = entry.Lines.Sum(line => line.Credit);
            var summary = string.Join("; ", entry.Lines.OrderBy(line => line.LineNumber).Select(line =>
            {
                var account = accounts.GetValueOrDefault(line.AccountId);
                var name = account is null ? "Unknown account" : $"{account.Code} {account.Name}";
                return line.Debit > 0 ? $"Dr {name}" : $"Cr {name}";
            }));
            var reversed = entry.ReversedByEntryId is Guid reversedBy ? numbers.GetValueOrDefault(reversedBy, string.Empty) : string.Empty;
            var reversalOf = entry.ReversalOfEntryId is Guid of ? numbers.GetValueOrDefault(of, string.Empty) : string.Empty;
            return new JournalEntryRowDto(
                entry.Id, entry.Number, entry.EntryDate, entry.SourceModule, entry.SourceType, entry.SourceReference,
                entry.SourceId, entry.Description, summary, debits, entry.BranchId,
                !actor.BranchEnabled ? "Company" : entry.BranchId is Guid id ? branches.GetValueOrDefault(id, "Unknown branch") : "Company-level",
                entry.Status, StatusLabel(entry), reversed, reversalOf, debits == credits && entry.Lines.Count >= 2);
        }).ToList();
    }

    internal static string StatusLabel(JournalEntry entry) => entry.Status switch
    {
        JournalEntryStatuses.PendingReview => "Pending review",
        JournalEntryStatuses.Posted when entry.ReversedByEntryId is not null => "Posted · reversed",
        JournalEntryStatuses.Posted when entry.ReversalOfEntryId is not null => "Posted · reversal",
        JournalEntryStatuses.Posted => "Posted",
        JournalEntryStatuses.Discarded => "Discarded",
        _ => entry.Status
    };

    public async Task<PostEntriesResultDto> PostAsync(
        FinanceActor actor, Guid? branchId, PostEntriesCommand command, CancellationToken cancellationToken)
    {
        RequireOfficer(actor);
        var settings = await RequireSettingsAsync(cancellationToken);
        var scope = await FinanceScopes.ResolveAsync(db, actor, branchId, cancellationToken);
        var query = db.JournalEntries.Include(entry => entry.Lines)
            .Where(entry => entry.Status == JournalEntryStatuses.PendingReview);
        if (!scope.All)
            query = query.Where(entry => entry.BranchId == scope.BranchId);
        if (!command.AllPending)
        {
            var ids = command.EntryIds ?? [];
            if (ids.Count == 0)
                throw new ArgumentException("Choose the entries to post.");
            query = query.Where(entry => ids.Contains(entry.Id));
        }

        var entries = await query.ToListAsync(cancellationToken);
        var activeAccounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.IsActive)
            .Select(item => item.Id).ToListAsync(cancellationToken);
        var issues = new List<FinanceIssueDto>();
        var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        string Branch(Guid? id) => !actor.BranchEnabled ? "Company" : id is Guid value ? branchNames.GetValueOrDefault(value, "?") : "Company-level";
        var posted = 0;
        var now = DateTime.UtcNow;

        foreach (var entry in entries)
        {
            string? problem = null;
            if (entry.EntryDate < settings.BooksStartDate)
                problem = $"It is dated before the books start ({settings.BooksStartDate:MMM d, yyyy}).";
            else if (settings.LockedThroughDate is DateTime locked && entry.EntryDate <= locked)
                problem = $"It is dated in the period locked through {locked:MMM d, yyyy}.";
            else if (entry.Lines.Count < 2 || entry.Lines.Sum(line => line.Debit) != entry.Lines.Sum(line => line.Credit))
                problem = "Its debits and credits do not balance.";
            else if (entry.Lines.Any(line => !activeAccounts.Contains(line.AccountId)))
                problem = "It uses an account that has been deactivated.";

            if (problem is not null)
            {
                issues.Add(new FinanceIssueDto("Error", entry.SourceModule, $"{entry.Number} · {entry.SourceReference}",
                    Branch(entry.BranchId), $"Not posted. {problem}",
                    entry.SourceKey is null
                        ? "Discard this pending entry and record it again with a valid date and accounts."
                        : $"Discard it so it is rebuilt from the source after the fix, or adjust {WhereSetup}."));
                continue;
            }

            entry.Status = JournalEntryStatuses.Posted;
            entry.PostedBy = actor.Name;
            entry.PostedAtUtc = now;
            posted++;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidOperationException("Another user changed these entries at the same time. Refresh and try again.");
        }

        return new PostEntriesResultDto(posted, issues);
    }

    public async Task<JournalEntryDetailDto> RecordManualAsync(
        FinanceActor actor, RecordManualEntryCommand command, CancellationToken cancellationToken)
    {
        RequireOfficer(actor);
        var settings = await RequireSettingsAsync(cancellationToken);
        var kind = command.Kind ?? "Expense";
        if (kind is not ("Expense" or "Adjustment"))
            throw new ArgumentException("Choose whether this is an operating expense or an adjustment.");
        if (command.EntryDate is not DateTime entryDate)
            throw new ArgumentException("Enter the entry date.");
        entryDate = entryDate.Date;
        CheckOpenDate(settings, entryDate);

        var amount = Round(command.Amount);
        if (amount <= 0)
            throw new ArgumentException("Enter an amount greater than zero.");
        if (command.DebitAccountId == command.CreditAccountId)
            throw new ArgumentException("Choose two different accounts.");
        var description = command.Description?.Trim() ?? string.Empty;
        if (description.Length is 0 or > 500)
            throw new ArgumentException("Describe the entry in up to 500 characters.");
        var reference = command.Reference?.Trim() ?? string.Empty;
        if (reference.Length > 120)
            throw new ArgumentException("Keep the reference to 120 characters.");

        var accounts = await db.FinanceAccounts.AsNoTracking()
            .Where(item => item.Id == command.DebitAccountId || item.Id == command.CreditAccountId)
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        if (!accounts.TryGetValue(command.DebitAccountId, out var debit) || !debit.IsActive ||
            !accounts.TryGetValue(command.CreditAccountId, out var credit) || !credit.IsActive)
            throw new ArgumentException("Choose active accounts for both sides of the entry.");
        if (kind == "Expense")
        {
            if (debit.Type != FinanceAccountTypes.Expense)
                throw new ArgumentException("An operating expense is charged to an expense account.");
            if (!(credit.IsCash || credit.Type == FinanceAccountTypes.Liability))
                throw new ArgumentException("Pay an operating expense from a cash account, or record it as owed in a liability account.");
        }

        var scope = await FinanceScopes.ResolveAsync(db, actor, command.BranchId, cancellationToken);
        Guid? branch = null;
        if (actor.BranchEnabled)
        {
            if (scope.All)
                throw new ArgumentException("Choose the branch this entry belongs to.");
            branch = scope.BranchId;
        }

        var entry = new JournalEntry
        {
            Number = NewNumber(entryDate),
            EntryDate = entryDate,
            BranchId = branch,
            SourceModule = JournalSourceModules.Manual,
            SourceType = kind == "Expense" ? "OperatingExpense" : "Adjustment",
            SourceReference = reference,
            Description = description,
            Status = command.PostNow ? JournalEntryStatuses.Posted : JournalEntryStatuses.PendingReview,
            CreatedBy = actor.Name,
            PostedBy = command.PostNow ? actor.Name : string.Empty,
            PostedAtUtc = command.PostNow ? DateTime.UtcNow : null
        };
        AddLine(entry, debit.Id, amount, 0, description);
        AddLine(entry, credit.Id, 0, amount, description);
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        return await GetEntryAsync(actor, entry.Id, cancellationToken);
    }

    private static void CheckOpenDate(FinanceSettings settings, DateTime date)
    {
        if (date < settings.BooksStartDate)
            throw new ArgumentException($"The books start on {settings.BooksStartDate:MMM d, yyyy}. Choose a date on or after it.");
        if (settings.LockedThroughDate is DateTime locked && date <= locked)
            throw new ArgumentException(
                $"The books are locked through {locked:MMM d, yyyy}. Choose a later date, or ask the Tenant Admin to reopen the period.");
    }

    /// <summary>
    /// Reverses a posted entry with an equal and opposite posted entry. The original is kept and
    /// marked as reversed, so the audit trail shows both.
    /// </summary>
    public async Task<JournalEntryDetailDto> ReverseAsync(
        FinanceActor actor, Guid id, ReverseEntryCommand command, CancellationToken cancellationToken)
    {
        RequireOfficer(actor);
        var settings = await RequireSettingsAsync(cancellationToken);
        var entry = await db.JournalEntries.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The entry no longer exists.");
        await RequireInScopeAsync(actor, entry, cancellationToken);

        if (entry.Status != JournalEntryStatuses.Posted)
            throw new InvalidOperationException("Only a posted entry can be reversed. A pending entry can be discarded instead.");
        if (entry.ReversedByEntryId is not null)
            throw new InvalidOperationException("This entry has already been reversed.");
        if (entry.ReversalOfEntryId is not null)
            throw new InvalidOperationException("This entry is itself a reversal. Record a new entry if the original is still needed.");
        var reason = command.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > 1000)
            throw new ArgumentException("Explain why the entry is being reversed (up to 1000 characters).");
        var date = (command.ReversalDate ?? DateTime.Today).Date;
        if (date < entry.EntryDate)
            throw new ArgumentException($"Date the reversal on or after the original entry ({entry.EntryDate:MMM d, yyyy}).");
        CheckOpenDate(settings, date);

        var reversal = new JournalEntry
        {
            Number = NewNumber(date),
            EntryDate = date,
            BranchId = entry.BranchId,
            SourceModule = JournalSourceModules.Reversal,
            SourceType = entry.SourceType,
            SourceId = entry.SourceId,
            SourceReference = Truncate($"{entry.Number} · {entry.SourceReference}", 120),
            SourceKey = $"Reversal:{entry.Id}",
            Description = Truncate($"Reversal of {entry.Number}: {entry.Description}", 500),
            Status = JournalEntryStatuses.Posted,
            ReversalOfEntryId = entry.Id,
            Note = reason,
            CreatedBy = actor.Name,
            PostedBy = actor.Name,
            PostedAtUtc = DateTime.UtcNow
        };
        foreach (var line in entry.Lines.OrderBy(item => item.LineNumber))
            AddLine(reversal, line.AccountId, line.Credit, line.Debit, $"Reversal: {line.Memo}");
        db.JournalEntries.Add(reversal);
        entry.ReversedByEntryId = reversal.Id;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("This entry was reversed by someone else at the same time. Refresh to see it.");
        }

        return await GetEntryAsync(actor, reversal.Id, cancellationToken);
    }

    /// <summary>
    /// Withdraws a pending entry before it reaches the books. A manual entry is kept as
    /// Discarded with the reason. A generated entry is removed so the next bring-in rebuilds it
    /// from the source with the current account mappings.
    /// </summary>
    public async Task DiscardAsync(FinanceActor actor, Guid id, DiscardEntryCommand command, CancellationToken cancellationToken)
    {
        RequireOfficer(actor);
        var entry = await db.JournalEntries.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The entry no longer exists.");
        await RequireInScopeAsync(actor, entry, cancellationToken);
        if (entry.Status != JournalEntryStatuses.PendingReview)
            throw new InvalidOperationException("Only a pending entry can be discarded. Reverse a posted entry instead.");

        var reason = command.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > 1000)
            throw new ArgumentException("Explain why the entry is being discarded (up to 1000 characters).");

        if (entry.SourceKey is null)
        {
            entry.Status = JournalEntryStatuses.Discarded;
            entry.Note = reason;
        }
        else
        {
            db.JournalEntries.Remove(entry);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    internal static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
