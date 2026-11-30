using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
/// Focused integration tests over the real EF model (SQLite in-memory) for the procurement
/// approval workflow: a draft must be submitted and approved before it can be placed.
/// </summary>
public sealed class PurchaseOrderApprovalTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TenantDbContext _db;
    private readonly MasterDbContext _master;
    private readonly CurrentTenantContext _tenant;
    private readonly TenantBranchAssignmentService _branchAssignments;
    private readonly OperationalRequestService _approvals;
    private readonly Branch _branch;
    private readonly Supplier _supplier;
    private readonly Product _product;
    private readonly Guid _requesterId = Guid.NewGuid();
    private readonly Guid _managerId = Guid.NewGuid();

    public PurchaseOrderApprovalTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var tenantOptions = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new TenantDbContext(tenantOptions);
        _db.Database.EnsureCreated();

        var masterOptions = new DbContextOptionsBuilder<MasterDbContext>()
            .UseSqlite(_connection)
            .Options;
        _master = new MasterDbContext(masterOptions);

        _tenant = new CurrentTenantContext();
        _tenant.Set(Guid.NewGuid(), "TEST", "Small", "ThreadFlow_Tests");

        _branchAssignments = new TenantBranchAssignmentService(_master, _db, _tenant);
        _approvals = new OperationalRequestService(_db, _master, _tenant);

        _branch = new Branch { Code = "MAIN", Name = "Main Branch", IsActive = true };
        _supplier = new Supplier
        {
            Name = "Fabric Supply",
            ContactName = "Ana",
            Email = "ana@example.test",
            Phone = "1",
            Address = "1 Road",
            IsActive = true
        };
        _product = new Product
        {
            Sku = "SKU-1",
            Name = "Shirt",
            UnitPrice = 100m,
            Color = "Blue",
            Size = "M",
            SupplierId = _supplier.Id,
            IsActive = true
        };
        _db.AddRange(_branch, _supplier, _product,
            new SupplierProduct { SupplierId = _supplier.Id, ProductId = _product.Id, UnitCost = 40m },
            new BranchProductStock { BranchId = _branch.Id, ProductId = _product.Id, QuantityOnHand = 2 });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Submission_moves_draft_to_pending_without_placing_or_changing_stock()
    {
        var order = await SeedProductOrderAsync();

        var request = await SubmitAsync(order.Id);

        var saved = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("PendingApproval", saved.Status);
        Assert.Equal(BranchOperationalRequest.PendingStatus, request.Status);
        Assert.True(await _db.BranchOperationalRequestEvents.AnyAsync(item =>
            item.RequestId == request.Id &&
            item.EventType == BranchOperationalRequestEvent.SubmittedEvent));
        var stock = await _db.BranchProductStocks.AsNoTracking()
            .SingleAsync(item => item.BranchId == _branch.Id && item.ProductId == _product.Id);
        Assert.Equal(2, stock.QuantityOnHand);
    }

    [Fact]
    public async Task Direct_placement_before_approval_is_rejected()
    {
        var order = await SeedProductOrderAsync();
        var controller = ProductController();

        var result = await controller.PlacePurchaseOrder(order.Id, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        var saved = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("Draft", saved.Status);
    }

    [Fact]
    public async Task Approval_unlocks_placement_and_receiving_updates_stock()
    {
        var order = await SeedProductOrderAsync();
        var request = await SubmitAsync(order.Id);
        await DecideAsync(request.Id, approve: true);

        var approved = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("Approved", approved.Status);

        var controller = ProductController();
        var placed = await controller.PlacePurchaseOrder(order.Id, CancellationToken.None);
        Assert.IsType<NoContentResult>(placed);

        var ordered = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("Ordered", ordered.Status);

        var line = await _db.PurchaseOrderLines.AsNoTracking().SingleAsync(item => item.PurchaseOrderId == order.Id);
        var receipt = await controller.ReceivePurchaseOrder(
            order.Id,
            new ReceivePurchaseOrderRequest("DR-1",
                [new ReceivePurchaseOrderLineRequest(line.Id, 4)]),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(receipt);

        var received = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("Received", received.Status);
        var stock = await _db.BranchProductStocks.AsNoTracking()
            .SingleAsync(item => item.BranchId == _branch.Id && item.ProductId == _product.Id);
        Assert.Equal(6, stock.QuantityOnHand);
    }

    [Fact]
    public async Task Rejection_leaves_order_unplaced_and_it_can_be_resubmitted()
    {
        var order = await SeedProductOrderAsync();
        var request = await SubmitAsync(order.Id);
        await DecideAsync(request.Id, approve: false);

        var rejected = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("Rejected", rejected.Status);
        Assert.IsType<ConflictObjectResult>(
            await ProductController().PlacePurchaseOrder(order.Id, CancellationToken.None));

        var second = await SubmitAsync(order.Id);
        Assert.Equal(BranchOperationalRequest.PendingStatus, second.Status);
        Assert.Equal("PendingApproval",
            (await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id)).Status);
    }

    [Fact]
    public async Task Editing_an_approved_order_invalidates_approval_and_requires_resubmission()
    {
        var order = await SeedProductOrderAsync();
        var request = await SubmitAsync(order.Id);
        await DecideAsync(request.Id, approve: true);

        var controller = ProductController();
        var edited = await controller.UpdatePurchaseOrder(
            order.Id,
            new SavePurchaseOrderRequest(_branch.Id, _supplier.Id, null, "changed contents",
                [new PurchaseOrderLineRequest(_product.Id, 9)]),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(edited.Result);

        var draft = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("Draft", draft.Status);
        Assert.Equal(1, draft.Revision);
        Assert.Equal(BranchOperationalRequest.CancelledStatus,
            (await _db.BranchOperationalRequests.AsNoTracking().SingleAsync(item => item.Id == request.Id)).Status);

        // The old approval cannot authorise the changed contents.
        Assert.IsType<ConflictObjectResult>(await controller.PlacePurchaseOrder(order.Id, CancellationToken.None));

        var second = await SubmitAsync(order.Id);
        await DecideAsync(second.Id, approve: true);
        Assert.IsType<NoContentResult>(await controller.PlacePurchaseOrder(order.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Manager_cannot_decide_an_order_for_another_branch()
    {
        var order = await SeedProductOrderAsync();
        var request = await SubmitAsync(order.Id);
        var otherBranch = new Branch { Code = "OTHER", Name = "Other", IsActive = true };
        _db.Branches.Add(otherBranch);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _approvals.DecideAsync(
                new DecideOperationalRequestCommand(request.Id, otherBranch.Id, _managerId, true, "not allowed"),
                CancellationToken.None));

        var saved = await _db.PurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id);
        Assert.Equal("PendingApproval", saved.Status);
    }

    [Fact]
    public async Task Duplicate_submission_and_repeated_decisions_are_rejected()
    {
        var order = await SeedProductOrderAsync();
        var request = await SubmitAsync(order.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => SubmitAsync(order.Id));

        await DecideAsync(request.Id, approve: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DecideAsync(request.Id, approve: true));
    }

    [Fact]
    public async Task Material_order_follows_the_same_approval_gate()
    {
        var material = new InventoryMaterial { Sku = "MAT-1", Name = "Cotton", UnitOfMeasure = "m" };
        var order = new MaterialPurchaseOrder
        {
            Number = "MPO-TEST-1",
            SupplierId = _supplier.Id,
            BranchId = _branch.Id,
            Status = "Draft",
            Lines = [new MaterialPurchaseOrderLine { MaterialId = material.Id, QuantityOrdered = 5m, UnitCost = 10m }]
        };
        _db.AddRange(material,
            new SupplierMaterial { SupplierId = _supplier.Id, MaterialId = material.Id, UnitCost = 10m },
            order);
        await _db.SaveChangesAsync();

        var controller = MaterialController();
        Assert.IsType<ConflictObjectResult>(await controller.PlacePurchaseOrder(order.Id, CancellationToken.None));

        Assert.IsType<NoContentResult>(await controller.SubmitPurchaseOrderForApproval(
            order.Id, new SubmitMaterialOrderApprovalRequest("restock"), CancellationToken.None));
        var request = await _db.BranchOperationalRequests.AsNoTracking()
            .SingleAsync(item => item.RelatedRecordId == order.Id);
        await DecideAsync(request.Id, approve: true);

        Assert.IsType<NoContentResult>(await controller.PlacePurchaseOrder(order.Id, CancellationToken.None));
        var line = await _db.MaterialPurchaseOrderLines.AsNoTracking()
            .SingleAsync(item => item.PurchaseOrderId == order.Id);
        var materialReceipt = await controller.ReceivePurchaseOrder(
            order.Id,
            new ReceiveMaterialPurchaseOrderRequest("DEL-1",
                [new ReceiveMaterialPurchaseOrderLineRequest(line.Id, 5m)]),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(materialReceipt.Result);

        var stock = await _db.BranchMaterialStocks.AsNoTracking()
            .SingleAsync(item => item.BranchId == _branch.Id && item.MaterialId == material.Id);
        Assert.Equal(5m, stock.QuantityOnHand);
        Assert.Equal("Received",
            (await _db.MaterialPurchaseOrders.AsNoTracking().SingleAsync(item => item.Id == order.Id)).Status);
    }

    private async Task<PurchaseOrder> SeedProductOrderAsync()
    {
        var order = new PurchaseOrder
        {
            Number = $"PO-TEST-{Guid.NewGuid():N}"[..20],
            SupplierId = _supplier.Id,
            BranchId = _branch.Id,
            Status = "Draft",
            CreatedByUserId = _requesterId,
            Lines = [new PurchaseOrderLine { ProductId = _product.Id, QuantityOrdered = 4, UnitCost = 40m }]
        };
        _db.PurchaseOrders.Add(order);
        await _db.SaveChangesAsync();
        return order;
    }

    private Task<BranchOperationalRequest> SubmitAsync(Guid orderId) =>
        _approvals.CreateAsync(
            new CreateOperationalRequestCommand(
                _branch.Id, BranchOperationalRequest.PurchaseOrderApprovalType, "Need stock", orderId),
            _requesterId,
            CancellationToken.None);

    private Task<BranchOperationalRequest> DecideAsync(Guid requestId, bool approve) =>
        _approvals.DecideAsync(
            new DecideOperationalRequestCommand(
                requestId, _branch.Id, _managerId, approve, approve ? "Approved for purchase" : "Not needed now"),
            CancellationToken.None);

    private InventoryOperationsController ProductController()
    {
        var controller = new InventoryOperationsController(_db, _branchAssignments, _approvals, _tenant);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = Principal() }
        };
        return controller;
    }

    private InventoryMaterialsController MaterialController()
    {
        var controller = new InventoryMaterialsController(_db, _branchAssignments, _approvals, _tenant);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = Principal() }
        };
        return controller;
    }

    private ClaimsPrincipal Principal() => new(new ClaimsIdentity(
        [new Claim("sub", _requesterId.ToString())], "test"));

    public void Dispose()
    {
        _db.Dispose();
        _master.Dispose();
        _connection.Dispose();
    }
}
