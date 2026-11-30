using System.Data;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record CreateSaleApprovalCommand(
    Guid SaleId,
    Guid BranchId,
    string? RequestType,
    Guid? SaleLineId,
    int Quantity,
    decimal RequestedAmount,
    string? Reason,
    Guid RequestedByUserId);

public sealed record DecideSaleApprovalCommand(
    Guid RequestId,
    Guid BranchId,
    Guid DecidedByUserId,
    bool Approve,
    string? DecisionNote);

public sealed record SaleApprovalRow(
    Guid Id,
    string Number,
    Guid SaleId,
    string SaleNumber,
    decimal SaleTotal,
    string SaleStatus,
    Guid BranchId,
    string RequestType,
    string Status,
    Guid? SaleLineId,
    string? SaleLineLabel,
    int Quantity,
    decimal RequestedAmount,
    string Reason,
    Guid RequestedByUserId,
    string RequestedBy,
    DateTime RequestedAtUtc,
    Guid? DecidedByUserId,
    string? DecidedBy,
    DateTime? DecidedAtUtc,
    string? DecisionNote,
    Guid? ResultSaleReturnId,
    DateTime? AppliedAtUtc);

public sealed record SaleApprovalEventRow(
    string EventType,
    string Actor,
    DateTime OccurredAtUtc,
    string? Note);

public sealed record SaleApprovalDetail(
    SaleApprovalRow Request,
    IReadOnlyList<SaleApprovalEventRow> Events);

public sealed record SaleApprovalTypeInfo(string Value, string Label, string Description);

