using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Staff raise operational requests for their own branch. Nothing outside the request rows is
/// written here; the Branch Manager's approval performs the actual operation.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.InventoryPurchasingStaff + "," + ThreadFlowRoles.Manufacturing)]
[Route("api/operational-requests")]
public sealed class OperationalRequestsController(
    TenantDbContext db,
    OperationalRequestService requests,
    TenantBranchAssignmentService branchAssignments,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpGet("types")]
    public ActionResult<IReadOnlyList<OperationalRequestTypeInfo>> GetTypes() =>
        Ok(OperationalRequestService.RequestTypes);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OperationalRequestRow>>> GetAll(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var branchId = await AssignedBranchIdAsync(cancellationToken);
        if (branchId is null) return BranchNotAssigned();
        return Ok(await requests.GetAsync(branchId.Value, status, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OperationalRequestDetail>> Get(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branchId = await AssignedBranchIdAsync(cancellationToken);
        if (branchId is null) return BranchNotAssigned();
        var detail = await requests.GetDetailAsync(id, branchId.Value, cancellationToken);
        return detail is null ? NotFound(new { error = "Request not found for your branch." }) : Ok(detail);
    }

    [HttpPost]
    public async Task<ActionResult<OperationalRequestRow>> Create(
        [FromBody] CreateOperationalRequestRequest request,
        CancellationToken cancellationToken)
    {
        var branchId = await AssignedBranchIdAsync(cancellationToken);
        if (branchId is null) return BranchNotAssigned();

        try
        {
            var created = await requests.CreateAsync(
                new CreateOperationalRequestCommand(
                    branchId.Value,
                    request.RequestType,
                    request.Reason,
                    request.RelatedRecordId),
                UserId(),
                cancellationToken);

            return StatusCode(StatusCodes.Status201Created, new
            {
                created.Id,
                created.Number,
                created.RequestType,
                created.Status,
                created.RequestedAtUtc
            });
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

    /// <summary>
    /// Staff work in their assigned branch. Plans without branch management have a single
    /// operating branch, so the request goes to the first active branch instead of failing.
    /// </summary>
    private async Task<Guid?> AssignedBranchIdAsync(CancellationToken cancellationToken)
    {
        var assigned = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
        if (assigned is Guid branchId)
            return branchId;
        if (string.Equals(currentTenant.CompanySize, "Medium", StringComparison.OrdinalIgnoreCase))
            return null;

        return await db.Branches.AsNoTracking()
            .Where(branch => branch.IsActive)
            .OrderBy(branch => branch.Code)
            .Select(branch => (Guid?)branch.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private ObjectResult BranchNotAssigned() =>
        Conflict(new
        {
            error = "Your account has no branch assignment. Ask the Tenant Admin to assign you to a branch."
        });

    private Guid UserId() => Guid.TryParse(User.FindFirstValue("sub"), out var userId)
        ? userId
        : Guid.Empty;
}

public sealed record CreateOperationalRequestRequest(
    string? RequestType,
    string? Reason,
    Guid? RelatedRecordId);
