using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Selling-price promotions owned by the Tenant Owner/Manager. Product and SKU records stay in the
/// Inventory/Purchasing workflow; this controller only manages the promotion wrapper, its scope,
/// eligibility, effective dates and active state.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.TenantOwnerManager)]
[Route("api/company/promotions")]
public sealed class PromotionsController(PromotionService promotions) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PromotionRow>>> GetAll(
        [FromQuery] bool includeInactive,
        [FromQuery] Guid? branchId,
        CancellationToken cancellationToken) =>
        Ok(await promotions.GetAsync(includeInactive, branchId, cancellationToken));

    [HttpGet("catalog")]
    public async Task<ActionResult<IReadOnlyList<PromotionProductRow>>> GetCatalog(
        CancellationToken cancellationToken) =>
        Ok(await promotions.GetProductsAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<PromotionRow>> Create(
        [FromBody] SavePromotionCommand request,
        CancellationToken cancellationToken)
    {
        try
        {
            var created = await promotions.CreateAsync(request, UserId(), cancellationToken);
            return StatusCode(StatusCodes.Status201Created, created);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<PromotionRow>> Update(
        Guid id,
        [FromBody] SavePromotionCommand request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await promotions.UpdateAsync(id, request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<PromotionRow>> SetStatus(
        Guid id,
        [FromBody] SetPromotionStatusRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await promotions.SetActiveAsync(id, request.IsActive, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    private Guid? UserId() => Guid.TryParse(User.FindFirstValue("sub"), out var userId)
        ? userId
        : null;
}

public sealed record SetPromotionStatusRequest(bool IsActive);
