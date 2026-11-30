using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;
using ThreadFlow.Api.Modules.Sales;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.data.Tenant;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

[ApiController]
[Authorize(Roles = ThreadFlowRoles.SalesClerk)]
[Route("api/sales")]
public sealed class SalesController(
    CreateSale createSale,
    GetSalesCatalog getSalesCatalog,
    LoyaltyService loyaltyService,
    TenantDbContext db,
    MasterDbContext masterDb,
    TenantBranchAssignmentService branchAssignments,
    SaleApprovalService saleApprovals,
    PromotionPricingService promotionPricing,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpPost("promotion-quote")]
    public async Task<ActionResult<IReadOnlyList<PromotionLineQuoteResponse>>> QuotePromotions(
        [FromBody] PromotionQuoteRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Lines is null)
            return BadRequest(new { error = "Add at least one product to quote promotions." });
        var branchId = request.BranchId;
        if (IsBranchEnabled())
        {
            var assignedBranchId = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
            if (assignedBranchId is null)
                return Conflict(new { error = "Your account needs an active branch assignment. Contact your Tenant Admin." });
            if (request.BranchId != assignedBranchId.Value)
                return Forbid();
            branchId = assignedBranchId.Value;
        }
        try
        {
            var lines = await promotionPricing.QuoteAsync(branchId, request.CustomerId,
                request.Lines.Select(line => (line.ProductId, line.Quantity)).ToArray(), cancellationToken);
            return Ok(lines.Select(line => new PromotionLineQuoteResponse(
                line.ProductId, line.Quantity, line.UnitPrice, line.PromotionId, line.PromotionName,
                line.DiscountType, line.DiscountValue, line.DiscountPerUnit, line.DiscountAmount,
                line.UnitPrice * line.Quantity - line.DiscountAmount)).ToArray());
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPost]
    public async Task<ActionResult<SaleResponse>> Create(
        [FromBody] CreateSaleRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Lines is null)
            return BadRequest(new { error = "A sale must contain at least one product." });

        if (request.Payments is null)
            return BadRequest(new { error = "A sale must contain at least one payment." });

        var branchId = request.BranchId;
        if (IsBranchEnabled())
        {
            var assignedBranchId = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
            if (assignedBranchId is null)
                return Conflict(new { error = "Your account needs an active branch assignment. Contact your Tenant Admin." });
            if (request.BranchId != assignedBranchId.Value)
                return Forbid();
            branchId = assignedBranchId.Value;
        }

        try
        {
            var sale = await createSale.ExecuteAsync(
                new CreateSaleCommand(
                    branchId,
                    request.CashierShiftId,
                    UserId(),
                    request.CustomerId,
                    request.RewardClaimIds ?? [],
                    request.RewardReservationId,
                    request.DiscountAmount,
                    request.DiscountReason ?? string.Empty,
                    request.Lines
                        .Select(line => new CreateSaleLineCommand(
                            line.ProductId,
                            line.Quantity))
                        .ToList(),
                    request.Payments
                        .Select(payment => new CreateSalePaymentCommand(
                            payment.Method,
                            payment.Amount))
                        .ToList()),
                cancellationToken);

            var earnedPoints = await db.LoyaltyTransactions.AsNoTracking()
                .Where(transaction => transaction.SaleId == sale.Id)
                .Select(transaction => (int?)transaction.Points)
                .FirstOrDefaultAsync(cancellationToken) ?? 0;
            var response = new SaleResponse(
                sale.Id,
                sale.SaleNumber,
                sale.BranchId,
                sale.CustomerId,
                sale.OccurredAtUtc,
                sale.Status,
                sale.DiscountAmount,
                sale.TotalAmount,
                earnedPoints,
                sale.RewardName,
                sale.RewardDiscountAmount,
                sale.PromotionDiscountAmount,
                sale.Lines
                    .Select(line => new SaleLineResponse(
                        line.ProductId,
                        line.Quantity,
                        line.UnitPrice,
                        line.LineTotal,
                        line.PromotionId,
                        line.PromotionName,
                        line.PromotionDiscountPerUnit,
                        line.PromotionDiscountAmount))
                    .ToList(),
                sale.Payments
                    .Select(payment => new SalePaymentResponse(
                        payment.Method,
                        payment.Amount,
                        payment.PaidAtUtc))
                    .ToList());

            return StatusCode(StatusCodes.Status201Created, response);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (DbUpdateException)
        {
            return Conflict(new
            {
                error = "The sale could not be saved because another request changed the same stock or reward. Review the sale and try again."
            });
        }
    }

    [HttpGet("shift")]
    public async Task<ActionResult<CashierShiftResponse>> GetShift(
        [FromQuery] Guid branchId, CancellationToken cancellationToken)
    {
        if (!await IsAllowedBranchAsync(branchId, cancellationToken)) return Forbid();
        var userId = UserId();
        var shift = await db.CashierShifts.AsNoTracking()
            .Where(item => item.BranchId == branchId && item.OpenedByUserId == userId && item.Status == "Open")
            .OrderByDescending(item => item.OpenedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (shift is null) return NoContent();
        var cashSales = await GetCashSalesAsync(shift.Id, cancellationToken);
        return Ok(new CashierShiftResponse(shift.Id, shift.BranchId, shift.OpenedAtUtc,
            shift.OpeningCash, cashSales, shift.Status));
    }

    [HttpGet("receipt-settings")]
    public async Task<ActionResult<SalesReceiptSettings>> GetReceiptSettings(CancellationToken cancellationToken)
    {
        var settings = await masterDb.TenantCompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(item => item.TenantId == currentTenant.TenantId, cancellationToken);
        return Ok(new SalesReceiptSettings(settings?.ReceiptHeader, settings?.ReceiptFooter));
    }

    [HttpGet("shifts")]
    public async Task<ActionResult<IReadOnlyList<CashierShiftHistoryItem>>> GetShifts(
        [FromQuery] Guid branchId, CancellationToken cancellationToken)
    {
        if (!await IsAllowedBranchAsync(branchId, cancellationToken)) return Forbid();

        var shifts = await db.CashierShifts.AsNoTracking()
            .Where(item => item.BranchId == branchId)
            .OrderByDescending(item => item.OpenedAtUtc)
            .Select(item => new
            {
                item.Id,
                item.OpenedByUserId,
                item.ClosedByUserId,
                item.OpenedAtUtc,
                item.ClosedAtUtc,
                item.OpeningCash,
                item.ClosingCash,
                item.Status
            })
            .ToListAsync(cancellationToken);

        var shiftIds = shifts.Select(item => item.Id).ToArray();
        var cashierIds = shifts.SelectMany(item => new[] { item.OpenedByUserId, item.ClosedByUserId })
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var cashierNames = cashierIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await masterDb.Users.AsNoTracking()
                .Where(user => user.TenantId == currentTenant.TenantId && cashierIds.Contains(user.Id))
                .ToDictionaryAsync(user => user.Id,
                    user => user.Email ?? user.UserName ?? "Staff account", cancellationToken);
        var cashSalesByShift = shiftIds.Length == 0
            ? new Dictionary<Guid, decimal>()
            : await (from payment in db.SalePayments.AsNoTracking()
                join sale in db.Sales.AsNoTracking() on payment.SaleId equals sale.Id
                where sale.CashierShiftId.HasValue && shiftIds.Contains(sale.CashierShiftId.Value) &&
                      (sale.Status == "Completed" || sale.Status == "Discounted") && payment.Method == PaymentMethod.Cash
                group payment by sale.CashierShiftId!.Value into paymentsByShift
                select new { ShiftId = paymentsByShift.Key, Amount = paymentsByShift.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.ShiftId, item => item.Amount, cancellationToken);

        return Ok(shifts.Select(shift =>
        {
            var cashSales = cashSalesByShift.GetValueOrDefault(shift.Id);
            var expectedCash = shift.OpeningCash + cashSales;
            var variance = shift.ClosingCash is decimal countedCash
                ? countedCash - expectedCash
                : (decimal?)null;
            return new CashierShiftHistoryItem(
                shift.Id,
                cashierNames.GetValueOrDefault(shift.OpenedByUserId, "Staff account"),
                shift.ClosedByUserId is Guid closedById
                    ? cashierNames.GetValueOrDefault(closedById, "Staff account")
                    : null,
                shift.OpenedAtUtc,
                shift.ClosedAtUtc,
                shift.OpeningCash,
                cashSales,
                expectedCash,
                shift.ClosingCash,
                variance,
                shift.Status);
        }).ToArray());
    }

    [HttpPost("shift/open")]
    public async Task<ActionResult<CashierShiftResponse>> OpenShift(
        [FromBody] OpenCashierShiftRequest request, CancellationToken cancellationToken)
    {
        if (!await IsAllowedBranchAsync(request.BranchId, cancellationToken)) return Forbid();
        if (request.OpeningCash < 0) return BadRequest(new { error = "Opening cash cannot be negative." });
        var userId = UserId();
        if (await db.CashierShifts.AnyAsync(item => item.BranchId == request.BranchId &&
                item.OpenedByUserId == userId && item.Status == "Open", cancellationToken))
            return Conflict(new { error = "You already have an open cashier shift at this branch." });

        var shift = new CashierShift
        {
            BranchId = request.BranchId,
            OpenedByUserId = userId,
            OpeningCash = decimal.Round(request.OpeningCash, 2)
        };
        db.CashierShifts.Add(shift);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new CashierShiftResponse(shift.Id, shift.BranchId, shift.OpenedAtUtc,
            shift.OpeningCash, 0m, shift.Status));
    }

    [HttpPost("shift/{id:guid}/close")]
    public async Task<ActionResult<CashierShiftResponse>> CloseShift(
        Guid id, [FromBody] CloseCashierShiftRequest request, CancellationToken cancellationToken)
    {
        if (request.CountedCash < 0) return BadRequest(new { error = "Counted cash cannot be negative." });
        var shift = await db.CashierShifts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (shift is null) return NotFound(new { error = "Cashier shift not found." });
        if (!await IsAllowedBranchAsync(shift.BranchId, cancellationToken)) return Forbid();
        if (shift.OpenedByUserId != UserId()) return Forbid();
        if (shift.Status != "Open") return Conflict(new { error = "This cashier shift is already closed." });

        var cashPayments = await GetCashSalesAsync(id, cancellationToken);
        shift.ClosingCash = decimal.Round(request.CountedCash, 2);
        shift.ClosedByUserId = UserId();
        shift.ClosedAtUtc = DateTime.UtcNow;
        shift.Status = "Closed";
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new CashierShiftResponse(shift.Id, shift.BranchId, shift.OpenedAtUtc,
            shift.OpeningCash, cashPayments, shift.Status));
    }

    [HttpGet("customers")]
    public async Task<ActionResult<IReadOnlyList<SalesCustomerOption>>> GetCustomers(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var query = db.Customers.AsNoTracking();
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(item => item.Name.Contains(term) ||
                (item.Phone != null && item.Phone.Contains(term)) ||
                (item.Email != null && item.Email.Contains(term)));
        }

        return Ok(await query.OrderBy(item => item.Name)
            .Select(item => new SalesCustomerOption(item.Id, item.Name, item.Phone, item.Email))
            .Take(string.IsNullOrEmpty(term) ? 200 : 50)
            .ToListAsync(cancellationToken));
    }

    /// <summary>
    /// The cashier's view of one customer: the live points balance and only the reward claims
    /// that have not been used yet. Tenant isolation comes from the tenant database itself.
    /// </summary>
    [HttpGet("customers/{id:guid}/loyalty")]
    public async Task<ActionResult<CashierLoyaltySummary>> GetCustomerLoyalty(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await loyaltyService.GetCashierSummaryAsync(id, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return NotFound(new { error = exception.Message });
        }
    }

    [HttpPost("customers/{id:guid}/reward-reservations")]
    public async Task<ActionResult<CashierLoyaltySummary>> ReserveCustomerRewards(
        Guid id,
        [FromBody] ReserveCustomerRewardsRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await loyaltyService.ReserveClaimsAsync(
                id, request.ClaimIds ?? [], request.ReservationId, UserId(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return Conflict(new { error = exception.Message });
        }
        catch (DbUpdateException)
        {
            return Conflict(new { error = "One or more rewards changed while they were being applied. Refresh the list and try again." });
        }
    }

    [HttpPost("reward-reservations/{reservationId:guid}/release")]
    public async Task<IActionResult> ReleaseCustomerRewards(
        Guid reservationId,
        CancellationToken cancellationToken)
    {
        await loyaltyService.ReleaseReservationAsync(reservationId, UserId(), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// The cashier's requests to void, refund or discount a completed sale. Raising one changes
    /// nothing about the sale; it waits for the branch's manager.
    /// </summary>
    [HttpGet("approval-types")]
    public ActionResult<IReadOnlyList<SaleApprovalTypeInfo>> GetApprovalTypes() =>
        Ok(SaleApprovalService.RequestTypes);

    [HttpGet("approval-requests")]
    public async Task<ActionResult<IReadOnlyList<SaleApprovalRow>>> GetApprovalRequests(
        [FromQuery] Guid branchId,
        CancellationToken cancellationToken)
    {
        if (!await IsAllowedBranchAsync(branchId, cancellationToken)) return Forbid();
        return Ok(await saleApprovals.GetAsync(branchId, status: null, cancellationToken));
    }

    [HttpGet("approval-requests/{id:guid}")]
    public async Task<ActionResult<SaleApprovalDetail>> GetApprovalRequest(
        Guid id,
        CancellationToken cancellationToken)
    {
        var request = await db.SaleApprovalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null) return NotFound(new { error = "Request not found." });
        if (!await IsAllowedBranchAsync(request.BranchId, cancellationToken)) return Forbid();
        var detail = await saleApprovals.GetDetailAsync(id, request.BranchId, cancellationToken);
        return detail is null ? NotFound(new { error = "Request not found." }) : Ok(detail);
    }

    [HttpGet("{id:guid}/approval-requests")]
    public async Task<ActionResult<IReadOnlyList<SaleApprovalRow>>> GetSaleApprovalRequests(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sale = await db.Sales.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (sale is null) return NotFound(new { error = "Sale not found." });
        if (!await IsAllowedBranchAsync(sale.BranchId, cancellationToken)) return Forbid();
        return Ok(await saleApprovals.GetForSaleAsync(id, sale.BranchId, cancellationToken));
    }

    [HttpPost("approval-requests")]
    public async Task<ActionResult<SaleApprovalRow>> CreateApprovalRequest(
        [FromBody] CreateSaleApprovalRequest request,
        CancellationToken cancellationToken)
    {
        var sale = await db.Sales.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.SaleId, cancellationToken);
        if (sale is null) return NotFound(new { error = "Sale not found." });
        if (!await IsAllowedBranchAsync(sale.BranchId, cancellationToken)) return Forbid();

        try
        {
            var created = await saleApprovals.CreateAsync(
                new CreateSaleApprovalCommand(
                    sale.Id,
                    sale.BranchId,
                    request.RequestType,
                    request.SaleLineId,
                    request.Quantity,
                    request.RequestedAmount,
                    request.Reason,
                    UserId()),
                cancellationToken);
            return StatusCode(StatusCodes.Status201Created, new
            {
                created.Id,
                created.Number,
                created.RequestType,
                created.Status,
                created.RequestedAtUtc
            });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = exception.Message });
        }
    }

    [HttpPost("approval-requests/{id:guid}/cancel")]
    public async Task<IActionResult> CancelApprovalRequest(
        Guid id,
        CancellationToken cancellationToken)
    {
        var request = await db.SaleApprovalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null) return NotFound(new { error = "Request not found." });
        if (!await IsAllowedBranchAsync(request.BranchId, cancellationToken)) return Forbid();

        try
        {
            await saleApprovals.CancelAsync(id, request.BranchId, UserId(), cancellationToken);
            return NoContent();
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

    [HttpGet("holds")]
    public async Task<ActionResult<IReadOnlyList<HeldSaleSummary>>> GetHolds(
        [FromQuery] Guid branchId, CancellationToken cancellationToken)
    {
        if (!await IsAllowedBranchAsync(branchId, cancellationToken)) return Forbid();
        return Ok(await db.HeldSales.AsNoTracking().Where(item => item.BranchId == branchId && item.Status == "Held")
            .OrderBy(item => item.CreatedAtUtc)
            .Select(item => new HeldSaleSummary(item.Id, item.HoldNumber, item.CreatedAtUtc,
                item.Lines.Sum(line => line.Quantity), item.CustomerName))
            .ToListAsync(cancellationToken));
    }

    [HttpPost("holds")]
    public async Task<ActionResult<HeldSaleDto>> HoldSale(
        [FromBody] SaveHeldSaleRequest request, CancellationToken cancellationToken)
    {
        if (!await IsAllowedBranchAsync(request.BranchId, cancellationToken)) return Forbid();
        if (request.Lines is null || request.Lines.Count == 0 || request.Lines.Count > 100 ||
            request.Lines.Any(line => line.Quantity <= 0) || request.Lines.GroupBy(line => line.ProductId).Any(group => group.Count() > 1))
            return BadRequest(new { error = "A held sale needs 1 to 100 unique products with positive quantities." });
        if (request.CustomerName?.Length > 160)
            return BadRequest(new { error = "Customer name cannot exceed 160 characters." });
        if (request.CustomerId is Guid customerId && !await db.Customers.AnyAsync(item => item.Id == customerId, cancellationToken))
            return BadRequest(new { error = "The selected customer does not exist." });

        // Holding a cart takes no payment, so it does not need an open cashier shift;
        // the shift is still required to complete the sale later.
        var productIds = request.Lines.Select(line => line.ProductId).ToArray();
        if (await db.Products.CountAsync(item => productIds.Contains(item.Id) && item.IsActive, cancellationToken) != productIds.Length)
            return BadRequest(new { error = "Every held item must be an active product." });

        var hold = new HeldSale
        {
            HoldNumber = $"H-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}".ToUpperInvariant(),
            BranchId = request.BranchId,
            CashierUserId = UserId(),
            CustomerId = request.CustomerId,
            CustomerName = string.IsNullOrWhiteSpace(request.CustomerName) ? null : request.CustomerName.Trim(),
            Lines = request.Lines.Select(line => new HeldSaleLine { ProductId = line.ProductId, Quantity = line.Quantity }).ToList()
        };
        db.HeldSales.Add(hold);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new HeldSaleDto(hold.Id, hold.HoldNumber, hold.BranchId, hold.CustomerId, hold.CustomerName,
            hold.Lines.Select(line => new HeldSaleLineDto(line.ProductId, line.Quantity)).ToArray()));
    }

    [HttpPost("holds/{id:guid}/resume")]
    public async Task<ActionResult<HeldSaleDto>> ResumeHold(Guid id, CancellationToken cancellationToken)
    {
        var hold = await db.HeldSales.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (hold is null) return NotFound(new { error = "Held sale not found." });
        if (!await IsAllowedBranchAsync(hold.BranchId, cancellationToken)) return Forbid();
        if (hold.Status != "Held") return Conflict(new { error = "This held sale is no longer available." });
        hold.Status = "Resumed";
        hold.ResumedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new HeldSaleDto(hold.Id, hold.HoldNumber, hold.BranchId, hold.CustomerId, hold.CustomerName,
            hold.Lines.Select(line => new HeldSaleLineDto(line.ProductId, line.Quantity)).ToArray()));
    }

    [HttpPost("holds/{id:guid}/cancel")]
    public async Task<IActionResult> CancelHold(Guid id, CancellationToken cancellationToken)
    {
        var hold = await db.HeldSales.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (hold is null) return NotFound(new { error = "Held sale not found." });
        if (!await IsAllowedBranchAsync(hold.BranchId, cancellationToken)) return Forbid();
        if (hold.Status != "Held") return Conflict(new { error = "This held sale is no longer available." });

        // The hold never touched stock, so cancelling only takes it out of the queue.
        hold.Status = "Cancelled";
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("history")]
    public async Task<ActionResult<IReadOnlyList<SaleHistoryItem>>> GetHistory(
        [FromQuery] Guid branchId, CancellationToken cancellationToken)
    {
        if (!await IsAllowedBranchAsync(branchId, cancellationToken)) return Forbid();
        var sales = await db.Sales.AsNoTracking().Where(sale => sale.BranchId == branchId)
            .OrderByDescending(sale => sale.OccurredAtUtc).Take(250)
            .Select(sale => new
            {
                sale.Id,
                sale.SaleNumber,
                sale.OccurredAtUtc,
                sale.Status,
                sale.TotalAmount,
                Units = sale.Lines.Sum(line => line.Quantity),
                sale.CustomerId,
                sale.CashierUserId
            })
            .ToListAsync(cancellationToken);

        var saleIds = sales.Select(sale => sale.Id).ToArray();
        var cashierIds = sales.Where(sale => sale.CashierUserId.HasValue)
            .Select(sale => sale.CashierUserId!.Value).Distinct().ToArray();
        var cashierNames = cashierIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await masterDb.Users.AsNoTracking()
                .Where(user => user.TenantId == currentTenant.TenantId && cashierIds.Contains(user.Id))
                .ToDictionaryAsync(user => user.Id,
                    user => user.Email ?? user.UserName ?? "Staff account", cancellationToken);
        var payments = await db.SalePayments.AsNoTracking()
            .Where(payment => saleIds.Contains(payment.SaleId))
            .Select(payment => new { payment.SaleId, payment.Method })
            .ToListAsync(cancellationToken);
        var paymentMethodsBySale = payments.GroupBy(payment => payment.SaleId)
            .ToDictionary(group => group.Key, group => string.Join(" + ",
                group.Select(payment => DisplayPaymentMethod(payment.Method)).Distinct()));

        return Ok(sales.Select(sale => new SaleHistoryItem(
            sale.Id,
            sale.SaleNumber,
            sale.OccurredAtUtc,
            sale.Status,
            sale.TotalAmount,
            sale.Units,
            sale.CustomerId,
            sale.CashierUserId is Guid cashierId && cashierNames.TryGetValue(cashierId, out var cashierName)
                ? cashierName
                : "Staff not recorded",
            paymentMethodsBySale.TryGetValue(sale.Id, out var paymentMethods)
                ? paymentMethods
                : "No payment recorded")));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SaleDetailResponse>> GetSale(Guid id, CancellationToken cancellationToken)
    {
        var sale = await db.Sales.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (sale is null) return NotFound(new { error = "Sale not found." });
        if (!await IsAllowedBranchAsync(sale.BranchId, cancellationToken)) return Forbid();

        var lines = await (from line in db.SaleLines.AsNoTracking()
            join product in db.Products.AsNoTracking() on line.ProductId equals product.Id
            where line.SaleId == sale.Id
            orderby product.Sku
            select new SaleDetailLine(line.Id, product.Sku, product.Name, product.Color, product.Size,
                line.Quantity, line.UnitPrice, line.LineTotal, line.PromotionName,
                line.PromotionDiscountPerUnit, line.PromotionDiscountAmount, 0, line.Quantity)).ToListAsync(cancellationToken);
        var refundedByLine = await (from returned in db.SaleReturnLines.AsNoTracking()
                                    join saleReturn in db.SaleReturns.AsNoTracking()
                                        on returned.SaleReturnId equals saleReturn.Id
                                    where saleReturn.SaleId == sale.Id
                                    group returned by returned.SaleLineId into grouped
                                    select new { SaleLineId = grouped.Key, Quantity = grouped.Sum(item => item.Quantity) })
            .ToDictionaryAsync(item => item.SaleLineId, item => item.Quantity, cancellationToken);
        if (refundedByLine.Count > 0)
        {
            lines = lines.Select(line =>
            {
                var refunded = Math.Min(line.Quantity, refundedByLine.GetValueOrDefault(line.Id));
                return line with
                {
                    RefundedQuantity = refunded,
                    RemainingQuantity = line.Quantity - refunded
                };
            }).ToList();
        }

        var payments = await db.SalePayments.AsNoTracking().Where(item => item.SaleId == sale.Id)
            .OrderBy(item => item.PaidAtUtc)
            .Select(item => new SalePaymentResponse(item.Method, item.Amount, item.PaidAtUtc))
            .ToListAsync(cancellationToken);

        return Ok(new SaleDetailResponse(sale.Id, sale.SaleNumber, sale.BranchId, sale.OccurredAtUtc,
            sale.Status, sale.DiscountAmount, sale.DiscountReason, sale.TotalAmount, lines, payments));
    }

    [HttpGet("availability/{productId:guid}")]
    public async Task<ActionResult<IReadOnlyList<BranchAvailability>>> GetAvailability(
        Guid productId, CancellationToken cancellationToken)
    {
        if (!await db.Products.AnyAsync(item => item.Id == productId && item.IsActive, cancellationToken))
            return NotFound(new { error = "Product not found." });
        // All branches belong to the current tenant database. Cashiers can check
        // availability elsewhere in their own company without changing their sale branch.
        var query = db.Branches.AsNoTracking().Where(branch => branch.IsActive);
        return Ok(await query.OrderBy(branch => branch.Name).Select(branch => new BranchAvailability(
            branch.Id, branch.Name,
            db.BranchProductStocks.Where(stock => stock.BranchId == branch.Id && stock.ProductId == productId)
                .Select(stock => (int?)stock.QuantityOnHand).FirstOrDefault() ?? 0))
            .ToListAsync(cancellationToken));
    }

    [HttpGet("catalog")]
    public async Task<ActionResult<SalesCatalogResponse>> GetCatalog(
        [FromQuery] Guid? branchId,
        [FromQuery] string? searchTerm,
        CancellationToken cancellationToken)
    {
        try
        {
            var branchToLoad = branchId;
            Guid? assignedBranchId = null;
            if (IsBranchEnabled())
            {
                assignedBranchId = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
                if (assignedBranchId is null)
                    return Conflict(new { error = "Your account needs an active branch assignment. Contact your Tenant Admin." });
                if (branchId is Guid requestedBranchId && requestedBranchId != assignedBranchId.Value)
                    return Forbid();
                branchToLoad = assignedBranchId;
            }

            var catalog = await getSalesCatalog.ExecuteAsync(
                branchToLoad,
                searchTerm,
                cancellationToken);

            if (assignedBranchId is Guid employeeBranchId)
            {
                catalog = catalog with
                {
                    Branches = catalog.Branches
                        .Where(branch => branch.Id == employeeBranchId)
                        .ToArray()
                };
            }

            return Ok(catalog);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    private bool IsBranchEnabled() =>
        string.Equals(currentTenant.CompanySize, "Medium", StringComparison.OrdinalIgnoreCase);

    private async Task<bool> IsAllowedBranchAsync(Guid branchId, CancellationToken cancellationToken)
    {
        if (!IsBranchEnabled())
            return await db.Branches.AnyAsync(branch => branch.Id == branchId && branch.IsActive, cancellationToken);
        return await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken) == branchId;
    }

    private Guid UserId() => Guid.TryParse(User.FindFirstValue("sub"), out var userId)
        ? userId
        : Guid.Empty;

    private static string DisplayPaymentMethod(PaymentMethod method) => method switch
    {
        PaymentMethod.EWallet => "E-Wallet",
        _ => method.ToString()
    };

    private async Task<decimal> GetCashSalesAsync(Guid shiftId, CancellationToken cancellationToken) =>
        await (from payment in db.SalePayments.AsNoTracking()
            join sale in db.Sales.AsNoTracking() on payment.SaleId equals sale.Id
            where sale.CashierShiftId == shiftId &&
                  (sale.Status == "Completed" || sale.Status == "Discounted") &&
                  payment.Method == PaymentMethod.Cash
            select (decimal?)payment.Amount).SumAsync(cancellationToken) ?? 0m;
}

public sealed record CreateSaleRequest(
    Guid BranchId,
    Guid CashierShiftId,
    Guid? CustomerId,
    IReadOnlyList<Guid>? RewardClaimIds,
    Guid? RewardReservationId,
    decimal DiscountAmount,
    string? DiscountReason,
    IReadOnlyList<CreateSaleLineRequest>? Lines,
    IReadOnlyList<CreateSalePaymentRequest>? Payments);

public sealed record ReserveCustomerRewardsRequest(Guid ReservationId, IReadOnlyList<Guid>? ClaimIds);

public sealed record CreateSaleLineRequest(Guid ProductId, int Quantity);
public sealed record PromotionQuoteRequest(Guid BranchId, Guid? CustomerId, IReadOnlyList<CreateSaleLineRequest>? Lines);
public sealed record PromotionLineQuoteResponse(Guid ProductId, int Quantity, decimal UnitPrice,
    Guid? PromotionId, string? PromotionName, string? DiscountType, decimal DiscountValue,
    decimal DiscountPerUnit, decimal DiscountAmount, decimal LineTotal);
public sealed record CreateSalePaymentRequest(PaymentMethod Method, decimal Amount);

public sealed record SaleResponse(
    Guid Id,
    string SaleNumber,
    Guid BranchId,
    Guid? CustomerId,
    DateTime OccurredAtUtc,
    string Status,
    decimal DiscountAmount,
    decimal TotalAmount,
    int EarnedPoints,
    string? RewardName,
    decimal RewardDiscountAmount,
    decimal PromotionDiscountAmount,
    IReadOnlyList<SaleLineResponse> Lines,
    IReadOnlyList<SalePaymentResponse> Payments);

public sealed record SaleLineResponse(
    Guid ProductId,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    Guid? PromotionId,
    string? PromotionName,
    decimal PromotionDiscountPerUnit,
    decimal PromotionDiscountAmount);

public sealed record SalePaymentResponse(
    PaymentMethod Method,
    decimal Amount,
    DateTime PaidAtUtc);

public sealed record OpenCashierShiftRequest(Guid BranchId, decimal OpeningCash);
public sealed record CloseCashierShiftRequest(decimal CountedCash);
public sealed record CashierShiftResponse(Guid Id, Guid BranchId, DateTime OpenedAtUtc,
    decimal OpeningCash, decimal? CashSales, string Status);
public sealed record SalesReceiptSettings(string? ReceiptHeader, string? ReceiptFooter);
public sealed record CashierShiftHistoryItem(Guid Id, string OpenedBy, string? ClosedBy,
    DateTime OpenedAtUtc, DateTime? ClosedAtUtc, decimal OpeningCash, decimal CashSales,
    decimal ExpectedCash, decimal? ClosingCash, decimal? Variance, string Status);
public sealed record SalesCustomerOption(Guid Id, string Name, string? Phone, string? Email);
public sealed record SaveHeldSaleRequest(Guid BranchId, Guid? CustomerId, string? CustomerName, IReadOnlyList<CreateSaleLineRequest>? Lines);
public sealed record HeldSaleSummary(Guid Id, string HoldNumber, DateTime CreatedAtUtc, int Units, string? CustomerName);
public sealed record HeldSaleLineDto(Guid ProductId, int Quantity);
public sealed record HeldSaleDto(Guid Id, string HoldNumber, Guid BranchId, Guid? CustomerId,
    string? CustomerName, IReadOnlyList<HeldSaleLineDto> Lines);
public sealed record SaleHistoryItem(Guid Id, string SaleNumber, DateTime OccurredAtUtc,
    string Status, decimal TotalAmount, int Units, Guid? CustomerId,
    string CashierName, string PaymentMethods);
public sealed record SaleDetailResponse(Guid Id, string SaleNumber, Guid BranchId, DateTime OccurredAtUtc,
    string Status, decimal DiscountAmount, string DiscountReason, decimal TotalAmount,
    IReadOnlyList<SaleDetailLine> Lines, IReadOnlyList<SalePaymentResponse> Payments);
public sealed record SaleDetailLine(Guid Id, string Sku, string ProductName, string Color, string Size,
    int Quantity, decimal UnitPrice, decimal LineTotal, string? PromotionName,
    decimal PromotionDiscountPerUnit, decimal PromotionDiscountAmount,
    int RefundedQuantity, int RemainingQuantity);
public sealed record BranchAvailability(Guid BranchId, string BranchName, int QuantityOnHand);

public sealed record CreateSaleApprovalRequest(
    Guid SaleId,
    string? RequestType,
    Guid? SaleLineId,
    int Quantity,
    decimal RequestedAmount,
    string? Reason);
