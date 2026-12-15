using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Company-level branch manager setup. The Tenant Admin can change assignments; Tenant Admins
/// and company-wide Owner/Managers can read assignment status. Branch Managers cannot.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.TenantAdmin + "," + ThreadFlowRoles.TenantOwnerManager)]
[Route("api/tenant/branch-managers")]
public sealed class TenantBranchManagersController(
    BranchManagerAssignmentService assignments) : ControllerBase
{
    [HttpGet("preflight")]
    public async Task<ActionResult<BranchManagerPreflight>> GetPreflight(
        CancellationToken cancellationToken) =>
        Ok(await assignments.GetPreflightAsync(cancellationToken));

    [HttpPut("{branchId:guid}")]
    [Authorize(Roles = ThreadFlowRoles.TenantAdmin)]
    public async Task<ActionResult<BranchManagerPreflight>> Assign(
        Guid branchId,
        [FromBody] AssignBranchManagerRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await assignments.AssignAsync(
                branchId,
                request.ManagerUserId,
                UserId(),
                request.Note,
                cancellationToken);
            return Ok(await assignments.GetPreflightAsync(cancellationToken));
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

public sealed record AssignBranchManagerRequest(Guid ManagerUserId, string? Note);
