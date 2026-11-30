using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record CrmInsightsQuery(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtcExclusive,
    Guid? BranchId = null);

public sealed record CrmKpiRow(string Key, string Label, string Value, string Description);

public sealed record CrmSeriesPoint(string Label, decimal Primary, decimal Secondary);

public sealed record CrmChart(
    string Key,
    string Title,
    string Subtitle,
    string PrimaryLabel,
    string SecondaryLabel,
    IReadOnlyList<CrmSeriesPoint> Points);

public sealed record CrmInsightDetailRow(
    string Metric,
    string Reference,
    string Label,
    string Status,
    DateTime? OccurredAtUtc,
    decimal? Amount,
    int? Quantity,
    string Detail);

public sealed record CrmInsightsReport(
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    Guid? BranchId,
    IReadOnlyList<CrmKpiRow> Kpis,
    IReadOnlyList<CrmChart> Charts,
    IReadOnlyList<CrmInsightDetailRow> Details);

/// <summary>
/// CRM reporting for the Tenant Owner/Manager. Every figure is calculated from the tenant's own
/// customers, non-voided sales, loyalty ledger and customer interactions. A voided sale never
/// counts as a purchase; refunds and approved post-sale discounts reduce the money attributed to a
/// customer through the sale's recorded returns.
/// </summary>
public sealed class CrmInsightsService(TenantDbContext db)
{
    public const string NewCustomersMetric = "new-customers";
    public const string FirstTimeMetric = "first-time";
    public const string FrequencyMetric = "purchase-frequency";
    public const string GroupsMetric = "customer-groups";
    public const string LoyaltyMetric = "loyalty-points";
    public const string InteractionsMetric = "interactions";
    public const string SalesMetric = "sales";

