using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.Sales;

public sealed record CreateSaleLineCommand(Guid ProductId, int Quantity);
public sealed record CreateSalePaymentCommand(PaymentMethod Method, decimal Amount);

public sealed record CreateSaleCommand(
    Guid BranchId,
    Guid CashierShiftId,
    Guid CashierUserId,
    Guid? CustomerId,
    IReadOnlyList<Guid> RewardClaimIds,
    Guid? RewardReservationId,
    decimal DiscountAmount,
    string DiscountReason,
    IReadOnlyList<CreateSaleLineCommand> Lines,
    IReadOnlyList<CreateSalePaymentCommand> Payments);

public sealed class CreateSale(TenantDbContext db, LoyaltyService loyalty, PromotionPricingService promotionPricing)
{
    public async Task<Sale> ExecuteAsync(
        CreateSaleCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.Lines is null || command.Lines.Count == 0)
            throw new ArgumentException("A sale must contain at least one product.");

        if (command.Lines.Any(line => line.Quantity <= 0))
            throw new ArgumentException("Each product quantity must be greater than zero.");

        if (command.Lines.Select(line => line.ProductId).Distinct().Count()
            != command.Lines.Count)
        {
            throw new ArgumentException("Each product can appear only once in a sale.");
        }

        if (command.Payments is null || command.Payments.Count == 0)
            throw new ArgumentException("A sale must contain at least one payment.");

        if (command.Payments.Any(payment => payment.Amount <= 0))
            throw new ArgumentException("Each payment amount must be greater than zero.");

        if (command.DiscountAmount < 0)
            throw new ArgumentException("Discount cannot be negative.");
        if (command.DiscountAmount > 0 && string.IsNullOrWhiteSpace(command.DiscountReason))
            throw new ArgumentException("Enter the promotion or discount reason.");
        if (command.DiscountReason?.Trim().Length > 500)
            throw new ArgumentException("Discount reason must be 500 characters or fewer.");

        if (command.Payments.Any(payment =>
                !Enum.IsDefined(typeof(PaymentMethod), payment.Method)))
        {
            throw new ArgumentException("One or more payment methods are invalid.");
        }

        var branchIsActive = await db.Branches.AnyAsync(
            branch => branch.Id == command.BranchId && branch.IsActive,
            cancellationToken);

        if (!branchIsActive)
            throw new ArgumentException("The selected branch does not exist or is inactive.");

        var shiftIsOpen = await db.CashierShifts.AnyAsync(
            shift => shift.Id == command.CashierShiftId && shift.BranchId == command.BranchId &&
                shift.OpenedByUserId == command.CashierUserId && shift.Status == "Open" &&
                shift.ClosedAtUtc == null,
            cancellationToken);
        if (!shiftIsOpen)
            throw new ArgumentException("Open a cashier shift at this branch before completing a sale.");

        if (command.CustomerId is Guid customerId &&
            !await db.Customers.AnyAsync(
                customer => customer.Id == customerId,
                cancellationToken))
        {
            throw new ArgumentException("The selected customer does not exist.");
        }

        var rewardClaimIds = command.RewardClaimIds?.ToList() ?? [];
        if (rewardClaimIds.Distinct().Count() != rewardClaimIds.Count)
            throw new ArgumentException("A reward can be applied to a sale only once.");

