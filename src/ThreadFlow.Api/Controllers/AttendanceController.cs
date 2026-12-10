using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.Payroll;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Attendance and timesheets. Branch Managers record only for their assigned branch, the Tenant
/// Owner records for the whole company, and the HR Officer reviews, locks and decides
/// corrections. The branch is resolved from the token, never from the request body.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.HROfficer + "," + ThreadFlowRoles.TenantOwnerManager + "," +
    ThreadFlowRoles.BranchManager)]
[RequireWorkforceTenantPlan]
[Route("api/attendance")]
public sealed class AttendanceController(
    AttendanceService attendance,
    TenantBranchAssignmentService branchAssignments,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpGet("context")]
    public async Task<ActionResult<AttendanceContext>> GetContext(CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        return Ok(await attendance.GetContextAsync(access, cancellationToken));
    }

    [HttpGet("options")]
    public async Task<ActionResult<AttendanceOptions>> GetOptions(CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        return Ok(await attendance.GetOptionsAsync(access, cancellationToken));
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AttendanceRow>>> GetPage(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] Guid? branchId,
        [FromQuery] Guid? employeeId,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        var query = new AttendanceQuery(
            from ?? default,
            to ?? default,
            branchId,
            employeeId,
            status);

        return Ok(await attendance.GetPageAsync(query, access, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AttendanceDetail>> GetDetail(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        var detail = await attendance.GetAsync(id, access, cancellationToken);
        return detail is null
            ? NotFound(new { error = "Attendance not found for your scope." })
            : Ok(detail);
    }

    [HttpPost]
    public async Task<ActionResult<AttendanceDetail>> Create(
        [FromBody] SaveAttendanceCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await attendance.CreateAsync(command, access, Actor(), cancellationToken));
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

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AttendanceDetail>> Update(
        Guid id,
        [FromBody] SaveAttendanceCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await attendance.UpdateAsync(id, command, access, Actor(), cancellationToken));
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

    [HttpPost("{id:guid}/submit")]
    public async Task<ActionResult<AttendanceDetail>> Submit(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await attendance.SubmitAsync(id, access, Actor(), cancellationToken));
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

    /// <summary>Submits every draft or returned entry in a period with one audited action.</summary>
    [HttpPost("submit-period")]
    public async Task<ActionResult<object>> SubmitPeriod(
        [FromBody] AttendanceQuery query,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            var count = await attendance.SubmitPeriodAsync(query, access, Actor(), cancellationToken);
            return Ok(new { submitted = count });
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

    [HttpPost("{id:guid}/review")]
    public async Task<ActionResult<AttendanceDetail>> Review(
        Guid id,
        [FromBody] ReviewAttendanceCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await attendance.ReviewAsync(id, command, access, Actor(), cancellationToken));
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

    [HttpPost("{id:guid}/lock")]
    public async Task<ActionResult<AttendanceDetail>> Lock(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await attendance.LockAsync(id, access, Actor(), cancellationToken));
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

    [HttpPost("{id:guid}/corrections")]
    public async Task<ActionResult<AttendanceDetail>> RequestCorrection(
        Guid id,
        [FromBody] AttendanceCorrectionCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await attendance.RequestCorrectionAsync(
                id, command, access, Actor(), cancellationToken));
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

    [HttpPost("corrections/{id:guid}/decision")]
    public async Task<ActionResult<AttendanceDetail>> DecideCorrection(
        Guid id,
        [FromBody] ReviewAttendanceCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await attendance.DecideCorrectionAsync(
                id, command, access, Actor(), cancellationToken));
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

    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<IReadOnlyList<AttendanceAuditEntry>>> GetHistory(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        return Ok(await attendance.GetHistoryAsync(id, access, cancellationToken));
    }

    /// <summary>
    /// Builds the caller's window. A Branch Manager is pinned to the branch on their account;
    /// HR and the owner act company-wide. Recording is limited to the owner and branch managers;
    /// only HR can review or lock.
    /// </summary>
    private async Task<AttendanceAccess?> AccessAsync(CancellationToken cancellationToken)
    {
        var branchEnabled = TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize);
        var isBranchManager = User.IsInRole(ThreadFlowRoles.BranchManager);
        var isHr = User.IsInRole(ThreadFlowRoles.HROfficer);
        var isOwner = User.IsInRole(ThreadFlowRoles.TenantOwnerManager);

        if (!isBranchManager)
        {
            return new AttendanceAccess(
                branchEnabled,
                CompanyWide: true,
                BranchId: null,
                CanRecord: isOwner,
                CanReview: isHr);
        }

        var branchId = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
        if (branchId is null)
            return null;

        return new AttendanceAccess(
            branchEnabled,
            CompanyWide: false,
            BranchId: branchId,
            CanRecord: true,
            CanReview: false);
    }

    private PayrollActor Actor()
    {
        var role = User.IsInRole(ThreadFlowRoles.HROfficer)
            ? ThreadFlowRoles.HROfficer
            : User.IsInRole(ThreadFlowRoles.TenantOwnerManager)
                ? ThreadFlowRoles.TenantOwnerManager
                : ThreadFlowRoles.BranchManager;

        return new PayrollActor(
            Guid.TryParse(User.FindFirstValue("sub"), out var userId) ? userId : null,
            User.FindFirstValue("email") ?? User.Identity?.Name ?? "Staff",
            role);
    }

    private ObjectResult BranchNotAssigned() =>
        Conflict(new
        {
            error = "Your account has no branch assignment. Ask the Tenant Admin to assign you to a branch."
        });
}
