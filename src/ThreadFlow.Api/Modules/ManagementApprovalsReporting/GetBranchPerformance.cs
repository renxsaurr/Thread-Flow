using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record BranchPerformanceQuery(
    Guid BranchId,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtcExclusive);

public sealed record BranchPerformanceDay(
    DateTime DateUtc,
    int SaleCount,
    int UnitsSold,
    decimal GrossSales,
    decimal Discounts,
    decimal Refunds);

public sealed record BranchPerformanceReport(
    Guid BranchId,
    string BranchCode,
    string BranchName,
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    int SaleCount,
    int UnitsSold,
    decimal GrossSales,
    decimal Discounts,
    int VoidCount,
    decimal VoidValue,
    int RefundCount,
    decimal RefundAmount,
    decimal NetSales,
    decimal AverageSale,
    IReadOnlyList<BranchPerformanceDay> Daily,
    IReadOnlyList<BranchManagerDetailRow> Details);

/// <summary>
/// Sales metrics for exactly one branch. The branch id is supplied by the controller from the
/// manager's assignment, never from the request, so a manager cannot widen the query.
///
/// The same definitions feed the company report, so a company total is always the sum of its
/// branch rows. They follow what the sale and return records actually store:
/// <list type="bullet">
/// <item>Valid sales are the sales whose status is Completed, Refunded or Discounted. Voided sales
/// are excluded from every money and unit figure and reported on their own.</item>
/// <item>A sale stores the amount after every discount in <c>TotalAmount</c>, and the discount it
/// gave away (checkout, promotion, reward and approved post-sale) in <c>DiscountAmount</c>.
/// Gross sales are therefore <c>TotalAmount + DiscountAmount</c>: the value before discounts.
/// Adding them is safe because a post-sale discount lowers TotalAmount and raises DiscountAmount
/// by the same amount.</item>
/// <item>An approved post-sale discount also writes a SaleReturn for the money handed back. That
/// return is excluded from refunds, because the same money is already in <c>DiscountAmount</c>;
/// counting both would subtract it twice.</item>
/// <item>Refunds are the remaining SaleReturn rows dated inside the range, and they follow those
/// effective dates rather than the original sale's date.</item>
/// <item>Net sales are gross sales less discounts less refunds.</item>
/// <item>Units sold are the units on valid sales less the units returned inside the range.</item>
/// </list>
/// </summary>
public sealed class GetBranchPerformance(TenantDbContext db)
{
    public async Task<BranchPerformanceReport> ExecuteAsync(
        BranchPerformanceQuery query,
        CancellationToken cancellationToken = default)
    {
        var fromUtc = query.FromUtc.UtcDateTime;
        var toUtcExclusive = query.ToUtcExclusive.UtcDateTime;
        if (fromUtc >= toUtcExclusive)
            throw new ArgumentException("The start date must be earlier than the end date.");

        var branch = await db.Branches.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == query.BranchId, cancellationToken)
            ?? throw new ArgumentException("The branch does not exist.");

        var saleRows = await db.Sales.AsNoTracking()
            .Where(sale => sale.BranchId == query.BranchId &&
                sale.OccurredAtUtc >= fromUtc && sale.OccurredAtUtc < toUtcExclusive)
            .Select(sale => new
            {
                sale.Id,
                sale.SaleNumber,
                sale.OccurredAtUtc,
                sale.Status,
                sale.TotalAmount,
                sale.DiscountAmount,
                sale.VoidReason,
                sale.VoidedAtUtc
            })
            .ToListAsync(cancellationToken);
        var sales = saleRows.Select(sale => new SaleRow(
            sale.Id,
            sale.SaleNumber,
            sale.OccurredAtUtc,
            sale.Status,
            sale.TotalAmount,
            sale.DiscountAmount,
            sale.VoidReason,
            sale.VoidedAtUtc)).ToList();

