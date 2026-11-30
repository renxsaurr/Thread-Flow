using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Company-wide approval queue. The Owner/Manager may review and decide operational requests and
/// sale changes for every branch; the decision itself is executed by the same service the Branch
/// Manager uses, so stock, payment, sale and loyalty effects cannot diverge between the two
/// workspaces. An optional branch filter is applied on the server.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.TenantOwnerManager)]
[Route("api/company/approvals")]
public sealed class CompanyApprovalsController(
    CompanyApprovalSummaryService approvalSummary,
    OperationalRequestService operationalRequests,
    SaleApprovalService saleApprovals) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<ActionResult<CompanyApprovalCounts>> GetSummary(
        [FromQuery] Guid? branchId,
        CancellationToken cancellationToken) =>
        Ok(await approvalSummary.ExecuteAsync(branchId, cancellationToken));

    [HttpGet("operational")]
    public async Task<ActionResult<IReadOnlyList<OrderApprovalRow>>> GetOperational(
        [FromQuery] Guid? branchId,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        Ok(await operationalRequests.GetCompanyOrderApprovalsAsync(branchId, status, cancellationToken));

    [HttpGet("operational/{id:guid}")]
    public async Task<ActionResult<OrderApprovalDetail>> GetOperationalDetail(
        Guid id,
        CancellationToken cancellationToken)
    {
        var detail = await operationalRequests.GetAnyOrderApprovalDetailAsync(id, cancellationToken);
        return detail is null
            ? NotFound(new { error = "The operational request does not exist." })
            : Ok(detail);
    }

    [HttpPost("operational/{id:guid}/decision")]
    public async Task<IActionResult> DecideOperational(
        Guid id,
        [FromBody] DecisionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var branchId = await operationalRequests.FindBranchIdAsync(id, cancellationToken);
            if (branchId is not Guid requestBranchId)
                return NotFound(new { error = "The operational request does not exist." });

            var decided = await operationalRequests.DecideAsync(
                new DecideOperationalRequestCommand(
                    id, requestBranchId, UserId(), request.Approve, request.Note),
                cancellationToken);
            return Ok(new
            {
                decided.Id,
                decided.Number,
                decided.Status,
                decided.DecidedAtUtc,
                decided.DecisionNote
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

    [HttpGet("sale-changes")]
    public async Task<ActionResult<IReadOnlyList<SaleApprovalRow>>> GetSaleChanges(
        [FromQuery] Guid? branchId,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        Ok(await saleApprovals.GetCompanyAsync(branchId, status, cancellationToken));

    [HttpGet("sale-changes/{id:guid}")]
    public async Task<ActionResult<SaleApprovalDetail>> GetSaleChangeDetail(
        Guid id,
        CancellationToken cancellationToken)
    {
        var detail = await saleApprovals.GetAnyDetailAsync(id, cancellationToken);
        return detail is null
            ? NotFound(new { error = "The sale change request does not exist." })
            : Ok(detail);
    }

    [HttpPost("sale-changes/{id:guid}/decision")]
    public async Task<IActionResult> DecideSaleChange(
        Guid id,
        [FromBody] DecisionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var branchId = await saleApprovals.FindBranchIdAsync(id, cancellationToken);
            if (branchId is not Guid requestBranchId)
                return NotFound(new { error = "The sale change request does not exist." });

            var decided = await saleApprovals.DecideAsync(
                new DecideSaleApprovalCommand(
                    id, requestBranchId, UserId(), request.Approve, request.Note),
                cancellationToken);
            return Ok(new
            {
                decided.Id,
                decided.Number,
                decided.Status,
                decided.ResultSaleReturnId,
                decided.AppliedAtUtc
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

    private Guid UserId() => Guid.TryParse(User.FindFirstValue("sub"), out var userId)
        ? userId
        : Guid.Empty;
}
