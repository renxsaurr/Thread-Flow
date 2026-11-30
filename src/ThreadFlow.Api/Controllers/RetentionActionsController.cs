using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;
using ThreadFlow.Api.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Retention plans and their follow-ups. The Owner/Manager creates and edits plans for any branch;
/// Customer Service can read the plans that cover its branch and record progress and outcomes.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.TenantOwnerManager + "," + ThreadFlowRoles.CustomerServiceAgent)]
[Route("api/company/retention-actions")]
public sealed class RetentionActionsController(
    RetentionActionService retentionActions,
    TenantBranchAssignmentService branchAssignments) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RetentionActionRow>>> GetAll(
        [FromQuery] string? status,
        [FromQuery] Guid? branchId,
        CancellationToken cancellationToken)
    {
        try
        {
            var companyOnly = false;
            if (IsCustomerServiceOnly)
            {
                branchId = await ScopedBranchIdAsync(cancellationToken);
                companyOnly = branchId is null;
            }

            return Ok(await retentionActions.GetAsync(
                status, branchId, cancellationToken, companyOnly));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("customers")]
    public async Task<ActionResult<IReadOnlyList<RetentionCustomerRow>>> GetCustomers(
        CancellationToken cancellationToken) =>
        Ok(await retentionActions.GetCustomersAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<RetentionActionDetail>> Get(
        Guid id,
        CancellationToken cancellationToken)
    {
        var scope = IsCustomerServiceOnly ? await ScopedBranchIdAsync(cancellationToken) : null;
        var detail = await retentionActions.GetDetailAsync(
            id, scope, cancellationToken, companyOnly: IsCustomerServiceOnly && scope is null);
        return detail is null ? NotFound(new { error = "The retention action does not exist." }) : Ok(detail);
    }

    [HttpPost]
    public async Task<ActionResult<RetentionActionRow>> Create(
        [FromBody] SaveRetentionActionCommand request,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.TenantOwnerManager))
            return Forbid();

        try
        {
            var created = await retentionActions.CreateAsync(request, UserId(), cancellationToken);
            return StatusCode(StatusCodes.Status201Created, created);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<RetentionActionRow>> Update(
        Guid id,
        [FromBody] SaveRetentionActionCommand request,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.TenantOwnerManager))
            return Forbid();

        try
        {
            return Ok(await retentionActions.UpdateAsync(id, request, UserId(), cancellationToken));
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

    [HttpPost("{id:guid}/status")]
    public async Task<ActionResult<RetentionActionRow>> ChangeStatus(
        Guid id,
        [FromBody] ChangeRetentionStatusRequest request,
        CancellationToken cancellationToken)
    {
        var scope = IsCustomerServiceOnly ? await ScopedBranchIdAsync(cancellationToken) : null;
        if (IsCustomerServiceOnly &&
            !string.Equals(request.Status, "InProgress", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(request.Status, "Completed", StringComparison.OrdinalIgnoreCase))
            return Forbid();

        try
        {
            return Ok(await retentionActions.ChangeStatusAsync(
                id, request.Status, request.Note, UserId(), scope, cancellationToken,
                companyOnly: IsCustomerServiceOnly && scope is null));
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

    [HttpPost("{id:guid}/outcome")]
    public async Task<ActionResult<RetentionActionRow>> RecordOutcome(
        Guid id,
        [FromBody] RecordRetentionOutcomeRequest request,
        CancellationToken cancellationToken)
    {
        var scope = IsCustomerServiceOnly ? await ScopedBranchIdAsync(cancellationToken) : null;
        try
        {
            return Ok(await retentionActions.RecordOutcomeAsync(
                id, request.Notes, UserId(), scope, cancellationToken,
                companyOnly: IsCustomerServiceOnly && scope is null));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    private bool IsCustomerServiceOnly =>
        !User.IsInRole(ThreadFlowRoles.TenantOwnerManager) &&
        User.IsInRole(ThreadFlowRoles.CustomerServiceAgent);

    private async Task<Guid?> ScopedBranchIdAsync(CancellationToken cancellationToken) =>
        await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);

    private Guid UserId() => Guid.TryParse(User.FindFirstValue("sub"), out var userId)
        ? userId
        : Guid.Empty;
}

public sealed record ChangeRetentionStatusRequest(string? Status, string? Note);
public sealed record RecordRetentionOutcomeRequest(string? Notes);
