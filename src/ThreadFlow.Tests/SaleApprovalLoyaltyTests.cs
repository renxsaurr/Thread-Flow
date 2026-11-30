using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;
using Xunit;

namespace ThreadFlow.Tests;

/// <summary>
/// Integration tests over the real EF model and sale approval service: only an approved refund or
/// post-sale discount reverses points, and the reversal is allocated from the points the sale
/// actually earned so repeated partial changes cannot reverse a point twice.
/// </summary>
public sealed class SaleApprovalLoyaltyTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TenantDbContext _db;
    private readonly MasterDbContext _master;
    private readonly CurrentTenantContext _tenant;
    private readonly SaleApprovalService _approvals;
    private readonly Branch _branch;
    private readonly Customer _customer;
    private readonly Product _productA;
    private readonly Product _productB;
    private readonly Guid _requesterId = Guid.NewGuid();
    private readonly Guid _managerId = Guid.NewGuid();

    public SaleApprovalLoyaltyTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _db = new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlite(_connection)
            .Options);
        _db.Database.EnsureCreated();

        _master = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>()
            .UseSqlite(_connection)
            .Options);

        _tenant = new CurrentTenantContext();
        _tenant.Set(Guid.NewGuid(), "TEST", "Small", "ThreadFlow_Tests");

        _approvals = new SaleApprovalService(_db, _master, _tenant);

        _branch = new Branch { Code = "MAIN", Name = "Main Branch", IsActive = true };
        _customer = new Customer { Name = "Loyal Customer", Phone = "1", Email = "loyal@example.test" };
        _productA = new Product
        {
            Sku = "SKU-A",
            Name = "Shirt",
            UnitPrice = 20m,
            Color = "Blue",
            Size = "M",
            IsActive = true
        };
        _productB = new Product
        {
            Sku = "SKU-B",
            Name = "Jacket",
            UnitPrice = 60m,
            Color = "Black",
            Size = "L",
            IsActive = true
        };
        _db.AddRange(_branch, _customer, _productA, _productB,
            new BranchProductStock { BranchId = _branch.Id, ProductId = _productA.Id, QuantityOnHand = 20 },
            new BranchProductStock { BranchId = _branch.Id, ProductId = _productB.Id, QuantityOnHand = 20 });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Submitting_a_request_changes_nothing()
    {
        var sale = await SeedSaleAsync();
        var request = await RequestRefundAsync(sale, line: null, quantity: 3);

        Assert.Equal(SaleApprovalRequest.PendingStatus, request.Status);
        Assert.Equal(10, await BalanceAsync());
        Assert.Empty(await ReversalsAsync(sale.Id));
        Assert.Equal("Completed", (await LoadSaleAsync(sale.Id)).Status);
    }

    [Fact]
    public async Task Approved_partial_refund_reverses_only_the_points_for_that_value()
    {
        var sale = await SeedSaleAsync();
        var lineA = sale.Lines.Single(item => item.ProductId == _productA.Id);
        var request = await RequestRefundAsync(sale, lineA.Id, quantity: 1);

        await DecideAsync(request.Id);

        Assert.Equal(8, await BalanceAsync());
        var reversal = Assert.Single(await ReversalsAsync(sale.Id));
        Assert.Equal(-2, reversal.Points);
        Assert.Equal(8, reversal.BalanceAfter);
        Assert.Equal("Refund approval", reversal.Source);
        Assert.Equal(_managerId, reversal.PerformedByUserId);
        Assert.Contains(sale.SaleNumber, reversal.Reference);
        Assert.Contains(request.Number, reversal.Reference);

        // The original earning row is untouched and still nets ten points for the sale.
        var earned = await _db.LoyaltyTransactions.AsNoTracking()
            .SingleAsync(item => item.SaleId == sale.Id && item.Points > 0);
        Assert.Equal(10, earned.Points);

        var saleReturn = await _db.SaleReturns.AsNoTracking().SingleAsync(item => item.SaleId == sale.Id);
        Assert.Equal(20m, saleReturn.RefundAmount);
        Assert.Equal(request.Id, (await _db.SaleApprovalRequests.AsNoTracking()
            .SingleAsync(item => item.Id == request.Id)).Id);
    }

    [Fact]
    public async Task Successive_partial_refunds_accumulate_and_full_refund_reverses_the_rest()
    {
        var sale = await SeedSaleAsync();
        var lineA = sale.Lines.Single(item => item.ProductId == _productA.Id);
        var lineB = sale.Lines.Single(item => item.ProductId == _productB.Id);

        await DecideAsync((await RequestRefundAsync(sale, lineA.Id, 1)).Id);
        Assert.Equal(8, await BalanceAsync());

        await DecideAsync((await RequestRefundAsync(sale, lineB.Id, 1)).Id);
        Assert.Equal(2, await BalanceAsync());

        await DecideAsync((await RequestRefundAsync(sale, lineA.Id, 1)).Id);

        Assert.Equal(0, await BalanceAsync());
        var reversals = await ReversalsAsync(sale.Id);
        Assert.Equal([-2, -6, -2], reversals.Select(item => item.Points).ToArray());
        Assert.Equal(10, -reversals.Sum(item => item.Points));

        var saved = await LoadSaleAsync(sale.Id);
        Assert.Equal("Refunded", saved.Status);
        await Assert.ThrowsAsync<ArgumentException>(() => RequestRefundAsync(sale, lineA.Id, 1));
    }

    [Fact]
    public async Task Approved_discount_and_later_refund_share_the_same_point_budget()
    {
        var sale = await SeedSaleAsync();
        var discount = await RequestDiscountAsync(sale, 25m);

        await DecideAsync(discount.Id);

        var discounted = await LoadSaleAsync(sale.Id);
        Assert.Equal(25m, discounted.DiscountAmount);
        Assert.Equal(75m, discounted.TotalAmount);
        Assert.Equal(8, await BalanceAsync());

        var refund = await RequestRefundAsync(sale, line: null, quantity: 3);
        Assert.Equal(50m, refund.RequestedAmount);
        await DecideAsync(refund.Id);

        Assert.Equal(0, await BalanceAsync());
        Assert.Equal(10, -(await ReversalsAsync(sale.Id)).Sum(item => item.Points));
        Assert.Equal(2, (await ReversalsAsync(sale.Id)).Count);
    }

    [Fact]
    public async Task A_later_policy_change_does_not_rewrite_the_old_sale_reversal()
    {
        var sale = await SeedSaleAsync();
        var policy = await _db.LoyaltyPolicies.SingleAsync();
        policy.PointsPerCurrencyUnit = 1m;
        await _db.SaveChangesAsync();

        var lineB = sale.Lines.Single(item => item.ProductId == _productB.Id);
        await DecideAsync((await RequestRefundAsync(sale, lineB.Id, 1)).Id);

        Assert.Equal(4, await BalanceAsync());
        Assert.Equal(-6, Assert.Single(await ReversalsAsync(sale.Id)).Points);
    }

    [Fact]
    public async Task Rejected_and_cancelled_requests_leave_points_unchanged()
    {
        var sale = await SeedSaleAsync();

        var rejected = await RequestRefundAsync(sale, line: null, quantity: 3);
        await DecideAsync(rejected.Id, approve: false);

        var cancelled = await RequestRefundAsync(sale, line: null, quantity: 3);
        await _approvals.CancelAsync(cancelled.Id, _branch.Id, _requesterId);

        Assert.Equal(10, await BalanceAsync());
        Assert.Empty(await ReversalsAsync(sale.Id));
        Assert.Empty(await _db.SaleReturns.AsNoTracking().Where(item => item.SaleId == sale.Id).ToListAsync());
        Assert.Equal("Completed", (await LoadSaleAsync(sale.Id)).Status);
        Assert.Equal(SaleApprovalRequest.CancelledStatus,
            (await _db.SaleApprovalRequests.AsNoTracking().SingleAsync(item => item.Id == cancelled.Id)).Status);
    }

    [Fact]
    public async Task Repeated_decision_is_rejected_and_does_not_reverse_twice()
    {
        var sale = await SeedSaleAsync();
        var request = await RequestRefundAsync(sale, line: null, quantity: 3);
        await DecideAsync(request.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => DecideAsync(request.Id));

        Assert.Equal(0, await BalanceAsync());
        Assert.Single(await ReversalsAsync(sale.Id));
    }

    [Fact]
    public async Task Void_reverses_the_sale_points_and_restores_its_reward_claim()
    {
        var sale = await SeedSaleAsync();
        var reward = new LoyaltyReward
        {
            Name = "Free tote",
            PointsCost = 100,
            DiscountAmount = 10m,
            IsActive = true
        };
        var claim = new LoyaltyRewardClaim
        {
            CustomerId = _customer.Id,
            RewardId = reward.Id,
            RewardName = reward.Name,
            PointsCost = reward.PointsCost,
            DiscountAmount = reward.DiscountAmount,
            Status = LoyaltyRewardClaim.UsedStatus,
            SaleId = sale.Id,
            UsedAtUtc = DateTime.UtcNow,
            UsedByUserId = _requesterId
        };
        _db.AddRange(reward, claim);
        await _db.SaveChangesAsync();

        var request = await _approvals.CreateAsync(
            new CreateSaleApprovalCommand(
                sale.Id, _branch.Id, SaleApprovalRequest.VoidType, null, 0, 0m,
                "Customer returned the whole purchase", _requesterId),
            CancellationToken.None);
        await DecideAsync(request.Id);

        Assert.Equal(0, await BalanceAsync());
        var reversal = Assert.Single(await ReversalsAsync(sale.Id));
        Assert.Equal(-10, reversal.Points);
        Assert.Equal("Void approval", reversal.Source);

        var savedClaim = await _db.LoyaltyRewardClaims.AsNoTracking()
            .SingleAsync(item => item.Id == claim.Id);
        Assert.Equal(LoyaltyRewardClaim.AvailableStatus, savedClaim.Status);
        Assert.Null(savedClaim.SaleId);
        Assert.Equal("Voided", (await LoadSaleAsync(sale.Id)).Status);

        await Assert.ThrowsAsync<ArgumentException>(() => RequestRefundAsync(sale, null, 3));
        Assert.Single(await ReversalsAsync(sale.Id));
    }

    [Fact]
    public async Task Points_already_spent_limit_the_reversal_to_the_current_balance()
    {
        var sale = await SeedSaleAsync(balanceOverride: 3);

        await DecideAsync((await RequestRefundAsync(sale, line: null, quantity: 3)).Id);

        Assert.Equal(0, await BalanceAsync());
        var reversal = Assert.Single(await ReversalsAsync(sale.Id));
        Assert.Equal(-3, reversal.Points);
        Assert.Equal(0, reversal.BalanceAfter);
        Assert.Contains("limited", reversal.Reason, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<Sale> SeedSaleAsync(decimal rate = 0.1m, int? balanceOverride = null)
    {
        var sale = new Sale
        {
            SaleNumber = $"TF-TEST-{Guid.NewGuid():N}"[..20],
            BranchId = _branch.Id,
            CashierUserId = _requesterId,
            CustomerId = _customer.Id,
            Status = "Completed",
            Lines =
            [
                new SaleLine
                {
                    ProductId = _productA.Id,
                    Quantity = 2,
                    UnitPrice = _productA.UnitPrice,
                    LineTotal = _productA.UnitPrice * 2
                },
                new SaleLine
                {
                    ProductId = _productB.Id,
                    Quantity = 1,
                    UnitPrice = _productB.UnitPrice,
                    LineTotal = _productB.UnitPrice
                }
            ]
        };
        sale.TotalAmount = sale.Lines.Sum(item => item.LineTotal);

        var policy = await _db.LoyaltyPolicies.FirstOrDefaultAsync();
        if (policy is null)
        {
            policy = new LoyaltyPolicy();
            _db.LoyaltyPolicies.Add(policy);
        }
        policy.EarningEnabled = true;
        policy.PointsPerCurrencyUnit = rate;
        policy.MinimumSaleAmount = 0m;

        _db.Sales.Add(sale);

        var earned = (int)Math.Floor(sale.TotalAmount * rate);
        var balance = balanceOverride ?? earned;
        var account = new LoyaltyAccount
        {
            CustomerId = _customer.Id,
            PointsBalance = balance
        };
        _db.LoyaltyAccounts.Add(account);
        _db.LoyaltyTransactions.Add(new LoyaltyTransaction
        {
            LoyaltyAccountId = account.Id,
            CustomerId = _customer.Id,
            Type = LoyaltyTransactionType.Earned,
            Points = earned,
            BalanceAfter = balance,
            Source = "Sale",
            Reference = sale.SaleNumber,
            SaleId = sale.Id,
            PerformedByUserId = _requesterId,
            OccurredAtUtc = sale.OccurredAtUtc
        });

        await _db.SaveChangesAsync();
        return sale;
    }

    private Task<SaleApprovalRequest> RequestRefundAsync(Sale sale, Guid? line, int quantity) =>
        _approvals.CreateAsync(
            new CreateSaleApprovalCommand(
                sale.Id, _branch.Id, SaleApprovalRequest.RefundType, line, quantity, 0m,
                "Customer returned the item", _requesterId),
            CancellationToken.None);

    private Task<SaleApprovalRequest> RequestDiscountAsync(Sale sale, decimal amount) =>
        _approvals.CreateAsync(
            new CreateSaleApprovalCommand(
                sale.Id, _branch.Id, SaleApprovalRequest.DiscountType, null, 0, amount,
                "Goodwill discount agreed with the customer", _requesterId),
            CancellationToken.None);

    private Task<SaleApprovalRequest> DecideAsync(Guid requestId, bool approve = true) =>
        _approvals.DecideAsync(
            new DecideSaleApprovalCommand(
                requestId, _branch.Id, _managerId, approve,
                approve ? "Checked with the customer" : "Not warranted"),
            CancellationToken.None);

    private Task<Sale> LoadSaleAsync(Guid saleId) =>
        _db.Sales.AsNoTracking().SingleAsync(item => item.Id == saleId);

    private Task<int> BalanceAsync() =>
        _db.LoyaltyAccounts.AsNoTracking()
            .Where(item => item.CustomerId == _customer.Id)
            .Select(item => item.PointsBalance)
            .SingleAsync();

    private Task<List<LoyaltyTransaction>> ReversalsAsync(Guid saleId) =>
        _db.LoyaltyTransactions.AsNoTracking()
            .Where(item => item.SaleId == saleId && item.Points < 0)
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync();

    public void Dispose()
    {
        _db.Dispose();
        _master.Dispose();
        _connection.Dispose();
    }
}
