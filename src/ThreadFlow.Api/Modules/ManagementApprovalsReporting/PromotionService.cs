using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record SavePromotionCommand(
    string? Name,
    string? Description,
    string? Scope,
    Guid? BranchId,
    Guid? ProductId,
    string? DiscountType,
    decimal DiscountValue,
    string? Eligibility,
    DateTime EffectiveFromUtc,
    DateTime EffectiveToUtc,
    bool IsActive);

public sealed record PromotionRow(
    Guid Id,
    string Name,
    string Description,
    string Scope,
    Guid? BranchId,
    string? BranchName,
    Guid? ProductId,
    string? ProductLabel,
    string DiscountType,
    decimal DiscountValue,
    string Eligibility,
    DateTime EffectiveFromUtc,
    DateTime EffectiveToUtc,
    bool IsActive,
    string Status,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record PromotionProductRow(Guid Id, string Sku, string Name, decimal UnitPrice, bool IsActive);

internal sealed record NormalizedPromotion(
    string Name,
    string Description,
    string Scope,
    Guid? BranchId,
    Guid? ProductId,
    string DiscountType,
    decimal DiscountValue,
    string Eligibility,
    DateTime EffectiveFromUtc,
    DateTime EffectiveToUtc,
    bool IsActive);

/// <summary>
/// Company selling-price promotions. The catalog itself is still maintained by Inventory/Purchasing;
/// this service only records the discount, its scope, its eligibility and its effective window.
/// It deliberately does not touch the post-sale discount approval queue.
/// </summary>
public sealed class PromotionService(TenantDbContext db)
{
    public async Task<IReadOnlyList<PromotionRow>> GetAsync(
        bool includeInactive,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var query = db.Promotions.AsNoTracking().AsQueryable();
        if (!includeInactive)
            query = query.Where(promotion => promotion.IsActive);
        if (branchId is Guid selected)
            query = query.Where(promotion =>
                promotion.Scope == Promotion.CompanyScope || promotion.BranchId == selected);

        var promotions = await query
            .OrderByDescending(promotion => promotion.IsActive)
            .ThenBy(promotion => promotion.EffectiveFromUtc)
            .Take(400)
            .ToListAsync(cancellationToken);

        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);
        var products = await db.Products.AsNoTracking()
            .ToDictionaryAsync(
                product => product.Id,
                product => $"{product.Sku} · {product.Name}",
                cancellationToken);

        return promotions.Select(promotion => ToRow(promotion, branchNames, products)).ToList();
    }

    public async Task<IReadOnlyList<PromotionProductRow>> GetProductsAsync(
        CancellationToken cancellationToken = default) =>
        await db.Products.AsNoTracking()
            .OrderBy(product => product.Name)
            .Select(product => new PromotionProductRow(
                product.Id, product.Sku, product.Name, product.UnitPrice, product.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<PromotionRow> CreateAsync(
        SavePromotionCommand command,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        var normalized = await NormalizeAsync(command, existing: null, cancellationToken);
        var promotion = new Promotion
        {
            Name = normalized.Name,
            Description = normalized.Description,
            Scope = normalized.Scope,
            BranchId = normalized.BranchId,
            ProductId = normalized.ProductId,
            DiscountType = normalized.DiscountType,
            DiscountValue = normalized.DiscountValue,
            Eligibility = normalized.Eligibility,
            EffectiveFromUtc = normalized.EffectiveFromUtc,
            EffectiveToUtc = normalized.EffectiveToUtc,
            IsActive = normalized.IsActive,
            CreatedByUserId = actorUserId,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        db.Promotions.Add(promotion);
        await db.SaveChangesAsync(cancellationToken);
        return await GetRowAsync(promotion.Id, cancellationToken);
    }

    public async Task<PromotionRow> UpdateAsync(
        Guid id,
        SavePromotionCommand command,
        CancellationToken cancellationToken = default)
    {
        var promotion = await db.Promotions
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The promotion does not exist.");

        var normalized = await NormalizeAsync(command, promotion, cancellationToken);
        promotion.Name = normalized.Name;
        promotion.Description = normalized.Description;
        promotion.Scope = normalized.Scope;
        promotion.BranchId = normalized.BranchId;
        promotion.ProductId = normalized.ProductId;
        promotion.DiscountType = normalized.DiscountType;
        promotion.DiscountValue = normalized.DiscountValue;
        promotion.Eligibility = normalized.Eligibility;
        promotion.EffectiveFromUtc = normalized.EffectiveFromUtc;
        promotion.EffectiveToUtc = normalized.EffectiveToUtc;
        promotion.IsActive = normalized.IsActive;
        promotion.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
        return await GetRowAsync(promotion.Id, cancellationToken);
    }

    /// <summary>Turns a promotion on or off. Repeated calls with the same state are harmless.</summary>
    public async Task<PromotionRow> SetActiveAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var promotion = await db.Promotions
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The promotion does not exist.");

        if (promotion.IsActive != isActive)
        {
            promotion.IsActive = isActive;
            promotion.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return await GetRowAsync(promotion.Id, cancellationToken);
    }

    private async Task<PromotionRow> GetRowAsync(Guid id, CancellationToken cancellationToken)
    {
        var promotion = await db.Promotions.AsNoTracking()
            .SingleAsync(item => item.Id == id, cancellationToken);
        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);
        var products = await db.Products.AsNoTracking()
            .ToDictionaryAsync(
                product => product.Id,
                product => $"{product.Sku} · {product.Name}",
                cancellationToken);
        return ToRow(promotion, branchNames, products);
    }

    private static PromotionRow ToRow(
        Promotion promotion,
        IReadOnlyDictionary<Guid, string> branchNames,
        IReadOnlyDictionary<Guid, string> products) =>
        new(
            promotion.Id,
            promotion.Name,
            promotion.Description,
            promotion.Scope,
            promotion.BranchId,
            promotion.BranchId is Guid branchId
                ? branchNames.GetValueOrDefault(branchId, "Branch removed")
                : null,
            promotion.ProductId,
            promotion.ProductId is Guid productId
                ? products.GetValueOrDefault(productId, "Product removed")
                : "Whole catalog",
            promotion.DiscountType,
            promotion.DiscountValue,
            promotion.Eligibility,
            promotion.EffectiveFromUtc,
            promotion.EffectiveToUtc,
            promotion.IsActive,
            Promotion.StatusFor(promotion, DateTime.UtcNow),
            promotion.CreatedAtUtc,
            promotion.UpdatedAtUtc);

    private async Task<NormalizedPromotion> NormalizeAsync(
        SavePromotionCommand command,
        Promotion? existing,
        CancellationToken cancellationToken)
    {
        var name = command.Name?.Trim() ?? string.Empty;
        if (name.Length is < 3 or > 120)
            throw new ArgumentException("The promotion name must be 3 to 120 characters.");

        var description = command.Description?.Trim() ?? string.Empty;
        if (description.Length > 500)
            throw new ArgumentException("The description must be 500 characters or fewer.");

        var scope = string.Equals(command.Scope?.Trim(), Promotion.BranchScope,
            StringComparison.OrdinalIgnoreCase)
            ? Promotion.BranchScope
            : Promotion.CompanyScope;
        Guid? branchId = null;
        if (scope == Promotion.BranchScope)
        {
            if (command.BranchId is not Guid selectedBranch)
                throw new ArgumentException("Choose the branch the promotion applies to.");
            if (!await db.Branches.AnyAsync(branch => branch.Id == selectedBranch, cancellationToken))
                throw new ArgumentException("The selected branch does not exist.");
            branchId = selectedBranch;
        }

        Guid? productId = null;
        if (command.ProductId is Guid selectedProduct)
        {
            if (!await db.Products.AnyAsync(product => product.Id == selectedProduct, cancellationToken))
                throw new ArgumentException("The selected product does not exist.");
            productId = selectedProduct;
        }

        var discountType = string.Equals(command.DiscountType?.Trim(), Promotion.AmountDiscount,
            StringComparison.OrdinalIgnoreCase)
            ? Promotion.AmountDiscount
            : Promotion.PercentDiscount;
        var value = decimal.Round(command.DiscountValue, 2);
        if (discountType == Promotion.PercentDiscount && (value <= 0 || value > 100))
            throw new ArgumentException("A percentage promotion must be greater than 0 and at most 100.");
        if (discountType == Promotion.AmountDiscount && value <= 0)
            throw new ArgumentException("An amount promotion must be greater than 0.");

        var eligibility = string.Equals(command.Eligibility?.Trim(), Promotion.LoyaltyMembers,
            StringComparison.OrdinalIgnoreCase)
            ? Promotion.LoyaltyMembers
            : Promotion.AllCustomers;

        var from = command.EffectiveFromUtc.Kind == DateTimeKind.Unspecified
            ? command.EffectiveFromUtc
            : command.EffectiveFromUtc.ToUniversalTime();
        var to = command.EffectiveToUtc.Kind == DateTimeKind.Unspecified
            ? command.EffectiveToUtc
            : command.EffectiveToUtc.ToUniversalTime();
        if (from >= to)
            throw new ArgumentException("The promotion start must be earlier than its end.");

        return new NormalizedPromotion(
            name, description, scope, branchId, productId, discountType, value, eligibility,
            from, to, command.IsActive);
    }
}
