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
/// Focused tests over the real EF model (SQLite in-memory) for the Tenant Owner/Manager
/// workflow: company-wide approvals, performance and CRM figures, promotions, and retention
/// plans with their audit trail.
/// </summary>
public sealed class TenantOwnerWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SqliteConnection _masterConnection;
    private readonly TenantDbContext _db;
    private readonly MasterDbContext _master;
    private readonly CurrentTenantContext _tenant;
    private readonly Guid _actorId = Guid.NewGuid();

    public TenantOwnerWorkflowTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _db = new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        // The two contexts share no tables, and SQLite EnsureCreated only creates the first
        // model it sees, so the master database gets its own in-memory connection.
        _masterConnection = new SqliteConnection("Data Source=:memory:");
        _masterConnection.Open();
        _master = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>()
            .UseSqlite(_masterConnection).Options);
        _master.Database.EnsureCreated();

        _tenant = new CurrentTenantContext();
        _tenant.Set(Guid.NewGuid(), "TEST", "Medium", "ThreadFlow_Tests");
    }

    public void Dispose()
    {
        _db.Dispose();
        _master.Dispose();
        _connection.Dispose();
        _masterConnection.Dispose();
    }

    // ---- Company operational approvals ----

    [Fact]
    public async Task Company_queue_lists_every_branch_and_decision_approves_the_order()
    {
        var (branchA, orderA) = await SeedOrderAsync("A");
        var (branchB, orderB) = await SeedOrderAsync("B");
        var approvals = new OperationalRequestService(_db, _master, _tenant);

        var requestA = await approvals.CreateAsync(
            new CreateOperationalRequestCommand(
                branchA.Id, BranchOperationalRequest.PurchaseOrderApprovalType,
                "Ready to order", orderA.Id),
            _actorId);
        await approvals.CreateAsync(
            new CreateOperationalRequestCommand(
                branchB.Id, BranchOperationalRequest.PurchaseOrderApprovalType,
                "Ready to order", orderB.Id),
            _actorId);

        var company = await approvals.GetCompanyOrderApprovalsAsync(null, "Pending");
        Assert.Equal(2, company.Count);
        Assert.Contains(company, row => row.BranchId == branchA.Id);
        Assert.Contains(company, row => row.BranchId == branchB.Id);

        var filtered = await approvals.GetCompanyOrderApprovalsAsync(branchA.Id, null);
        Assert.Single(filtered);
        Assert.Equal(branchA.Id, filtered[0].BranchId);

        await approvals.DecideAsync(
            new DecideOperationalRequestCommand(
                requestA.Id, branchA.Id, _actorId, true, "Approved for the branch"),
            CancellationToken.None);

        Assert.Equal("Approved",
            (await _db.PurchaseOrders.AsNoTracking()
                .SingleAsync(order => order.Id == orderA.Id)).Status);
        Assert.Equal(BranchOperationalRequest.ApprovedStatus,
            (await _db.BranchOperationalRequests.AsNoTracking()
                .SingleAsync(request => request.Id == requestA.Id)).Status);

        // A repeated decision on the same request is rejected, not applied twice.
        await Assert.ThrowsAsync<InvalidOperationException>(() => approvals.DecideAsync(
            new DecideOperationalRequestCommand(
                requestA.Id, branchA.Id, _actorId, true, "Second decision")));
    }

    // ---- Company performance ----

    [Fact]
    public async Task Company_performance_sums_branches_and_nets_out_refunds_and_voids()
    {
        var branchA = await SeedBranchAsync("MAIN", "Main Branch");
        var branchB = await SeedBranchAsync("NORTH", "North Branch");
        var product = await SeedProductAsync();

        await SeedSaleAsync(branchA, product, "S-1", 100m, "Completed",
            DateTime.UtcNow.AddDays(-2), customerId: null);
        await SeedSaleAsync(branchB, product, "S-2", 50m, "Completed",
            DateTime.UtcNow.AddDays(-1), customerId: null);
        var voided = await SeedSaleAsync(branchA, product, "S-3", 999m, "Voided",
            DateTime.UtcNow.AddDays(-1), customerId: null);

        var sale = await _db.Sales.AsNoTracking().SingleAsync(item => item.SaleNumber == "S-2");
        _db.SaleReturns.Add(new SaleReturn
        {
            ReturnNumber = "RT-1",
            SaleId = sale.Id,
            BranchId = branchB.Id,
            RecordedByUserId = _actorId,
            OccurredAtUtc = DateTime.UtcNow,
            Reason = "Approved refund",
            RefundAmount = 10m
        });
        await _db.SaveChangesAsync();

        var service = new CompanyPerformanceService(_db, new GetBranchPerformance(_db));
        var report = await service.ExecuteAsync(new CompanyPerformanceQuery(
            new DateTimeOffset(DateTime.UtcNow.AddDays(-7)),
            new DateTimeOffset(DateTime.UtcNow.AddDays(1))));

        Assert.Equal(2, report.SaleCount);
        Assert.Equal(150m, report.GrossSales);
        Assert.Equal(10m, report.RefundAmount);
        Assert.Equal(140m, report.NetSales);
        Assert.Equal(1, report.VoidCount);
        Assert.Equal(999m, report.VoidValue);
        Assert.Equal(2, report.Branches.Count);

        // The voided sale never contributes to gross or net sales.
        Assert.DoesNotContain(report.Details,
            row => row.Reference == voided.SaleNumber && row.Metric == BranchManagerMetricKeys.Sales);

        var onlyNorth = await service.ExecuteAsync(new CompanyPerformanceQuery(
            new DateTimeOffset(DateTime.UtcNow.AddDays(-7)),
            new DateTimeOffset(DateTime.UtcNow.AddDays(1)),
            branchB.Id));
        Assert.Equal(50m, onlyNorth.GrossSales);
        Assert.Single(onlyNorth.Branches);
    }

    [Fact]
    public async Task Company_performance_values_gross_before_discounts_and_counts_a_post_sale_discount_once()
    {
        var branch = await SeedBranchAsync("MAIN", "Main Branch");
        var product = await SeedProductAsync();
        var now = DateTime.UtcNow;

        // A sale stores the amount after every discount (75) and the discount given away (25).
        var discounted = await SeedSaleAsync(branch, product, "S-1", 75m, "Discounted",
            now.AddDays(-2), customerId: null);
        discounted.DiscountAmount = 25m;
        var refunded = await SeedSaleAsync(branch, product, "S-2", 50m, "Completed",
            now.AddDays(-1), customerId: null);

        // One real refund of 10 and the 5 that an approved post-sale discount handed back. The
        // post-sale discount is already inside DiscountAmount, so it must not count as a refund.
        var postSaleDiscountReturn = new SaleReturn
        {
            ReturnNumber = "RT-DISCOUNT",
            SaleId = discounted.Id,
            BranchId = branch.Id,
            RecordedByUserId = _actorId,
            OccurredAtUtc = now.AddDays(-1),
            Reason = "Approved post-sale discount: loyalty gesture",
            RefundAmount = 5m
        };
        _db.SaleReturns.AddRange(postSaleDiscountReturn, new SaleReturn
        {
            ReturnNumber = "RT-REFUND",
            SaleId = refunded.Id,
            BranchId = branch.Id,
            RecordedByUserId = _actorId,
            OccurredAtUtc = now,
            Reason = "Approved refund",
            RefundAmount = 10m
        });
        _db.SaleApprovalRequests.Add(new SaleApprovalRequest
        {
            Number = "SAREQ-1",
            SaleId = discounted.Id,
            BranchId = branch.Id,
            RequestType = SaleApprovalRequest.DiscountType,
            Status = SaleApprovalRequest.ApprovedStatus,
            RequestedAmount = 5m,
            Reason = "Loyalty gesture",
            RequestedByUserId = _actorId,
            DecidedByUserId = _actorId,
            DecidedAtUtc = now,
            ResultSaleReturnId = postSaleDiscountReturn.Id
        });
        await _db.SaveChangesAsync();

        var service = new CompanyPerformanceService(_db, new GetBranchPerformance(_db));
        var report = await service.ExecuteAsync(new CompanyPerformanceQuery(
            new DateTimeOffset(now.AddDays(-7)),
            new DateTimeOffset(now.AddDays(1))));

        Assert.Equal(150m, report.GrossSales);
        Assert.Equal(25m, report.Discounts);
        Assert.Equal(1, report.RefundCount);
        Assert.Equal(10m, report.RefundAmount);
        Assert.Equal(115m, report.NetSales);
        Assert.Equal(2, report.UnitsSold);

        var row = Assert.Single(report.Branches);
        Assert.Equal(report.GrossSales, row.GrossSales);
        Assert.Equal(report.NetSales, row.NetSales);

        // The drill-down keeps the post-sale discount in sales and discounts, never in refunds.
        Assert.Contains(report.Details, detail =>
            detail.Metric == BranchManagerMetricKeys.Refunds && detail.Reference == "RT-REFUND");
        Assert.DoesNotContain(report.Details, detail => detail.Reference == "RT-DISCOUNT");
    }

    // ---- CRM insights ----

    [Fact]
    public async Task Crm_insights_use_non_voided_sales_and_exclude_voids_from_every_figure()
    {
        var branch = await SeedBranchAsync("MAIN", "Main Branch");
        var product = await SeedProductAsync();
        var now = DateTime.UtcNow;

        var firstTimer = new Customer
        {
            Name = "Ada First",
            Email = "ada@example.test",
            CreatedAtUtc = now.AddDays(-3)
        };
        var repeat = new Customer
        {
            Name = "Ben Repeat",
            Email = "ben@example.test",
            CreatedAtUtc = now.AddDays(-90)
        };
        _db.Customers.AddRange(firstTimer, repeat);
        await _db.SaveChangesAsync();

        // Repeat had a purchase before the window; the first timer did not.
        await SeedSaleAsync(branch, product, "S-OLD", 40m, "Completed",
            now.AddDays(-60), repeat.Id);
        await SeedSaleAsync(branch, product, "S-1", 100m, "Completed",
            now.AddDays(-2), firstTimer.Id);
        await SeedSaleAsync(branch, product, "S-2", 60m, "Completed",
            now.AddDays(-1), firstTimer.Id);
        await SeedSaleAsync(branch, product, "S-3", 70m, "Completed",
            now.AddDays(-1), repeat.Id);
        await SeedSaleAsync(branch, product, "S-VOID", 999m, "Voided",
            now.AddDays(-1), repeat.Id);
        await SeedSaleAsync(branch, product, "S-WALKIN", 50m, "Completed",
            now.AddDays(-1), null);

        var account = new LoyaltyAccount
        {
            CustomerId = firstTimer.Id,
            PointsBalance = 6,
            CreatedAtUtc = now.AddDays(-3),
            UpdatedAtUtc = now
        };
        _db.LoyaltyAccounts.Add(account);
        _db.LoyaltyTransactions.AddRange(
            new LoyaltyTransaction
            {
                LoyaltyAccountId = account.Id,
                CustomerId = firstTimer.Id,
                Type = LoyaltyTransactionType.Earned,
                Points = 10,
                BalanceAfter = 10,
                Source = "Sale",
                Reference = "S-1",
                OccurredAtUtc = now.AddDays(-2)
            },
            new LoyaltyTransaction
            {
                LoyaltyAccountId = account.Id,
                CustomerId = firstTimer.Id,
                Type = LoyaltyTransactionType.Redeemed,
                Points = -4,
                BalanceAfter = 6,
                Source = "Reward",
                Reference = "R-1",
                OccurredAtUtc = now.AddDays(-1)
            });

        _db.CustomerInteractions.AddRange(
            new CustomerInteraction
            {
                CustomerId = firstTimer.Id,
                BranchId = branch.Id,
                Type = InteractionType.Inquiry,
                Status = InteractionStatus.Open,
                Subject = "Sizing",
                Details = "Asked about sizes",
                SubmittedAtUtc = now.AddDays(-1)
            },
            new CustomerInteraction
            {
                CustomerId = repeat.Id,
                BranchId = branch.Id,
                Type = InteractionType.Complaint,
                Status = InteractionStatus.Resolved,
                Subject = "Late delivery",
                Details = "Resolved with an apology",
                SubmittedAtUtc = now.AddDays(-2)
            });
        await _db.SaveChangesAsync();

        var service = new CrmInsightsService(_db);
        var report = await service.ExecuteAsync(new CrmInsightsQuery(
            new DateTimeOffset(now.AddDays(-7)),
            new DateTimeOffset(now.AddDays(1))));

        var newCustomers = report.Charts.Single(chart => chart.Key == CrmInsightsService.NewCustomersMetric);
        Assert.Equal(1, newCustomers.Points.Sum(point => point.Primary));

        var firstTime = report.Charts.Single(chart => chart.Key == CrmInsightsService.FirstTimeMetric);
        Assert.Equal(1m, firstTime.Points.Single(point => point.Label == "First-time").Primary);
        Assert.Equal(1m, firstTime.Points.Single(point => point.Label == "Repeat").Primary);

        var groups = report.Charts.Single(chart => chart.Key == CrmInsightsService.GroupsMetric);
        Assert.Equal(160m, groups.Points.Single(point => point.Label == "First-time").Primary);
        Assert.Equal(70m, groups.Points.Single(point => point.Label == "Repeat").Primary);
        Assert.Equal(50m, groups.Points.Single(point => point.Label == "Walk-in").Primary);

        // Net customer sales exclude the voided sale and walk-in sales, but keep identified buyers.
        Assert.Equal("230.00", report.Kpis.Single(kpi => kpi.Key == "sales").Value);
        Assert.Equal("10", report.Kpis.Single(kpi => kpi.Key == "points-earned").Value);
        Assert.Equal("4", report.Kpis.Single(kpi => kpi.Key == "points-redeemed").Value);
        Assert.Equal("1", report.Kpis.Single(kpi => kpi.Key == "open-interactions").Value);

        var interactions = report.Charts.Single(chart => chart.Key == CrmInsightsService.InteractionsMetric);
        Assert.Equal(1m, interactions.Points.Single(point => point.Label == "Inquiry").Primary);
        Assert.Equal(1m, interactions.Points.Single(point => point.Label == "Complaint").Secondary);

        // Drill-down rows back every metric the dashboard offers.
        Assert.Contains(report.Details, row =>
            row.Metric == CrmInsightsService.SalesMetric && row.Reference == "S-1");
        Assert.DoesNotContain(report.Details,
            row => row.Reference == "S-VOID" && row.Metric == CrmInsightsService.SalesMetric);
        Assert.DoesNotContain(report.Details,
            row => row.Reference == "S-WALKIN" && row.Metric == CrmInsightsService.SalesMetric);
        Assert.Contains(report.Details,
            row => row.Reference == "S-WALKIN" && row.Metric == CrmInsightsService.GroupsMetric);

        // Every KPI card and every graph has its own records behind its modal.
        foreach (var kpi in report.Kpis)
            Assert.Contains(report.Details, row => row.Metric == kpi.Key);

        // Purchase frequency and recency are two separate distributions, never paired by position.
        var frequency = report.Charts.Single(
            chart => chart.Key == CrmInsightsService.FrequencyMetric);
        Assert.Equal(CrmChartKinds.Distribution, frequency.Kind);
        Assert.Equal(4, frequency.Points.Count);
        Assert.All(frequency.Points, point => Assert.Equal(0m, point.Secondary));

        var recency = report.Charts.Single(
            chart => chart.Key == CrmInsightsService.RecencyMetric);
        Assert.Equal(CrmChartKinds.Distribution, recency.Kind);
        Assert.Equal(4, recency.Points.Count);
        Assert.All(recency.Points, point => Assert.Equal(0m, point.Secondary));
        Assert.Equal(
            new[] { "Last 30 days", "31–60 days", "61–90 days", "Over 90 days" },
            recency.Points.Select(point => point.Label).ToArray());
        Assert.Contains(report.Details, row => row.Metric == CrmInsightsService.RecencyMetric);

        // The interaction graph keeps the open/resolved split beside each type.
        Assert.Equal(CrmChartKinds.Distribution, interactions.Kind);
        Assert.Contains("0 open · 1 resolved",
            interactions.Points.Single(point => point.Label == "Complaint").Annotation);

        // The label and the calculation agree: customer sales exclude walk-ins.
        var salesKpi = report.Kpis.Single(kpi => kpi.Key == "sales");
        Assert.Equal("Net customer sales", salesKpi.Label);
        Assert.Contains("Walk-in sales are excluded", salesKpi.Description);
    }

    // ---- Promotions ----

    [Fact]
    public async Task Promotion_validation_scope_and_status_follow_the_effective_window()
    {
        var branch = await SeedBranchAsync("MAIN", "Main Branch");
        var product = await SeedProductAsync();
        var promotions = new PromotionService(_db);
        var now = DateTime.UtcNow;

        await Assert.ThrowsAsync<ArgumentException>(() => promotions.CreateAsync(
            new SavePromotionCommand("X", "", "Company", null, null, "Percent", 10,
                "AllCustomers", now, now.AddDays(1), true), _actorId));

        await Assert.ThrowsAsync<ArgumentException>(() => promotions.CreateAsync(
            new SavePromotionCommand("Too much off", "", "Company", null, null, "Percent", 120,
                "AllCustomers", now, now.AddDays(1), true), _actorId));

        await Assert.ThrowsAsync<ArgumentException>(() => promotions.CreateAsync(
            new SavePromotionCommand("Branch offer", "", "Branch", null, product.Id, "Amount", 10,
                "LoyaltyMembers", now, now.AddDays(1), true), _actorId));

        var active = await promotions.CreateAsync(
            new SavePromotionCommand("Weekend offer", "20% off", "Branch", branch.Id, product.Id,
                "Percent", 20, "LoyaltyMembers", now.AddDays(-1), now.AddDays(1), true),
            _actorId);
        Assert.Equal(Promotion.ActiveStatus, active.Status);
        Assert.Equal(branch.Name, active.BranchName);
        Assert.Contains("SKU", active.ProductLabel);

        var scheduled = await promotions.CreateAsync(
            new SavePromotionCommand("Next month", "", "Company", null, null, "Amount", 25,
                "AllCustomers", now.AddDays(3), now.AddDays(10), true),
            _actorId);
        Assert.Equal(Promotion.ScheduledStatus, scheduled.Status);

        var inactive = await promotions.SetActiveAsync(active.Id, false);
        Assert.Equal(Promotion.InactiveStatus, inactive.Status);

        var list = await promotions.GetAsync(includeInactive: false, branchId: null);
        Assert.Contains(list, row => row.Id == scheduled.Id);
        Assert.DoesNotContain(list, row => row.Id == active.Id);
    }

    // ---- Retention actions ----

    [Fact]
    public async Task Retention_action_persists_customers_and_records_every_status_change()
    {
        var branch = await SeedBranchAsync("MAIN", "Main Branch");
        var customer = new Customer { Name = "Ada First", Email = "ada@example.test" };
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();

        var service = new RetentionActionService(_db, _master, _tenant);
        var today = DateTime.UtcNow.Date;

        var created = await service.CreateAsync(
            new SaveRetentionActionCommand(
                "Win back lapsing buyers", "Customers with one purchase",
                "Customers who bought once in the last quarter",
                "Branch", branch.Id, [customer.Id],
                "First-time customers with a single purchase",
                "Call each customer and offer a fitting appointment",
                today, today.AddDays(14), "Customer Service", ""),
            _actorId);

        Assert.Equal(RetentionAction.PlannedStatus, created.Status);
        Assert.Equal(1, created.CustomerCount);
        Assert.Equal(customer.Id, created.CustomerIds.Single());

        var detail = await service.GetDetailAsync(created.Id, branch.Id);
        Assert.NotNull(detail);
        Assert.Single(detail!.Events);

        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeStatusAsync(
            created.Id, "Completed", null, _actorId, branch.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeStatusAsync(
            created.Id, "InProgress", "Starting", _actorId, Guid.NewGuid()));

        var inProgress = await service.ChangeStatusAsync(
            created.Id, "InProgress", "Follow-ups started", _actorId, branch.Id);
        Assert.Equal(RetentionAction.InProgressStatus, inProgress.Status);

        var completed = await service.ChangeStatusAsync(
            created.Id, "Completed", "Twelve customers rebooked", _actorId, branch.Id);
        Assert.Equal(RetentionAction.CompletedStatus, completed.Status);
        Assert.NotNull(completed.CompletedAtUtc);

        var audit = await service.GetDetailAsync(created.Id, null);
        Assert.NotNull(audit);
        Assert.Equal(3, audit!.Events.Count);
        Assert.Contains(audit.Events, item =>
            item.EventType == RetentionActionEvent.CreatedEvent);
        Assert.Contains(audit.Events, item =>
            item.EventType == RetentionActionEvent.StatusChangedEvent &&
            item.FromStatus == "InProgress" && item.ToStatus == "Completed");

        // A completed plan is terminal.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeStatusAsync(
            created.Id, "InProgress", "Reopening", _actorId, branch.Id));

        // The plan and its customer link survive in the database.
        Assert.True(await _db.RetentionActions.AsNoTracking().AnyAsync(item => item.Id == created.Id));
        Assert.True(await _db.RetentionActionCustomers.AsNoTracking()
            .AnyAsync(item => item.RetentionActionId == created.Id && item.CustomerId == customer.Id));
    }

    [Fact]
    public async Task Retention_action_can_record_an_outcome_without_closing_the_plan()
    {
        var service = new RetentionActionService(_db, _master, _tenant);
        var today = DateTime.UtcNow.Date;
        var created = await service.CreateAsync(
            new SaveRetentionActionCommand(
                "Reactivation plan", "Lapsed customers", "",
                "Company", null, [],
                "No purchase in 90 days",
                "Send a personal follow-up through the existing customer service workflow",
                today, today.AddDays(7), "Customer Service", ""),
            _actorId);

        var updated = await service.RecordOutcomeAsync(
            created.Id, "Three customers replied and one booked an appointment.",
            _actorId, null);

        Assert.Equal(RetentionAction.PlannedStatus, updated.Status);
        Assert.Contains("Three customers", updated.OutcomeNotes);
        var detail = await service.GetDetailAsync(created.Id, null);
        Assert.Equal(2, detail!.Events.Count);
    }

    [Fact]
    public async Task Retention_without_a_branch_only_touches_company_scope_plans()
    {
        var branch = await SeedBranchAsync("MAIN", "Main Branch");
        var service = new RetentionActionService(_db, _master, _tenant);
        var today = DateTime.UtcNow.Date;

        var companyPlan = await service.CreateAsync(
            new SaveRetentionActionCommand(
                "Company reactivation", "Lapsed customers", "",
                "Company", null, [],
                "No purchase in 90 days",
                "Follow up through the customer service workflow",
                today, today.AddDays(7), "Customer Service", ""),
            _actorId);
        var branchPlan = await service.CreateAsync(
            new SaveRetentionActionCommand(
                "Main branch win-back", "Lapsed customers", "",
                "Branch", branch.Id, [],
                "No purchase in 90 days",
                "Follow up through the customer service workflow",
                today, today.AddDays(7), "Customer Service", ""),
            _actorId);

        // A customer service agent with no branch assignment sees and changes only company plans.
        var visible = await service.GetAsync(null, null, default, companyOnly: true);
        Assert.Single(visible);
        Assert.Equal(companyPlan.Id, visible[0].Id);
        Assert.Null(await service.GetDetailAsync(branchPlan.Id, null, default, companyOnly: true));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ChangeStatusAsync(
            branchPlan.Id, "InProgress", "Starting", _actorId, null, default, companyOnly: true));

        var started = await service.ChangeStatusAsync(
            companyPlan.Id, "InProgress", "Starting", _actorId, null, default, companyOnly: true);
        Assert.Equal(RetentionAction.InProgressStatus, started.Status);
    }

    // ---- Company overview ----

    [Fact]
    public async Task Company_overview_kpis_and_details_use_the_canonical_report_and_pending_rules()
    {
        var branchA = await SeedBranchAsync("MAIN", "Main Branch");
        var branchB = await SeedBranchAsync("NORTH", "North Branch");
        var product = await SeedProductAsync();
        var now = DateTime.UtcNow;

        // S-1 sold 100 with a 20 discount; S-2 sold 50 and 10 came back; S-VOID must not count.
        var saleA = await SeedSaleAsync(branchA, product, "S-1", 80m, "Completed",
            now.AddDays(-2), customerId: null);
        saleA.DiscountAmount = 20m;
        var saleB = await SeedSaleAsync(branchB, product, "S-2", 50m, "Completed",
            now.AddDays(-1), customerId: null);
        await SeedSaleAsync(branchA, product, "S-VOID", 999m, "Voided",
            now.AddDays(-1), customerId: null);
        _db.SaleReturns.Add(new SaleReturn
        {
            ReturnNumber = "RT-1",
            SaleId = saleB.Id,
            BranchId = branchB.Id,
            RecordedByUserId = _actorId,
            OccurredAtUtc = now,
            Reason = "Approved refund",
            RefundAmount = 10m
        });
        await _db.SaveChangesAsync();

        // One pending and one already-approved order request: only the pending one is waiting.
        var (orderBranchA, orderA) = await SeedOrderAsync("OA");
        var (orderBranchB, orderB) = await SeedOrderAsync("OB");
        var approvals = new OperationalRequestService(_db, _master, _tenant);
        var pendingOrder = await approvals.CreateAsync(
            new CreateOperationalRequestCommand(
                orderBranchA.Id, BranchOperationalRequest.PurchaseOrderApprovalType,
                "Ready to order", orderA.Id),
            _actorId);
        await approvals.CreateAsync(
            new CreateOperationalRequestCommand(
                orderBranchB.Id, BranchOperationalRequest.PurchaseOrderApprovalType,
                "Ready to order", orderB.Id),
            _actorId);
        await approvals.DecideAsync(
            new DecideOperationalRequestCommand(
                pendingOrder.Id, orderBranchA.Id, _actorId, true, "Approved"),
            CancellationToken.None);

        var saleChanges = new SaleApprovalService(_db, _master, _tenant);
        await saleChanges.CreateAsync(
            new CreateSaleApprovalCommand(
                saleB.Id, branchB.Id, SaleApprovalRequest.DiscountType,
                null, 0, 10m, "Damaged item", _actorId));

        var overview = new CompanyOverviewService(
            _db,
            new CompanyPerformanceService(_db, new GetBranchPerformance(_db)),
            new CompanyApprovalSummaryService(_db),
            approvals,
            saleChanges);
        var from = new DateTimeOffset(now.AddDays(-7));
        var to = new DateTimeOffset(now.AddDays(1));

        var report = await overview.ExecuteAsync(new CompanyOverviewQuery(from, to));
        Assert.Equal(120m, report.NetSales);
        Assert.Equal(2, report.CompletedSales);
        Assert.Equal(1, report.PendingOrderApprovals);
        Assert.Equal(1, report.PendingSaleChanges);
        Assert.Empty(report.Details);

        await Assert.ThrowsAsync<ArgumentException>(() => overview.ExecuteAsync(
            new CompanyOverviewQuery(from, to, "unknown-metric")));

        // Net sales: one row per contributing sale, and the rows add up to the KPI.
        var net = await overview.ExecuteAsync(new CompanyOverviewQuery(
            from, to, CompanyOverviewMetricKeys.NetSales));
        Assert.Equal(report.NetSales, net.Details.Sum(row => row.Net ?? 0m));
        Assert.Equal(2, net.Details.Count);

        var mainSale = Assert.Single(net.Details.Where(row => row.SaleNumber == "S-1"));
        Assert.Equal("Main Branch", mainSale.Branch);
        Assert.Equal(100m, mainSale.Gross);
        Assert.Equal(20m, mainSale.Discount);
        Assert.Equal(0m, mainSale.Refund ?? 0m);
        Assert.Equal(80m, mainSale.Net);

        var northSale = Assert.Single(net.Details.Where(row => row.SaleNumber == "S-2"));
        Assert.Equal("North Branch", northSale.Branch);
        Assert.Equal(50m, northSale.Gross);
        Assert.Equal(10m, northSale.Refund);
        Assert.Equal(40m, northSale.Net);

        Assert.DoesNotContain(net.Details, row => row.SaleNumber == "S-VOID");

        // Completed sales: exactly the non-voided sales counted by the KPI, with their branch.
        var completed = await overview.ExecuteAsync(new CompanyOverviewQuery(
            from, to, CompanyOverviewMetricKeys.CompletedSales));
        Assert.Equal(report.CompletedSales, completed.Details.Count);
        Assert.All(completed.Details, row => Assert.False(string.IsNullOrWhiteSpace(row.Branch)));
        Assert.Contains(completed.Details, row =>
            row.SaleNumber == "S-2" && row.Amount == 50m && row.Status == "Completed");
        Assert.DoesNotContain(completed.Details, row => row.SaleNumber == "S-VOID");

        // Order approvals: only the still-pending request, with its order, supplier and requester.
        var orders = await overview.ExecuteAsync(new CompanyOverviewQuery(
            from, to, CompanyOverviewMetricKeys.OrderApprovals));
        var orderRow = Assert.Single(orders.Details);
        Assert.Equal("Branch OB", orderRow.Branch);
        Assert.Equal("PO-OB", orderRow.OrderNumber);
        Assert.Equal("Supplier OB", orderRow.Supplier);
        Assert.Equal(BranchOperationalRequest.PendingStatus, orderRow.Status);
        Assert.False(string.IsNullOrWhiteSpace(orderRow.Requester));

        // Sale changes: the pending discount with its sale, amount, reason and requester.
        var changes = await overview.ExecuteAsync(new CompanyOverviewQuery(
            from, to, CompanyOverviewMetricKeys.SaleChanges));
        var changeRow = Assert.Single(changes.Details);
        Assert.Equal("North Branch", changeRow.Branch);
        Assert.Equal("S-2", changeRow.SaleNumber);
        Assert.Equal(SaleApprovalRequest.DiscountType, changeRow.Action);
        Assert.Equal(10m, changeRow.Amount);
        Assert.Equal("Damaged item", changeRow.Reason);
        Assert.Equal(SaleApprovalRequest.PendingStatus, changeRow.Status);
        Assert.False(string.IsNullOrWhiteSpace(changeRow.Requester));
    }

    // ---- Seeding helpers ----

    private async Task<Branch> SeedBranchAsync(string code, string name)
    {
        var branch = new Branch { Code = code, Name = name, IsActive = true };
        _db.Branches.Add(branch);
        await _db.SaveChangesAsync();
        return branch;
    }

    private async Task<Product> SeedProductAsync()
    {
        var product = new Product
        {
            Sku = "SKU-1",
            Name = "Shirt",
            UnitPrice = 100m,
            Color = "Blue",
            Size = "M",
            IsActive = true
        };
        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        return product;
    }

    private async Task<Sale> SeedSaleAsync(
        Branch branch,
        Product product,
        string number,
        decimal total,
        string status,
        DateTime occurredAtUtc,
        Guid? customerId)
    {
        var sale = new Sale
        {
            SaleNumber = number,
            BranchId = branch.Id,
            CustomerId = customerId,
            OccurredAtUtc = occurredAtUtc,
            Status = status,
            TotalAmount = total,
            CashierUserId = _actorId,
            Lines =
            [
                new SaleLine
                {
                    ProductId = product.Id,
                    Quantity = 1,
                    UnitPrice = total,
                    LineTotal = total
                }
            ]
        };
        _db.Sales.Add(sale);
        await _db.SaveChangesAsync();
        return sale;
    }

    private async Task<(Branch Branch, PurchaseOrder Order)> SeedOrderAsync(string code)
    {
        var branch = new Branch { Code = code, Name = $"Branch {code}", IsActive = true };
        var supplier = new Supplier
        {
            Name = $"Supplier {code}",
            ContactName = "Ana",
            Email = "ana@example.test",
            Phone = "1",
            Address = "1 Road",
            IsActive = true
        };
        var product = new Product
        {
            Sku = $"SKU-{code}",
            Name = $"Shirt {code}",
            UnitPrice = 100m,
            Color = "Blue",
            Size = "M",
            IsActive = true
        };
        var order = new PurchaseOrder
        {
            Number = $"PO-{code}",
            SupplierId = supplier.Id,
            BranchId = branch.Id,
            Status = "Draft",
            CreatedByUserId = _actorId,
            Lines =
            [
                new PurchaseOrderLine
                {
                    ProductId = product.Id,
                    QuantityOrdered = 5,
                    UnitCost = 40m
                }
            ]
        };

        _db.AddRange(branch, supplier, product, order);
        await _db.SaveChangesAsync();
        return (branch, order);
    }
}
