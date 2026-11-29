using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;

public sealed record LoyaltyTransactionView(
    Guid Id,
    string Type,
    int Points,
    int BalanceAfter,
    string Source,
    string Reference,
    string? Reason,
    DateTime OccurredAtUtc,
    string? PerformedBy);

public sealed record LoyaltyRewardView(
    Guid Id,
    string Name,
    string? Description,
    int PointsCost,
    bool IsActive,
    DateTime UpdatedAtUtc);

public sealed record LoyaltyPolicyView(
    bool EarningEnabled,
    decimal PointsPerCurrencyUnit,
    decimal MinimumSaleAmount,
    DateTime? UpdatedAtUtc,
    string? UpdatedBy);

public sealed record LoyaltySummary(
    Guid CustomerId,
    string CustomerName,
    int Balance,
    LoyaltyPolicyView Policy,
    IReadOnlyList<LoyaltyTransactionView> Transactions,
    IReadOnlyList<LoyaltyRewardView> Rewards);

public sealed record LoyaltyRewardInput(string? Name, string? Description, int PointsCost, bool IsActive);

public sealed record AwardFromSalesResult(int AwardedPoints, int SalesCount, int Balance);

/// <summary>
/// Loyalty balances are only ever changed through this service, which writes one ledger row for
/// every change. Earning uses the tenant's recorded policy; nothing is awarded when no policy is
/// configured, and a sale can only earn once because its id is unique in the ledger.
/// </summary>
public sealed class LoyaltyService(
    TenantDbContext db,
    MasterDbContext masterDb,
    ICurrentTenantContext currentTenant)
{
    private const string ManualSource = "Manual adjustment";
    private const string SaleSource = "Sale";
    private const string RewardSource = "Reward";

    public async Task<LoyaltySummary> GetSummaryAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var customer = await FindCustomerAsync(customerId, cancellationToken);
        var account = await db.LoyaltyAccounts.AsNoTracking()
            .FirstOrDefaultAsync(item => item.CustomerId == customerId, cancellationToken);
        var policy = await GetPolicyViewAsync(cancellationToken);

        var transactions = account is null
            ? []
            : await db.LoyaltyTransactions.AsNoTracking()
                .Where(transaction => transaction.CustomerId == customerId)
                .OrderByDescending(transaction => transaction.OccurredAtUtc)
                .Take(300)
                .ToListAsync(cancellationToken);

        var names = await UserNamesAsync(transactions, cancellationToken);
        var rewards = await db.LoyaltyRewards.AsNoTracking()
            .Where(reward => reward.IsActive)
            .OrderBy(reward => reward.PointsCost)
            .ThenBy(reward => reward.Name)
            .ToListAsync(cancellationToken);

        return new LoyaltySummary(
            customer.Id,
            customer.Name,
            account?.PointsBalance ?? 0,
            policy,
            transactions.Select(transaction => ToView(transaction, names)).ToList(),
            rewards.Select(ToView).ToList());
    }

    public Task<LoyaltyPolicyView> GetPolicyAsync(CancellationToken cancellationToken = default) =>
        GetPolicyViewAsync(cancellationToken);

    public async Task<LoyaltyPolicyView> SavePolicyAsync(
        bool earningEnabled,
        decimal pointsPerCurrencyUnit,
        decimal minimumSaleAmount,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        if (pointsPerCurrencyUnit is < 0 or > 1000)
            throw new ArgumentException("The earning rate must be between 0 and 1000 points per currency unit.");
        if (minimumSaleAmount < 0)
            throw new ArgumentException("The minimum sale amount cannot be negative.");
        if (earningEnabled && pointsPerCurrencyUnit <= 0)
            throw new ArgumentException("Set an earning rate above zero before switching earning on.");

        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);
        var policy = await db.LoyaltyPolicies.FirstOrDefaultAsync(cancellationToken);
        if (policy is null)
        {
            policy = new LoyaltyPolicy();
            db.LoyaltyPolicies.Add(policy);
        }

        policy.EarningEnabled = earningEnabled;
        policy.PointsPerCurrencyUnit = decimal.Round(pointsPerCurrencyUnit, 4);
        policy.MinimumSaleAmount = decimal.Round(minimumSaleAmount, 2);
        policy.UpdatedByUserId = userId;
        policy.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetPolicyViewAsync(cancellationToken);
    }

    public async Task<LoyaltySummary> AdjustAsync(
        Guid customerId,
        int points,
        string? reason,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        if (points == 0)
            throw new ArgumentException("Enter a non-zero number of points.");

        var trimmedReason = reason?.Trim() ?? string.Empty;
        if (trimmedReason.Length < 3)
            throw new ArgumentException("Enter the reason for this points adjustment.");
        if (trimmedReason.Length > 500)
            throw new ArgumentException("The adjustment reason must be 500 characters or fewer.");

        await FindCustomerAsync(customerId, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);
        var account = await EnsureAccountAsync(customerId, cancellationToken);
        Apply(account, LoyaltyTransactionType.Adjusted, points, ManualSource,
            $"Manual {points:+0;-0} points", trimmedReason, null, null, userId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetSummaryAsync(customerId, cancellationToken);
    }

    public async Task<LoyaltySummary> RedeemAsync(
        Guid customerId,
        Guid rewardId,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        await FindCustomerAsync(customerId, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);
        var reward = await db.LoyaltyRewards.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == rewardId, cancellationToken)
            ?? throw new ArgumentException("The selected reward does not exist.");
        if (!reward.IsActive)
            throw new ArgumentException("The selected reward is no longer available.");
        if (reward.PointsCost <= 0)
            throw new ArgumentException("The selected reward has no points cost.");

        var account = await EnsureAccountAsync(customerId, cancellationToken);
        if (account.PointsBalance < reward.PointsCost)
            throw new ArgumentException(
                $"The customer has {account.PointsBalance:N0} points; {reward.Name} costs {reward.PointsCost:N0}.");

        Apply(account, LoyaltyTransactionType.Redeemed, -reward.PointsCost, RewardSource,
            reward.Name, null, null, reward.Id, userId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetSummaryAsync(customerId, cancellationToken);
    }

    public async Task<AwardFromSalesResult> AwardFromSalesAsync(
        Guid customerId,
        Guid? branchId,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        await FindCustomerAsync(customerId, cancellationToken);

        var policy = await db.LoyaltyPolicies.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (policy is null)
            throw new ArgumentException(
                "Loyalty earning has not been configured for this company. Set the earning rate first.");
        if (!policy.EarningEnabled)
            throw new ArgumentException(
                "Loyalty earning is switched off. Switch it on in Loyalty settings once the policy is agreed.");

        var salesQuery = db.Sales.AsNoTracking()
            .Where(sale => sale.CustomerId == customerId &&
                sale.Status == "Completed" &&
                sale.TotalAmount >= policy.MinimumSaleAmount);
        if (branchId is Guid selectedBranchId)
            salesQuery = salesQuery.Where(sale => sale.BranchId == selectedBranchId);

        var sales = await salesQuery
            .OrderBy(sale => sale.OccurredAtUtc)
            .ToListAsync(cancellationToken);

        if (sales.Count == 0)
            throw new ArgumentException("This customer has no eligible completed sales yet.");

        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);
        var account = await EnsureAccountAsync(customerId, cancellationToken);
        var alreadyAwarded = await db.LoyaltyTransactions.AsNoTracking()
            .Where(item => item.CustomerId == customerId && item.SaleId != null)
            .Select(item => item.SaleId!.Value)
            .ToListAsync(cancellationToken);

        var awardedPoints = 0;
        var awardedSales = 0;
        foreach (var sale in sales.Where(sale => !alreadyAwarded.Contains(sale.Id)))
        {
            var calculatedPoints = Math.Floor(sale.TotalAmount * policy.PointsPerCurrencyUnit);
            if (calculatedPoints > int.MaxValue)
                throw new ArgumentException($"Sale {sale.SaleNumber} would exceed the supported points limit.");

            var points = (int)calculatedPoints;
            if (points <= 0)
                continue;

            Apply(account, LoyaltyTransactionType.Earned, points, SaleSource,
                sale.SaleNumber, null, sale.Id, null, userId);
            awardedPoints += points;
            awardedSales++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new AwardFromSalesResult(awardedPoints, awardedSales, account.PointsBalance);
    }

    public async Task<List<LoyaltyRewardView>> GetRewardsAsync(CancellationToken cancellationToken = default) =>
        (await db.LoyaltyRewards.AsNoTracking()
            .OrderByDescending(reward => reward.IsActive)
            .ThenBy(reward => reward.PointsCost)
            .ThenBy(reward => reward.Name)
            .ToListAsync(cancellationToken))
        .Select(ToView)
        .ToList();

    public async Task<LoyaltyRewardView> CreateRewardAsync(
        LoyaltyRewardInput input,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        var (name, description, cost) = NormalizeReward(input);
        await EnsureRewardNameAvailableAsync(name, null, cancellationToken);

        var reward = new LoyaltyReward
        {
            Name = name,
            Description = description,
            PointsCost = cost,
            IsActive = input.IsActive,
            CreatedByUserId = userId
        };
        db.LoyaltyRewards.Add(reward);
        await db.SaveChangesAsync(cancellationToken);
        return ToView(reward);
    }

    public async Task<LoyaltyRewardView> UpdateRewardAsync(
        Guid rewardId,
        LoyaltyRewardInput input,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        var (name, description, cost) = NormalizeReward(input);
        var reward = await db.LoyaltyRewards.SingleOrDefaultAsync(item => item.Id == rewardId, cancellationToken)
            ?? throw new ArgumentException("The selected reward does not exist.");

        await EnsureRewardNameAvailableAsync(name, rewardId, cancellationToken);
        reward.Name = name;
        reward.Description = description;
        reward.PointsCost = cost;
        reward.IsActive = input.IsActive;
        reward.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return ToView(reward);
    }

    private async Task<Customer> FindCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        await db.Customers.AsNoTracking()
            .SingleOrDefaultAsync(customer => customer.Id == customerId, cancellationToken)
        ?? throw new ArgumentException("The selected customer does not exist.");

    private async Task<LoyaltyPolicyView> GetPolicyViewAsync(CancellationToken cancellationToken)
    {
        var policy = await db.LoyaltyPolicies.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (policy is null)
            return new LoyaltyPolicyView(false, 0m, 0m, null, null);

        string? updatedBy = null;
        if (policy.UpdatedByUserId is Guid userId)
        {
            updatedBy = await masterDb.Users.AsNoTracking()
                .Where(user => user.TenantId == currentTenant.TenantId && user.Id == userId)
                .Select(user => user.Email ?? user.UserName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new LoyaltyPolicyView(
            policy.EarningEnabled,
            policy.PointsPerCurrencyUnit,
            policy.MinimumSaleAmount,
            policy.UpdatedAtUtc,
            updatedBy);
    }

    private async Task<LoyaltyAccount> EnsureAccountAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var account = await db.LoyaltyAccounts.FirstOrDefaultAsync(
            item => item.CustomerId == customerId, cancellationToken);
        if (account is not null)
            return account;

        account = new LoyaltyAccount { CustomerId = customerId };
        db.LoyaltyAccounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);
        return account;
    }

    private void Apply(
        LoyaltyAccount account,
        LoyaltyTransactionType type,
        int points,
        string source,
        string reference,
        string? reason,
        Guid? saleId,
        Guid? rewardId,
        Guid? userId)
    {
        var computedBalance = (long)account.PointsBalance + points;
        if (computedBalance > int.MaxValue)
            throw new ArgumentException("The points balance cannot exceed the supported limit.");
        var balance = (int)computedBalance;
        if (balance < 0)
            throw new ArgumentException("The points balance cannot go below zero.");

        account.PointsBalance = balance;
        account.UpdatedAtUtc = DateTime.UtcNow;
        db.LoyaltyTransactions.Add(new LoyaltyTransaction
        {
            LoyaltyAccountId = account.Id,
            CustomerId = account.CustomerId,
            Type = type,
            Points = points,
            BalanceAfter = balance,
            Source = source,
            Reference = reference,
            Reason = reason,
            SaleId = saleId,
            RewardId = rewardId,
            PerformedByUserId = userId,
            OccurredAtUtc = DateTime.UtcNow
        });
    }

    private async Task<Dictionary<Guid, string>> UserNamesAsync(
        IEnumerable<LoyaltyTransaction> transactions,
        CancellationToken cancellationToken)
    {
        var ids = transactions
            .Where(transaction => transaction.PerformedByUserId.HasValue)
            .Select(transaction => transaction.PerformedByUserId!.Value)
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
            return [];

        return await masterDb.Users.AsNoTracking()
            .Where(user => user.TenantId == currentTenant.TenantId && ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id,
                user => user.Email ?? user.UserName ?? "Staff account", cancellationToken);
    }

    private static LoyaltyTransactionView ToView(
        LoyaltyTransaction transaction,
        IReadOnlyDictionary<Guid, string> names) =>
        new(
            transaction.Id,
            transaction.Type.ToString(),
            transaction.Points,
            transaction.BalanceAfter,
            transaction.Source,
            transaction.Reference,
            transaction.Reason,
            transaction.OccurredAtUtc,
            transaction.PerformedByUserId is Guid userId && names.TryGetValue(userId, out var name) ? name : null);

    private static LoyaltyRewardView ToView(LoyaltyReward reward) =>
        new(reward.Id, reward.Name, reward.Description, reward.PointsCost, reward.IsActive, reward.UpdatedAtUtc);

    private static (string Name, string? Description, int PointsCost) NormalizeReward(LoyaltyRewardInput input)
    {
        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
            throw new ArgumentException("Enter the reward name.");
        if (name.Length > 120)
            throw new ArgumentException("The reward name must be 120 characters or fewer.");
        if (input.PointsCost <= 0 || input.PointsCost > 1_000_000)
            throw new ArgumentException("The points cost must be between 1 and 1,000,000.");

        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (description is { Length: > 500 })
            throw new ArgumentException("The reward description must be 500 characters or fewer.");

        return (name, description, input.PointsCost);
    }

    private async Task EnsureRewardNameAvailableAsync(
        string name,
        Guid? excludeRewardId,
        CancellationToken cancellationToken)
    {
        var exists = await db.LoyaltyRewards.AsNoTracking().AnyAsync(
            reward => reward.Id != excludeRewardId &&
                reward.Name.ToLower() == name.ToLower(),
            cancellationToken);
        if (exists)
            throw new ArgumentException("Another reward already uses that name.");
    }
}
