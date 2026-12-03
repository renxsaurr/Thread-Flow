using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Controllers;

/// <summary>Raw-material catalog, procurement, and production material issue workflow.</summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.InventoryPurchasingStaff)]
[RequireSmallTenantPlan]
[Route("api/inventory/materials")]
public sealed class InventoryMaterialsController(
    TenantDbContext db,
    TenantBranchAssignmentService branchAssignments,
    OperationalRequestService approvalRequests,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MaterialDto>>> GetMaterials([FromQuery] Guid branchId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        return Ok(await (from material in db.InventoryMaterials.AsNoTracking()
                         join stock in db.BranchMaterialStocks.AsNoTracking().Where(x => x.BranchId == branchId)
                             on material.Id equals stock.MaterialId into stocks
                         from stock in stocks.DefaultIfEmpty()
                         orderby material.Name
                         select new MaterialDto(material.Id, material.Sku, material.Name, material.UnitOfMeasure,
                             stock == null ? 0m : stock.QuantityOnHand,
                             stock == null ? 0m : stock.QuantityReserved,
                             stock == null ? 0m : stock.ReorderLevel, material.IsActive,
                             db.SupplierMaterials.Count(x => x.MaterialId == material.Id)))
            .ToListAsync(ct));
    }

    [HttpPost]
    public async Task<ActionResult<MaterialDto>> CreateMaterial([FromBody] SaveMaterialRequest request, CancellationToken ct)
    {
        var error = await ValidateMaterialAsync(request, null, ct);
        if (error is not null) return BadRequest(new { error });
        var material = new InventoryMaterial
        {
            Sku = request.Sku.Trim(), Name = request.Name.Trim(), UnitOfMeasure = request.UnitOfMeasure.Trim()
        };
        db.InventoryMaterials.Add(material);
        await db.SaveChangesAsync(ct);
        return Ok(await MaterialAsync(material.Id, request.BranchId, ct));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<MaterialDto>> UpdateMaterial(Guid id, [FromBody] SaveMaterialRequest request, CancellationToken ct)
    {
        var error = await ValidateMaterialAsync(request, id, ct);
        if (error is not null) return BadRequest(new { error });
        var material = await db.InventoryMaterials.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (material is null) return NotFound(new { error = "Material not found." });
        material.Sku = request.Sku.Trim();
        material.Name = request.Name.Trim();
        material.UnitOfMeasure = request.UnitOfMeasure.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(await MaterialAsync(id, request.BranchId, ct));
    }

    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> SetMaterialStatus(Guid id, [FromBody] SetMaterialStatusRequest request, CancellationToken ct)
    {
        var material = await db.InventoryMaterials.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (material is null) return NotFound(new { error = "Material not found." });
        if (!request.IsActive && await db.MaterialRequestLines.AnyAsync(x => x.MaterialId == id &&
                db.MaterialRequests.Any(r => r.Id == x.MaterialRequestId && (r.Status == "Pending" || r.Status == "PartiallyReserved" || r.Status == "Reserved")), ct))
            return Conflict(new { error = "This material is used by an open material request and cannot be deactivated yet." });
        material.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/supplier-offers")]
    public async Task<ActionResult<IReadOnlyList<MaterialOfferDto>>> GetSupplierOffers(Guid id, CancellationToken ct)
    {
        if (!await db.InventoryMaterials.AnyAsync(x => x.Id == id, ct)) return NotFound(new { error = "Material not found." });
        return Ok(await db.SupplierMaterials.AsNoTracking().Where(x => x.MaterialId == id)
            .OrderBy(x => db.Suppliers.Where(s => s.Id == x.SupplierId).Select(s => s.Name).FirstOrDefault())
            .Select(x => new MaterialOfferDto(x.SupplierId,
                db.Suppliers.Where(s => s.Id == x.SupplierId).Select(s => s.Name).FirstOrDefault() ?? "(supplier removed)",
                x.UnitCost, x.UpdatedAtUtc))
            .ToListAsync(ct));
    }

    [HttpPut("{id:guid}/supplier-offers")]
    public async Task<IActionResult> ReplaceSupplierOffers(Guid id, [FromBody] ReplaceMaterialOffersRequest request, CancellationToken ct)
    {
        if (!await db.InventoryMaterials.AnyAsync(x => x.Id == id && x.IsActive, ct)) return NotFound(new { error = "Active material not found." });
        if (request.Offers.Count > 100 || request.Offers.Any(x => x.UnitCost <= 0 || x.UnitCost > 9999999999999999.99m))
            return BadRequest(new { error = "Supplier quoted unit costs must be greater than zero and within the supported limit." });
        if (request.Offers.GroupBy(x => x.SupplierId).Any(x => x.Count() > 1)) return BadRequest(new { error = "A supplier can only have one price for a material." });
        var ids = request.Offers.Select(x => x.SupplierId).Distinct().ToArray();
        if (await db.Suppliers.CountAsync(x => ids.Contains(x.Id) && x.IsActive, ct) != ids.Length)
            return BadRequest(new { error = "Choose active suppliers." });
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var existing = await db.SupplierMaterials.Where(x => x.MaterialId == id).ToListAsync(ct);
        db.SupplierMaterials.RemoveRange(existing);
        var now = DateTime.UtcNow;
        db.SupplierMaterials.AddRange(request.Offers.Select(x => new SupplierMaterial
        {
            MaterialId = id, SupplierId = x.SupplierId, UnitCost = x.UnitCost, UpdatedAtUtc = now
        }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/stock/{branchId:guid}/reorder-level")]
    public async Task<IActionResult> SetReorderLevel(Guid id, Guid branchId, [FromBody] SetMaterialReorderLevelRequest request, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        if (request.ReorderLevel < 0 || request.ReorderLevel > 999999999999999.999m) return BadRequest(new { error = "Enter a non-negative reorder level." });
        if (!await db.InventoryMaterials.AnyAsync(x => x.Id == id, ct)) return NotFound(new { error = "Material not found." });
        var stock = await GetOrCreateStockAsync(branchId, id, ct);
        stock.ReorderLevel = request.ReorderLevel;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("purchase-orders")]
    public async Task<ActionResult<IReadOnlyList<MaterialPurchaseOrderDto>>> GetPurchaseOrders([FromQuery] Guid branchId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        var orders = await db.MaterialPurchaseOrders.AsNoTracking().Where(x => x.BranchId == branchId)
            .OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        return Ok(await ToPurchaseOrderDtosAsync(orders, ct));
    }

    [HttpPost("purchase-orders")]
    public async Task<ActionResult<MaterialPurchaseOrderDto>> CreatePurchaseOrder([FromBody] SaveMaterialPurchaseOrderRequest request, CancellationToken ct)
    {
        var prices = await ValidateMaterialPurchaseOrderAsync(request, ct);
        if (prices.Error is not null) return BadRequest(new { error = prices.Error });
        var now = DateTime.UtcNow;
        var order = new MaterialPurchaseOrder
        {
            Number = $"MPO-{now:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..40].ToUpperInvariant(),
            SupplierId = request.SupplierId, BranchId = request.BranchId,
            ExpectedAtUtc = request.ExpectedAtUtc, Notes = request.Notes?.Trim() ?? string.Empty,
            CreatedByUserId = UserId(),
            Lines = request.Lines.Select(x => new MaterialPurchaseOrderLine
            {
                MaterialId = x.MaterialId, QuantityOrdered = x.Quantity, UnitCost = prices.Values[x.MaterialId]
            }).ToList()
        };
        db.MaterialPurchaseOrders.Add(order);
        await db.SaveChangesAsync(ct);
        return Ok((await ToPurchaseOrderDtosAsync([order], ct)).Single());
    }

    [HttpPut("purchase-orders/{id:guid}")]
    public async Task<ActionResult<MaterialPurchaseOrderDto>> UpdatePurchaseOrder(Guid id, [FromBody] SaveMaterialPurchaseOrderRequest request, CancellationToken ct)
    {
        var order = await db.MaterialPurchaseOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Material purchase order not found." });
        if (order.Status is not ("Draft" or "Rejected" or "PendingApproval" or "Approved"))
            return Conflict(new { error = "Only drafts, rejected, pending or approved material orders can be edited." });
        if (order.BranchId != request.BranchId || !await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        var prices = await ValidateMaterialPurchaseOrderAsync(request, ct);
        if (prices.Error is not null) return BadRequest(new { error = prices.Error });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        // Editing changes the reviewed contents, so any older decision no longer applies.
        if (order.Status is "PendingApproval" or "Approved")
        {
            await approvalRequests.InvalidateForEditAsync(
                order.Id, BranchOperationalRequest.MaterialOrderApprovalType, UserId() ?? Guid.Empty,
                "Material order edited; its approval was invalidated and must be requested again.", ct);
        }
        order.Status = "Draft";
        order.Revision++;
        order.SupplierId = request.SupplierId;
        order.ExpectedAtUtc = request.ExpectedAtUtc;
        order.Notes = request.Notes?.Trim() ?? string.Empty;
        db.MaterialPurchaseOrderLines.RemoveRange(order.Lines);
        order.Lines.Clear();
        db.MaterialPurchaseOrderLines.AddRange(request.Lines.Select(x => new MaterialPurchaseOrderLine
        {
            PurchaseOrderId = order.Id, MaterialId = x.MaterialId, QuantityOrdered = x.Quantity,
            UnitCost = prices.Values[x.MaterialId]
        }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToPurchaseOrderDtosAsync([order], ct)).Single());
    }

    [HttpPost("purchase-orders/{id:guid}/submit-approval")]
    public async Task<IActionResult> SubmitPurchaseOrderForApproval(
        Guid id, [FromBody] SubmitMaterialOrderApprovalRequest request, CancellationToken ct)
    {
        var order = await db.MaterialPurchaseOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Material purchase order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();

        try
        {
            await approvalRequests.CreateAsync(
                new CreateOperationalRequestCommand(
                    order.BranchId,
                    BranchOperationalRequest.MaterialOrderApprovalType,
                    request.Note,
                    order.Id),
                UserId() ?? Guid.Empty,
                ct);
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

    [HttpPost("purchase-orders/{id:guid}/place")]
    public async Task<IActionResult> PlacePurchaseOrder(Guid id, CancellationToken ct)
    {
        var order = await db.MaterialPurchaseOrders.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Material purchase order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        if (order.Status != "Approved")
            return Conflict(new { error = "This material order must be approved by the Branch Manager before it can be placed." });
        if (!await approvalRequests.HasCurrentApprovalAsync(
                order.Id, order.BranchId, BranchOperationalRequest.MaterialOrderApprovalType, order.Revision, ct))
            return Conflict(new { error = "The approval does not cover the current contents of this order. Submit it for approval again." });
        if (order.ExpectedAtUtc is DateTime expected && expected.ToLocalTime().Date < DateTime.Today)
            return BadRequest(new { error = "Expected delivery cannot be before today." });
        order.Status = "Ordered";
        order.OrderedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("purchase-orders/{id:guid}/cancel")]
    public async Task<IActionResult> CancelPurchaseOrder(Guid id, CancellationToken ct)
    {
        var order = await db.MaterialPurchaseOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Material purchase order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        if (order.Status is "Received" or "Cancelled") return Conflict(new { error = "This material order cannot be cancelled." });
        if (order.Status is "PendingApproval" or "Approved")
        {
            await approvalRequests.InvalidateForEditAsync(
                order.Id, BranchOperationalRequest.MaterialOrderApprovalType, UserId() ?? Guid.Empty,
                "Material order cancelled.", ct);
        }
        order.Status = "Cancelled";
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("purchase-orders/{id:guid}/receive")]
    public async Task<ActionResult<MaterialPurchaseOrderDto>> ReceivePurchaseOrder(Guid id, [FromBody] ReceiveMaterialPurchaseOrderRequest request, CancellationToken ct)
    {
        if (request.Reference?.Trim().Length > 80) return BadRequest(new { error = "Reference must be 80 characters or fewer." });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var order = await db.MaterialPurchaseOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Material purchase order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        if (order.Status is not ("Ordered" or "PartiallyReceived")) return Conflict(new { error = "Place the order before receiving materials." });
        if (request.Lines.Count == 0 || request.Lines.Any(x => x.Quantity <= 0) || request.Lines.GroupBy(x => x.PurchaseOrderLineId).Any(x => x.Count() > 1))
            return BadRequest(new { error = "Enter a positive received quantity for each selected line." });
        foreach (var received in request.Lines)
        {
            var line = order.Lines.SingleOrDefault(x => x.Id == received.PurchaseOrderLineId);
            if (line is null || received.Quantity > line.QuantityOrdered - line.QuantityReceived)
                return BadRequest(new { error = "A received quantity exceeds the remaining quantity on the order." });
            line.QuantityReceived += received.Quantity;
            var stock = await GetOrCreateStockAsync(order.BranchId, line.MaterialId, ct);
            stock.QuantityOnHand += received.Quantity;
            AddMovement(order.BranchId, line.MaterialId, received.Quantity, "Material purchase receipt",
                $"{order.Number} {request.Reference?.Trim()}".Trim(), "Raw materials received from supplier.", order.SupplierId);
        }
        order.Status = order.Lines.All(x => x.QuantityReceived == x.QuantityOrdered) ? "Received" : "PartiallyReceived";
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToPurchaseOrderDtosAsync([order], ct)).Single());
    }

    [HttpPost("stock/adjustments")]
    public async Task<IActionResult> AdjustStock([FromBody] AdjustMaterialStockRequest request, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return Forbid();
        if (request.QuantityChange == 0 || decimal.Round(request.QuantityChange, 3) != request.QuantityChange)
            return BadRequest(new { error = "Enter a non-zero quantity change with up to 3 decimal places." });
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            return BadRequest(new { error = "Enter a reason up to 500 characters." });
        var material = await db.InventoryMaterials.SingleOrDefaultAsync(x => x.Id == request.MaterialId && x.IsActive, ct);
        if (material is null) return BadRequest(new { error = "Choose an active material." });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var stock = await GetOrCreateStockAsync(request.BranchId, request.MaterialId, ct);
        if (stock.QuantityOnHand + request.QuantityChange < stock.QuantityReserved)
            return BadRequest(new { error = "The adjustment cannot reduce stock below the quantity reserved for production." });
        if (stock.QuantityOnHand + request.QuantityChange < 0)
            return BadRequest(new { error = "The adjustment would make on-hand stock negative." });
        stock.QuantityOnHand += request.QuantityChange;
        var reference = $"MAT-ADJ-{Guid.NewGuid():N}".ToUpperInvariant();
        AddMovement(request.BranchId, request.MaterialId, request.QuantityChange, "Material stock adjustment",
            reference, request.Reason);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new AdjustMaterialStockResponse(reference));
    }

    [HttpGet("requests")]
    public async Task<ActionResult<IReadOnlyList<MaterialRequestDto>>> GetRequests([FromQuery] Guid branchId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        var requests = await db.MaterialRequests.AsNoTracking().Where(x => x.BranchId == branchId)
            .OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        return Ok(await ToRequestDtosAsync(requests, ct));
    }

    [HttpPost("requests")]
    public async Task<ActionResult<MaterialRequestDto>> CreateRequest([FromBody] CreateMaterialRequest request, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return Forbid();
        if (request.ProductionOrderReference?.Trim().Length > 80 || request.Notes?.Trim().Length > 1000)
            return BadRequest(new { error = "Production order reference or notes are too long." });
        if (request.Lines.Count is < 1 or > 100 || request.Lines.Any(x => x.Quantity <= 0 || decimal.Round(x.Quantity, 3) != x.Quantity))
            return BadRequest(new { error = "A material request needs 1 to 100 lines with positive quantities (up to 3 decimal places)." });
        if (request.Lines.GroupBy(x => x.MaterialId).Any(x => x.Count() > 1)) return BadRequest(new { error = "Each material can appear only once in a request." });
        var ids = request.Lines.Select(x => x.MaterialId).ToArray();
        if (await db.InventoryMaterials.CountAsync(x => ids.Contains(x.Id) && x.IsActive, ct) != ids.Length)
            return BadRequest(new { error = "Every requested line must reference an active material." });
        var now = DateTime.UtcNow;
        var entity = new MaterialRequest
        {
            Number = $"MR-{now:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..40].ToUpperInvariant(),
            BranchId = request.BranchId, ProductionOrderReference = request.ProductionOrderReference?.Trim() ?? string.Empty,
            Notes = request.Notes?.Trim() ?? string.Empty, RequestedByUserId = UserId(),
            Lines = request.Lines.Select(x => new MaterialRequestLine { MaterialId = x.MaterialId, QuantityRequested = x.Quantity }).ToList()
        };
        db.MaterialRequests.Add(entity);
        await db.SaveChangesAsync(ct);
        return Ok((await ToRequestDtosAsync([entity], ct)).Single());
    }

    [HttpPost("requests/{id:guid}/reserve-available")]
    public async Task<ActionResult<MaterialRequestDto>> ReserveAvailable(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var request = await db.MaterialRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (request is null) return NotFound(new { error = "Material request not found." });
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return Forbid();
        if (request.Status is "Issued" or "Cancelled") return Conflict(new { error = "This material request can no longer be reserved." });
        foreach (var line in request.Lines)
        {
            var outstanding = line.QuantityRequested - line.QuantityReserved - line.QuantityIssued;
            if (outstanding <= 0) continue;
            var stock = await GetOrCreateStockAsync(request.BranchId, line.MaterialId, ct);
            var available = Math.Max(0m, stock.QuantityOnHand - stock.QuantityReserved);
            var reserve = Math.Min(outstanding, available);
            if (reserve <= 0) continue;
            stock.QuantityReserved += reserve;
            line.QuantityReserved += reserve;
        }
        var allReserved = request.Lines.All(x => x.QuantityReserved + x.QuantityIssued >= x.QuantityRequested);
        request.Status = allReserved ? "Reserved" : request.Lines.Any(x => x.QuantityReserved > 0) ? "PartiallyReserved" : "Pending";
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToRequestDtosAsync([request], ct)).Single());
    }

    [HttpPost("requests/{id:guid}/issue-reserved")]
    public async Task<ActionResult<MaterialRequestDto>> IssueReserved(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var request = await db.MaterialRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (request is null) return NotFound(new { error = "Material request not found." });
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return Forbid();
        if (request.Status is "Issued" or "Cancelled") return Conflict(new { error = "This material request can no longer be issued." });
        var issuedAny = false;
        foreach (var line in request.Lines.Where(x => x.QuantityReserved > 0))
        {
            var stock = await GetOrCreateStockAsync(request.BranchId, line.MaterialId, ct);
            var issue = Math.Min(line.QuantityReserved, stock.QuantityReserved);
            if (issue <= 0 || stock.QuantityOnHand < issue) continue;
            stock.QuantityOnHand -= issue;
            stock.QuantityReserved -= issue;
            line.QuantityReserved -= issue;
            line.QuantityIssued += issue;
            issuedAny = true;
            AddMovement(request.BranchId, line.MaterialId, -issue, "Issued to production", request.Number,
                $"Issued for production order {request.ProductionOrderReference}".TrimEnd(), null);
        }
        if (!issuedAny) return Conflict(new { error = "Reserve available materials before issuing them." });
        request.FulfilledByUserId = UserId();
        request.Status = request.Lines.All(x => x.QuantityIssued >= x.QuantityRequested) ? "Issued" : "PartiallyIssued";
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToRequestDtosAsync([request], ct)).Single());
    }

    [HttpPost("requests/{id:guid}/return-unused")]
    public async Task<ActionResult<MaterialRequestDto>> ReturnUnused(Guid id, [FromBody] ReturnUnusedMaterialsRequest requestBody, CancellationToken ct)
    {
        if (requestBody.Lines.Count == 0 || requestBody.Lines.Any(x => x.Quantity <= 0 || decimal.Round(x.Quantity, 3) != x.Quantity) ||
            requestBody.Lines.GroupBy(x => x.RequestLineId).Any(x => x.Count() > 1))
            return BadRequest(new { error = "Enter positive return quantities (up to 3 decimal places) for each line." });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var materialRequest = await db.MaterialRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (materialRequest is null) return NotFound(new { error = "Material request not found." });
        if (!await IsAllowedBranchAsync(materialRequest.BranchId, ct)) return Forbid();
        foreach (var returned in requestBody.Lines)
        {
            var line = materialRequest.Lines.SingleOrDefault(x => x.Id == returned.RequestLineId);
            if (line is null || returned.Quantity > line.QuantityIssued - line.QuantityReturned)
                return BadRequest(new { error = "A return quantity exceeds the amount issued and not yet returned." });
            line.QuantityReturned += returned.Quantity;
            var stock = await GetOrCreateStockAsync(materialRequest.BranchId, line.MaterialId, ct);
            stock.QuantityOnHand += returned.Quantity;
            AddMovement(materialRequest.BranchId, line.MaterialId, returned.Quantity, "Returned from production",
                materialRequest.Number, $"Unused material returned from production order {materialRequest.ProductionOrderReference}".TrimEnd());
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToRequestDtosAsync([materialRequest], ct)).Single());
    }

    [HttpPost("requests/{id:guid}/cancel")]
    public async Task<IActionResult> CancelRequest(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var request = await db.MaterialRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (request is null) return NotFound(new { error = "Material request not found." });
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return Forbid();
        if (request.Status is "Issued" or "Cancelled" || request.Lines.Any(x => x.QuantityIssued > x.QuantityReturned))
            return Conflict(new { error = "Return any issued materials before cancelling this request." });
        foreach (var line in request.Lines.Where(x => x.QuantityReserved > 0))
        {
            var stock = await GetOrCreateStockAsync(request.BranchId, line.MaterialId, ct);
            stock.QuantityReserved = Math.Max(0m, stock.QuantityReserved - line.QuantityReserved);
            line.QuantityReserved = 0;
        }
        request.Status = "Cancelled";
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    private async Task<string?> ValidateMaterialAsync(SaveMaterialRequest request, Guid? existingId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return "The selected branch is not available to your account.";
        if (string.IsNullOrWhiteSpace(request.Sku) || request.Sku.Trim().Length > 48) return "Enter an SKU up to 48 characters.";
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 160) return "Enter a material name up to 160 characters.";
        if (string.IsNullOrWhiteSpace(request.UnitOfMeasure) || request.UnitOfMeasure.Trim().Length > 24) return "Enter a unit of measure up to 24 characters.";
        var sku = request.Sku.Trim();
        if (await db.InventoryMaterials.AnyAsync(x => x.Sku == sku && x.Id != (existingId ?? Guid.Empty), ct)) return "That material SKU is already in use.";
        return null;
    }

    private async Task<MaterialDto?> MaterialAsync(Guid id, Guid branchId, CancellationToken ct) =>
        await (from material in db.InventoryMaterials.AsNoTracking().Where(x => x.Id == id)
               join stock in db.BranchMaterialStocks.AsNoTracking().Where(x => x.BranchId == branchId)
                   on material.Id equals stock.MaterialId into stocks
               from stock in stocks.DefaultIfEmpty()
               select new MaterialDto(material.Id, material.Sku, material.Name, material.UnitOfMeasure,
                   stock == null ? 0m : stock.QuantityOnHand, stock == null ? 0m : stock.QuantityReserved,
                   stock == null ? 0m : stock.ReorderLevel, material.IsActive,
                   db.SupplierMaterials.Count(x => x.MaterialId == material.Id))).SingleOrDefaultAsync(ct);

    private async Task<(string? Error, Dictionary<Guid, decimal> Values)> ValidateMaterialPurchaseOrderAsync(SaveMaterialPurchaseOrderRequest request, CancellationToken ct)
    {
        var empty = new Dictionary<Guid, decimal>();
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return ("The selected branch is not available to your account.", empty);
        if (!await db.Suppliers.AnyAsync(x => x.Id == request.SupplierId && x.IsActive, ct)) return ("Choose an active supplier.", empty);
        if (request.Lines.Count is < 1 or > 100 || request.Lines.Any(x => x.Quantity <= 0 || decimal.Round(x.Quantity, 3) != x.Quantity))
            return ("A material order needs 1 to 100 lines with positive quantities (up to 3 decimal places).", empty);
        if (request.Lines.GroupBy(x => x.MaterialId).Any(x => x.Count() > 1)) return ("A material can only appear once in an order.", empty);
        if (request.Notes?.Trim().Length > 1000) return ("Notes must be 1,000 characters or fewer.", empty);
        if (request.ExpectedAtUtc is DateTime expected && expected.ToLocalTime().Date < DateTime.Today) return ("Expected date cannot be in the past.", empty);
        var ids = request.Lines.Select(x => x.MaterialId).Distinct().ToArray();
        if (await db.InventoryMaterials.CountAsync(x => ids.Contains(x.Id) && x.IsActive, ct) != ids.Length) return ("Every line must reference an active material.", empty);
        var values = await db.SupplierMaterials.AsNoTracking().Where(x => x.SupplierId == request.SupplierId && ids.Contains(x.MaterialId))
            .ToDictionaryAsync(x => x.MaterialId, x => x.UnitCost, ct);
        return values.Count == ids.Length && values.Values.All(x => x > 0)
            ? (null, values)
            : ("Every material needs a saved price greater than zero from the selected supplier. Manage material supplier offers first.", empty);
    }

    private async Task<List<MaterialPurchaseOrderDto>> ToPurchaseOrderDtosAsync(IReadOnlyCollection<MaterialPurchaseOrder> orders, CancellationToken ct)
    {
        if (orders.Count == 0) return [];
        var ids = orders.Select(x => x.Id).ToArray();
        var details = await (from line in db.MaterialPurchaseOrderLines.AsNoTracking().Where(x => ids.Contains(x.PurchaseOrderId))
                             join material in db.InventoryMaterials.AsNoTracking() on line.MaterialId equals material.Id
                             select new { line.PurchaseOrderId, Line = new MaterialPurchaseOrderLineDto(line.Id, line.MaterialId,
                                 material.Sku, material.Name, material.UnitOfMeasure, line.QuantityOrdered, line.QuantityReceived, line.UnitCost) })
            .ToListAsync(ct);
        var supplierNames = await db.Suppliers.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        return orders.Select(x => new MaterialPurchaseOrderDto(x.Id, x.Number, x.BranchId, x.SupplierId,
            supplierNames.GetValueOrDefault(x.SupplierId, "(supplier removed)"), x.Status, x.CreatedAtUtc,
            x.ExpectedAtUtc, x.OrderedAtUtc, x.Notes, details.Where(d => d.PurchaseOrderId == x.Id).Select(d => d.Line).ToList())).ToList();
    }

    private async Task<List<MaterialRequestDto>> ToRequestDtosAsync(IReadOnlyCollection<MaterialRequest> requests, CancellationToken ct)
    {
        if (requests.Count == 0) return [];
        var ids = requests.Select(x => x.Id).ToArray();
        var details = await (from line in db.MaterialRequestLines.AsNoTracking().Where(x => ids.Contains(x.MaterialRequestId))
                             join material in db.InventoryMaterials.AsNoTracking() on line.MaterialId equals material.Id
                             select new { line.MaterialRequestId, Line = new MaterialRequestLineDto(line.Id, line.MaterialId,
                                 material.Sku, material.Name, material.UnitOfMeasure, line.QuantityRequested,
                                 line.QuantityReserved, line.QuantityIssued, line.QuantityReturned) })
            .ToListAsync(ct);
        var branches = await db.Branches.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        return requests.Select(x => new MaterialRequestDto(x.Id, x.Number, x.BranchId,
            branches.GetValueOrDefault(x.BranchId, "(branch removed)"), x.ProductionOrderReference, x.Status,
            x.CreatedAtUtc, x.Notes, details.Where(d => d.MaterialRequestId == x.Id).Select(d => d.Line).ToList())).ToList();
    }

    private async Task<BranchMaterialStock> GetOrCreateStockAsync(Guid branchId, Guid materialId, CancellationToken ct)
    {
        var stock = await db.BranchMaterialStocks.SingleOrDefaultAsync(x => x.BranchId == branchId && x.MaterialId == materialId, ct);
        if (stock is not null) return stock;
        stock = new BranchMaterialStock { BranchId = branchId, MaterialId = materialId };
        db.BranchMaterialStocks.Add(stock);
        return stock;
    }

    private void AddMovement(Guid branchId, Guid materialId, decimal delta, string type, string? reference, string notes, Guid? supplierId = null) =>
        db.MaterialStockMovements.Add(new MaterialStockMovement
        {
            Type = type, BranchId = branchId, MaterialId = materialId, Quantity = Math.Abs(delta), QuantityChange = delta,
            SupplierId = supplierId, Reference = (reference ?? string.Empty).Trim()[..Math.Min(80, (reference ?? string.Empty).Trim().Length)],
            Notes = notes.Trim()[..Math.Min(500, notes.Trim().Length)], PerformedByUserId = UserId()
        });

    private Guid? UserId() => Guid.TryParse(User.FindFirst("sub")?.Value, out var id) ? id : null;
    private bool IsBranchEnabled() => string.Equals(currentTenant.CompanySize, "Medium", StringComparison.OrdinalIgnoreCase);

    private async Task<bool> IsAllowedBranchAsync(Guid branchId, CancellationToken ct)
    {
        if (branchId == Guid.Empty || !await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive, ct)) return false;
        if (IsBranchEnabled()) return await branchAssignments.GetAssignedBranchIdAsync(User, ct) == branchId;
        await TenantBranchDefaults.EnsureMainBranchAsync(db, ct);
        var main = await db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Code == "MAIN" ? 0 : 1)
            .ThenBy(b => b.Name).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
        return main == branchId;
    }
}

