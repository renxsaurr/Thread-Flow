using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Controllers;

[ApiController]
[Authorize(Roles = ThreadFlowRoles.TenantOwnerManager + "," + ThreadFlowRoles.BranchManager)]
[RequireSmallTenantPlan]
[Route("api/reports/inventory")]
public sealed class InventoryReportsController(
    TenantDbContext db,
    TenantBranchAssignmentService branchAssignments,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpGet("branches")]
    public async Task<ActionResult<IReadOnlyList<InventoryReportBranchDto>>> GetBranches(
        CancellationToken cancellationToken)
    {
        var branches = await GetScopedBranchesAsync(cancellationToken);
        if (branches is null)
            return Conflict(new { error = "Your account needs an active branch assignment. Contact your Tenant Admin." });

        return Ok(branches.Select(branch =>
            new InventoryReportBranchDto(branch.Id, branch.Code, branch.Name)).ToList());
    }

    [HttpGet]
    public async Task<ActionResult<InventoryReportDto>> GetReport(
        [FromQuery] Guid? branchId,
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken)
    {
        if (fromUtc >= toUtcExclusive)
            return BadRequest(new { error = "The report start must be earlier than its end." });

        var branches = await GetScopedBranchesAsync(cancellationToken);
        if (branches is null)
            return Conflict(new { error = "Your account needs an active branch assignment. Contact your Tenant Admin." });

        if (branchId is Guid requestedBranchId)
        {
            if (!branches.Any(branch => branch.Id == requestedBranchId))
                return Forbid();
            branches = branches.Where(branch => branch.Id == requestedBranchId).ToList();
        }

        var branchIds = branches.Select(branch => branch.Id).ToArray();

        var products = await db.Products.AsNoTracking()
            .Where(product => product.IsActive)
            .OrderBy(product => product.Name)
            .Select(product => new
            {
                product.Id,
                product.Sku,
                product.Name,
                product.Color,
                product.Size
            })
            .ToListAsync(cancellationToken);
        var productStocks = await db.BranchProductStocks.AsNoTracking()
            .Where(stock => branchIds.Contains(stock.BranchId))
            .ToListAsync(cancellationToken);
        var productStockByKey = productStocks.ToDictionary(
            stock => (stock.BranchId, stock.ProductId));

        var materials = await db.InventoryMaterials.AsNoTracking()
            .Where(material => material.IsActive)
            .OrderBy(material => material.Name)
            .Select(material => new
            {
                material.Id,
                material.Sku,
                material.Name,
                material.UnitOfMeasure
            })
            .ToListAsync(cancellationToken);
        var materialStocks = await db.BranchMaterialStocks.AsNoTracking()
            .Where(stock => branchIds.Contains(stock.BranchId))
            .ToListAsync(cancellationToken);
        var materialStockByKey = materialStocks.ToDictionary(
            stock => (stock.BranchId, stock.MaterialId));

        var items = new List<InventoryReportItemDto>(branches.Count * (products.Count + materials.Count));
        foreach (var branch in branches)
        {
            foreach (var product in products)
            {
                productStockByKey.TryGetValue((branch.Id, product.Id), out var stock);
                var variant = string.Join(" · ", new[] { product.Color, product.Size }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
                items.Add(new InventoryReportItemDto(
                    branch.Id, branch.Name, "Product", product.Sku, product.Name, variant,
                    stock?.QuantityOnHand ?? 0, 0, stock?.ReorderLevel ?? 0, "units"));
            }

            foreach (var material in materials)
            {
                materialStockByKey.TryGetValue((branch.Id, material.Id), out var stock);
                items.Add(new InventoryReportItemDto(
                    branch.Id, branch.Name, "Material", material.Sku, material.Name, string.Empty,
                    stock?.QuantityOnHand ?? 0, stock?.QuantityReserved ?? 0,
                    stock?.ReorderLevel ?? 0, material.UnitOfMeasure));
            }
        }

        var productMovements = await (
            from movement in db.InventoryStockMovements.AsNoTracking()
            join product in db.Products.AsNoTracking() on movement.ProductId equals product.Id
            join sourceBranch in db.Branches.AsNoTracking() on movement.BranchId equals sourceBranch.Id
            where (branchIds.Contains(movement.BranchId) ||
                   (movement.DestinationBranchId != null && branchIds.Contains(movement.DestinationBranchId.Value))) &&
                  movement.OccurredAtUtc >= fromUtc.UtcDateTime &&
                  movement.OccurredAtUtc < toUtcExclusive.UtcDateTime
            orderby movement.OccurredAtUtc descending
            select new InventoryReportMovementDto(
                movement.Id,
                movement.Type,
                "Product",
                product.Sku,
                product.Name,
                sourceBranch.Name,
                movement.DestinationBranchId == null
                    ? null
                    : db.Branches.Where(branch => branch.Id == movement.DestinationBranchId)
                        .Select(branch => branch.Name).FirstOrDefault(),
                branchIds.Contains(movement.BranchId)
                    ? movement.QuantityChange
                    : movement.Quantity,
                movement.Reference,
                movement.Notes,
                movement.OccurredAtUtc,
                "units"))
            .Take(250)
            .ToListAsync(cancellationToken);

        var materialMovements = await (
            from movement in db.MaterialStockMovements.AsNoTracking()
            join material in db.InventoryMaterials.AsNoTracking() on movement.MaterialId equals material.Id
            join branch in db.Branches.AsNoTracking() on movement.BranchId equals branch.Id
            where branchIds.Contains(movement.BranchId) &&
                  movement.OccurredAtUtc >= fromUtc.UtcDateTime &&
                  movement.OccurredAtUtc < toUtcExclusive.UtcDateTime
            orderby movement.OccurredAtUtc descending
            select new InventoryReportMovementDto(
                movement.Id,
                movement.Type,
                "Material",
                material.Sku,
                material.Name,
                branch.Name,
                null,
                movement.QuantityChange,
                movement.Reference,
                movement.Notes,
                movement.OccurredAtUtc,
                material.UnitOfMeasure))
            .Take(250)
            .ToListAsync(cancellationToken);

        var movements = productMovements.Concat(materialMovements)
            .OrderByDescending(movement => movement.OccurredAtUtc)
            .Take(250)
            .ToList();

        return Ok(new InventoryReportDto(
            branches.Select(branch => new InventoryReportBranchDto(branch.Id, branch.Code, branch.Name)).ToList(),
            items.OrderBy(item => item.BranchName)
                .ThenBy(item => item.ItemType)
                .ThenBy(item => item.ItemName)
                .ToList(),
            movements));
    }

    private async Task<List<ThreadFlow.Domain.Modules.Management.Branch>?> GetScopedBranchesAsync(
        CancellationToken cancellationToken)
    {
        await TenantBranchDefaults.EnsureMainBranchAsync(db, cancellationToken);
        var activeBranches = db.Branches.AsNoTracking().Where(branch => branch.IsActive);

        if (User.IsInRole(ThreadFlowRoles.BranchManager))
        {
            var assignedBranchId = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
            if (assignedBranchId is null)
                return null;
            return await activeBranches.Where(branch => branch.Id == assignedBranchId.Value)
                .OrderBy(branch => branch.Name).ToListAsync(cancellationToken);
        }

        if (string.Equals(currentTenant.CompanySize, "Medium", StringComparison.OrdinalIgnoreCase))
            return await activeBranches.OrderBy(branch => branch.Name).ToListAsync(cancellationToken);

        return await activeBranches
            .OrderBy(branch => branch.Code == "MAIN" ? 0 : 1)
            .ThenBy(branch => branch.Name)
            .Take(1)
            .ToListAsync(cancellationToken);
    }
}

public sealed record InventoryReportBranchDto(Guid Id, string Code, string Name);

public sealed record InventoryReportItemDto(
    Guid BranchId,
    string BranchName,
    string ItemType,
    string Sku,
    string ItemName,
    string Variant,
    decimal QuantityOnHand,
    decimal QuantityReserved,
    decimal ReorderLevel,
    string UnitOfMeasure);

public sealed record InventoryReportMovementDto(
    Guid Id,
    string Type,
    string ItemType,
    string Sku,
    string ItemName,
    string BranchName,
    string? DestinationBranchName,
    decimal QuantityChange,
    string Reference,
    string Notes,
    DateTime OccurredAtUtc,
    string UnitOfMeasure);

public sealed record InventoryReportDto(
    IReadOnlyList<InventoryReportBranchDto> Branches,
    IReadOnlyList<InventoryReportItemDto> Items,
    IReadOnlyList<InventoryReportMovementDto> Movements);
