using Microsoft.EntityFrameworkCore;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record CompanyPerformanceQuery(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtcExclusive,
    Guid? BranchId = null);

public sealed record CompanyPerformanceBranchRow(
    Guid BranchId,
    string BranchCode,
    string BranchName,
    int SaleCount,
    int UnitsSold,
    decimal GrossSales,
    decimal Discounts,
    int VoidCount,
    decimal VoidValue,
    int RefundCount,
    decimal RefundAmount,
    decimal NetSales,
    decimal AverageSale);

public sealed record CompanyPerformanceReport(
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    Guid? BranchId,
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
    IReadOnlyList<CompanyPerformanceBranchRow> Branches,
    IReadOnlyList<BranchManagerDetailRow> Details);

/// <summary>
/// Company-wide sales performance. Each branch is measured by the same query the Branch Manager
/// dashboard uses, then the branch figures are summed, so a company total always equals the sum of
/// the branch reports. Gross sales are the value of valid (completed, refunded, discounted) sales
/// before discounts; discounts count once, refunds come from the return records excluding the
/// returns that approved post-sale discounts already write, and net sales are gross less discounts
/// less refunds. Voided sales are reported separately and never inflate gross, net or units.
/// </summary>
public sealed class CompanyPerformanceService(
    TenantDbContext db,
    GetBranchPerformance branchPerformance)
{
    public async Task<CompanyPerformanceReport> ExecuteAsync(
        CompanyPerformanceQuery query,
        CancellationToken cancellationToken = default)
    {
        var fromUtc = query.FromUtc.UtcDateTime;
        var toUtcExclusive = query.ToUtcExclusive.UtcDateTime;
        if (fromUtc >= toUtcExclusive)
            throw new ArgumentException("The start date must be earlier than the end date.");

        var branchQuery = db.Branches.AsNoTracking().AsQueryable();
        if (query.BranchId is Guid selectedBranch)
        {
            branchQuery = branchQuery.Where(branch => branch.Id == selectedBranch);
        }

        var branches = await branchQuery
            .OrderBy(branch => branch.Name)
            .Select(branch => new { branch.Id, branch.Code, branch.Name })
            .ToListAsync(cancellationToken);
        if (query.BranchId is Guid requestedBranch && branches.Count == 0)
            throw new ArgumentException("The selected branch does not exist.");

        var rows = new List<CompanyPerformanceBranchRow>();
        var details = new List<BranchManagerDetailRow>();
        foreach (var branch in branches)
        {
            var report = await branchPerformance.ExecuteAsync(
                new BranchPerformanceQuery(branch.Id, query.FromUtc, query.ToUtcExclusive),
                cancellationToken);
            rows.Add(new CompanyPerformanceBranchRow(
                branch.Id,
                branch.Code,
                branch.Name,
                report.SaleCount,
                report.UnitsSold,
                report.GrossSales,
                report.Discounts,
                report.VoidCount,
                report.VoidValue,
                report.RefundCount,
                report.RefundAmount,
                report.NetSales,
                report.AverageSale));
            // Company detail rows name their branch and keep its id, so a row can always be
            // traced to the store that produced it even when the report mixes every branch.
            details.AddRange(report.Details.Select(row => row with
            {
                Detail = string.IsNullOrWhiteSpace(row.Detail)
                    ? branch.Name
                    : $"{branch.Name} · {row.Detail}"
            }));
        }

        var saleCount = rows.Sum(row => row.SaleCount);
        var unitsSold = rows.Sum(row => row.UnitsSold);
        var grossSales = rows.Sum(row => row.GrossSales);
        var discounts = rows.Sum(row => row.Discounts);
        var voidCount = rows.Sum(row => row.VoidCount);
        var voidValue = rows.Sum(row => row.VoidValue);
        var refundCount = rows.Sum(row => row.RefundCount);
        var refundAmount = rows.Sum(row => row.RefundAmount);
        var netSales = rows.Sum(row => row.NetSales);

        return new CompanyPerformanceReport(
            fromUtc,
            toUtcExclusive,
            query.BranchId,
            saleCount,
            unitsSold,
            decimal.Round(grossSales, 2),
            decimal.Round(discounts, 2),
            voidCount,
            decimal.Round(voidValue, 2),
            refundCount,
            decimal.Round(refundAmount, 2),
            decimal.Round(netSales, 2),
            saleCount == 0 ? 0m : decimal.Round(grossSales / saleCount, 2),
            rows,
            details
                .OrderBy(row => row.Metric)
                .ThenBy(row => row.OccurredAtUtc)
                .ThenBy(row => row.Reference)
                .ToArray());
    }
}
