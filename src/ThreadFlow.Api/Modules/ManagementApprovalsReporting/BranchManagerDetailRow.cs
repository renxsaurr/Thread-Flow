namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

/// <summary>
/// One row in a Branch Manager KPI detail table. A single shape lets every detail table reuse
/// the same grid styling while each KPI chooses the columns that describe its own definition.
/// The metric tag keeps performance rows from being mixed when a manager switches KPIs.
/// </summary>
public sealed record BranchManagerDetailRow(
    string Metric,
    string Reference,
    string Label,
    string Status,
    DateTime? OccurredAtUtc,
    decimal? Amount,
    decimal? SecondaryAmount,
    decimal? Quantity,
    decimal? ReorderLevel,
    string Detail,
    Guid? BranchId = null);

/// <summary>Stable metric keys shared by the API and the Branch Manager client.</summary>
public static class BranchManagerMetricKeys
{
    public const string TodaySales = "todaySales";
    public const string TodayReceipts = "todayReceipts";
    public const string MonthToDate = "monthToDate";
    public const string OrderApprovals = "orderApprovals";
    public const string SaleApprovals = "saleApprovals";
    public const string LowStock = "lowStock";
    public const string OpenShifts = "openShifts";

    public const string Sales = "sales";
    public const string Units = "units";
    public const string NetSales = "netSales";
    public const string Refunds = "refunds";
    public const string Voids = "voids";

    private static readonly HashSet<string> OverviewMetrics =
    [
        TodaySales,
        TodayReceipts,
        MonthToDate,
        OrderApprovals,
        SaleApprovals,
        LowStock,
        OpenShifts
    ];

    private static readonly HashSet<string> PerformanceMetrics =
    [
        Sales,
        Units,
        NetSales,
        Refunds,
        Voids
    ];

    public static bool IsOverviewMetric(string? metric) =>
        metric is not null && OverviewMetrics.Contains(metric);

    public static bool IsPerformanceMetric(string? metric) =>
        metric is not null && PerformanceMetrics.Contains(metric);
}