        var completed = sales.Where(sale => IsValidSaleStatus(sale.Status)).ToList();
        var voids = sales.Where(sale => sale.Status == "Voided").ToList();
        var saleIds = sales.Select(sale => sale.Id).ToArray();

        var lineRows = await db.SaleLines.AsNoTracking()
            .Where(line => saleIds.Contains(line.SaleId))
            .Select(line => new { line.SaleId, line.Quantity })
            .ToListAsync(cancellationToken);
        var unitsBySale = lineRows
            .GroupBy(line => line.SaleId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));

        // Post-sale discount approvals record their money as a return. That amount is already part
        // of the sale's DiscountAmount, so those returns are never counted as refunds again.
        var approvedDiscountReturnIds = (await db.SaleApprovalRequests.AsNoTracking()
                .Where(request => request.RequestType == SaleApprovalRequest.DiscountType &&
                    request.Status == SaleApprovalRequest.ApprovedStatus &&
                    request.ResultSaleReturnId != null)
                .Select(request => request.ResultSaleReturnId)
                .ToListAsync(cancellationToken))
            .OfType<Guid>()
            .ToHashSet();

        var returnRows = await db.SaleReturns.AsNoTracking()
            .Where(item => item.BranchId == query.BranchId &&
                item.OccurredAtUtc >= fromUtc && item.OccurredAtUtc < toUtcExclusive)
            .Select(item => new
            {
                item.Id,
                item.ReturnNumber,
                item.SaleId,
                item.OccurredAtUtc,
                item.RefundAmount,
                item.Reason
            })
            .ToListAsync(cancellationToken);
        var returns = returnRows.Select(item => new RefundRow(
            item.Id,
            item.ReturnNumber,
            item.SaleId,
            item.OccurredAtUtc,
            item.RefundAmount,
            item.Reason)).ToList();
        var refundRows = returns
            .Where(item => !approvedDiscountReturnIds.Contains(item.Id))
            .ToList();

        var returnIds = returns.Select(item => item.Id).ToArray();
        var returnLineRows = returnIds.Length == 0
            ? []
            : await db.SaleReturnLines.AsNoTracking()
                .Where(line => returnIds.Contains(line.SaleReturnId))
                .Select(line => new { line.SaleReturnId, line.Quantity })
                .ToListAsync(cancellationToken);
        var returnedUnitsByReturn = returnLineRows
            .GroupBy(line => line.SaleReturnId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));
        var refundedUnits = refundRows.Sum(item => returnedUnitsByReturn.GetValueOrDefault(item.Id));

        var unitsSold = Math.Max(
            0,
            completed.Sum(sale => unitsBySale.GetValueOrDefault(sale.Id)) - refundedUnits);
        var refundAmount = refundRows.Sum(item => item.RefundAmount);
        var grossSales = completed.Sum(sale => sale.TotalAmount + sale.DiscountAmount);
        var discounts = completed.Sum(sale => sale.DiscountAmount);
        var netSales = grossSales - discounts - refundAmount;

        // The day rows use the same definitions as the totals, so they always add up to the KPI.
        var refundUnitsByDay = refundRows
            .GroupBy(item => item.OccurredAtUtc.Date)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => returnedUnitsByReturn.GetValueOrDefault(item.Id)));

        var days = new List<BranchPerformanceDay>();
        for (var day = fromUtc.Date; day < toUtcExclusive.Date.AddDays(1); day = day.AddDays(1))
        {
            var daySales = completed.Where(sale => sale.OccurredAtUtc.Date == day).ToList();
            var dayRefunds = refundRows.Where(item => item.OccurredAtUtc.Date == day).ToList();
            var dayUnits = daySales.Sum(sale => unitsBySale.GetValueOrDefault(sale.Id)) -
                refundUnitsByDay.GetValueOrDefault(day);
            if (daySales.Count == 0 && dayRefunds.Count == 0)
                continue;

            days.Add(new BranchPerformanceDay(
                day,
                daySales.Count,
                dayUnits,
                daySales.Sum(sale => sale.TotalAmount + sale.DiscountAmount),
                daySales.Sum(sale => sale.DiscountAmount),
                dayRefunds.Sum(item => item.RefundAmount)));
        }

        var details = BuildDetails(branch.Id, voids, days, refundRows, returnedUnitsByReturn);

        return new BranchPerformanceReport(
            branch.Id,
            branch.Code,
            branch.Name,
            fromUtc,
            toUtcExclusive,
            completed.Count,
            unitsSold,
            decimal.Round(grossSales, 2),
            decimal.Round(discounts, 2),
            voids.Count,
            decimal.Round(voids.Sum(sale => sale.TotalAmount), 2),
            refundRows.Count,
            decimal.Round(refundAmount, 2),
            decimal.Round(netSales, 2),
            completed.Count == 0 ? 0m : decimal.Round(netSales / completed.Count, 2),
            days,
            details);
    }

    private static bool IsValidSaleStatus(string status) =>
        status is "Completed" or "Refunded" or "Discounted";

    /// <summary>
    /// Detail rows are derived from the same in-range sets that produce the KPI values. Sales and
    /// net sales are daily rows that use the report's definitions; units are daily rows that
    /// exclude voids and deduct returns; refunds and voids are the underlying records.
    /// </summary>
    private static IReadOnlyList<BranchManagerDetailRow> BuildDetails(
        Guid branchId,
        IReadOnlyList<SaleRow> voids,
        IReadOnlyList<BranchPerformanceDay> days,
        IReadOnlyList<RefundRow> refundRows,
        IReadOnlyDictionary<Guid, int> returnedUnitsByReturn)
    {
        var details = new List<BranchManagerDetailRow>();

        foreach (var day in days)
        {
            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.Sales,
                "Daily",
                "Valid sales",
                string.Empty,
                day.DateUtc,
                day.GrossSales,
                null,
                day.SaleCount,
                null,
                "Valid, non-voided sales valued before discounts and refunds",
                branchId));

            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.NetSales,
                "Daily",
                "Net sales",
                string.Empty,
                day.DateUtc,
                day.GrossSales - day.Discounts - day.Refunds,
                day.GrossSales,
                null,
                null,
                "Gross sales less discounts less refunds recorded that day",
                branchId));

            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.Units,
                "Daily",
                "Net units",
                string.Empty,
                day.DateUtc,
                null,
                null,
                day.UnitsSold,
                null,
                "Units on valid sales less units returned that day; voided sales excluded",
                branchId));
        }

        foreach (var item in refundRows)
        {
            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.Refunds,
                item.ReturnNumber,
                "Refund",
                "Refund",
                item.OccurredAtUtc,
                item.RefundAmount,
                null,
                returnedUnitsByReturn.GetValueOrDefault(item.Id),
                null,
                item.Reason,
                branchId));
        }

        foreach (var sale in voids)
        {
            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.Voids,
                sale.SaleNumber,
                "Voided sale",
                "Voided",
                sale.OccurredAtUtc,
                sale.TotalAmount,
                sale.TotalAmount + sale.DiscountAmount,
                null,
                null,
                sale.VoidReason ?? "Void reason not recorded",
                branchId));
        }

        return details
            .OrderBy(row => row.Metric)
            .ThenBy(row => row.OccurredAtUtc)
            .ThenBy(row => row.Reference)
            .ToArray();
    }

    private sealed record SaleRow(
        Guid Id,
        string SaleNumber,
        DateTime OccurredAtUtc,
        string Status,
        decimal TotalAmount,
        decimal DiscountAmount,
        string? VoidReason,
        DateTime? VoidedAtUtc);

    private sealed record RefundRow(
        Guid Id,
        string ReturnNumber,
        Guid SaleId,
        DateTime OccurredAtUtc,
        decimal RefundAmount,
        string Reason);
}