        List<LoyaltyRewardClaim> rewardClaims = [];
        if (rewardClaimIds.Count > 0)
        {
            if (command.CustomerId is null)
                throw new ArgumentException("Select the customer who owns these rewards before applying them.");

            // A claim on another till's unfinished sale is not this sale's to take, and one whose
            // reservation has expired is available again.
            await loyalty.ReleaseExpiredReservationsAsync(cancellationToken);

            rewardClaims = await db.LoyaltyRewardClaims.AsNoTracking()
                .Where(claim => rewardClaimIds.Contains(claim.Id) &&
                    claim.CustomerId == command.CustomerId.Value)
                .ToListAsync(cancellationToken);
            if (rewardClaims.Count != rewardClaimIds.Count)
                throw new ArgumentException("One or more of the selected rewards are not available for this customer.");

            foreach (var claim in rewardClaims)
            {
                if (claim.Status == LoyaltyRewardClaim.UsedStatus)
                    throw new ArgumentException($"{claim.RewardName} has already been used by another sale.");
                if (claim.Status == LoyaltyRewardClaim.ReservedStatus &&
                    (claim.ReservationId != command.RewardReservationId ||
                        claim.ReservedByUserId != command.CashierUserId))
                    throw new ArgumentException(
                        $"{claim.RewardName} is reserved by another sale. Refresh the customer's rewards and try again.");
                if (claim.Status != LoyaltyRewardClaim.AvailableStatus &&
                    claim.Status != LoyaltyRewardClaim.ReservedStatus)
                    throw new ArgumentException($"{claim.RewardName} is not available.");
                if (claim.DiscountAmount <= 0)
                    throw new ArgumentException($"{claim.RewardName} has no discount value.");
            }
        }

        var productIds = command.Lines.Select(line => line.ProductId).ToList();

        var products = await db.Products
            .Where(product => productIds.Contains(product.Id) && product.IsActive)
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        if (products.Count != productIds.Count)
            throw new ArgumentException("One or more products do not exist or are inactive.");

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        var promotionPrices = await promotionPricing.CalculateAsync(
            command.BranchId,
            command.CustomerId,
            command.Lines.Select(line => new PromotionPricingInput(
                line.ProductId, line.Quantity, products[line.ProductId].UnitPrice)).ToArray(),
            cancellationToken: cancellationToken);
        var promotionByProduct = promotionPrices.ToDictionary(line => line.ProductId);

