using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record CrmInsightsQuery(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtcExclusive,
    Guid? BranchId = null);

public sealed record CrmKpiRow(string Key, string Label, string Value, string Description);

/// <summary>
/// One plotted value. <paramref name="Group"/> separates distributions that must not be paired
/// with each other (purchase frequency is not the same axis as recency), and
/// <paramref name="Annotation"/> carries a quiet caption shown under the label.
/// </summary>
public sealed record CrmSeriesPoint(
    string Label,
    decimal Primary,
    decimal Secondary,
    string Group = "",
    string Annotation = "");

public sealed record CrmChart(
    string Key,
    string Title,
    string Subtitle,
    string PrimaryLabel,
    string SecondaryLabel,
    IReadOnlyList<CrmSeriesPoint> Points,
    string Kind = CrmChartKinds.Bars,
    string ValueFormat = CrmValueFormats.Count);

/// <summary>How a graph is drawn: a dated time series, a category comparison, or distributions.</summary>
public static class CrmChartKinds
{
    public const string Time = "time";
    public const string Bars = "bars";
    public const string Distribution = "distribution";
}

public static class CrmValueFormats
{
    public const string Count = "count";
    public const string Money = "money";
    public const string Points = "points";
}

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
    public const string ActiveCustomersMetric = "active-customers";
    public const string RepeatCustomersMetric = "repeat-customers";
    public const string AverageSpendMetric = "average-spend";
    public const string PointsEarnedMetric = "points-earned";
    public const string PointsRedeemedMetric = "points-redeemed";
    public const string OpenInteractionsMetric = "open-interactions";
    public const string FirstTimeMetric = "first-time";
    public const string FrequencyMetric = "purchase-frequency";
    public const string RecencyMetric = "purchase-recency";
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

        // A post-sale discount approval records its money as a return, but that amount is already
        // part of the sale's discounted total, so it is never subtracted a second time.
        var approvedDiscountReturnIds = (await db.SaleApprovalRequests.AsNoTracking()
                .Where(request => request.RequestType == SaleApprovalRequest.DiscountType &&
                    request.Status == SaleApprovalRequest.ApprovedStatus &&
                    request.ResultSaleReturnId != null)
                .Select(request => request.ResultSaleReturnId)
                .ToListAsync(cancellationToken))
            .OfType<Guid>()
            .ToHashSet();

        var refundRows = saleIds.Length == 0
            ? []
            : await db.SaleReturns.AsNoTracking()
                .Where(item => saleIds.Contains(item.SaleId))
                .Select(item => new { item.Id, item.SaleId, item.RefundAmount })
                .ToListAsync(cancellationToken);
        var refundsBySale = refundRows
            .Where(item => !approvedDiscountReturnIds.Contains(item.Id))
            .GroupBy(item => item.SaleId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.RefundAmount));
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
        var nowUtc = DateTime.UtcNow;

        string CustomerName(Guid? customerId) =>
            customerId is Guid id
                ? customersById.GetValueOrDefault(id)?.Name ?? "Customer"
                : "Walk-in customer";

        // ---- Underlying records, one set per KPI or graph ----

        foreach (var customer in newCustomers)
        {
            details.Add(new CrmInsightDetailRow(
                NewCustomersMetric,
                ShortReference(customer.Id),
                customer.Name,
                "New profile",
                customer.CreatedAtUtc,
                null,
                null,
                $"Created {customer.CreatedAtUtc:yyyy-MM-dd} · {customer.Email ?? "no email"}"));
        }

        foreach (var item in customerSales.OrderByDescending(pair => pair.Value.NetSales))
        {
            details.Add(new CrmInsightDetailRow(
                ActiveCustomersMetric,
                ShortReference(item.Key),
                CustomerName(item.Key),
                "Active",
                item.Value.LastPurchaseUtc,
                decimal.Round(item.Value.NetSales, 2),
                item.Value.SalesInPeriod,
                $"{item.Value.SalesInPeriod} purchase(s) in the period"));
        }

        foreach (var item in customerSales
            .Where(pair => priorCustomerIds.Contains(pair.Key))
            .OrderByDescending(pair => pair.Value.NetSales))
        {
            details.Add(new CrmInsightDetailRow(
                RepeatCustomersMetric,
                ShortReference(item.Key),
                CustomerName(item.Key),
                "Repeat",
                item.Value.LastPurchaseUtc,
                decimal.Round(item.Value.NetSales, 2),
                item.Value.SalesInPeriod,
                $"Bought before this period · {item.Value.SalesInPeriod} purchase(s) in it"));
        }

        foreach (var item in customerSales.OrderBy(pair => pair.Value.NetSales))
        {
            var average = item.Value.SalesInPeriod == 0
                ? 0m
                : item.Value.NetSales / item.Value.SalesInPeriod;
            details.Add(new CrmInsightDetailRow(
                AverageSpendMetric,
                ShortReference(item.Key),
                CustomerName(item.Key),
                "Active",
                item.Value.LastPurchaseUtc,
                decimal.Round(item.Value.NetSales, 2),
                item.Value.SalesInPeriod,
                $"{item.Value.SalesInPeriod} purchase(s) · {Money(average)} per purchase"));
        }

        foreach (var sale in countedSales)
        {
            // "Net customer sales" is identified-customer revenue only. Walk-in sales still belong
            // to the Sales by customer group chart, but not to this KPI or its drill-down.
            if (sale.CustomerId.HasValue)
            {
                details.Add(new CrmInsightDetailRow(
                    SalesMetric,
                    sale.SaleNumber,
                    CustomerName(sale.CustomerId),
                    sale.Status,
                    sale.OccurredAtUtc,
                    decimal.Round(netBySale.GetValueOrDefault(sale.Id), 2),
                    null,
                    $"Sale total {sale.TotalAmount:0.00} · refunded " +
                    $"{refundsBySale.GetValueOrDefault(sale.Id):0.00}"));
            }

            details.Add(new CrmInsightDetailRow(
                GroupsMetric,
                sale.SaleNumber,
                CustomerName(sale.CustomerId),
                sale.CustomerId is null
                    ? "Walk-in"
                    : loyaltyMembers.Contains(sale.CustomerId.Value) ? "Loyalty member"
                    : priorCustomerIds.Contains(sale.CustomerId.Value) ? "Repeat"
                    : "First-time",
                sale.OccurredAtUtc,
                decimal.Round(netBySale.GetValueOrDefault(sale.Id), 2),
                null,
                $"Sale total {sale.TotalAmount:0.00} · refunded " +
                $"{refundsBySale.GetValueOrDefault(sale.Id):0.00}"));
        }

        foreach (var customerId in customerIds)
        {
            var activity = customerSales.GetValueOrDefault(customerId)
                ?? new CustomerActivity(0, 0m, fromUtc);
            details.Add(new CrmInsightDetailRow(
                FirstTimeMetric,
                ShortReference(customerId),
                CustomerName(customerId),
                priorCustomerIds.Contains(customerId) ? "Repeat" : "First-time",
                activity.SalesInPeriod > 0 ? activity.LastPurchaseUtc : null,
                decimal.Round(activity.NetSales, 2),
                activity.SalesInPeriod,
                $"{activity.SalesInPeriod} purchase(s) in the period"));
        }

        foreach (var item in customerSales.OrderByDescending(pair => pair.Value.SalesInPeriod))
        {
            details.Add(new CrmInsightDetailRow(
                FrequencyMetric,
                ShortReference(item.Key),
                CustomerName(item.Key),
                FrequencyBucketLabel(item.Value.SalesInPeriod),
                item.Value.LastPurchaseUtc,
                decimal.Round(item.Value.NetSales, 2),
                item.Value.SalesInPeriod,
                $"Last purchase {Math.Max(0, (nowUtc - item.Value.LastPurchaseUtc).Days)} day(s) ago"));
        }

        foreach (var item in customerSales
            .OrderByDescending(pair => (nowUtc - pair.Value.LastPurchaseUtc).Days))
        {
            var days = Math.Max(0, (nowUtc - item.Value.LastPurchaseUtc).Days);
            details.Add(new CrmInsightDetailRow(
                RecencyMetric,
                ShortReference(item.Key),
                CustomerName(item.Key),
                RecencyBucketLabel(days),
                item.Value.LastPurchaseUtc,
                decimal.Round(item.Value.NetSales, 2),
                item.Value.SalesInPeriod,
                $"Last purchase {days} day(s) ago · {item.Value.SalesInPeriod} purchase(s) in the period"));
        }

        foreach (var item in loyalty)
        {
            var reference = item.Reference.Length == 0
                ? ShortReference(item.Id)
                : item.Reference;
            var row = new CrmInsightDetailRow(
                LoyaltyMetric,
                reference,
                CustomerName(item.CustomerId),
                item.Type.ToString(),
                item.OccurredAtUtc,
                null,
                item.Points,
                $"{item.Source} · {item.Reason ?? "no reason recorded"}");

            // The loyalty graph only plots earned and redeemed points, so its records do too;
            // manual adjustments stay out of both rather than appearing in only one of them.
            if (item.Type == LoyaltyTransactionType.Earned)
            {
                details.Add(row);
                details.Add(row with { Metric = PointsEarnedMetric, Quantity = Math.Abs(item.Points) });
            }
            else if (item.Type == LoyaltyTransactionType.Redeemed)
            {
                details.Add(row);
                details.Add(row with { Metric = PointsRedeemedMetric, Quantity = Math.Abs(item.Points) });
            }
        }

        foreach (var item in interactions)
        {
            var row = new CrmInsightDetailRow(
                InteractionsMetric,
                ShortReference(item.Id),
                CustomerName(item.CustomerId),
                item.Status.ToString(),
                item.SubmittedAtUtc,
                null,
                null,
                $"{item.Type}: {item.Subject}");
            details.Add(row);
            if (item.Status != InteractionStatus.Resolved)
                details.Add(row with { Metric = OpenInteractionsMetric });
        }

        // ---- Graphs ----

        // 1. New customer profiles over time: one column per day, week or month.
        var profileBuckets = BuildBuckets(fromUtc, toUtcExclusive);
        charts.Add(new CrmChart(
            NewCustomersMetric,
            "New customer profiles over time",
            $"Profiles created per {BucketUnit(fromUtc, toUtcExclusive)} in the selected period",
            "New profiles",
            string.Empty,
            profileBuckets
                .Select(bucket => new CrmSeriesPoint(
                    bucket.Label,
                    newCustomers.Count(customer =>
                        customer.CreatedAtUtc >= bucket.Start &&
                        customer.CreatedAtUtc < bucket.EndExclusive),
                    0m))
                .ToList(),
            CrmChartKinds.Time,
            CrmValueFormats.Count));

        // 2. First-time versus repeat customers: two categories, measured in customers.
        var firstTimeCount = customerIds.Count(customerId => !priorCustomerIds.Contains(customerId));
        var repeatCount = customerIds.Length - firstTimeCount;
        charts.Add(new CrmChart(
            FirstTimeMetric,
            "First-time versus repeat customers",
            "Customers who bought in the period, by purchase history",
            "Customers",
            string.Empty,
            [
                new CrmSeriesPoint(
                    "First-time", firstTimeCount, 0m, string.Empty,
                    $"Net sales {Money(customerSales
                        .Where(item => !priorCustomerIds.Contains(item.Key))
                        .Sum(item => item.Value.NetSales))}"),
                new CrmSeriesPoint(
                    "Repeat", repeatCount, 0m, string.Empty,
                    $"Net sales {Money(customerSales
                        .Where(item => priorCustomerIds.Contains(item.Key))
                        .Sum(item => item.Value.NetSales))}")
            ],
            CrmChartKinds.Bars,
            CrmValueFormats.Count));

        // 3. Purchase frequency: four purchase-count groups as one horizontal distribution.
        var frequencyBuckets = new (string Label, Func<int, bool> Match)[]
        {
            ("1 purchase", count => count == 1),
            ("2–3 purchases", count => count is >= 2 and <= 3),
            ("4–5 purchases", count => count is >= 4 and <= 5),
            ("6+ purchases", count => count >= 6)
        };
        charts.Add(new CrmChart(
            FrequencyMetric,
            "Purchase frequency",
            "Customers by number of purchases in the period",
            "Customers",
            string.Empty,
            frequencyBuckets.Select(bucket => new CrmSeriesPoint(
                bucket.Label,
                customerSales.Count(item => bucket.Match(item.Value.SalesInPeriod)),
                0m,
                "Purchase frequency")).ToList(),
            CrmChartKinds.Distribution,
            CrmValueFormats.Count));

        // 4. Recency: a separate distribution, never paired with the frequency buckets.
        var recencyBuckets = new (string Label, Func<int, bool> Match)[]
        {
            ("Last 30 days", days => days <= 30),
            ("31–60 days", days => days is > 30 and <= 60),
            ("61–90 days", days => days is > 60 and <= 90),
            ("Over 90 days", days => days > 90)
        };
        charts.Add(new CrmChart(
            RecencyMetric,
            "Days since last purchase",
            "Customers by days since their last purchase",
            "Customers",
            string.Empty,
            recencyBuckets.Select(bucket => new CrmSeriesPoint(
                bucket.Label,
                customerSales.Count(item => bucket.Match(
                    Math.Max(0, (nowUtc - item.Value.LastPurchaseUtc).Days))),
                0m,
                "Days since last purchase")).ToList(),
            CrmChartKinds.Distribution,
            CrmValueFormats.Count));

        // 4. Net sales by customer group, with the number of sales behind each bar.
        var groups = new (string Label, Func<SaleFacts, bool> Match)[]
        {
            ("Walk-in", sale => sale.CustomerId is null),
            ("First-time", sale => sale.CustomerId is Guid id && !priorCustomerIds.Contains(id)),
            ("Repeat", sale => sale.CustomerId is Guid id && priorCustomerIds.Contains(id)),
            ("Loyalty member", sale => sale.CustomerId is Guid id && loyaltyMembers.Contains(id))
        };
        charts.Add(new CrmChart(
            GroupsMetric,
            "Sales by customer group",
            "Net sales per group (a sale total less its recorded refunds)",
            "Net sales",
            string.Empty,
            groups.Select(group =>
            {
                var groupSales = countedSales.Where(group.Match).ToList();
                return new CrmSeriesPoint(
                    group.Label,
                    decimal.Round(groupSales.Sum(sale => netBySale.GetValueOrDefault(sale.Id)), 2),
                    0m,
                    string.Empty,
                    $"{groupSales.Count} sale(s)");
            }).ToList(),
            CrmChartKinds.Bars,
            CrmValueFormats.Money));

        // 5. Loyalty points earned and redeemed, one pair of columns per day, week or month.
        var pointsEarned = loyalty.Where(item => item.Type == LoyaltyTransactionType.Earned)
            .Sum(item => item.Points);
        var pointsRedeemed = -loyalty.Where(item => item.Type == LoyaltyTransactionType.Redeemed)
            .Sum(item => item.Points);
        charts.Add(new CrmChart(
            LoyaltyMetric,
            "Loyalty points earned and redeemed",
            "Points movement in the period; manual adjustments excluded",
            "Points earned",
            "Points redeemed",
            BuildBuckets(fromUtc, toUtcExclusive)
                .Select(bucket => new CrmSeriesPoint(
                    bucket.Label,
                    loyalty.Where(item => item.Type == LoyaltyTransactionType.Earned &&
                            item.OccurredAtUtc >= bucket.Start &&
                            item.OccurredAtUtc < bucket.EndExclusive)
                        .Sum(item => item.Points),
                    Math.Abs(loyalty.Where(item => item.Type == LoyaltyTransactionType.Redeemed &&
                            item.OccurredAtUtc >= bucket.Start &&
                            item.OccurredAtUtc < bucket.EndExclusive)
                        .Sum(item => item.Points))))
                .ToList(),
            CrmChartKinds.Time,
            CrmValueFormats.Points));

        // 6. Customer interactions by type, as a horizontal volume distribution with the
        // resolved and open counts written beside each bar.
        charts.Add(new CrmChart(
            InteractionsMetric,
            "Customer inquiries, complaints and feedback",
            "Volume by type, with open and resolved counts",
            "Volume",
            "Resolved",
            new[] { InteractionType.Inquiry, InteractionType.Complaint, InteractionType.Feedback }
                .Select(type =>
                {
                    var typeRows = interactions.Where(item => item.Type == type).ToList();
                    var resolved = typeRows.Count(item => item.Status == InteractionStatus.Resolved);
                    return new CrmSeriesPoint(
                        type.ToString(),
                        typeRows.Count,
                        resolved,
                        "Volume by type",
                        $"{typeRows.Count - resolved} open · {resolved} resolved");
                }).ToList(),
            CrmChartKinds.Distribution,
            CrmValueFormats.Count));

        // ---- KPI cards ----

        var identifiedNetSales = customerSales.Sum(item => item.Value.NetSales);
        var activeCustomers = customerSales.Count;
        var averageSpend = activeCustomers == 0
            ? 0m
            : decimal.Round(identifiedNetSales / activeCustomers, 2);
        var openInteractions = interactions.Count(item => item.Status != InteractionStatus.Resolved);

        var kpis = new List<CrmKpiRow>
        {
            new(NewCustomersMetric, "New customers", newCustomers.Count.ToString(),
                "Customer profiles created in the selected period."),
            new(ActiveCustomersMetric, "Active customers", activeCustomers.ToString(),
                "Identified customers with at least one non-voided sale in the period."),
            new(SalesMetric, "Net customer sales", Money(identifiedNetSales),
                "Identified customers only: non-voided sales less recorded refunds. " +
                "Walk-in sales are excluded."),
            new(AverageSpendMetric, "Average spend", Money(averageSpend),
                "Net sales from identified customers divided by active customers. " +
                "Walk-in sales are excluded."),
            new(RepeatCustomersMetric, "Repeat customers", repeatCount.ToString(),
                "Customers who had already bought before the period."),
            new(PointsEarnedMetric, "Points earned", pointsEarned.ToString(),
                "Points awarded to loyalty accounts in the period."),
            new(PointsRedeemedMetric, "Points redeemed", pointsRedeemed.ToString(),
                "Points spent on rewards in the period."),
            new(OpenInteractionsMetric, "Open interactions", openInteractions.ToString(),
                "Inquiries, complaints and feedback not yet resolved.")
        };

        return new CrmInsightsReport(
            fromUtc,
            toUtcExclusive,
            query.BranchId,
            kpis,
            charts,
            details.Take(6000).ToArray());
    }

    private static string ShortReference(Guid id) =>
        id.ToString("N")[..8].ToUpperInvariant();

    private static string Money(decimal value) =>
        value.ToString("N2", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>
    /// Even date buckets for the time-series graphs: days for a short range, weeks for up to four
    /// months, and months for anything longer. A 90-day range therefore shows 13 readable columns
    /// instead of a wall of 90 dates.
    /// </summary>
    private static IReadOnlyList<PeriodBucket> BuildBuckets(
        DateTime fromUtc,
        DateTime toUtcExclusive)
    {
        var buckets = new List<PeriodBucket>();
        var span = toUtcExclusive - fromUtc;
        if (span.TotalDays > 120)
        {
            for (var month = new DateTime(fromUtc.Year, fromUtc.Month, 1);
                 month < toUtcExclusive;
                 month = month.AddMonths(1))
            {
                var start = month < fromUtc ? fromUtc : month;
                var next = month.AddMonths(1);
                buckets.Add(new PeriodBucket(
                    month.ToString("MMM yyyy"),
                    start,
                    next < toUtcExclusive ? next : toUtcExclusive));
            }

            return buckets;
        }

        var step = span.TotalDays > 14 ? 7 : 1;
        for (var start = fromUtc; start < toUtcExclusive; start = start.AddDays(step))
        {
            var next = start.AddDays(step);
            buckets.Add(new PeriodBucket(
                start.ToString("d MMM"),
                start,
                next < toUtcExclusive ? next : toUtcExclusive));
        }

        return buckets;
    }

    private static string BucketUnit(DateTime fromUtc, DateTime toUtcExclusive)
    {
        var days = (toUtcExclusive - fromUtc).TotalDays;
        return days > 120 ? "month" : days > 14 ? "week" : "day";
    }

    private static string FrequencyBucketLabel(int purchases) => purchases switch
    {
        <= 1 => "1 purchase",
        <= 3 => "2–3 purchases",
        <= 5 => "4–5 purchases",
        _ => "6+ purchases"
    };

    private static string RecencyBucketLabel(int days) => days switch
    {
        <= 30 => "Last 30 days",
        <= 60 => "31–60 days",
        <= 90 => "61–90 days",
        _ => "Over 90 days"
    };

    private sealed record PeriodBucket(string Label, DateTime Start, DateTime EndExclusive);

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
