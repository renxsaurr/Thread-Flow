using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record CompanyOverviewQuery(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtcExclusive,
    string? Metric = null);

/// <summary>
/// One underlying record behind a company overview KPI. A single row shape keeps every detail
/// table on the same grid chrome; each metric fills only the columns it defines.
/// </summary>
public sealed record CompanyOverviewRow(
    Guid BranchId,
    string Branch,
    string Reference,
    string SaleNumber,
    string OrderNumber,
    string Supplier,
    string Action,
    string Requester,
    string Reason,
    string Status,
    DateTime? OccurredAtUtc,
    decimal? Gross,
    decimal? Discount,
    decimal? Refund,
    decimal? Net,
    decimal? Amount,
    int? Quantity);

public sealed record CompanyOverviewReport(
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    string? Metric,
    decimal NetSales,
    int CompletedSales,
    int PendingOrderApprovals,
    int PendingSaleChanges,
    IReadOnlyList<CompanyOverviewRow> Details);

/// <summary>Stable metric keys shared by the overview API and its WinForms page.</summary>
public static class CompanyOverviewMetricKeys
{
    public const string NetSales = "netSales";
    public const string CompletedSales = "completedSales";
    public const string OrderApprovals = "orderApprovals";
    public const string SaleChanges = "saleChanges";

    public static bool IsMetric(string? metric) => metric is
        NetSales or CompletedSales or OrderApprovals or SaleChanges;
}

