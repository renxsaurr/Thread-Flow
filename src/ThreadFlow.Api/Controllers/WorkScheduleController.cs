using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.Payroll;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>Reusable schedules and daily attendance for HR's company or assigned branch.</summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.HROfficer)]
[RequireWorkforceTenantPlan]
[Route("api/attendance")]
public sealed class WorkScheduleController(
    WorkScheduleService schedules,
    AttendanceRosterService roster,
    TenantBranchAssignmentService branchAssignments,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    // ---- Work schedules ----------------------------------------------------------------------

    [HttpGet("schedules")]
    public async Task<ActionResult<IReadOnlyList<WorkScheduleTemplateRow>>> ListSchedules(
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await schedules.ListAsync(access, cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = exception.Message });
        }
    }

    [HttpPost("schedules")]
    public async Task<ActionResult<WorkScheduleTemplateRow>> SaveSchedule(
        [FromBody] SaveWorkScheduleTemplateCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await schedules.SaveTemplateAsync(
                command, access, AttendanceAccessResolver.Actor(User), cancellationToken));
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

    [HttpPost("schedules/{templateId:guid}/assign")]
    public async Task<ActionResult<object>> AssignSchedule(
        Guid templateId,
        [FromBody] AssignWorkScheduleCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            var assigned = await schedules.AssignAsync(
                templateId, command, access, AttendanceAccessResolver.Actor(User), cancellationToken);
            return Ok(new { assigned });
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

    [HttpGet("schedules/employees/{employeeId:guid}")]
    public async Task<ActionResult<EmployeeScheduleDetail>> GetEmployeeSchedule(
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await schedules.GetEmployeeScheduleAsync(employeeId, access, cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return NotFound(new { error = exception.Message });
        }
    }

    [HttpPost("schedules/employees/{employeeId:guid}/overrides")]
    public async Task<ActionResult<EmployeeScheduleDetail>> SaveOverride(
        Guid employeeId,
        [FromBody] SaveRosterOverrideCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await schedules.SaveOverrideAsync(
                employeeId, command, access, AttendanceAccessResolver.Actor(User), cancellationToken));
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

    // ---- Daily roster ------------------------------------------------------------------------

    [HttpGet("roster")]
    public async Task<ActionResult<AttendanceRoster>> GetRoster(
        [FromQuery] DateTime? date,
        [FromQuery] Guid? branchId,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await roster.BuildAsync(date, branchId, access, cancellationToken));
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

    [HttpPost("roster")]
    public async Task<ActionResult<RosterSaveResult>> SaveRoster(
        [FromBody] SaveRosterCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await roster.SaveAsync(
                command, access, AttendanceAccessResolver.Actor(User), cancellationToken));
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

    [HttpPost("roster/finalize")]
    public async Task<ActionResult<RosterSubmitResult>> FinalizeRoster(
        [FromBody] SaveRosterCommand command,
        CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        if (access is null)
            return BranchNotAssigned();

        try
        {
            return Ok(await roster.FinalizeAsync(
                command.WorkDate, command.BranchId, access,
                AttendanceAccessResolver.Actor(User), cancellationToken));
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

    private Task<AttendanceAccess?> AccessAsync(CancellationToken cancellationToken) =>
        AttendanceAccessResolver.ResolveAsync(User, currentTenant, branchAssignments, cancellationToken);

    private ObjectResult BranchNotAssigned() =>
        Conflict(new
        {
            error = "Your account has no branch assignment. Ask the Tenant Admin to assign you to a branch."
        });
}