/// <summary>
/// Cashier requests to void, refund or discount a completed sale. Only the branch's assigned
/// manager may decide one, and the effect is applied exactly once inside a serializable
/// transaction together with the status change. Business rules used here, and the product
/// decisions they still need, are documented in the module README the implementation report cites.
/// </summary>
public sealed class SaleApprovalService(
    TenantDbContext db,
    MasterDbContext masterDb,
    ICurrentTenantContext currentTenant)
{
    public static readonly IReadOnlyList<SaleApprovalTypeInfo> RequestTypes =
    [
        new(SaleApprovalRequest.VoidType, "Void sale",
            "Reverse a completed sale: restock every unit, mark the sale voided, and reverse the points it earned."),
        new(SaleApprovalRequest.RefundType, "Refund",
            "Return specific units and record the refund and restock against the original sale."),
        new(SaleApprovalRequest.DiscountType, "Post-sale discount",
            "Reduce a completed sale's total and record the difference as a refund.")
    ];

    public async Task<SaleApprovalRequest> CreateAsync(
        CreateSaleApprovalCommand command,
        CancellationToken cancellationToken = default)
    {
        var type = NormalizeType(command.RequestType);
        var reason = command.Reason?.Trim() ?? string.Empty;
        if (reason.Length < 3 || reason.Length > 500)
            throw new ArgumentException("Enter a reason of 3 to 500 characters.");

        var sale = await db.Sales.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == command.SaleId, cancellationToken)
            ?? throw new ArgumentException("The sale does not exist.");
        if (sale.BranchId != command.BranchId)
            throw new UnauthorizedAccessException("The sale belongs to another branch.");
        // A sale that already took an approved discount can still return its remaining units;
        // voids and further discounts only apply to a sale that is still Completed.
        var allowed = type == SaleApprovalRequest.RefundType
            ? sale.Status is "Completed" or "Discounted"
            : sale.Status == "Completed";
        if (!allowed)
            throw new ArgumentException("Only a completed sale can be changed through an approval.");

        var request = new SaleApprovalRequest
        {
            Number = $"SA-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}".ToUpperInvariant(),
            SaleId = sale.Id,
            BranchId = sale.BranchId,
            RequestType = type,
            Reason = reason,
            RequestedByUserId = command.RequestedByUserId
        };

        switch (type)
        {
            case SaleApprovalRequest.VoidType:
                if (command.Quantity != 0 || command.RequestedAmount != 0 || command.SaleLineId is not null)
                    throw new ArgumentException("A void request covers the whole sale and takes no amount.");
                request.RequestedAmount = sale.TotalAmount;
                break;

            case SaleApprovalRequest.RefundType:
            {
                if (command.Quantity <= 0)
                    throw new ArgumentException("Enter how many units are being refunded.");
                var remaining = await RemainingUnitsAsync(sale.Id, cancellationToken);
                if (command.SaleLineId is Guid lineId)
                {
                    var line = await db.SaleLines.AsNoTracking()
                        .SingleOrDefaultAsync(item => item.Id == lineId && item.SaleId == sale.Id, cancellationToken)
                        ?? throw new ArgumentException("The selected sale line does not belong to this sale.");
                    var available = remaining.GetValueOrDefault(lineId);
                    if (command.Quantity > available)
                        throw new ArgumentException(
                            $"Only {available} unit(s) of that line can still be refunded.");
                    request.SaleLineId = lineId;
                    request.RequestedAmount = decimal.Round(line.UnitPrice * command.Quantity, 2);
                }
                else
                {
                    if (command.Quantity != remaining.Values.Sum())
                        throw new ArgumentException(
                            $"A whole-sale refund must return the remaining {remaining.Values.Sum()} unit(s).");
                    request.RequestedAmount = await RemainingSaleValueAsync(sale, remaining, cancellationToken);
                }

                request.Quantity = command.Quantity;
                break;
            }

            case SaleApprovalRequest.DiscountType:
            {
                var amount = decimal.Round(command.RequestedAmount, 2);
                if (amount <= 0)
                    throw new ArgumentException("Enter the discount amount.");
                if (amount >= sale.TotalAmount)
                    throw new ArgumentException(
                        "The discount must be smaller than the sale total. Use a refund for the whole sale.");
                request.RequestedAmount = amount;
                break;
            }
        }

        db.SaleApprovalRequests.Add(request);
        db.SaleApprovalRequestEvents.Add(new SaleApprovalRequestEvent
        {
            RequestId = request.Id,
            EventType = SaleApprovalRequestEvent.SubmittedEvent,
            ActorUserId = command.RequestedByUserId,
            Note = reason
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new ArgumentException(
                $"This sale already has a pending {type.ToLowerInvariant()} request.");
        }

        return request;
    }

    /// <summary>
    /// Approves or rejects one pending request. The conditional status update is the exactly-once
    /// guard: if another manager already decided it, nothing is applied and the caller sees a
    /// conflict. Every stock, sale, loyalty and return change happens inside the same transaction.
    /// </summary>
    public async Task<SaleApprovalRequest> DecideAsync(
        DecideSaleApprovalCommand command,
        CancellationToken cancellationToken = default)
    {
        var note = command.DecisionNote?.Trim() ?? string.Empty;
        if (command.Approve && note.Length < 3)
            throw new ArgumentException("Record a decision note before approving the request.");
        if (note.Length > 1000)
            throw new ArgumentException("The decision note must be 1,000 characters or fewer.");

        await using var transaction = await db.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var request = await db.SaleApprovalRequests
            .SingleOrDefaultAsync(item => item.Id == command.RequestId, cancellationToken)
            ?? throw new ArgumentException("The request does not exist.");
        if (request.BranchId != command.BranchId)
            throw new UnauthorizedAccessException("This request belongs to another branch.");
        if (request.Status != SaleApprovalRequest.PendingStatus)
            throw new InvalidOperationException("This request has already been decided.");

        if (command.Approve)
        {
            var sale = await db.Sales
                .SingleOrDefaultAsync(item => item.Id == request.SaleId, cancellationToken)
                ?? throw new ArgumentException("The sale no longer exists.");
            if (sale.BranchId != command.BranchId)
                throw new UnauthorizedAccessException("The sale belongs to another branch.");

            request.ResultSaleReturnId = request.RequestType switch
            {
                SaleApprovalRequest.VoidType => await ApplyVoidAsync(request, sale, command.DecidedByUserId, cancellationToken),
                SaleApprovalRequest.RefundType => await ApplyRefundAsync(request, sale, command.DecidedByUserId, cancellationToken),
                SaleApprovalRequest.DiscountType => await ApplyDiscountAsync(request, sale, command.DecidedByUserId, cancellationToken),
                _ => throw new InvalidOperationException("Unknown sale approval type.")
            };
            request.AppliedAtUtc = DateTime.UtcNow;
        }

        var newStatus = command.Approve
            ? SaleApprovalRequest.ApprovedStatus
            : SaleApprovalRequest.RejectedStatus;
        var claimed = await db.SaleApprovalRequests
            .Where(item => item.Id == request.Id && item.Status == SaleApprovalRequest.PendingStatus)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.Status, newStatus),
                cancellationToken);
        if (claimed != 1)
            throw new InvalidOperationException("This request was decided by another user. Refresh the queue.");

        request.Status = newStatus;
        request.DecidedByUserId = command.DecidedByUserId;
        request.DecidedAtUtc = DateTime.UtcNow;
        request.DecisionNote = note;
        db.SaleApprovalRequestEvents.Add(new SaleApprovalRequestEvent
        {
            RequestId = request.Id,
            EventType = command.Approve
                ? SaleApprovalRequestEvent.ApprovedEvent
                : SaleApprovalRequestEvent.RejectedEvent,
            ActorUserId = command.DecidedByUserId,
            Note = note
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return request;
    }

    public async Task<IReadOnlyList<SaleApprovalRow>> GetAsync(
        Guid branchId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var query = db.SaleApprovalRequests.AsNoTracking().Where(item => item.BranchId == branchId);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(item => item.Status == status.Trim());

        var requests = await query.OrderByDescending(item => item.RequestedAtUtc)
            .Take(300)
            .ToListAsync(cancellationToken);
        return await ToRowsAsync(requests, cancellationToken);
    }

    /// <summary>Company-wide sale-change queue for the Tenant Owner/Manager.</summary>
    public async Task<IReadOnlyList<SaleApprovalRow>> GetCompanyAsync(
        Guid? branchId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var query = db.SaleApprovalRequests.AsNoTracking().AsQueryable();
        if (branchId is Guid selectedBranch)
            query = query.Where(item => item.BranchId == selectedBranch);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(item => item.Status == status.Trim());

        var requests = await query.OrderByDescending(item => item.RequestedAtUtc)
            .Take(500)
            .ToListAsync(cancellationToken);
        return await ToRowsAsync(requests, cancellationToken);
    }

    public async Task<SaleApprovalDetail?> GetAnyDetailAsync(
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var request = await db.SaleApprovalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null)
            return null;

        return await GetDetailAsync(requestId, request.BranchId, cancellationToken);
    }

    /// <summary>The branch a request belongs to, so a company-wide decision can name it.</summary>
    public Task<Guid?> FindBranchIdAsync(
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        db.SaleApprovalRequests.AsNoTracking()
            .Where(item => item.Id == requestId)
            .Select(item => (Guid?)item.BranchId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SaleApprovalRow>> GetForSaleAsync(
        Guid saleId,
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        var requests = await db.SaleApprovalRequests.AsNoTracking()
            .Where(item => item.SaleId == saleId && item.BranchId == branchId)
            .OrderByDescending(item => item.RequestedAtUtc)
            .ToListAsync(cancellationToken);
        return await ToRowsAsync(requests, cancellationToken);
    }

    public async Task<SaleApprovalDetail?> GetDetailAsync(
        Guid requestId,
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        var request = await db.SaleApprovalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId && item.BranchId == branchId, cancellationToken);
        if (request is null)
            return null;

        var rows = await ToRowsAsync([request], cancellationToken);
        var events = await db.SaleApprovalRequestEvents.AsNoTracking()
            .Where(item => item.RequestId == requestId)
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync(cancellationToken);
        var names = await StaffNamesAsync(
            events.Select(item => item.ActorUserId).Distinct().ToArray(), cancellationToken);

        return new SaleApprovalDetail(
            rows[0],
            events.Select(item => new SaleApprovalEventRow(
                item.EventType,
                names.GetValueOrDefault(item.ActorUserId, "Staff account"),
                item.OccurredAtUtc,
                item.Note)).ToList());
    }

    /// <summary>Lets a cashier withdraw a request the manager has not decided yet.</summary>
    public async Task<SaleApprovalRequest> CancelAsync(
        Guid requestId,
        Guid branchId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var request = await db.SaleApprovalRequests
            .SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken)
            ?? throw new ArgumentException("The request does not exist.");
        if (request.BranchId != branchId)
            throw new UnauthorizedAccessException("This request belongs to another branch.");
        if (request.RequestedByUserId != actorUserId)
            throw new UnauthorizedAccessException("Only the cashier who raised the request can cancel it.");
        if (request.Status != SaleApprovalRequest.PendingStatus)
            throw new InvalidOperationException("This request has already been decided.");

        var claimed = await db.SaleApprovalRequests
            .Where(item => item.Id == requestId && item.Status == SaleApprovalRequest.PendingStatus)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    item => item.Status, SaleApprovalRequest.CancelledStatus),
                cancellationToken);
        if (claimed != 1)
            throw new InvalidOperationException("This request has already been decided.");

        request.Status = SaleApprovalRequest.CancelledStatus;
        db.SaleApprovalRequestEvents.Add(new SaleApprovalRequestEvent
        {
            RequestId = request.Id,
            EventType = SaleApprovalRequestEvent.CancelledEvent,
            ActorUserId = actorUserId,
            Note = "Withdrawn by the cashier."
        });
        await db.SaveChangesAsync(cancellationToken);
        return request;
    }

    /// <summary>
    /// Restocks every unit, marks the sale voided, reverses points the sale earned and returns its
    /// reward claims to the customer. Restoring the claims is a product decision: the customer paid
    /// points for them, so a void hands the reward back instead of consuming it.
    /// </summary>
    private async Task<Guid?> ApplyVoidAsync(
        SaleApprovalRequest request,
        Sale sale,
        Guid decidedByUserId,
        CancellationToken cancellationToken)
    {
        if (sale.Status != "Completed")
            throw new InvalidOperationException("Only a completed sale can be voided.");

        var lines = await db.SaleLines
            .Where(item => item.SaleId == sale.Id)
            .ToListAsync(cancellationToken);
        var previouslyRefunded = await RefundedUnitsAsync(sale.Id, cancellationToken);
        if (previouslyRefunded.Values.Sum() > 0)
            throw new InvalidOperationException(
                "This sale has already been partly refunded. Refund the remaining units instead of voiding it.");

        var now = DateTime.UtcNow;
        foreach (var line in lines)
        {
            await RestockAsync(sale.BranchId, line.ProductId, line.Quantity, "Sale void",
                sale.SaleNumber, $"Voided sale: {request.Reason}", decidedByUserId, now, cancellationToken);
        }

        sale.Status = "Voided";
        sale.VoidReason = Truncate($"Approved void: {request.Reason}", 500);
        sale.VoidedByUserId = decidedByUserId;
        sale.VoidedAtUtc = now;

        await ReverseEarnedPointsAsync(sale, request.Reason, decidedByUserId, now, cancellationToken);

        var claims = await db.LoyaltyRewardClaims
            .Where(claim => claim.SaleId == sale.Id &&
                claim.Status == LoyaltyRewardClaim.UsedStatus)
            .ToListAsync(cancellationToken);
        foreach (var claim in claims)
        {
            claim.Status = LoyaltyRewardClaim.AvailableStatus;
            claim.SaleId = null;
            claim.UsedAtUtc = null;
            claim.UsedByUserId = null;
        }

        return null;
    }

    private async Task<Guid> ApplyRefundAsync(
        SaleApprovalRequest request,
        Sale sale,
        Guid decidedByUserId,
        CancellationToken cancellationToken)
    {
        if (sale.Status == "Voided")
            throw new InvalidOperationException("A voided sale cannot be refunded.");

        var lines = await db.SaleLines
            .Where(item => item.SaleId == sale.Id)
            .ToListAsync(cancellationToken);
        var remaining = await RemainingUnitsAsync(sale.Id, cancellationToken);
        var refunded = await RefundedUnitsAsync(sale.Id, cancellationToken);
        var now = DateTime.UtcNow;

        var refundLines = new List<SaleReturnLine>();
        if (request.SaleLineId is Guid lineId)
        {
            var line = lines.SingleOrDefault(item => item.Id == lineId)
                ?? throw new ArgumentException("The sale line no longer exists.");
            var available = remaining.GetValueOrDefault(lineId);
            if (request.Quantity > available)
                throw new InvalidOperationException(
                    $"Only {available} unit(s) of that line can still be refunded.");
            refundLines.Add(new SaleReturnLine
            {
                SaleLineId = line.Id,
                Quantity = request.Quantity,
                UnitPrice = Math.Max(0m, line.UnitPrice - line.PromotionDiscountPerUnit)
            });
        }
        else
        {
            foreach (var line in lines)
            {
                var available = remaining.GetValueOrDefault(line.Id);
                if (available <= 0)
                    continue;
                refundLines.Add(new SaleReturnLine
                {
                    SaleLineId = line.Id,
                    Quantity = available,
                    UnitPrice = Math.Max(0m, line.UnitPrice - line.PromotionDiscountPerUnit)
                });
            }
        }

        if (refundLines.Count == 0)
            throw new InvalidOperationException("There are no units left to refund on this sale.");

        // Returning every remaining unit closes the sale for points, even when an earlier
        // post-sale discount made the recorded cash refund smaller than the original value.
        var coversRemainingUnits = lines.All(line =>
        {
            var available = remaining.GetValueOrDefault(line.Id);
            return available <= 0 || refundLines.Any(item =>
                item.SaleLineId == line.Id && item.Quantity >= available);
        });

        var refundAmount = decimal.Round(
            refundLines.Sum(line => line.UnitPrice * line.Quantity), 2);
        refundAmount = Math.Min(refundAmount, sale.TotalAmount);
        var originalSaleTotal = await OriginalSaleTotalAsync(sale, cancellationToken);

        var saleReturn = new SaleReturn
        {
            ReturnNumber = $"RT-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}".ToUpperInvariant(),
            SaleId = sale.Id,
            BranchId = sale.BranchId,
            RecordedByUserId = decidedByUserId,
            OccurredAtUtc = now,
            Reason = Truncate($"Approved refund: {request.Reason}", 500),
            RefundAmount = refundAmount,
            Lines = refundLines
        };
        db.SaleReturns.Add(saleReturn);

        foreach (var refundLine in refundLines)
        {
            var productId = lines.Single(item => item.Id == refundLine.SaleLineId).ProductId;
            await RestockAsync(sale.BranchId, productId, refundLine.Quantity, "Sale return",
                saleReturn.ReturnNumber, $"Refunded against {sale.SaleNumber}: {request.Reason}",
                decidedByUserId, now, cancellationToken);
        }

        var refundedAfter = new Dictionary<Guid, int>(refunded);
        foreach (var refundLine in refundLines)
            refundedAfter[refundLine.SaleLineId] = refundedAfter.GetValueOrDefault(refundLine.SaleLineId) + refundLine.Quantity;

        if (lines.All(line => refundedAfter.GetValueOrDefault(line.Id) >= line.Quantity))
            sale.Status = "Refunded";

        await ReversePointsForAdjustmentAsync(
            sale, request, originalSaleTotal, refundAmount, coversRemainingUnits,
            decidedByUserId, now, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return saleReturn.Id;
    }

    /// <summary>
    /// Applies a post-sale discount and records the difference as a refund. Payments already taken
    /// are not rewritten; the return row is the record of money owed back to the customer.
    /// </summary>
    private async Task<Guid> ApplyDiscountAsync(
        SaleApprovalRequest request,
        Sale sale,
        Guid decidedByUserId,
        CancellationToken cancellationToken)
    {
        if (sale.Status != "Completed")
            throw new InvalidOperationException("Only a completed sale can take a post-sale discount.");
        var amount = decimal.Round(request.RequestedAmount, 2);
        if (amount <= 0 || amount >= sale.TotalAmount)
            throw new InvalidOperationException("The approved discount must be smaller than the sale total.");

        var now = DateTime.UtcNow;
        var originalSaleTotal = await OriginalSaleTotalAsync(sale, cancellationToken);
        sale.DiscountAmount += amount;
        sale.TotalAmount -= amount;
        sale.Status = "Discounted";
        sale.DiscountReason = Truncate(
            string.IsNullOrWhiteSpace(sale.DiscountReason)
                ? $"Approved post-sale discount: {request.Reason}"
                : $"{sale.DiscountReason} · Approved post-sale discount: {request.Reason}",
            500);

        var saleReturn = new SaleReturn
        {
            ReturnNumber = $"RT-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}".ToUpperInvariant(),
            SaleId = sale.Id,
            BranchId = sale.BranchId,
            RecordedByUserId = decidedByUserId,
            OccurredAtUtc = now,
            Reason = Truncate($"Approved post-sale discount: {request.Reason}", 500),
            RefundAmount = amount
        };
        db.SaleReturns.Add(saleReturn);

        await ReversePointsForAdjustmentAsync(
            sale, request, originalSaleTotal, amount, coversRemainingUnits: false,
            decidedByUserId, now, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return saleReturn.Id;
    }

    /// <summary>
    /// Reverses the points attributable to the value a refund or post-sale discount gives back.
    /// It allocates the points actually awarded for this sale across the sale's total at earning
    /// time, floors the cumulative share and subtracts what earlier approvals already reversed.
    /// Using the ledger, not the current policy, keeps a later rate change from rewriting what an
    /// old sale earned; the cumulative form is what stops successive partial refunds from
    /// reversing the same points twice.
    /// </summary>
    private async Task ReversePointsForAdjustmentAsync(
        Sale sale,
        SaleApprovalRequest request,
        decimal originalSaleTotal,
        decimal adjustmentAmount,
        bool coversRemainingUnits,
        Guid decidedByUserId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (sale.CustomerId is not Guid customerId || adjustmentAmount <= 0 || originalSaleTotal <= 0)
            return;

        var earnedPoints = await db.LoyaltyTransactions.AsNoTracking()
            .Where(item => item.SaleId == sale.Id && item.Points > 0)
            .SumAsync(item => (int?)item.Points, cancellationToken) ?? 0;
        if (earnedPoints <= 0)
            return;

        var alreadyReversed = -(await db.LoyaltyTransactions.AsNoTracking()
            .Where(item => item.SaleId == sale.Id && item.Points < 0)
            .SumAsync(item => (int?)item.Points, cancellationToken) ?? 0);
        if (alreadyReversed >= earnedPoints)
            return;

        // Every approved return records the money actually given back, including a post-sale
        // discount. The current return is still unsaved, so this is the value adjusted before it.
        var priorAdjustments = await db.SaleReturns.AsNoTracking()
            .Where(item => item.SaleId == sale.Id)
            .SumAsync(item => (decimal?)item.RefundAmount, cancellationToken) ?? 0m;
        var cumulativeValue = coversRemainingUnits
            ? originalSaleTotal
            : Math.Min(originalSaleTotal, priorAdjustments + adjustmentAmount);
        var targetReversed = (int)Math.Floor(earnedPoints * cumulativeValue / originalSaleTotal);
        targetReversed = Math.Clamp(targetReversed, alreadyReversed, earnedPoints);
        var pointsDue = targetReversed - alreadyReversed;
        if (pointsDue <= 0)
            return;

        var account = await db.LoyaltyAccounts
            .SingleOrDefaultAsync(item => item.CustomerId == customerId, cancellationToken);
        if (account is null)
            return;

        // The existing balance rule never lets points go below zero. A void caps its reversal the
        // same way, so this follows that convention: reverse what the customer still holds and
        // leave the shortfall visible in the ledger reason rather than creating a negative balance.
        var reversed = Math.Min(pointsDue, Math.Max(0, account.PointsBalance));
        if (reversed <= 0)
            return;

        account.PointsBalance -= reversed;
        account.UpdatedAtUtc = now;

        var isDiscount = request.RequestType == SaleApprovalRequest.DiscountType;
        var shortfall = reversed < pointsDue
            ? " (limited to the customer's available balance)"
            : string.Empty;
        db.LoyaltyTransactions.Add(new LoyaltyTransaction
        {
            LoyaltyAccountId = account.Id,
            CustomerId = customerId,
            Type = LoyaltyTransactionType.Adjusted,
            Points = -reversed,
            BalanceAfter = account.PointsBalance,
            Source = isDiscount ? "Post-sale discount" : "Refund approval",
            Reference = Truncate($"{request.Number} / {sale.SaleNumber}", 80),
            Reason = Truncate(
                $"Points reversed by approved {(isDiscount ? "post-sale discount" : "refund")}: " +
                $"{request.Reason}{shortfall}",
                500),
            SaleId = sale.Id,
            PerformedByUserId = decidedByUserId,
            OccurredAtUtc = now
        });
    }

    /// <summary>
    /// The sale's total when it earned its points. Post-sale discounts are the only approvals that
    /// rewrite TotalAmount, so adding back the discounts already approved restores the earning base.
    /// </summary>
    private async Task<decimal> OriginalSaleTotalAsync(
        Sale sale,
        CancellationToken cancellationToken)
    {
        var appliedDiscounts = await (from approval in db.SaleApprovalRequests.AsNoTracking()
                                      join saleReturn in db.SaleReturns.AsNoTracking()
                                          on approval.ResultSaleReturnId equals saleReturn.Id
                                      where approval.SaleId == sale.Id &&
                                          approval.RequestType == SaleApprovalRequest.DiscountType &&
                                          approval.Status == SaleApprovalRequest.ApprovedStatus
                                      select saleReturn.RefundAmount)
            .SumAsync(item => (decimal?)item, cancellationToken) ?? 0m;
        return sale.TotalAmount + appliedDiscounts;
    }

    private async Task ReverseEarnedPointsAsync(
        Sale sale,
        string reason,
        Guid decidedByUserId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (sale.CustomerId is not Guid customerId)
            return;

        var earned = await db.LoyaltyTransactions.AsNoTracking()
            .Where(item => item.SaleId == sale.Id && item.Points > 0)
            .ToListAsync(cancellationToken);
        if (earned.Count == 0)
            return;

        var account = await db.LoyaltyAccounts
            .SingleOrDefaultAsync(item => item.CustomerId == customerId, cancellationToken);
        if (account is null)
            return;

        var pointsToReverse = earned.Sum(item => item.Points);
        var reversed = Math.Min(pointsToReverse, account.PointsBalance);
        if (reversed <= 0)
            return;

        account.PointsBalance -= reversed;
        account.UpdatedAtUtc = now;
        db.LoyaltyTransactions.Add(new LoyaltyTransaction
        {
            LoyaltyAccountId = account.Id,
            CustomerId = customerId,
            Type = LoyaltyTransactionType.Adjusted,
            Points = -reversed,
            BalanceAfter = account.PointsBalance,
            Source = "Void approval",
            Reference = Truncate(sale.SaleNumber, 80),
            Reason = Truncate($"Points reversed by approved void: {reason}", 500),
            SaleId = sale.Id,
            PerformedByUserId = decidedByUserId,
            OccurredAtUtc = now
        });
    }

    private async Task<Dictionary<Guid, int>> RemainingUnitsAsync(
        Guid saleId,
        CancellationToken cancellationToken)
    {
        var sold = await db.SaleLines.AsNoTracking()
            .Where(item => item.SaleId == saleId)
            .Select(item => new { item.Id, item.Quantity })
            .ToListAsync(cancellationToken);
        var refunded = await RefundedUnitsAsync(saleId, cancellationToken);
        return sold.ToDictionary(
            item => item.Id,
            item => Math.Max(0, item.Quantity - refunded.GetValueOrDefault(item.Id)));
    }

    private async Task<Dictionary<Guid, int>> RefundedUnitsAsync(
        Guid saleId,
        CancellationToken cancellationToken) =>
        await (from line in db.SaleReturnLines.AsNoTracking()
               join saleReturn in db.SaleReturns.AsNoTracking()
                   on line.SaleReturnId equals saleReturn.Id
               where saleReturn.SaleId == saleId
               group line by line.SaleLineId into grouped
               select new { SaleLineId = grouped.Key, Quantity = grouped.Sum(item => item.Quantity) })
            .ToDictionaryAsync(item => item.SaleLineId, item => item.Quantity, cancellationToken);

    /// <summary>
    /// The money still owed back: the value of the units not yet returned, capped by what is left
    /// of the sale total after earlier refunds, so a partial refund cannot over-refund the sale.
    /// </summary>
    private async Task<decimal> RemainingSaleValueAsync(
        Sale sale,
        IReadOnlyDictionary<Guid, int> remainingUnits,
        CancellationToken cancellationToken)
    {
        var lineValues = await db.SaleLines.AsNoTracking()
            .Where(item => item.SaleId == sale.Id)
            .Select(item => new { item.Id, item.UnitPrice })
            .ToListAsync(cancellationToken);
        var unitValue = lineValues.Sum(line =>
            line.UnitPrice * remainingUnits.GetValueOrDefault(line.Id));

        var alreadyRefunded = await db.SaleReturns.AsNoTracking()
            .Where(item => item.SaleId == sale.Id)
            .SumAsync(item => (decimal?)item.RefundAmount, cancellationToken) ?? 0m;
        var saleValueLeft = Math.Max(0m, sale.TotalAmount - alreadyRefunded);
        return decimal.Round(Math.Min(unitValue, saleValueLeft), 2);
    }

    private async Task RestockAsync(
        Guid branchId,
        Guid productId,
        int quantity,
        string type,
        string reference,
        string notes,
        Guid performedByUserId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var stock = await db.BranchProductStocks
            .SingleOrDefaultAsync(
                item => item.BranchId == branchId && item.ProductId == productId,
                cancellationToken);
        if (stock is null)
        {
            stock = new BranchProductStock { BranchId = branchId, ProductId = productId };
            db.BranchProductStocks.Add(stock);
        }

        var next = (long)stock.QuantityOnHand + quantity;
        if (next > int.MaxValue)
            throw new InvalidOperationException("Restocking this sale would exceed the supported stock level.");
        stock.QuantityOnHand = (int)next;

        db.InventoryStockMovements.Add(new InventoryStockMovement
        {
            Type = type,
            BranchId = branchId,
            ProductId = productId,
            Quantity = quantity,
            QuantityChange = quantity,
            Reference = Truncate(reference, 80),
            Notes = Truncate(notes, 500),
            PerformedByUserId = performedByUserId,
            OccurredAtUtc = occurredAtUtc
        });
    }

    private async Task<List<SaleApprovalRow>> ToRowsAsync(
        IReadOnlyList<SaleApprovalRequest> requests,
        CancellationToken cancellationToken)
    {
        var saleIds = requests.Select(item => item.SaleId).Distinct().ToArray();
        var sales = saleIds.Length == 0
            ? new Dictionary<Guid, Sale>()
            : await db.Sales.AsNoTracking()
                .Where(sale => saleIds.Contains(sale.Id))
                .ToDictionaryAsync(sale => sale.Id, cancellationToken);

        var lineIds = requests.Where(item => item.SaleLineId.HasValue)
            .Select(item => item.SaleLineId!.Value).Distinct().ToArray();
        var lineLabels = lineIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await (from line in db.SaleLines.AsNoTracking()
                     join product in db.Products.AsNoTracking() on line.ProductId equals product.Id
                     where lineIds.Contains(line.Id)
                     select new { line.Id, Label = product.Sku + " · " + product.Name })
                .ToDictionaryAsync(item => item.Id, item => item.Label, cancellationToken);

        var actorIds = requests.Select(item => item.RequestedByUserId)
            .Concat(requests.Where(item => item.DecidedByUserId.HasValue)
                .Select(item => item.DecidedByUserId!.Value))
            .Distinct().ToArray();
        var names = await StaffNamesAsync(actorIds, cancellationToken);

        return requests.Select(item =>
        {
            sales.TryGetValue(item.SaleId, out var sale);
            return new SaleApprovalRow(
                item.Id,
                item.Number,
                item.SaleId,
                sale?.SaleNumber ?? "Sale removed",
                sale?.TotalAmount ?? 0m,
                sale?.Status ?? "Unknown",
                item.BranchId,
                item.RequestType,
                item.Status,
                item.SaleLineId,
                item.SaleLineId is Guid lineId ? lineLabels.GetValueOrDefault(lineId) : null,
                item.Quantity,
                item.RequestedAmount,
                item.Reason,
                item.RequestedByUserId,
                names.GetValueOrDefault(item.RequestedByUserId, "Staff account"),
                item.RequestedAtUtc,
                item.DecidedByUserId,
                item.DecidedByUserId is Guid decidedById ? names.GetValueOrDefault(decidedById) : null,
                item.DecidedAtUtc,
                item.DecisionNote,
                item.ResultSaleReturnId,
                item.AppliedAtUtc);
        }).ToList();
    }

    private async Task<Dictionary<Guid, string>> StaffNamesAsync(
        Guid[] userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Length == 0)
            return [];
        return await masterDb.Users.AsNoTracking()
            .Where(user => user.TenantId == currentTenant.TenantId && userIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.Email ?? user.UserName ?? "Staff account",
                cancellationToken);
    }

    private static string NormalizeType(string? requestType)
    {
        var allowed = RequestTypes.FirstOrDefault(item =>
            string.Equals(item.Value, requestType?.Trim(), StringComparison.OrdinalIgnoreCase));
        return allowed?.Value
            ?? throw new ArgumentException("Choose void, refund or post-sale discount.");
    }

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
