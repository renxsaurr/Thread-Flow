using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Domain.Modules.Manufacturing;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Manufacturing actor: product recipes, production orders and finished-goods output.
/// Material reservation, issue and returns stay with Inventory/Purchasing, so this controller only
/// creates the material request and reads back what Inventory recorded against it.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.Manufacturing)]
[RequireSmallTenantPlan]
[Route("api/manufacturing")]
public sealed class ManufacturingController(
    TenantDbContext db,
    TenantBranchAssignmentService branchAssignments,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    private const int MaxLines = 100;
    private const int MaxPlannedQuantity = 1_000_000;

    [HttpGet("branches")]
    public async Task<ActionResult<IReadOnlyList<ManufacturingBranchDto>>> GetBranches(CancellationToken ct)
    {
        await TenantBranchDefaults.EnsureMainBranchAsync(db, ct);
        if (IsBranchEnabled())
        {
            var assignedBranchId = await branchAssignments.GetAssignedBranchIdAsync(User, ct);
            return Ok(await db.Branches.AsNoTracking()
                .Where(x => x.IsActive && x.Id == assignedBranchId)
                .OrderBy(x => x.Name)
                .Select(x => new ManufacturingBranchDto(x.Id, x.Code, x.Name)).ToListAsync(ct));
        }

        return Ok(await db.Branches.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Code == "MAIN" ? 0 : 1)
            .ThenBy(x => x.Name)
            .Select(x => new ManufacturingBranchDto(x.Id, x.Code, x.Name))
            .Take(1).ToListAsync(ct));
    }

    [HttpGet("products")]
    public async Task<ActionResult<IReadOnlyList<ManufacturingProductDto>>> GetProducts([FromQuery] Guid branchId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        return Ok(await (from product in db.Products.AsNoTracking()
                         join stock in db.BranchProductStocks.AsNoTracking().Where(x => x.BranchId == branchId)
                             on product.Id equals stock.ProductId into stocks
                         from stock in stocks.DefaultIfEmpty()
                         where product.IsActive
                         orderby product.Name
                         select new ManufacturingProductDto(product.Id, product.Sku, product.Name, product.Color,
                             product.Size, product.UnitPrice, stock == null ? 0 : stock.QuantityOnHand))
            .ToListAsync(ct));
    }

    [HttpGet("materials")]
    public async Task<ActionResult<IReadOnlyList<ManufacturingMaterialDto>>> GetMaterials([FromQuery] Guid branchId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        return Ok(await (from material in db.InventoryMaterials.AsNoTracking()
                         join stock in db.BranchMaterialStocks.AsNoTracking().Where(x => x.BranchId == branchId)
                             on material.Id equals stock.MaterialId into stocks
                         from stock in stocks.DefaultIfEmpty()
                         orderby material.Name
                         select new ManufacturingMaterialDto(material.Id, material.Sku, material.Name,
                             material.UnitOfMeasure, material.IsActive,
                             stock == null ? 0m : stock.QuantityOnHand,
                             stock == null ? 0m : stock.QuantityReserved))
            .ToListAsync(ct));
    }

    [HttpGet("recipes")]
    public async Task<ActionResult<IReadOnlyList<ProductRecipeDto>>> GetRecipes([FromQuery] Guid branchId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        var recipes = await db.ProductRecipes.AsNoTracking().OrderBy(x => x.UpdatedAtUtc).ToListAsync(ct);
        return Ok(await ToRecipeDtosAsync(recipes, ct));
    }

    [HttpPost("recipes")]
    public async Task<ActionResult<ProductRecipeDto>> CreateRecipe([FromBody] SaveProductRecipeRequest request, CancellationToken ct)
    {
        var error = await ValidateRecipeAsync(request, null, ct);
        if (error is not null) return BadRequest(new { error });
        var now = DateTime.UtcNow;
        var recipe = new ProductRecipe
        {
            ProductId = request.ProductId,
            Revision = 1,
            Notes = request.Notes?.Trim() ?? string.Empty,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            UpdatedByUserId = UserId(),
            Lines = request.Lines.Select(x => new ProductRecipeLine
            {
                MaterialId = x.MaterialId,
                QuantityPerUnit = x.QuantityPerUnit
            }).ToList()
        };
        db.ProductRecipes.Add(recipe);
        await db.SaveChangesAsync(ct);
        return Ok((await ToRecipeDtosAsync([recipe], ct)).Single());
    }

    [HttpPut("recipes/{id:guid}")]
    public async Task<ActionResult<ProductRecipeDto>> UpdateRecipe(Guid id, [FromBody] SaveProductRecipeRequest request, CancellationToken ct)
    {
        var recipe = await db.ProductRecipes.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (recipe is null) return NotFound(new { error = "Recipe not found." });
        if (recipe.ProductId != request.ProductId)
            return BadRequest(new { error = "A recipe belongs to one finished product and cannot be moved to another." });
        var error = await ValidateRecipeAsync(request, id, ct);
        if (error is not null) return BadRequest(new { error });
        recipe.Notes = request.Notes?.Trim() ?? string.Empty;
        recipe.Revision += 1;
        recipe.UpdatedAtUtc = DateTime.UtcNow;
        recipe.UpdatedByUserId = UserId();
        db.ProductRecipeLines.RemoveRange(recipe.Lines);
        recipe.Lines.Clear();
        db.ProductRecipeLines.AddRange(request.Lines.Select(x => new ProductRecipeLine
        {
            ProductRecipeId = recipe.Id,
            MaterialId = x.MaterialId,
            QuantityPerUnit = x.QuantityPerUnit
        }));
        await db.SaveChangesAsync(ct);
        return Ok((await ToRecipeDtosAsync([recipe], ct)).Single());
    }

    /// <summary>
    /// Requirements for a product and quantity without saving anything, so the planned output and
    /// the branch's stock availability can be reviewed before the production order is submitted.
    /// </summary>
    [HttpGet("recipe-preview")]
    public async Task<ActionResult<IReadOnlyList<MaterialRequirementPreviewDto>>> PreviewRequirements(
        [FromQuery] Guid branchId, [FromQuery] Guid productId, [FromQuery] int plannedQuantity, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        if (plannedQuantity is < 1 or > MaxPlannedQuantity)
            return BadRequest(new { error = $"Planned quantity must be between 1 and {MaxPlannedQuantity:N0}." });
        var recipe = await LoadRecipeAsync(productId, ct);
        if (recipe is null) return BadRequest(new { error = "This product does not have a recipe yet. Maintain the recipe first." });
        var requirements = await BuildRequirementsAsync(recipe, plannedQuantity, branchId, ct);
        return Ok(requirements);
    }

    [HttpGet("orders")]
    public async Task<ActionResult<IReadOnlyList<ProductionOrderDto>>> GetOrders([FromQuery] Guid branchId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(branchId, ct)) return Forbid();
        var orders = await db.ProductionOrders.AsNoTracking().Where(x => x.BranchId == branchId)
            .OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        return Ok(await ToOrderDtosAsync(orders, ct));
    }

    [HttpGet("orders/{id:guid}")]
    public async Task<ActionResult<ProductionOrderDto>> GetOrder(Guid id, CancellationToken ct)
    {
        var order = await db.ProductionOrders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Production order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        return Ok((await ToOrderDtosAsync([order], ct)).Single());
    }

    [HttpPost("orders")]
    public async Task<ActionResult<ProductionOrderDto>> CreateOrder([FromBody] CreateProductionOrderRequest request, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(request.BranchId, ct))
            return BadRequest(new { error = "The selected branch is not available to your account." });
        if (request.PlannedQuantity is < 1 or > MaxPlannedQuantity)
            return BadRequest(new { error = $"Planned quantity must be between 1 and {MaxPlannedQuantity:N0}." });
        if (request.Notes?.Trim().Length > 1000)
            return BadRequest(new { error = "Notes must be 1,000 characters or fewer." });
        if (!await db.Products.AnyAsync(x => x.Id == request.ProductId && x.IsActive, ct))
            return BadRequest(new { error = "Choose an active finished product." });

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var recipe = await LoadRecipeAsync(request.ProductId, ct);
        if (recipe is null)
            return BadRequest(new { error = "This product does not have a recipe yet. Maintain the recipe first." });
        var requirements = await BuildRequirementsAsync(recipe, request.PlannedQuantity, request.BranchId, ct);
        if (requirements.Count == 0)
            return BadRequest(new { error = "The recipe has no material lines, so no requirements can be calculated." });

        var now = DateTime.UtcNow;
        var order = new ProductionOrder
        {
            Number = $"PRO-{now:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..40].ToUpperInvariant(),
            BranchId = request.BranchId,
            ProductId = request.ProductId,
            RecipeRevision = recipe.Revision,
            PlannedQuantity = request.PlannedQuantity,
            Status = ProductionOrderStatuses.Draft,
            CreatedAtUtc = now,
            CreatedByUserId = UserId(),
            Notes = request.Notes?.Trim() ?? string.Empty,
            Requirements = requirements.Select(x => new ProductionOrderRequirement
            {
                MaterialId = x.MaterialId,
                MaterialSku = x.Sku,
                MaterialName = x.MaterialName,
                UnitOfMeasure = x.UnitOfMeasure,
                QuantityPerUnit = x.QuantityPerUnit,
                RequiredQuantity = x.RequiredQuantity
            }).ToList()
        };
        db.ProductionOrders.Add(order);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToOrderDtosAsync([order], ct)).Single());
    }

    /// <summary>
    /// Creates the linked material request from the order's frozen requirements. Inventory/Purchasing
    /// keeps handling reservation and issue through its own workflow.
    /// </summary>
    [HttpPost("orders/{id:guid}/request-materials")]
    public async Task<ActionResult<ProductionOrderDto>> RequestMaterials(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var order = await db.ProductionOrders.Include(x => x.Requirements).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Production order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        if (order.Status == ProductionOrderStatuses.Cancelled)
            return Conflict(new { error = "A cancelled production order cannot request materials." });
        if (order.Status == ProductionOrderStatuses.Completed)
            return Conflict(new { error = "This production order is already completed." });
        if (order.MaterialRequestId is not null)
            return Conflict(new { error = "Materials were already requested for this production order." });
        if (order.Requirements.Count == 0)
            return Conflict(new { error = "This production order has no calculated requirements." });

        var now = DateTime.UtcNow;
        var materialRequest = new MaterialRequest
        {
            Number = $"MR-{now:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..40].ToUpperInvariant(),
            BranchId = order.BranchId,
            ProductionOrderReference = order.Number,
            Notes = $"Materials for production order {order.Number}.",
            RequestedByUserId = UserId(),
            Lines = order.Requirements.Select(x => new MaterialRequestLine
            {
                MaterialId = x.MaterialId,
                QuantityRequested = x.RequiredQuantity
            }).ToList()
        };
        db.MaterialRequests.Add(materialRequest);
        order.MaterialRequestId = materialRequest.Id;
        order.Status = ProductionOrderStatuses.Requested;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToOrderDtosAsync([order], ct)).Single());
    }

    /// <summary>
    /// Records the actual quantity completed and adds exactly that quantity to the branch's
    /// sellable product stock. A second completion is rejected so stock is never added twice.
    /// </summary>
    [HttpPost("orders/{id:guid}/complete")]
    public async Task<ActionResult<ProductionOrderDto>> CompleteOrder(Guid id, [FromBody] CompleteProductionOrderRequest request, CancellationToken ct)
    {
        if (request.ActualQuantity is < 1 or > MaxPlannedQuantity)
            return BadRequest(new { error = "Enter the actual quantity completed (at least 1)." });
        if (request.Notes?.Trim().Length > 1000)
            return BadRequest(new { error = "Completion notes must be 1,000 characters or fewer." });

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var order = await db.ProductionOrders.Include(x => x.Requirements).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Production order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        if (order.Status == ProductionOrderStatuses.Completed)
            return Conflict(new { error = "This production order is already completed. Finished stock is only added once." });
        if (order.Status == ProductionOrderStatuses.Cancelled)
            return Conflict(new { error = "A cancelled production order cannot be completed." });
        if (request.ActualQuantity > order.PlannedQuantity)
            return BadRequest(new { error = $"Actual output cannot exceed the planned quantity of {order.PlannedQuantity:N0}." });

        var stock = await db.BranchProductStocks.SingleOrDefaultAsync(
            x => x.BranchId == order.BranchId && x.ProductId == order.ProductId, ct);
        if (stock is null)
        {
            stock = new BranchProductStock { BranchId = order.BranchId, ProductId = order.ProductId };
            db.BranchProductStocks.Add(stock);
        }
        if ((long)stock.QuantityOnHand + request.ActualQuantity > int.MaxValue)
            return BadRequest(new { error = "Finished stock would exceed the supported limit." });
        stock.QuantityOnHand += request.ActualQuantity;

        var now = DateTime.UtcNow;
        db.InventoryStockMovements.Add(new InventoryStockMovement
        {
            Type = "Production output",
            BranchId = order.BranchId,
            ProductId = order.ProductId,
            Quantity = request.ActualQuantity,
            QuantityChange = request.ActualQuantity,
            Reference = order.Number,
            Notes = $"Actual output of {request.ActualQuantity:N0} unit(s) completed against a plan of {order.PlannedQuantity:N0}.".Trim(),
            PerformedByUserId = UserId(),
            OccurredAtUtc = now
        });

        order.CompletedQuantity = request.ActualQuantity;
        order.Status = ProductionOrderStatuses.Completed;
        order.CompletedAtUtc = now;
        order.CompletedByUserId = UserId();
        order.CompletionNotes = request.Notes?.Trim() ?? string.Empty;

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok((await ToOrderDtosAsync([order], ct)).Single());
    }

    [HttpPost("orders/{id:guid}/cancel")]
    public async Task<IActionResult> CancelOrder(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var order = await db.ProductionOrders.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound(new { error = "Production order not found." });
        if (!await IsAllowedBranchAsync(order.BranchId, ct)) return Forbid();
        if (order.Status == ProductionOrderStatuses.Completed)
            return Conflict(new { error = "A completed production order cannot be cancelled." });
        if (order.Status == ProductionOrderStatuses.Cancelled)
            return Conflict(new { error = "This production order is already cancelled." });

        if (order.MaterialRequestId is Guid requestId)
        {
            var request = await db.MaterialRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == requestId, ct);
            if (request is not null && request.Status != "Cancelled")
            {
                if (request.Lines.Any(x => x.QuantityIssued > x.QuantityReturned))
                    return Conflict(new { error = "Return the materials issued to production before cancelling this order." });
                foreach (var line in request.Lines.Where(x => x.QuantityReserved > 0))
                {
                    var stock = await db.BranchMaterialStocks.SingleOrDefaultAsync(
                        x => x.BranchId == request.BranchId && x.MaterialId == line.MaterialId, ct);
                    if (stock is null) continue;
                    stock.QuantityReserved = Math.Max(0m, stock.QuantityReserved - line.QuantityReserved);
                    line.QuantityReserved = 0;
                }
                request.Status = "Cancelled";
            }
        }

        order.Status = ProductionOrderStatuses.Cancelled;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    private async Task<string?> ValidateRecipeAsync(SaveProductRecipeRequest request, Guid? existingId, CancellationToken ct)
    {
        if (!await IsAllowedBranchAsync(request.BranchId, ct)) return "The selected branch is not available to your account.";
        if (!await db.Products.AnyAsync(x => x.Id == request.ProductId && x.IsActive, ct)) return "Choose an active finished product.";
        if (request.Notes?.Trim().Length > 1000) return "Recipe notes must be 1,000 characters or fewer.";
        if (request.Lines.Count is < 1 or > MaxLines) return $"A recipe needs 1 to {MaxLines} material lines.";
        if (request.Lines.Any(x => x.QuantityPerUnit <= 0 || x.QuantityPerUnit > 999999999999999.999m || decimal.Round(x.QuantityPerUnit, 3) != x.QuantityPerUnit))
            return "Every recipe quantity must be greater than zero with up to 3 decimal places, in the material's unit.";
        if (request.Lines.GroupBy(x => x.MaterialId).Any(x => x.Count() > 1))
            return "Each material can appear only once in a recipe.";
        if (await db.ProductRecipes.AnyAsync(x => x.ProductId == request.ProductId && x.Id != (existingId ?? Guid.Empty), ct))
            return "This product already has a recipe. Edit the existing recipe instead.";
        var ids = request.Lines.Select(x => x.MaterialId).Distinct().ToArray();
        var materials = await db.InventoryMaterials.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        if (materials.Count != ids.Length) return "Every recipe line must reference an existing raw material.";
        if (materials.Any(x => !x.IsActive)) return "Every recipe line must reference an active raw material.";
        return null;
    }

    private Task<ProductRecipe?> LoadRecipeAsync(Guid productId, CancellationToken ct) =>
        db.ProductRecipes.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.ProductId == productId, ct);

    private async Task<List<MaterialRequirementPreviewDto>> BuildRequirementsAsync(
        ProductRecipe recipe, int plannedQuantity, Guid branchId, CancellationToken ct)
    {
        var materialIds = recipe.Lines.Select(x => x.MaterialId).ToArray();
        var materials = await db.InventoryMaterials.AsNoTracking().Where(x => materialIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        var stocks = await db.BranchMaterialStocks.AsNoTracking()
            .Where(x => x.BranchId == branchId && materialIds.Contains(x.MaterialId))
            .ToDictionaryAsync(x => x.MaterialId, ct);

        return recipe.Lines
            .OrderBy(x => materials.TryGetValue(x.MaterialId, out var known) ? known.Name : x.MaterialId.ToString())
            .Select(line =>
            {
                materials.TryGetValue(line.MaterialId, out var material);
                stocks.TryGetValue(line.MaterialId, out var stock);
                var required = decimal.Round(line.QuantityPerUnit * plannedQuantity, 3);
                var onHand = stock?.QuantityOnHand ?? 0m;
                var reserved = stock?.QuantityReserved ?? 0m;
                return new MaterialRequirementPreviewDto(line.MaterialId,
                    material?.Sku ?? string.Empty,
                    material?.Name ?? "(material removed)",
                    material?.UnitOfMeasure ?? string.Empty,
                    line.QuantityPerUnit,
                    required,
                    onHand,
                    reserved,
                    Math.Max(0m, onHand - reserved));
            })
            .ToList();
    }

    private async Task<List<ProductRecipeDto>> ToRecipeDtosAsync(IReadOnlyCollection<ProductRecipe> recipes, CancellationToken ct)
    {
        if (recipes.Count == 0) return [];
        var recipeIds = recipes.Select(x => x.Id).ToArray();
        var productIds = recipes.Select(x => x.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => new { x.Sku, x.Name }, ct);
        var lines = await (from line in db.ProductRecipeLines.AsNoTracking().Where(x => recipeIds.Contains(x.ProductRecipeId))
                           join material in db.InventoryMaterials.AsNoTracking() on line.MaterialId equals material.Id
                           orderby material.Name
                           select new
                           {
                               line.ProductRecipeId,
                               Line = new ProductRecipeLineDto(line.Id, line.MaterialId, material.Sku, material.Name,
                                   material.UnitOfMeasure, line.QuantityPerUnit)
                           }).ToListAsync(ct);
        return recipes.Select(recipe =>
        {
            products.TryGetValue(recipe.ProductId, out var product);
            return new ProductRecipeDto(recipe.Id, recipe.ProductId, product?.Sku ?? string.Empty,
                product?.Name ?? "(product removed)", recipe.Revision, recipe.Notes, recipe.UpdatedAtUtc,
                lines.Where(x => x.ProductRecipeId == recipe.Id).Select(x => x.Line).ToList());
        }).ToList();
    }

    private async Task<List<ProductionOrderDto>> ToOrderDtosAsync(IReadOnlyCollection<ProductionOrder> orders, CancellationToken ct)
    {
        if (orders.Count == 0) return [];
        var orderIds = orders.Select(x => x.Id).ToArray();
        var requirements = await db.ProductionOrderRequirements.AsNoTracking()
            .Where(x => orderIds.Contains(x.ProductionOrderId)).OrderBy(x => x.MaterialName).ToListAsync(ct);
        var productIds = orders.Select(x => x.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => new { x.Sku, x.Name }, ct);
        var branchIds = orders.Select(x => x.BranchId).Distinct().ToArray();
        var branches = await db.Branches.AsNoTracking().Where(x => branchIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var requestIds = orders.Where(x => x.MaterialRequestId.HasValue).Select(x => x.MaterialRequestId!.Value).ToArray();
        List<MaterialRequest> requests = requestIds.Length == 0
            ? []
            : await db.MaterialRequests.AsNoTracking().Where(x => requestIds.Contains(x.Id)).ToListAsync(ct);
        List<MaterialRequestLine> requestLines = requestIds.Length == 0
            ? []
            : await db.MaterialRequestLines.AsNoTracking().Where(x => requestIds.Contains(x.MaterialRequestId)).ToListAsync(ct);

        return orders.Select(order =>
        {
            products.TryGetValue(order.ProductId, out var product);
            var request = order.MaterialRequestId is Guid requestId
                ? requests.SingleOrDefault(x => x.Id == requestId)
                : null;
            var lines = request is null ? [] : requestLines.Where(x => x.MaterialRequestId == request.Id).ToList();
            var orderRequirements = requirements.Where(x => x.ProductionOrderId == order.Id).Select(requirement =>
            {
                var line = lines.FirstOrDefault(x => x.MaterialId == requirement.MaterialId);
                return new ProductionOrderRequirementDto(requirement.Id, requirement.MaterialId, requirement.MaterialSku,
                    requirement.MaterialName, requirement.UnitOfMeasure, requirement.QuantityPerUnit,
                    requirement.RequiredQuantity, line?.QuantityReserved ?? 0m, line?.QuantityIssued ?? 0m,
                    line?.QuantityReturned ?? 0m);
            }).ToList();
            return new ProductionOrderDto(order.Id, order.Number, order.BranchId,
                branches.GetValueOrDefault(order.BranchId, "(branch removed)"), order.ProductId,
                product?.Sku ?? string.Empty, product?.Name ?? "(product removed)", order.RecipeRevision,
                order.PlannedQuantity, order.CompletedQuantity, order.Status, order.CreatedAtUtc,
                order.CompletedAtUtc, order.Notes, order.CompletionNotes,
                request is null ? null : new LinkedMaterialRequestDto(request.Id, request.Number, request.Status,
                    request.CreatedAtUtc, lines.Sum(x => x.QuantityRequested), lines.Sum(x => x.QuantityReserved),
                    lines.Sum(x => x.QuantityIssued), lines.Sum(x => x.QuantityReturned)),
                orderRequirements);
        }).ToList();
    }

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

public sealed record ManufacturingBranchDto(Guid Id, string Code, string Name);
public sealed record ManufacturingProductDto(Guid Id, string Sku, string Name, string Color, string Size,
    decimal UnitPrice, int QuantityOnHand);
public sealed record ManufacturingMaterialDto(Guid Id, string Sku, string Name, string UnitOfMeasure,
    bool IsActive, decimal QuantityOnHand, decimal QuantityReserved)
{
    public decimal QuantityAvailable => QuantityOnHand - QuantityReserved;
}
public sealed record MaterialRequirementPreviewDto(Guid MaterialId, string Sku, string MaterialName,
    string UnitOfMeasure, decimal QuantityPerUnit, decimal RequiredQuantity, decimal QuantityOnHand,
    decimal QuantityReserved, decimal QuantityAvailable);
public sealed record ProductRecipeLineDto(Guid Id, Guid MaterialId, string Sku, string MaterialName,
    string UnitOfMeasure, decimal QuantityPerUnit);
public sealed record ProductRecipeDto(Guid Id, Guid ProductId, string ProductSku, string ProductName,
    int Revision, string Notes, DateTime UpdatedAtUtc, IReadOnlyList<ProductRecipeLineDto> Lines);
public sealed record SaveRecipeLineRequest(Guid MaterialId, decimal QuantityPerUnit);
public sealed record SaveProductRecipeRequest(Guid BranchId, Guid ProductId, string? Notes,
    List<SaveRecipeLineRequest> Lines);
public sealed record CreateProductionOrderRequest(Guid BranchId, Guid ProductId, int PlannedQuantity, string? Notes);
public sealed record CompleteProductionOrderRequest(int ActualQuantity, string? Notes);
public sealed record LinkedMaterialRequestDto(Guid Id, string Number, string Status, DateTime CreatedAtUtc,
    decimal QuantityRequested, decimal QuantityReserved, decimal QuantityIssued, decimal QuantityReturned);
public sealed record ProductionOrderRequirementDto(Guid Id, Guid MaterialId, string Sku, string MaterialName,
    string UnitOfMeasure, decimal QuantityPerUnit, decimal RequiredQuantity, decimal QuantityReserved,
    decimal QuantityIssued, decimal QuantityReturned)
{
    public decimal OutstandingToIssue => Math.Max(0m, RequiredQuantity - QuantityIssued);
}
public sealed record ProductionOrderDto(Guid Id, string Number, Guid BranchId, string BranchName, Guid ProductId,
    string ProductSku, string ProductName, int RecipeRevision, int PlannedQuantity, int CompletedQuantity,
    string Status, DateTime CreatedAtUtc, DateTime? CompletedAtUtc, string Notes, string CompletionNotes,
    LinkedMaterialRequestDto? MaterialRequest, IReadOnlyList<ProductionOrderRequirementDto> Requirements);
