using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// The Branch Manager workspace. Every endpoint resolves the manager's branch from their branch
/// assignment; a branch id in the request is never trusted, so a manager cannot read or decide
/// another branch's work.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.BranchManager)]
[RequireBranchTenantPlan]
[Route("api/branch-manager")]
public sealed class BranchManagerController(
    TenantDbContext db,
    TenantBranchAssignmentService branchAssignments,
    OperationalRequestService operationalRequests,
    SaleApprovalService saleApprovals,
    GetBranchPerformance branchPerformance,
    MasterDbContext masterDb,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpGet("context")]
    public async Task<ActionResult<BranchManagerContext>> GetContext(
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();

        return Ok(new BranchManagerContext(
            branch.Id,
            branch.Code,
            branch.Name,
            currentTenant.Code,
            await PendingOrderApprovalCountAsync(branch.Id, cancellationToken),
            await PendingSaleApprovalCountAsync(branch.Id, cancellationToken)));
    }

    [HttpGet("overview")]
    public async Task<ActionResult<BranchManagerOverview>> GetOverview(
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();

        var todayStart = DateTime.UtcNow.Date;
        var todayEnd = todayStart.AddDays(1);
        var monthStart = new DateTime(todayStart.Year, todayStart.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var todaySales = await db.Sales.AsNoTracking()
            .Where(sale => sale.BranchId == branch.Id &&
                sale.OccurredAtUtc >= todayStart && sale.OccurredAtUtc < todayEnd &&
                (sale.Status == "Completed" || sale.Status == "Refunded" || sale.Status == "Discounted"))
            .Select(sale => sale.TotalAmount)
            .ToListAsync(cancellationToken);
        var monthSales = await db.Sales.AsNoTracking()
            .Where(sale => sale.BranchId == branch.Id &&
                sale.OccurredAtUtc >= monthStart && sale.OccurredAtUtc < todayEnd &&
                (sale.Status == "Completed" || sale.Status == "Refunded" || sale.Status == "Discounted"))
            .Select(sale => sale.TotalAmount)
            .ToListAsync(cancellationToken);

        var lowStock = await db.BranchProductStocks.AsNoTracking()
            .CountAsync(stock => stock.BranchId == branch.Id &&
                stock.ReorderLevel > 0 && stock.QuantityOnHand <= stock.ReorderLevel,
                cancellationToken);

        return Ok(new BranchManagerOverview(
            branch.Id,
            branch.Name,
            todaySales.Count,
            decimal.Round(todaySales.Sum(), 2),
            monthSales.Count,
            decimal.Round(monthSales.Sum(), 2),
            await PendingOrderApprovalCountAsync(branch.Id, cancellationToken),
            await PendingSaleApprovalCountAsync(branch.Id, cancellationToken),
            lowStock,
            await OpenShiftCountAsync(branch.Id, cancellationToken)));
    }

    /// <summary>
    /// Rows behind one overview KPI. The metric key only chooses a query shape; the branch always
    /// comes from the signed-in manager's assignment, never from the request.
    /// </summary>
    [HttpGet("overview-details")]
    public async Task<ActionResult<IReadOnlyList<BranchManagerDetailRow>>> GetOverviewDetails(
        [FromQuery] string? metric,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        if (!BranchManagerMetricKeys.IsOverviewMetric(metric))
            return BadRequest(new { error = "Unknown overview metric." });

        var (todayStart, todayEnd) = TodayWindow();
        var monthStart = new DateTime(todayStart.Year, todayStart.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var rows = metric switch
        {
            BranchManagerMetricKeys.TodaySales =>
                await SaleRowsAsync(branch.Id, metric!, todayStart, todayEnd, cancellationToken),
            BranchManagerMetricKeys.TodayReceipts =>
                await SaleRowsAsync(branch.Id, metric!, todayStart, todayEnd, cancellationToken),
            BranchManagerMetricKeys.MonthToDate =>
                await SaleRowsAsync(branch.Id, metric!, monthStart, todayEnd, cancellationToken),
            BranchManagerMetricKeys.OrderApprovals =>
                await OrderApprovalRowsAsync(branch.Id, metric!, cancellationToken),
            BranchManagerMetricKeys.SaleApprovals =>
                await SaleApprovalRowsAsync(branch.Id, metric!, cancellationToken),
            BranchManagerMetricKeys.LowStock =>
                await LowStockRowsAsync(branch.Id, metric!, cancellationToken),
            _ => await OpenShiftRowsAsync(branch.Id, metric!, cancellationToken)
        };
        return Ok(rows);
    }

    [HttpGet("request-types")]
    public ActionResult<IReadOnlyList<OperationalRequestTypeInfo>> GetRequestTypes() =>
        Ok(OperationalRequestService.RequestTypes);

    [HttpGet("approval-types")]
    public ActionResult<IReadOnlyList<SaleApprovalTypeInfo>> GetApprovalTypes() =>
        Ok(SaleApprovalService.RequestTypes);

    [HttpGet("requests")]
    public async Task<ActionResult<IReadOnlyList<OperationalRequestRow>>> GetRequests(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        return Ok(await operationalRequests.GetAsync(branch.Id, status, cancellationToken));
    }

    [HttpGet("requests/{id:guid}")]
    public async Task<ActionResult<OperationalRequestDetail>> GetRequest(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        var detail = await operationalRequests.GetDetailAsync(id, branch.Id, cancellationToken);
        return detail is null ? NotFound(new { error = "Request not found for your branch." }) : Ok(detail);
    }

    [HttpPost("requests/{id:guid}/decision")]
    public async Task<ActionResult<OperationalRequestRow>> DecideRequest(
        Guid id,
        [FromBody] DecisionRequest request,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        try
        {
            var decided = await operationalRequests.DecideAsync(
                new DecideOperationalRequestCommand(
                    id, branch.Id, UserId(), request.Approve, request.Note),
                cancellationToken);
            return Ok(new
            {
                decided.Id,
                decided.Number,
                decided.Status,
                decided.DecidedAtUtc,
                decided.DecisionNote
            });
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    [HttpGet("order-approvals")]
    public async Task<ActionResult<IReadOnlyList<OrderApprovalRow>>> GetOrderApprovals(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        return Ok(await operationalRequests.GetOrderApprovalsAsync(branch.Id, status, cancellationToken));
    }

    [HttpGet("order-approvals/{id:guid}")]
    public async Task<ActionResult<OrderApprovalDetail>> GetOrderApproval(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        var detail = await operationalRequests.GetOrderApprovalDetailAsync(id, branch.Id, cancellationToken);
        return detail is null ? NotFound(new { error = "Request not found for your branch." }) : Ok(detail);
    }

    [HttpGet("sale-approvals")]
    public async Task<ActionResult<IReadOnlyList<SaleApprovalRow>>> GetSaleApprovals(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        return Ok(await saleApprovals.GetAsync(branch.Id, status, cancellationToken));
    }

    [HttpGet("sale-approvals/{id:guid}")]
    public async Task<ActionResult<SaleApprovalDetail>> GetSaleApproval(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        var detail = await saleApprovals.GetDetailAsync(id, branch.Id, cancellationToken);
        return detail is null ? NotFound(new { error = "Request not found for your branch." }) : Ok(detail);
    }

    [HttpPost("sale-approvals/{id:guid}/decision")]
    public async Task<ActionResult<SaleApprovalRow>> DecideSaleApproval(
        Guid id,
        [FromBody] DecisionRequest request,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        try
        {
            var decided = await saleApprovals.DecideAsync(
                new DecideSaleApprovalCommand(
                    id, branch.Id, UserId(), request.Approve, request.Note),
                cancellationToken);
            return Ok(new
            {
                decided.Id,
                decided.Number,
                decided.Status,
                decided.ResultSaleReturnId,
                decided.AppliedAtUtc
            });
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    [HttpGet("performance")]
    public async Task<ActionResult<BranchPerformanceReport>> GetPerformance(
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken)
    {
        var branch = await AssignedBranchAsync(cancellationToken);
        if (branch is null) return BranchNotAssigned();
        try
        {
            return Ok(await branchPerformance.ExecuteAsync(
                new BranchPerformanceQuery(branch.Id, fromUtc, toUtcExclusive),
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    private static (DateTime Start, DateTime End) TodayWindow()
    {
        var start = DateTime.UtcNow.Date;
        return (start, start.AddDays(1));
    }

    /// <summary>Sales behind the today's sales, today's receipts and month-to-date cards.</summary>
    private async Task<IReadOnlyList<BranchManagerDetailRow>> SaleRowsAsync(
        Guid branchId,
        string metric,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        CancellationToken cancellationToken)
    {
        var sales = await db.Sales.AsNoTracking()
            .Where(sale => sale.BranchId == branchId &&
                sale.OccurredAtUtc >= fromUtc && sale.OccurredAtUtc < toUtcExclusive &&
                (sale.Status == "Completed" || sale.Status == "Refunded" || sale.Status == "Discounted"))
            .OrderByDescending(sale => sale.OccurredAtUtc)
            .Select(sale => new
            {
                sale.SaleNumber,
                sale.OccurredAtUtc,
                sale.Status,
                sale.TotalAmount,
                sale.CashierUserId
            })
            .ToListAsync(cancellationToken);

        var cashierIds = sales.Where(sale => sale.CashierUserId.HasValue)
            .Select(sale => sale.CashierUserId!.Value)
            .Distinct()
            .ToArray();
        var cashierNames = cashierIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await StaffNamesAsync(cashierIds, cancellationToken);

        return sales.Select(sale => new BranchManagerDetailRow(
            metric,
            sale.SaleNumber,
            cashierNames.GetValueOrDefault(sale.CashierUserId ?? Guid.Empty, "Staff account"),
            sale.Status,
            sale.OccurredAtUtc,
            sale.TotalAmount,
            null,
            null,
            null,
            "Sale recorded at this branch")).ToArray();
    }

    private async Task<IReadOnlyList<BranchManagerDetailRow>> OrderApprovalRowsAsync(
        Guid branchId,
        string metric,
        CancellationToken cancellationToken)
    {
        var requests = await operationalRequests.GetOrderApprovalsAsync(
            branchId, BranchOperationalRequest.PendingStatus, cancellationToken);
        return requests.Select(request => new BranchManagerDetailRow(
            metric,
            request.Number,
            $"{request.SupplierName} · {request.OrderNumber}",
            request.Status,
            request.RequestedAtUtc,
            request.TotalCost,
            null,
            null,
            null,
            $"{request.RequestType} · requested by {request.RequestedBy}: {request.Reason}")).ToArray();
    }

    private async Task<IReadOnlyList<BranchManagerDetailRow>> SaleApprovalRowsAsync(
        Guid branchId,
        string metric,
        CancellationToken cancellationToken)
    {
        var requests = await saleApprovals.GetAsync(
            branchId, SaleApprovalRequest.PendingStatus, cancellationToken);
        return requests.Select(request => new BranchManagerDetailRow(
            metric,
            request.Number,
            request.SaleNumber,
            request.Status,
            request.RequestedAtUtc,
            request.RequestedAmount,
            null,
            null,
            null,
            $"{request.RequestType} · requested by {request.RequestedBy}: {request.Reason}")).ToArray();
    }

    /// <summary>Uses the overview's low-stock definition, including its active-product policy.</summary>
    private async Task<IReadOnlyList<BranchManagerDetailRow>> LowStockRowsAsync(
        Guid branchId,
        string metric,
        CancellationToken cancellationToken)
    {
        var rows = await (from stock in db.BranchProductStocks.AsNoTracking()
                          join product in db.Products.AsNoTracking() on stock.ProductId equals product.Id
                          where stock.BranchId == branchId &&
                              stock.ReorderLevel > 0 && stock.QuantityOnHand <= stock.ReorderLevel
                          orderby stock.QuantityOnHand, product.Name
                          select new
                          {
                              product.Sku,
                              product.Name,
                              stock.QuantityOnHand,
                              stock.ReorderLevel
                          }).ToListAsync(cancellationToken);

        return rows.Select(row => new BranchManagerDetailRow(
            metric,
            row.Sku,
            row.Name,
            "Low stock",
            null,
            null,
            null,
            row.QuantityOnHand,
            row.ReorderLevel,
            "At or below reorder level")).ToArray();
    }

    private async Task<IReadOnlyList<BranchManagerDetailRow>> OpenShiftRowsAsync(
        Guid branchId,
        string metric,
        CancellationToken cancellationToken)
    {
        var shifts = await db.CashierShifts.AsNoTracking()
            .Where(shift => shift.BranchId == branchId && shift.Status == "Open")
            .OrderBy(shift => shift.OpenedAtUtc)
            .Select(shift => new
            {
                shift.Id,
                shift.OpenedByUserId,
                shift.OpenedAtUtc,
                shift.OpeningCash,
                shift.Status
            })
            .ToListAsync(cancellationToken);

        var cashierIds = shifts.Select(shift => shift.OpenedByUserId).Distinct().ToArray();
        var cashierNames = cashierIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await StaffNamesAsync(cashierIds, cancellationToken);

        return shifts.Select(shift => new BranchManagerDetailRow(
            metric,
            shift.Id.ToString("N")[..8].ToUpperInvariant(),
            cashierNames.GetValueOrDefault(shift.OpenedByUserId, "Staff account"),
            shift.Status,
            shift.OpenedAtUtc,
            shift.OpeningCash,
            null,
            null,
            null,
            "Cashier shift is open")).ToArray();
    }

    private async Task<Dictionary<Guid, string>> StaffNamesAsync(
        Guid[] userIds,
        CancellationToken cancellationToken) =>
        await masterDb.Users.AsNoTracking()
            .Where(user => user.TenantId == currentTenant.TenantId && userIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.Email ?? user.UserName ?? "Staff account",
                cancellationToken);

    private async Task<Branch?> AssignedBranchAsync(CancellationToken cancellationToken)
    {
        var branchId = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
        if (branchId is not Guid id)
            return null;
        return await db.Branches.AsNoTracking()
            .SingleOrDefaultAsync(branch => branch.Id == id, cancellationToken);
    }

    private ObjectResult BranchNotAssigned() =>
        Conflict(new
        {
            error = "Your account has no branch assignment. Ask the Tenant Admin to assign you to a branch."
        });

    private Task<int> PendingOrderApprovalCountAsync(Guid branchId, CancellationToken cancellationToken) =>
        db.BranchOperationalRequests.AsNoTracking()
            .CountAsync(
                request => request.BranchId == branchId &&
                    request.Status == BranchOperationalRequest.PendingStatus &&
                    (request.RequestType == BranchOperationalRequest.PurchaseOrderApprovalType ||
                     request.RequestType == BranchOperationalRequest.MaterialOrderApprovalType),
                cancellationToken);

    private Task<int> PendingSaleApprovalCountAsync(Guid branchId, CancellationToken cancellationToken) =>
        db.SaleApprovalRequests.AsNoTracking()
            .CountAsync(
                request => request.BranchId == branchId &&
                    request.Status == SaleApprovalRequest.PendingStatus,
                cancellationToken);

    private Task<int> OpenShiftCountAsync(Guid branchId, CancellationToken cancellationToken) =>
        db.CashierShifts.AsNoTracking()
            .CountAsync(
                shift => shift.BranchId == branchId && shift.Status == "Open",
                cancellationToken);

    private Guid UserId() => Guid.TryParse(User.FindFirstValue("sub"), out var userId)
        ? userId
        : Guid.Empty;
}

public sealed record BranchManagerContext(
    Guid BranchId,
    string BranchCode,
    string BranchName,
    string TenantCode,
    int PendingOrderApprovals,
    int PendingSaleApprovals);

public sealed record BranchManagerOverview(
    Guid BranchId,
    string BranchName,
    int TodaySaleCount,
    decimal TodaySales,
    int MonthSaleCount,
    decimal MonthSales,
    int PendingOrderApprovals,
    int PendingSaleApprovals,
    int LowStockProducts,
    int OpenShifts);

public sealed record DecisionRequest(bool Approve, string? Note);