        foreach (var line in command.Lines.OrderBy(line => line.ProductId))
        {
            var rowsUpdated = await db.BranchProductStocks
                .Where(stock =>
                    stock.BranchId == command.BranchId &&
                    stock.ProductId == line.ProductId &&
                    stock.QuantityOnHand >= line.Quantity)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        stock => stock.QuantityOnHand,
                        stock => stock.QuantityOnHand - line.Quantity),
                    cancellationToken);

            if (rowsUpdated != 1)
            {
                var sku = products[line.ProductId].Sku;
                throw new ArgumentException(
                    $"Not enough stock for {sku} at the selected branch.");
            }
        }

        var saleLines = command.Lines.Select(line =>
        {
            var product = products[line.ProductId];

            return new SaleLine
            {
                ProductId = product.Id,
                Quantity = line.Quantity,
                UnitPrice = product.UnitPrice,
                PromotionId = promotionByProduct[line.ProductId].PromotionId,
                PromotionName = promotionByProduct[line.ProductId].PromotionName,
                PromotionDiscountPerUnit = promotionByProduct[line.ProductId].DiscountPerUnit,
                PromotionDiscountAmount = promotionByProduct[line.ProductId].DiscountAmount,
                LineTotal = product.UnitPrice * line.Quantity
            };
        }).ToList();

        var subtotal = saleLines.Sum(line => line.LineTotal);
        var promotionDiscount = saleLines.Sum(line => line.PromotionDiscountAmount);
        var rewardDiscount = rewardClaims.Sum(claim => claim.DiscountAmount);
        var totalDiscount = command.DiscountAmount + rewardDiscount + promotionDiscount;
        if (totalDiscount > subtotal)
            throw new ArgumentException("Discount cannot exceed the sale subtotal.");
        if (totalDiscount == subtotal)
            throw new ArgumentException("The discount must leave an amount due for payment.");

        var rewardNames = string.Join(", ", rewardClaims.Select(claim => claim.RewardName));
        var discountReason = command.DiscountReason?.Trim() ?? string.Empty;
        var promotionNames = saleLines.Where(line => line.PromotionName is not null)
            .Select(line => line.PromotionName!).Distinct().ToArray();
        if (promotionNames.Length > 0)
        {
            var promotionText = string.Join(", ", promotionNames);
            discountReason = string.IsNullOrWhiteSpace(discountReason)
                ? $"Promotions: {promotionText}"
                : $"{discountReason} · Promotions: {promotionText}";
        }
        if (rewardClaims.Count > 0)
        {
            var rewardText = RewardLabel(rewardNames);
            discountReason = string.IsNullOrWhiteSpace(discountReason)
                ? $"Rewards: {rewardText}"
                : $"{discountReason} · Rewards: {rewardText}";
        }
        if (discountReason.Length > 500)
            throw new ArgumentException("Discount reason must be 500 characters or fewer.");

        var saleNumber =
            $"TF-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8]}";

        var sale = new Sale
        {
            SaleNumber = saleNumber,
            BranchId = command.BranchId,
            CashierShiftId = command.CashierShiftId,
            CashierUserId = command.CashierUserId,
            CustomerId = command.CustomerId,
            DiscountAmount = totalDiscount,
            DiscountReason = discountReason,
            TotalAmount = subtotal - totalDiscount,
            RewardClaimId = rewardClaims.Count > 0 ? rewardClaims[0].Id : null,
            RewardDiscountAmount = rewardDiscount,
            RewardName = RewardLabel(rewardNames),
            PromotionDiscountAmount = promotionDiscount,
            Lines = saleLines,
            Payments = command.Payments.Select(payment => new SalePayment
            {
                Method = payment.Method,
                Amount = payment.Amount
            }).ToList()
        };

        if (sale.Payments.Sum(payment => payment.Amount) != sale.TotalAmount)
        {
            throw new ArgumentException(
                "Payment amounts must add up to the sale total.");
        }

        foreach (var rewardClaim in rewardClaims)
        {
            // The conditional update is what makes applying a claim safe under two tills at once:
            // only one request can move the claim to Used and link its sale. A reserved claim is
            // only taken when this sale made the reservation.
            var claimId = rewardClaim.Id;
            var claimed = await db.LoyaltyRewardClaims
                .Where(claim => claim.Id == claimId &&
                    claim.CustomerId == command.CustomerId!.Value &&
                    (claim.Status == LoyaltyRewardClaim.AvailableStatus ||
                        (claim.Status == LoyaltyRewardClaim.ReservedStatus &&
                            claim.ReservationId == command.RewardReservationId &&
                            claim.ReservedByUserId == command.CashierUserId)))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(claim => claim.Status, LoyaltyRewardClaim.UsedStatus)
                    .SetProperty(claim => claim.SaleId, sale.Id)
                    .SetProperty(claim => claim.UsedAtUtc, sale.OccurredAtUtc)
                    .SetProperty(claim => claim.UsedByUserId, command.CashierUserId)
                    .SetProperty(claim => claim.ReservationId, (Guid?)null)
                    .SetProperty(claim => claim.ReservedAtUtc, (DateTime?)null)
                    .SetProperty(claim => claim.ReservedByUserId, (Guid?)null),
                    cancellationToken);
            if (claimed != 1)
                throw new ArgumentException($"{rewardClaim.RewardName} has already been used by another sale.");
        }

        db.Sales.Add(sale);
        foreach (var line in sale.Lines)
        {
            db.InventoryStockMovements.Add(new ThreadFlow.Domain.Modules.Inventory.InventoryStockMovement
            {
                Type = "Sale",
                BranchId = command.BranchId,
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                QuantityChange = -line.Quantity,
                Reference = saleNumber,
                Notes = "Stock reduced by completed sale.",
                PerformedByUserId = command.CashierUserId,
                OccurredAtUtc = sale.OccurredAtUtc
            });
        }
        await db.SaveChangesAsync(cancellationToken);

        // Earning happens in the same transaction as the sale, so a completed sale and its points
        // are recorded together. The service awards nothing when the policy is off, and its ledger
        // index keeps a sale from earning twice.
        await loyalty.AwardSaleAsync(sale, command.CashierUserId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return sale;
    }

    /// <summary>The reward names live in a 500-character column; a long stack is trimmed to fit.</summary>
    private static string? RewardLabel(string names) =>
        names.Length == 0 ? null : names.Length <= 500 ? names : $"{names[..497]}…";
}
