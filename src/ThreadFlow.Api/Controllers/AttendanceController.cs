using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.Payroll;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>Attendance history is readable by HR and the Tenant Owner; writes use the daily HR roster.</summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.HROfficer + "," + ThreadFlowRoles.TenantOwnerManager)]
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
        return access is null
            ? BranchNotAssigned()
            : Ok(await attendance.GetContextAsync(access, cancellationToken));
    }

    [HttpGet("options")]
    public async Task<ActionResult<AttendanceOptions>> GetOptions(CancellationToken cancellationToken)
    {
        var access = await AccessAsync(cancellationToken);
        return access is null
            ? BranchNotAssigned()
            : Ok(await attendance.GetOptionsAsync(access, cancellationToken));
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

        var query = new AttendanceQuery(from ?? default, to ?? default, branchId, employeeId, status);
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

    private Task<AttendanceAccess?> AccessAsync(CancellationToken cancellationToken) =>
        AttendanceAccessResolver.ResolveAsync(User, currentTenant, branchAssignments, cancellationToken);

    private ObjectResult BranchNotAssigned() => Conflict(new
    {
        error = "Your HR account has no branch assignment. Ask the Tenant Admin to assign you to a branch."
    });
}
