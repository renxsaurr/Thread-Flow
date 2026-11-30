using Microsoft.EntityFrameworkCore;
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
    decimal NetSales,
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

        var completed = sales.Where(sale => sale.Status is "Completed" or "Refunded" or "Discounted").ToList();
        var voids = sales.Where(sale => sale.Status == "Voided").ToList();
        var saleIds = sales.Select(sale => sale.Id).ToArray();

        var lineRows = await db.SaleLines.AsNoTracking()
            .Where(line => saleIds.Contains(line.SaleId))
            .Select(line => new { line.SaleId, line.Quantity })
            .ToListAsync(cancellationToken);
        var unitsSold = lineRows.Sum(line => line.Quantity);
        var unitsBySale = lineRows
            .GroupBy(line => line.SaleId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));

        var returnRows = await db.SaleReturns.AsNoTracking()
            .Where(item => item.BranchId == query.BranchId &&
                item.OccurredAtUtc >= fromUtc && item.OccurredAtUtc < toUtcExclusive)
            .Select(item => new
            {
                item.ReturnNumber,
                item.SaleId,
                item.OccurredAtUtc,
                item.RefundAmount,
                item.Reason
            })
            .ToListAsync(cancellationToken);
        var refundRows = returnRows.Select(item => new RefundRow(
            item.ReturnNumber,
            item.SaleId,
            item.OccurredAtUtc,
            item.RefundAmount,
            item.Reason)).ToList();

        var refundAmount = refundRows.Sum(item => item.RefundAmount);
        var grossSales = completed.Sum(sale => sale.TotalAmount);
        var discounts = completed.Sum(sale => sale.DiscountAmount);

        var days = new List<BranchPerformanceDay>();
        for (var day = fromUtc.Date; day < toUtcExclusive.Date.AddDays(1); day = day.AddDays(1))
        {
            var daySales = completed.Where(sale => sale.OccurredAtUtc.Date == day).ToList();
            var dayRefunds = refundRows.Where(item => item.OccurredAtUtc.Date == day)
                .Sum(item => item.RefundAmount);
            if (daySales.Count == 0 && dayRefunds == 0)
                continue;

            days.Add(new BranchPerformanceDay(
                day,
                daySales.Count,
                daySales.Sum(sale => unitsBySale.GetValueOrDefault(sale.Id)),
                daySales.Sum(sale => sale.TotalAmount),
                dayRefunds));
        }

        var details = BuildDetails(voids, days, unitsBySale, refundRows, sales);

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
            decimal.Round(grossSales - refundAmount, 2),
            completed.Count == 0 ? 0m : decimal.Round(grossSales / completed.Count, 2),
            days,
            details);
    }

    /// <summary>
    /// Detail rows are derived from the same in-range sets that produce the KPI values. Sales,
    /// units and net sales are daily rows; refunds and voids are the underlying records. Units
    /// include voided sale lines because the existing Units Sold KPI does too.
    /// </summary>
    private static IReadOnlyList<BranchManagerDetailRow> BuildDetails(
        IReadOnlyList<SaleRow> voids,
        IReadOnlyList<BranchPerformanceDay> days,
        IReadOnlyDictionary<Guid, int> unitsBySale,
        IReadOnlyList<RefundRow> refundRows,
        IReadOnlyList<SaleRow> allSales)
    {
        var details = new List<BranchManagerDetailRow>();

        foreach (var day in days)
        {
            // BranchPerformanceDay.NetSales carries the completed-sale total; the report's net
            // figure is that total less refunds. Keep both detail tables tied to those definitions.
            var gross = day.NetSales;
            var net = gross - day.Refunds;
            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.Sales,
                "Daily",
                "Completed sale days",
                string.Empty,
                day.DateUtc,
                gross,
                null,
                day.SaleCount,
                null,
                "Sale count by day"));

            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.NetSales,
                "Daily",
                "Completed sale days",
                string.Empty,
                day.DateUtc,
                net,
                gross,
                null,
                null,
                "Gross sales less refunds recorded that day"));
        }

        // The summary counts lines from every sale in the range, including voids. Grouping the
        // same sale set keeps the table total equal to the Units Sold card.
        var unitDays = allSales
            .GroupBy(sale => sale.OccurredAtUtc.Date)
            .Select(group => new
            {
                Date = group.Key,
                Units = group.Sum(sale => unitsBySale.GetValueOrDefault(sale.Id))
            })
            .Where(item => item.Units > 0)
            .OrderBy(item => item.Date);
        foreach (var item in unitDays)
        {
            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.Units,
                "Daily",
                "Sale lines in range",
                string.Empty,
                item.Date,
                null,
                null,
                item.Units,
                null,
                "All sale lines, including voided sales"));
        }

        var saleNumbers = allSales.ToDictionary(sale => sale.Id, sale => sale.SaleNumber);
        foreach (var item in refundRows)
        {
            details.Add(new BranchManagerDetailRow(
                BranchManagerMetricKeys.Refunds,
                item.ReturnNumber,
                saleNumbers.GetValueOrDefault(item.SaleId, "Sale"),
                "Refund",
                item.OccurredAtUtc,
                item.RefundAmount,
                null,
                null,
                null,
                item.Reason));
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
                null,
                null,
                null,
                sale.VoidReason ?? "Void reason not recorded"));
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
        string ReturnNumber,
        Guid SaleId,
        DateTime OccurredAtUtc,
        decimal RefundAmount,
        string Reason);
}