/// <summary>
/// The four company-wide KPIs and the records behind each one. Net sales and the completed-sale
/// count come from <see cref="CompanyPerformanceService"/> (the same per-branch reports the
/// Business performance page uses), and the waiting numbers come from
/// <see cref="CompanyApprovalSummaryService"/>, so the overview can never disagree with those
/// pages. Detail rows are read from the same sets that produce the KPIs.
/// </summary>
public sealed class CompanyOverviewService(
    TenantDbContext db,
    CompanyPerformanceService companyPerformance,
    CompanyApprovalSummaryService approvalSummary,
    OperationalRequestService operationalRequests,
    SaleApprovalService saleApprovals)
{
    private static readonly string[] CompletedStatuses = ["Completed", "Refunded", "Discounted"];

    public async Task<CompanyOverviewReport> ExecuteAsync(
        CompanyOverviewQuery query,
        CancellationToken cancellationToken = default)
    {
        var fromUtc = query.FromUtc.UtcDateTime;
        var toUtcExclusive = query.ToUtcExclusive.UtcDateTime;
        if (fromUtc >= toUtcExclusive)
            throw new ArgumentException("The start date must be earlier than the end date.");

        var metric = string.IsNullOrWhiteSpace(query.Metric) ? null : query.Metric.Trim();
        if (metric is not null && !CompanyOverviewMetricKeys.IsMetric(metric))
            throw new ArgumentException("Unknown overview metric.");

        var performance = await companyPerformance.ExecuteAsync(
            new CompanyPerformanceQuery(query.FromUtc, query.ToUtcExclusive),
            cancellationToken);
        var counts = await approvalSummary.ExecuteAsync(null, cancellationToken);

        IReadOnlyList<CompanyOverviewRow> details = metric switch
        {
            CompanyOverviewMetricKeys.NetSales =>
                await BuildNetSalesRowsAsync(fromUtc, toUtcExclusive, cancellationToken),
            CompanyOverviewMetricKeys.CompletedSales =>
                await BuildCompletedSaleRowsAsync(fromUtc, toUtcExclusive, cancellationToken),
            CompanyOverviewMetricKeys.OrderApprovals =>
                await BuildOrderApprovalRowsAsync(cancellationToken),
            CompanyOverviewMetricKeys.SaleChanges =>
                await BuildSaleChangeRowsAsync(cancellationToken),
            _ => []
        };

        return new CompanyOverviewReport(
            fromUtc,
            toUtcExclusive,
            metric,
            performance.NetSales,
            performance.SaleCount,
            counts.PendingOperational,
            counts.PendingSaleChanges,
            details);
    }

    /// <summary>
    /// One row per sale that contributes to the 30-day net-sales figure: completed sales in the
    /// window plus any in-window refund on an older sale. Gross is the pre-discount value, discount
    /// is what the sale gave away, refund is what came back, and net is the post-discount total
    /// less the refund — so the rows add up to the KPI exactly.
    /// </summary>
    private async Task<IReadOnlyList<CompanyOverviewRow>> BuildNetSalesRowsAsync(
        DateTime fromUtc,
        DateTime toUtcExclusive,
        CancellationToken cancellationToken)
    {
        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);

        var sales = await db.Sales.AsNoTracking()
            .Where(sale => sale.OccurredAtUtc >= fromUtc && sale.OccurredAtUtc < toUtcExclusive &&
                CompletedStatuses.Contains(sale.Status))
            .Select(sale => new
            {
                sale.Id,
                sale.SaleNumber,
                sale.BranchId,
                sale.OccurredAtUtc,
                sale.Status,
                sale.TotalAmount,
                sale.DiscountAmount
            })
            .ToListAsync(cancellationToken);

        var returns = await db.SaleReturns.AsNoTracking()
            .Where(item => item.OccurredAtUtc >= fromUtc && item.OccurredAtUtc < toUtcExclusive)
            .Select(item => new { item.SaleId, item.RefundAmount })
            .ToListAsync(cancellationToken);
        var refundsBySale = returns
            .GroupBy(item => item.SaleId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.RefundAmount));

        var knownIds = sales.Select(sale => sale.Id).ToHashSet();
        var missingIds = refundsBySale.Keys.Where(id => !knownIds.Contains(id)).ToArray();

        var rows = new List<CompanyOverviewRow>();
        foreach (var sale in sales)
        {
            var refund = decimal.Round(refundsBySale.GetValueOrDefault(sale.Id), 2);
            var net = decimal.Round(sale.TotalAmount - refund, 2);
            rows.Add(new CompanyOverviewRow(
                sale.BranchId,
                branchNames.GetValueOrDefault(sale.BranchId, "Branch"),
                sale.SaleNumber,
                sale.SaleNumber,
                string.Empty,
                string.Empty,
                "Sale",
                string.Empty,
                string.Empty,
                sale.Status,
                sale.OccurredAtUtc,
                decimal.Round(sale.TotalAmount + sale.DiscountAmount, 2),
                decimal.Round(sale.DiscountAmount, 2),
                refund,
                net,
                null,
                null));
        }

        // A refund recorded in this window against a sale outside it still reduces net sales. It
        // keeps its own row so the table never hides money that moved, but its gross and discount
        // stay at zero because that revenue belongs to another period.
        if (missingIds.Length > 0)
        {
            var refundOnlySales = await db.Sales.AsNoTracking()
                .Where(sale => missingIds.Contains(sale.Id))
                .Select(sale => new
                {
                    sale.Id,
                    sale.SaleNumber,
                    sale.BranchId,
                    sale.OccurredAtUtc,
                    sale.Status
                })
                .ToListAsync(cancellationToken);
            foreach (var sale in refundOnlySales)
            {
                var refund = decimal.Round(refundsBySale.GetValueOrDefault(sale.Id), 2);
                rows.Add(new CompanyOverviewRow(
                    sale.BranchId,
                    branchNames.GetValueOrDefault(sale.BranchId, "Branch"),
                    sale.SaleNumber,
                    sale.SaleNumber,
                    string.Empty,
                    string.Empty,
                    "Refund on earlier sale",
                    string.Empty,
                    string.Empty,
                    sale.Status,
                    sale.OccurredAtUtc,
                    0m,
                    0m,
                    refund,
                    decimal.Round(-refund, 2),
                    null,
                    null));
            }
        }

        return rows
            .OrderByDescending(row => row.OccurredAtUtc)
            .ThenBy(row => row.Branch)
            .ThenBy(row => row.Reference)
            .ToArray();
    }

    private async Task<IReadOnlyList<CompanyOverviewRow>> BuildCompletedSaleRowsAsync(
        DateTime fromUtc,
        DateTime toUtcExclusive,
        CancellationToken cancellationToken)
    {
        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);
        var sales = await db.Sales.AsNoTracking()
            .Where(sale => sale.OccurredAtUtc >= fromUtc && sale.OccurredAtUtc < toUtcExclusive &&
                CompletedStatuses.Contains(sale.Status))
            .Select(sale => new
            {
                sale.SaleNumber,
                sale.BranchId,
                sale.OccurredAtUtc,
                sale.Status,
                sale.TotalAmount
            })
            .OrderByDescending(sale => sale.OccurredAtUtc)
            .ToListAsync(cancellationToken);

        return sales.Select(sale => new CompanyOverviewRow(
                sale.BranchId,
                branchNames.GetValueOrDefault(sale.BranchId, "Branch"),
                sale.SaleNumber,
                sale.SaleNumber,
                string.Empty,
                string.Empty,
                "Sale",
                string.Empty,
                string.Empty,
                sale.Status,
                sale.OccurredAtUtc,
                null,
                null,
                null,
                null,
                decimal.Round(sale.TotalAmount, 2),
                null))
            .ToArray();
    }

    private async Task<IReadOnlyList<CompanyOverviewRow>> BuildOrderApprovalRowsAsync(
        CancellationToken cancellationToken)
    {
        var requests = await operationalRequests.GetCompanyOrderApprovalsAsync(
            null, BranchOperationalRequest.PendingStatus, cancellationToken);
        return requests
            .Select(request => new CompanyOverviewRow(
                request.BranchId,
                request.BranchName,
                request.Number,
                string.Empty,
                request.OrderNumber,
                request.SupplierName,
                request.RequestType,
                request.RequestedBy,
                request.Reason,
                request.Status,
                request.RequestedAtUtc,
                null,
                null,
                null,
                null,
                decimal.Round(request.TotalCost, 2),
                null))
            .OrderBy(row => row.Branch)
            .ThenBy(row => row.OccurredAtUtc)
            .ToArray();
    }

    private async Task<IReadOnlyList<CompanyOverviewRow>> BuildSaleChangeRowsAsync(
        CancellationToken cancellationToken)
    {
        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);
        var requests = await saleApprovals.GetCompanyAsync(
            null, SaleApprovalRequest.PendingStatus, cancellationToken);
        return requests
            .Select(request => new CompanyOverviewRow(
                request.BranchId,
                branchNames.GetValueOrDefault(request.BranchId, "Branch"),
                request.Number,
                request.SaleNumber,
                string.Empty,
                string.Empty,
                request.RequestType,
                request.RequestedBy,
                request.Reason,
                request.Status,
                request.RequestedAtUtc,
                null,
                null,
                null,
                null,
                decimal.Round(request.RequestedAmount, 2),
                request.Quantity))
            .OrderBy(row => row.Branch)
            .ThenBy(row => row.OccurredAtUtc)
            .ToArray();
    }
}
