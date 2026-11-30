using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.Sales;

public sealed record PromotionPricingInput(Guid ProductId, int Quantity, decimal UnitPrice);
public sealed record PromotionLinePrice(
    Guid ProductId,
    int Quantity,
    decimal UnitPrice,
    Guid? PromotionId,
    string? PromotionName,
    string? DiscountType,
    decimal DiscountValue,
    decimal DiscountPerUnit,
    decimal DiscountAmount);

/// <summary>Quotes active selling promotions without changing the catalog's configured prices.</summary>
public sealed class PromotionPricingService(TenantDbContext db)
{
    public async Task<IReadOnlyList<PromotionLinePrice>> CalculateAsync(
        Guid branchId,
        Guid? customerId,
        IReadOnlyCollection<PromotionPricingInput> lines,
        DateTime? nowUtc = null,
        CancellationToken cancellationToken = default)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var loyaltyMember = customerId is not null;
        var promotions = await db.Promotions.AsNoTracking()
            .Where(promotion => promotion.IsActive &&
                promotion.EffectiveFromUtc <= now && promotion.EffectiveToUtc >= now &&
                (promotion.Scope == Promotion.CompanyScope || promotion.BranchId == branchId) &&
                (promotion.Eligibility == Promotion.AllCustomers || loyaltyMember))
            .ToListAsync(cancellationToken);

        return lines.Select(line =>
        {
            var eligible = promotions
                .Where(promotion => promotion.ProductId is null || promotion.ProductId == line.ProductId)
                .Select(promotion =>
                {
                    var perUnit = promotion.DiscountType == Promotion.PercentDiscount
                        ? decimal.Round(line.UnitPrice * promotion.DiscountValue / 100m, 2, MidpointRounding.AwayFromZero)
                        : promotion.DiscountValue;
                    perUnit = Math.Min(line.UnitPrice, Math.Max(0m, perUnit));
                    return (Promotion: promotion, PerUnit: perUnit);
                })
                .Where(option => option.PerUnit > 0m)
                .OrderByDescending(option => option.PerUnit)
                .ThenBy(option => option.Promotion.Name)
                .ThenBy(option => option.Promotion.Id)
                .FirstOrDefault();

            if (eligible.Promotion is null)
                return new PromotionLinePrice(line.ProductId, line.Quantity, line.UnitPrice,
                    null, null, null, 0m, 0m, 0m);

            var amount = decimal.Round(eligible.PerUnit * line.Quantity, 2, MidpointRounding.AwayFromZero);
            return new PromotionLinePrice(line.ProductId, line.Quantity, line.UnitPrice,
                eligible.Promotion.Id, eligible.Promotion.Name, eligible.Promotion.DiscountType,
                eligible.Promotion.DiscountValue, eligible.PerUnit, amount);
        }).ToArray();
    }

    public async Task<IReadOnlyList<PromotionLinePrice>> QuoteAsync(
        Guid branchId,
        Guid? customerId,
        IReadOnlyCollection<(Guid ProductId, int Quantity)> requestedLines,
        CancellationToken cancellationToken = default)
    {
        if (requestedLines.Count == 0)
            return [];
        if (requestedLines.Any(line => line.Quantity <= 0))
            throw new ArgumentException("Each product quantity must be greater than zero.");
        if (requestedLines.Select(line => line.ProductId).Distinct().Count() != requestedLines.Count)
            throw new ArgumentException("Each product can appear only once in a sale.");
        if (!await db.Branches.AnyAsync(branch => branch.Id == branchId && branch.IsActive, cancellationToken))
            throw new ArgumentException("The selected branch does not exist or is inactive.");
        if (customerId is Guid selectedCustomerId &&
            !await db.Customers.AnyAsync(customer => customer.Id == selectedCustomerId, cancellationToken))
            throw new ArgumentException("The selected customer does not exist.");

        var productIds = requestedLines.Select(line => line.ProductId).ToArray();
        var products = await db.Products.AsNoTracking()
            .Where(product => productIds.Contains(product.Id) && product.IsActive)
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        if (products.Count != productIds.Length)
            throw new ArgumentException("One or more products do not exist or are inactive.");

        var inputs = requestedLines.Select(line => new PromotionPricingInput(
            line.ProductId, line.Quantity, products[line.ProductId].UnitPrice)).ToArray();
        return await CalculateAsync(branchId, customerId, inputs, cancellationToken: cancellationToken);
    }
}