    public async Task<CrmInsightsReport> ExecuteAsync(
        CrmInsightsQuery query,
        CancellationToken cancellationToken = default)
    {
        var fromUtc = query.FromUtc.UtcDateTime;
        var toUtcExclusive = query.ToUtcExclusive.UtcDateTime;
        if (fromUtc >= toUtcExclusive)
            throw new ArgumentException("The start date must be earlier than the end date.");

        if (query.BranchId is Guid branchId &&
            !await db.Branches.AnyAsync(branch => branch.Id == branchId, cancellationToken))
            throw new ArgumentException("The selected branch does not exist.");

        var sales = await db.Sales.AsNoTracking()
            .Where(sale => sale.OccurredAtUtc >= fromUtc && sale.OccurredAtUtc < toUtcExclusive &&
                (query.BranchId == null || sale.BranchId == query.BranchId))
            .Select(sale => new SaleFacts(
                sale.Id,
                sale.SaleNumber,
                sale.BranchId,
                sale.CustomerId,
                sale.OccurredAtUtc,
                sale.Status,
                sale.TotalAmount))
            .ToListAsync(cancellationToken);

        var countedSales = sales
            .Where(sale => sale.Status is "Completed" or "Refunded" or "Discounted")
            .ToList();
        var saleIds = countedSales.Select(sale => sale.Id).ToArray();

        var refundsBySale = saleIds.Length == 0
            ? new Dictionary<Guid, decimal>()
            : await db.SaleReturns.AsNoTracking()
                .Where(item => saleIds.Contains(item.SaleId))
                .GroupBy(item => item.SaleId)
                .Select(group => new { group.Key, Amount = group.Sum(item => item.RefundAmount) })
                .ToDictionaryAsync(item => item.Key, item => item.Amount, cancellationToken);
        var netBySale = countedSales.ToDictionary(
            sale => sale.Id,
            sale => Math.Max(0m, sale.TotalAmount - refundsBySale.GetValueOrDefault(sale.Id)));

        var customerIds = countedSales
            .Where(sale => sale.CustomerId.HasValue)
            .Select(sale => sale.CustomerId!.Value)
            .Distinct()
            .ToArray();

        var customers = customerIds.Length == 0
            ? []
            : await db.Customers.AsNoTracking()
                .Where(customer => customerIds.Contains(customer.Id))
                .Select(customer => new CustomerFacts(
                    customer.Id, customer.Name, customer.Email, customer.Phone, customer.CreatedAtUtc))
                .ToListAsync(cancellationToken);
        var customersById = customers.ToDictionary(customer => customer.Id);

        // A customer is "first-time" when they had no non-voided sale before this window.
        var priorCustomerIds = customerIds.Length == 0
            ? []
            : (await db.Sales.AsNoTracking()
                .Where(sale => sale.CustomerId.HasValue &&
                    customerIds.Contains(sale.CustomerId.Value) &&
                    sale.OccurredAtUtc < fromUtc &&
                    (sale.Status == "Completed" || sale.Status == "Refunded" ||
                     sale.Status == "Discounted"))
                .Select(sale => sale.CustomerId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken))
                .ToHashSet();

        var customerSales = countedSales
            .Where(sale => sale.CustomerId.HasValue)
            .GroupBy(sale => sale.CustomerId!.Value)
            .ToDictionary(
                group => group.Key,
                group => new CustomerActivity(
                    group.Count(),
                    group.Sum(sale => netBySale.GetValueOrDefault(sale.Id)),
                    group.Max(sale => sale.OccurredAtUtc)));

        var loyaltyCustomerIds = customerIds.Length == 0
            ? []
            : await db.LoyaltyAccounts.AsNoTracking()
                .Where(account => customerIds.Contains(account.CustomerId))
                .Select(account => account.CustomerId)
                .ToListAsync(cancellationToken);
        var loyaltyMembers = loyaltyCustomerIds.ToHashSet();

        // New profiles in the window (branch filter uses the customer's purchases at that branch).
        var newCustomerQuery = db.Customers.AsNoTracking()
            .Where(customer => customer.CreatedAtUtc >= fromUtc && customer.CreatedAtUtc < toUtcExclusive);
        if (query.BranchId is Guid selectedBranch)
        {
            newCustomerQuery = newCustomerQuery.Where(customer =>
                db.Sales.Any(sale => sale.CustomerId == customer.Id &&
                    sale.BranchId == selectedBranch &&
                    sale.OccurredAtUtc >= fromUtc && sale.OccurredAtUtc < toUtcExclusive &&
                    (sale.Status == "Completed" || sale.Status == "Refunded" ||
                     sale.Status == "Discounted")));
        }

        var newCustomers = await newCustomerQuery
            .OrderBy(customer => customer.CreatedAtUtc)
            .Take(2000)
            .Select(customer => new CustomerFacts(
                customer.Id, customer.Name, customer.Email, customer.Phone, customer.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        // Loyalty points in the window, limited to the customers seen at the selected branch.
        var loyaltyQuery = db.LoyaltyTransactions.AsNoTracking()
            .Where(transaction => transaction.OccurredAtUtc >= fromUtc &&
                transaction.OccurredAtUtc < toUtcExclusive);
        if (query.BranchId is Guid branchFilter)
        {
            var branchCustomerIds = customerIds;
            loyaltyQuery = loyaltyQuery.Where(transaction =>
                branchCustomerIds.Contains(transaction.CustomerId));
        }

        var loyalty = await loyaltyQuery
            .Select(transaction => new LoyaltyFacts(
                transaction.Id,
                transaction.CustomerId,
                transaction.Type,
                transaction.Points,
                transaction.Source,
                transaction.Reference,
                transaction.Reason,
                transaction.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        var interactionQuery = db.CustomerInteractions.AsNoTracking()
            .Where(interaction => interaction.SubmittedAtUtc >= fromUtc &&
                interaction.SubmittedAtUtc < toUtcExclusive);
        if (query.BranchId is Guid interactionBranch)
            interactionQuery = interactionQuery.Where(interaction =>
                interaction.BranchId == interactionBranch);

        var interactions = await interactionQuery
            .OrderBy(interaction => interaction.SubmittedAtUtc)
            .Select(interaction => new InteractionFacts(
                interaction.Id,
                interaction.CustomerId,
                interaction.Type,
                interaction.Status,
                interaction.Subject,
                interaction.SubmittedAtUtc))
            .ToListAsync(cancellationToken);

        var details = new List<CrmInsightDetailRow>();
        var charts = new List<CrmChart>();

        // 1. New customer profiles over time.
        var newPoints = BucketByPeriod(newCustomers, customer => customer.CreatedAtUtc, fromUtc, toUtcExclusive)
            .Select(bucket => new CrmSeriesPoint(
                bucket.Label,
                bucket.Count,
                newCustomers.Count(customer => customer.CreatedAtUtc.Date == bucket.Start.Date)))
            .ToList();
        charts.Add(new CrmChart(
            NewCustomersMetric,
            "New customer profiles",
            "Profiles created in the period",
            "New profiles",
            "On this day",
            newPoints));
        foreach (var customer in newCustomers)
        {
            details.Add(new CrmInsightDetailRow(
                NewCustomersMetric,
                customer.Id.ToString("N")[..8].ToUpperInvariant(),
                customer.Name,
                "New profile",
                customer.CreatedAtUtc,
                null,
                null,
                $"Created {customer.CreatedAtUtc:yyyy-MM-dd} · {customer.Email ?? "no email"}"));
        }

        // 2. First-time versus repeat customers (by whether they bought before the window).
        var firstTimeCount = customerIds.Count(customerId => !priorCustomerIds.Contains(customerId));
        var repeatCount = customerIds.Length - firstTimeCount;
        charts.Add(new CrmChart(
            FirstTimeMetric,
            "First-time versus repeat customers",
            "Customers who bought in the period, by purchase history",
            "Customers",
            "Net sales",
            [
                new CrmSeriesPoint("First-time", firstTimeCount,
                    decimal.Round(customerSales
                        .Where(item => !priorCustomerIds.Contains(item.Key))
                        .Sum(item => item.Value.NetSales), 2)),
                new CrmSeriesPoint("Repeat", repeatCount,
                    decimal.Round(customerSales
                        .Where(item => priorCustomerIds.Contains(item.Key))
                        .Sum(item => item.Value.NetSales), 2))
            ]));
        foreach (var customerId in customerIds)
        {
            var activity = customerSales.GetValueOrDefault(customerId)
                ?? new CustomerActivity(0, 0m, fromUtc);
            details.Add(new CrmInsightDetailRow(
                FirstTimeMetric,
                customerId.ToString("N")[..8].ToUpperInvariant(),
                customersById.GetValueOrDefault(customerId)?.Name ?? "Customer",
                priorCustomerIds.Contains(customerId) ? "Repeat" : "First-time",
                activity.SalesInPeriod > 0 ? activity.LastPurchaseUtc : null,
                decimal.Round(activity.NetSales, 2),
                activity.SalesInPeriod,
                $"{activity.SalesInPeriod} purchase(s) in the period"));
        }

        // 3. Purchase frequency and recency.
        var frequencyBuckets = new (string Label, Func<int, bool> Match)[]
        {
            ("1 purchase", count => count == 1),
            ("2–3 purchases", count => count is >= 2 and <= 3),
            ("4–5 purchases", count => count is >= 4 and <= 5),
            ("6+ purchases", count => count >= 6)
        };
        var recencyBuckets = new (string Label, Func<int, bool> Match)[]
        {
            ("Last 30 days", days => days <= 30),
            ("31–60 days", days => days is > 30 and <= 60),
            ("61–90 days", days => days is > 60 and <= 90),
            ("Over 90 days", days => days > 90)
        };
        var nowUtc = DateTime.UtcNow;
        charts.Add(new CrmChart(
            FrequencyMetric,
            "Purchase frequency and recency",
            "How often customers buy and how recently they last purchased",
            "Customers by frequency",
            "Customers by recency",
            frequencyBuckets.Select((bucket, index) => new CrmSeriesPoint(
                bucket.Label,
                customerSales.Count(item => bucket.Match(item.Value.SalesInPeriod)),
                index < recencyBuckets.Length
                    ? customerSales.Count(item => recencyBuckets[index].Match(
                        Math.Max(0, (nowUtc - item.Value.LastPurchaseUtc).Days)))
                    : 0)).ToList()));
        foreach (var item in customerSales.OrderByDescending(pair => pair.Value.SalesInPeriod))
        {
            details.Add(new CrmInsightDetailRow(
                FrequencyMetric,
                item.Key.ToString("N")[..8].ToUpperInvariant(),
                customersById.GetValueOrDefault(item.Key)?.Name ?? "Customer",
                $"{item.Value.SalesInPeriod} purchase(s)",
                item.Value.LastPurchaseUtc,
                decimal.Round(item.Value.NetSales, 2),
                item.Value.SalesInPeriod,
                $"Last purchase {(nowUtc - item.Value.LastPurchaseUtc).Days} day(s) ago"));
        }

        // 4. Sales / average spend by customer group.
        var groups = new List<(string Label, Func<SaleFacts, bool> Match)>
        {
            ("Walk-in", sale => sale.CustomerId is null),
            ("First-time", sale => sale.CustomerId is Guid id && !priorCustomerIds.Contains(id)),
            ("Repeat", sale => sale.CustomerId is Guid id && priorCustomerIds.Contains(id)),
            ("Loyalty member", sale => sale.CustomerId is Guid id && loyaltyMembers.Contains(id))
        };
        charts.Add(new CrmChart(
            GroupsMetric,
            "Sales by customer group",
            "Net sales and average spend for each group",
            "Net sales",
            "Average spend",
            groups.Select(group =>
            {
                var groupSales = countedSales.Where(group.Match).ToList();
                var total = groupSales.Sum(sale => netBySale.GetValueOrDefault(sale.Id));
                return new CrmSeriesPoint(
                    group.Label,
                    decimal.Round(total, 2),
                    groupSales.Count == 0 ? 0m : decimal.Round(total / groupSales.Count, 2));
            }).ToList()));
        foreach (var sale in countedSales)
        {
            var label = sale.CustomerId is null
                ? "Walk-in"
                : loyaltyMembers.Contains(sale.CustomerId.Value) ? "Loyalty member"
                : priorCustomerIds.Contains(sale.CustomerId.Value) ? "Repeat"
                : "First-time";
            details.Add(new CrmInsightDetailRow(
                GroupsMetric,
                sale.SaleNumber,
                customersById.GetValueOrDefault(sale.CustomerId ?? Guid.Empty)?.Name ?? "Walk-in customer",
                label,
                sale.OccurredAtUtc,
                decimal.Round(netBySale.GetValueOrDefault(sale.Id), 2),
                null,
                $"Gross {sale.TotalAmount:0.00} · refunded " +
                $"{refundsBySale.GetValueOrDefault(sale.Id):0.00}"));
        }

        // 5. Loyalty points earned and redeemed.
        var pointsEarned = loyalty.Where(item => item.Type == LoyaltyTransactionType.Earned)
            .Sum(item => item.Points);
        var pointsRedeemed = -loyalty.Where(item => item.Type == LoyaltyTransactionType.Redeemed)
            .Sum(item => item.Points);
        var adjusted = loyalty.Where(item => item.Type == LoyaltyTransactionType.Adjusted)
            .Sum(item => item.Points);
        charts.Add(new CrmChart(
            LoyaltyMetric,
            "Loyalty points earned and redeemed",
            "Points movement in the period (adjustments excluded)",
            "Points earned",
            "Points redeemed",
            BucketByPeriod(loyalty, item => item.OccurredAtUtc, fromUtc, toUtcExclusive)
                .Select(bucket => new CrmSeriesPoint(
                    bucket.Label,
                    loyalty.Where(item => item.Type == LoyaltyTransactionType.Earned &&
                            item.OccurredAtUtc.Date == bucket.Start.Date)
                        .Sum(item => item.Points),
                    -loyalty.Where(item => item.Type == LoyaltyTransactionType.Redeemed &&
                            item.OccurredAtUtc.Date == bucket.Start.Date)
                        .Sum(item => item.Points)))
                .ToList()));
        foreach (var item in loyalty)
        {
            details.Add(new CrmInsightDetailRow(
                LoyaltyMetric,
                item.Reference.Length == 0 ? item.Id.ToString("N")[..8].ToUpperInvariant() : item.Reference,
                customersById.GetValueOrDefault(item.CustomerId)?.Name ?? "Customer",
                item.Type.ToString(),
                item.OccurredAtUtc,
                null,
                item.Points,
                $"{item.Source} · {item.Reason ?? "no reason recorded"}"));
        }

        // 6. Interactions by type and status.
        charts.Add(new CrmChart(
            InteractionsMetric,
            "Customer inquiries, complaints and feedback",
            "Volume by type, with the resolved share",
            "Total",
            "Resolved",
            new[] { InteractionType.Inquiry, InteractionType.Complaint, InteractionType.Feedback }
                .Select(type =>
                {
                    var typeRows = interactions.Where(item => item.Type == type).ToList();
                    return new CrmSeriesPoint(
                        type.ToString(),
                        typeRows.Count,
                        typeRows.Count(item => item.Status == InteractionStatus.Resolved));
                }).ToList()));
        foreach (var item in interactions)
        {
            details.Add(new CrmInsightDetailRow(
                InteractionsMetric,
                item.Id.ToString("N")[..8].ToUpperInvariant(),
                customersById.GetValueOrDefault(item.CustomerId ?? Guid.Empty)?.Name ?? "General customer",
                item.Status.ToString(),
                item.SubmittedAtUtc,
                null,
                null,
                $"{item.Type}: {item.Subject}"));
        }

        // Underlying sale records for the sales and average-spend KPIs.
        foreach (var sale in countedSales)
        {
            details.Add(new CrmInsightDetailRow(
                SalesMetric,
                sale.SaleNumber,
                customersById.GetValueOrDefault(sale.CustomerId ?? Guid.Empty)?.Name ?? "Walk-in customer",
                sale.Status,
                sale.OccurredAtUtc,
                decimal.Round(netBySale.GetValueOrDefault(sale.Id), 2),
                null,
                $"Gross {sale.TotalAmount:0.00} · refunded " +
                $"{refundsBySale.GetValueOrDefault(sale.Id):0.00}"));
        }

        var totalNetSales = countedSales.Sum(sale => netBySale.GetValueOrDefault(sale.Id));
        var activeCustomers = customerSales.Count;
        var averageSpend = activeCustomers == 0
            ? 0m
            : decimal.Round(customerSales.Sum(item => item.Value.NetSales) / activeCustomers, 2);
        var openInteractions = interactions.Count(item => item.Status != InteractionStatus.Resolved);

        var kpis = new List<CrmKpiRow>
        {
            new("new-customers", "New customers", newCustomers.Count.ToString(),
                "Profiles created in the selected period."),
            new("active-customers", "Active customers", activeCustomers.ToString(),
                "Customers with at least one non-voided sale in the period."),
            new("repeat-customers", "Repeat customers", repeatCount.ToString(),
                "Customers who had already bought before the period."),
            new("sales", "Net customer sales", Money(totalNetSales),
                "Non-voided sales less recorded refunds."),
            new("average-spend", "Average spend", Money(averageSpend),
                "Net sales divided by active customers."),
            new("points-earned", "Points earned", pointsEarned.ToString(),
                "Points awarded to loyalty accounts in the period."),
            new("points-redeemed", "Points redeemed", pointsRedeemed.ToString(),
                "Points spent on rewards in the period."),
            new("open-interactions", "Open interactions", openInteractions.ToString(),
                "Inquiries, complaints and feedback not yet resolved.")
        };

        if (adjusted != 0)
        {
            kpis.Add(new CrmKpiRow(
                "points-adjusted", "Points adjustments", adjusted.ToString(),
                "Net adjustments from approved refunds, discounts and voids in the period."));
        }

        return new CrmInsightsReport(
            fromUtc,
            toUtcExclusive,
            query.BranchId,
            kpis,
            charts,
            details.Take(2000).ToArray());
    }

    private static string Money(decimal value) =>
        value.ToString("N2", System.Globalization.CultureInfo.CurrentCulture);

    private static IReadOnlyList<PeriodBucket> BucketByPeriod<T>(
        IReadOnlyList<T> rows,
        Func<T, DateTime> dateSelector,
        DateTime fromUtc,
        DateTime toUtcExclusive)
    {
        var span = toUtcExclusive - fromUtc;
        if (span.TotalDays > 120)
        {
            var buckets = new List<PeriodBucket>();
            for (var month = new DateTime(fromUtc.Year, fromUtc.Month, 1);
                 month < toUtcExclusive;
                 month = month.AddMonths(1))
            {
                var start = month < fromUtc ? fromUtc.Date : month;
                buckets.Add(new PeriodBucket(
                    month.ToString("MMM yyyy"),
                    start,
                    rows.Count(row => dateSelector(row).Year == month.Year &&
                        dateSelector(row).Month == month.Month)));
            }

            return buckets;
        }

        var days = new List<PeriodBucket>();
        for (var day = fromUtc.Date; day < toUtcExclusive.Date.AddDays(1); day = day.AddDays(1))
        {
            days.Add(new PeriodBucket(
                day.ToString("d MMM"),
                day,
                rows.Count(row => dateSelector(row).Date == day)));
        }

        return days;
    }

    private sealed record PeriodBucket(string Label, DateTime Start, int Count);

    private sealed record SaleFacts(
        Guid Id,
        string SaleNumber,
        Guid BranchId,
        Guid? CustomerId,
        DateTime OccurredAtUtc,
        string Status,
        decimal TotalAmount);

    private sealed record CustomerFacts(
        Guid Id,
        string Name,
        string? Email,
        string? Phone,
        DateTime CreatedAtUtc);

    private sealed record CustomerActivity(int SalesInPeriod, decimal NetSales, DateTime LastPurchaseUtc);

    private sealed record LoyaltyFacts(
        Guid Id,
        Guid CustomerId,
        LoyaltyTransactionType Type,
        int Points,
        string Source,
        string Reference,
        string? Reason,
        DateTime OccurredAtUtc);

    private sealed record InteractionFacts(
        Guid Id,
        Guid? CustomerId,
        InteractionType Type,
        InteractionStatus Status,
        string Subject,
        DateTime SubmittedAtUtc);
}