public sealed record MaterialDto(Guid Id, string Sku, string Name, string UnitOfMeasure, decimal QuantityOnHand,
    decimal QuantityReserved, decimal ReorderLevel, bool IsActive, int SupplierCount)
{
    public decimal QuantityAvailable => QuantityOnHand - QuantityReserved;
}
public sealed record SaveMaterialRequest(Guid BranchId, string Sku, string Name, string UnitOfMeasure);
public sealed record SetMaterialStatusRequest(bool IsActive);
public sealed record MaterialOfferDto(Guid SupplierId, string SupplierName, decimal UnitCost, DateTime UpdatedAtUtc);
public sealed record MaterialOfferRequest(Guid SupplierId, decimal UnitCost);
public sealed record ReplaceMaterialOffersRequest(List<MaterialOfferRequest> Offers);
public sealed record SetMaterialReorderLevelRequest(decimal ReorderLevel);
public sealed record AdjustMaterialStockRequest(Guid BranchId, Guid MaterialId, decimal QuantityChange, string Reason);
public sealed record AdjustMaterialStockResponse(string Reference);
public sealed record SubmitMaterialOrderApprovalRequest(string? Note);
public sealed record SaveMaterialPurchaseOrderLineRequest(Guid MaterialId, decimal Quantity);
public sealed record SaveMaterialPurchaseOrderRequest(Guid BranchId, Guid SupplierId, DateTime? ExpectedAtUtc, string? Notes, List<SaveMaterialPurchaseOrderLineRequest> Lines);
public sealed record ReceiveMaterialPurchaseOrderLineRequest(Guid PurchaseOrderLineId, decimal Quantity);
public sealed record ReceiveMaterialPurchaseOrderRequest(string? Reference, List<ReceiveMaterialPurchaseOrderLineRequest> Lines);
public sealed record MaterialPurchaseOrderLineDto(Guid Id, Guid MaterialId, string Sku, string MaterialName, string UnitOfMeasure, decimal QuantityOrdered, decimal QuantityReceived, decimal UnitCost);
public sealed record MaterialPurchaseOrderDto(Guid Id, string Number, Guid BranchId, Guid SupplierId, string SupplierName, string Status, DateTime CreatedAtUtc, DateTime? ExpectedAtUtc, DateTime? OrderedAtUtc, string Notes, IReadOnlyList<MaterialPurchaseOrderLineDto> Lines);
public sealed record CreateMaterialRequestLine(Guid MaterialId, decimal Quantity);
public sealed record CreateMaterialRequest(Guid BranchId, string? ProductionOrderReference, string? Notes, List<CreateMaterialRequestLine> Lines);
public sealed record ReturnUnusedMaterialLine(Guid RequestLineId, decimal Quantity);
public sealed record ReturnUnusedMaterialsRequest(List<ReturnUnusedMaterialLine> Lines);
public sealed record MaterialRequestLineDto(Guid Id, Guid MaterialId, string Sku, string MaterialName, string UnitOfMeasure, decimal QuantityRequested, decimal QuantityReserved, decimal QuantityIssued, decimal QuantityReturned);
public sealed record MaterialRequestDto(Guid Id, string Number, Guid BranchId, string BranchName, string ProductionOrderReference, string Status, DateTime CreatedAtUtc, string Notes, IReadOnlyList<MaterialRequestLineDto> Lines);
