using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Controllers;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;
using Xunit;

namespace ThreadFlow.Tests;

/// <summary>
/// Focused tests for the Branch Manager KPI detail queries: branch scoping, the KPI definitions
/// behind the rows, date filtering, invalid metric keys and empty results.
/// </summary>
public sealed class BranchManagerKpiDetailTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SqliteConnection _masterConnection;
    private readonly TenantDbContext _db;
    private readonly MasterDbContext _master;
    private readonly CurrentTenantContext _tenant;
    private readonly TenantBranchAssignmentService _branchAssignments;
    private readonly OperationalRequestService _operationalRequests;
    private readonly SaleApprovalService _saleApprovals;
    private readonly GetBranchPerformance _performance;
    private readonly Branch _assignedBranch;
    private readonly Branch _otherBranch;
    private readonly Product _assignedProduct;
    private readonly Product _otherProduct;
    private readonly Sale _assignedSale;
    private readonly Sale _assignedVoid;
    private readonly Sale _otherSale;
    // Matches the seeded Medium-plan tenant in MasterDbContext so the test manager is a valid tenant user.
    private readonly Guid _tenantId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    private readonly Guid _managerId = Guid.NewGuid();
    private readonly DateTime _today;
    private readonly DateTime _fromUtc;
    private readonly DateTime _toUtcExclusive;

    public BranchManagerKpiDetailTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _masterConnection = new SqliteConnection("Data Source=:memory:");
        _masterConnection.Open();

        var tenantOptions = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new TenantDbContext(tenantOptions);
        _db.Database.EnsureCreated();

        var masterOptions = new DbContextOptionsBuilder<MasterDbContext>()
            .UseSqlite(_masterConnection)
            .Options;
        _master = new MasterDbContext(masterOptions);
        _master.Database.EnsureCreated();

        _tenant = new CurrentTenantContext();
        _tenant.Set(_tenantId, "TEST", "Medium", "ThreadFlow_Tests");
        _branchAssignments = new TenantBranchAssignmentService(_master, _db, _tenant);
        _operationalRequests = new OperationalRequestService(_db, _master, _tenant);
        _saleApprovals = new SaleApprovalService(_db, _master, _tenant);
        _performance = new GetBranchPerformance(_db);

        _assignedBranch = new Branch { Code = "A", Name = "Assigned Branch", IsActive = true };
        _otherBranch = new Branch { Code = "B", Name = "Other Branch", IsActive = true };
        var supplier = new Supplier
        {
            Name = "Supplier",
            ContactName = "Ana",
            Email = "ana@example.test",
            Phone = "1",
            Address = "1 Road",
            IsActive = true
        };
        _assignedProduct = new Product
        {
            Sku = "A-SKU",
            Name = "Assigned Shirt",
            UnitPrice = 50m,
            Color = "Blue",
            Size = "M",
            SupplierId = supplier.Id,
            IsActive = true
        };
        _otherProduct = new Product
        {
            Sku = "B-SKU",
            Name = "Other Shirt",
            UnitPrice = 50m,
            Color = "Red",
            Size = "M",
            SupplierId = supplier.Id,
            IsActive = true
        };

        _today = DateTime.UtcNow.Date.AddHours(10);
        _fromUtc = _today.Date;
        _toUtcExclusive = _fromUtc.AddDays(1);
        _assignedSale = new Sale
        {
            SaleNumber = "A-SALE-1",
            BranchId = _assignedBranch.Id,
            CashierUserId = _managerId,
            OccurredAtUtc = _today,
            Status = "Completed",
            TotalAmount = 120m
        };
        _assignedVoid = new Sale
        {
            SaleNumber = "A-VOID-1",
            BranchId = _assignedBranch.Id,
            CashierUserId = _managerId,
            OccurredAtUtc = _today.AddHours(1),
            Status = "Voided",
            TotalAmount = 40m,
            VoidReason = "Wrong size",
            VoidedAtUtc = _today.AddHours(2)
        };
        _otherSale = new Sale
        {
            SaleNumber = "B-SALE-1",
            BranchId = _otherBranch.Id,
            CashierUserId = _managerId,
            OccurredAtUtc = _today,
            Status = "Completed",
            TotalAmount = 999m
        };

        _master.Users.Add(new PlatformUser
        {
            Id = _managerId,
            TenantId = _tenantId,
            BranchId = _assignedBranch.Id,
            Email = "manager@example.test",
            UserName = "manager@example.test"
        });
        _master.SaveChanges();

        _db.AddRange(
            _assignedBranch,
            _otherBranch,
            supplier,
            _assignedProduct,
            _otherProduct,
            new BranchProductStock
            {
                BranchId = _assignedBranch.Id,
                ProductId = _assignedProduct.Id,
                QuantityOnHand = 2,
                ReorderLevel = 5
            },
            new BranchProductStock
            {
                BranchId = _otherBranch.Id,
                ProductId = _otherProduct.Id,
                QuantityOnHand = 1,
                ReorderLevel = 5
            },
            _assignedSale,
            _assignedVoid,
            _otherSale,
            new SaleLine
            {
                SaleId = _assignedSale.Id,
                ProductId = _assignedProduct.Id,
                Quantity = 3,
                UnitPrice = 40m,
                LineTotal = 120m
            },
            new SaleLine
            {
                SaleId = _assignedVoid.Id,
                ProductId = _assignedProduct.Id,
                Quantity = 1,
                UnitPrice = 40m,
                LineTotal = 40m
            },
            new SaleLine
            {
                SaleId = _otherSale.Id,
                ProductId = _otherProduct.Id,
                Quantity = 9,
                UnitPrice = 111m,
                LineTotal = 999m
            },
            new SaleReturn
            {
                ReturnNumber = "A-RETURN-1",
                SaleId = _assignedSale.Id,
                BranchId = _assignedBranch.Id,
                RecordedByUserId = _managerId,
                OccurredAtUtc = _today.AddMinutes(30),
                Reason = "Damaged item",
                RefundAmount = 20m
            },
            new CashierShift
            {
                BranchId = _assignedBranch.Id,
                OpenedByUserId = _managerId,
                OpenedAtUtc = _today.AddHours(-1),
                OpeningCash = 100m,
                Status = "Open"
            },
            new CashierShift
            {
                BranchId = _otherBranch.Id,
                OpenedByUserId = _managerId,
                OpenedAtUtc = _today.AddHours(-2),
                OpeningCash = 500m,
                Status = "Open"
            },
            new BranchOperationalRequest
            {
                Number = "A-REQ-1",
                BranchId = _assignedBranch.Id,
                RequestType = BranchOperationalRequest.PurchaseOrderApprovalType,
                Status = BranchOperationalRequest.PendingStatus,
                Reason = "Replenish stock",
                Details = "Product order",
                RelatedRecordLabel = "Draft order A",
                RequestedByUserId = _managerId,
                RequestedAtUtc = _today
            },
            new BranchOperationalRequest
            {
                Number = "B-REQ-1",
                BranchId = _otherBranch.Id,
                RequestType = BranchOperationalRequest.PurchaseOrderApprovalType,
                Status = BranchOperationalRequest.PendingStatus,
                Reason = "Replenish stock",
                Details = "Product order",
                RelatedRecordLabel = "Draft order B",
                RequestedByUserId = _managerId,
                RequestedAtUtc = _today
            },
            new SaleApprovalRequest
            {
                Number = "A-SAREQ-1",
                SaleId = _assignedSale.Id,
                BranchId = _assignedBranch.Id,
                RequestType = SaleApprovalRequest.RefundType,
                Status = SaleApprovalRequest.PendingStatus,
                Reason = "Customer request",
                Quantity = 1,
                RequestedAmount = 20m,
                RequestedByUserId = _managerId,
                RequestedAtUtc = _today
            },
            new SaleApprovalRequest
            {
                Number = "B-SAREQ-1",
                SaleId = _otherSale.Id,
                BranchId = _otherBranch.Id,
                RequestType = SaleApprovalRequest.RefundType,
                Status = SaleApprovalRequest.PendingStatus,
                Reason = "Customer request",
                Quantity = 1,
                RequestedAmount = 99m,
                RequestedByUserId = _managerId,
                RequestedAtUtc = _today
            });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Overview_details_only_contain_the_assigned_branch_rows()
    {
        var controller = Controller();

        var sales = Rows(await controller.GetOverviewDetails(BranchManagerMetricKeys.TodaySales, CancellationToken.None));
        var lowStock = Rows(await controller.GetOverviewDetails(BranchManagerMetricKeys.LowStock, CancellationToken.None));
        var shifts = Rows(await controller.GetOverviewDetails(BranchManagerMetricKeys.OpenShifts, CancellationToken.None));
        var orders = Rows(await controller.GetOverviewDetails(BranchManagerMetricKeys.OrderApprovals, CancellationToken.None));
        var saleApprovals = Rows(await controller.GetOverviewDetails(BranchManagerMetricKeys.SaleApprovals, CancellationToken.None));

        Assert.Equal(new[] { "A-SALE-1" }, sales.Select(row => row.Reference));
        Assert.Equal(new[] { "A-SKU" }, lowStock.Select(row => row.Reference));
        Assert.All(lowStock, row =>
        {
            Assert.Equal(2, row.Quantity);
            Assert.Equal(5, row.ReorderLevel);
        });
        Assert.Equal("manager@example.test", Assert.Single(shifts).Label);
        Assert.Equal(new[] { "A-REQ-1" }, orders.Select(row => row.Reference));
        Assert.Equal(new[] { "A-SAREQ-1" }, saleApprovals.Select(row => row.Reference));
        Assert.DoesNotContain(sales, row => row.Reference == "B-SALE-1");
    }

    [Fact]
    public async Task Overview_details_match_the_existing_figure_definitions()
    {
        var controller = Controller();

        var receipts = Rows(await controller.GetOverviewDetails(BranchManagerMetricKeys.TodayReceipts, CancellationToken.None));
        Assert.Single(receipts);
        Assert.Equal(120m, receipts[0].Amount);

        var month = Rows(await controller.GetOverviewDetails(BranchManagerMetricKeys.MonthToDate, CancellationToken.None));
        Assert.Single(month);
        Assert.Equal(120m, month[0].Amount);
    }

    [Fact]
    public async Task Overview_details_are_empty_for_a_metric_with_no_rows()
    {
        var controller = Controller();
        _db.SaleApprovalRequests.RemoveRange(_db.SaleApprovalRequests);
        await _db.SaveChangesAsync();

        var rows = Rows(await controller.GetOverviewDetails(
            BranchManagerMetricKeys.SaleApprovals, CancellationToken.None));

        Assert.Empty(rows);
    }

    [Fact]
    public async Task Unknown_metric_is_rejected()
    {
        var controller = Controller();

        var result = await controller.GetOverviewDetails("voidedSalesForOtherBranch", CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task Performance_details_respect_the_date_range_and_metric_semantics()
    {
        var report = await _performance.ExecuteAsync(
            new BranchPerformanceQuery(_assignedBranch.Id, _fromUtc, _toUtcExclusive),
            CancellationToken.None);

        var sales = report.Details.Where(row => row.Metric == BranchManagerMetricKeys.Sales).ToList();
        var units = report.Details.Where(row => row.Metric == BranchManagerMetricKeys.Units).ToList();
        var net = report.Details.Where(row => row.Metric == BranchManagerMetricKeys.NetSales).ToList();
        var refunds = report.Details.Where(row => row.Metric == BranchManagerMetricKeys.Refunds).ToList();
        var voids = report.Details.Where(row => row.Metric == BranchManagerMetricKeys.Voids).ToList();

        Assert.Equal(1, Assert.Single(sales).Quantity);
        Assert.Equal(120m, Assert.Single(sales).Amount);
        // Three units on the valid sale; the voided sale's unit is excluded.
        Assert.Equal(3, Assert.Single(units).Quantity);
        Assert.Equal(100m, Assert.Single(net).Amount);
        Assert.Equal(new[] { "A-RETURN-1" }, refunds.Select(row => row.Reference));
        Assert.Equal(20m, Assert.Single(refunds).Amount);
        Assert.Equal(new[] { "A-VOID-1" }, voids.Select(row => row.Reference));
        Assert.Equal(40m, Assert.Single(voids).Amount);
        Assert.Equal(report.NetSales, net.Sum(row => row.Amount ?? 0m));
        Assert.Equal(report.RefundAmount, refunds.Sum(row => row.Amount ?? 0m));
        Assert.DoesNotContain(report.Details, row => row.Reference == "B-SALE-1");
    }

    [Fact]
    public async Task Performance_details_are_empty_outside_the_report_range()
    {
        var report = await _performance.ExecuteAsync(
            new BranchPerformanceQuery(
                _assignedBranch.Id,
                _toUtcExclusive.AddDays(1),
                _toUtcExclusive.AddDays(2)),
            CancellationToken.None);

        Assert.Empty(report.Details);
        Assert.Equal(0, report.SaleCount);
    }

    private BranchManagerController Controller()
    {
        var controller = new BranchManagerController(
            _db,
            _branchAssignments,
            _operationalRequests,
            _saleApprovals,
            _performance,
            _master,
            _tenant);
        var identity = new ClaimsIdentity(
        [
            new Claim("sub", _managerId.ToString()),
            new Claim("role", ThreadFlowRoles.BranchManager)
        ], "test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private static IReadOnlyList<BranchManagerDetailRow> Rows(ActionResult<IReadOnlyList<BranchManagerDetailRow>> result)
    {
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        return Assert.IsAssignableFrom<IReadOnlyList<BranchManagerDetailRow>>(ok.Value);
    }

    public void Dispose()
    {
        _db.Dispose();
        _master.Dispose();
        _connection.Dispose();
        _masterConnection.Dispose();
    }
}
