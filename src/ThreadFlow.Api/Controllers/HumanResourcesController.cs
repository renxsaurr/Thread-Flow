using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.HumanResources;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// The HR Officer workspace. Every route needs the HR Officer role and a Small or Medium tenant
/// plan; the tenant itself comes from the authenticated request context, never from the body.
/// Employee records and login accounts are separate, so nothing here invites or edits users.
/// Pay setup is not part of this workspace: it belongs to the Payroll Officer.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.HROfficer)]
[RequireWorkforceTenantPlan]
[Route("api/hr")]
public sealed class HumanResourcesController(
    EmployeeDirectoryService directory,
    ICurrentTenantContext currentTenant,
    TenantBranchAssignmentService branchAssignments) : ControllerBase
{
    [HttpGet("context")]
    public ActionResult<WorkforceContext> GetContext() =>
        Ok(new WorkforceContext(
            currentTenant.Code,
            currentTenant.CompanySize,
            TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize)));

    [HttpGet("options")]
    public async Task<ActionResult<WorkforceOptions>> GetOptions(CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        return Ok(await directory.GetOptionsAsync(BranchEnabled(), branchId, cancellationToken));
    }

    [HttpGet("summary")]
    public async Task<ActionResult<WorkforceSummary>> GetSummary(CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        return Ok(await directory.GetSummaryAsync(branchId, cancellationToken));
    }

    [HttpGet("employees")]
    public async Task<ActionResult<EmployeePage>> GetEmployees(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] string? department,
        [FromQuery] bool unassignedDepartment,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        var query = new EmployeeDirectoryQuery(
            search,
            status,
            BranchEnabled() ? branchId : null,
            department,
            unassignedDepartment,
            page ?? 1,
            pageSize ?? EmployeeDirectoryService.DefaultPageSize);

        return Ok(await directory.GetPageAsync(query, cancellationToken));
    }

    [HttpGet("employees/{id:guid}")]
    public async Task<ActionResult<EmployeeProfile>> GetEmployee(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        var employee = await directory.GetAsync(id, cancellationToken);
        if (employee is not null && BranchEnabled() && employee.BranchId != branchId)
            return NotFound(new { error = "The employee record does not exist in your branch." });
        return employee is null
            ? NotFound(new { error = "The employee record does not exist." })
            : Ok(employee);
    }

    [HttpGet("employees/{id:guid}/history")]
    public async Task<ActionResult<IReadOnlyList<EmployeeAuditEntry>>> GetHistory(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        var employee = await directory.GetAsync(id, cancellationToken);
        if (employee is null || (BranchEnabled() && employee.BranchId != branchId))
            return NotFound(new { error = "The employee record does not exist in your branch." });
        try
        {
            return Ok(await directory.GetHistoryAsync(id, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return NotFound(new { error = exception.Message });
        }
    }

    [HttpPost("employees")]
    public async Task<ActionResult<EmployeeProfile>> CreateEmployee(
        [FromBody] SaveEmployeeCommand command,
        CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        try
        {
            var created = await directory.CreateAsync(
                command with { BranchId = BranchEnabled() ? branchId : null }, BranchEnabled(), Actor(), cancellationToken);
            return CreatedAtAction(nameof(GetEmployee), new { id = created.Id }, created);
        }
        catch (EmployeeNumberConflictException exception)
        {
            return Conflict(new { error = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPut("employees/{id:guid}")]
    public async Task<ActionResult<EmployeeProfile>> UpdateEmployee(
        Guid id,
        [FromBody] SaveEmployeeCommand command,
        CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        var employee = await directory.GetAsync(id, cancellationToken);
        if (employee is null || (BranchEnabled() && employee.BranchId != branchId))
            return NotFound(new { error = "The employee record does not exist in your branch." });
        try
        {
            return Ok(await directory.UpdateAsync(id,
                command with { BranchId = BranchEnabled() ? branchId : null }, BranchEnabled(), Actor(), cancellationToken));
        }
        catch (EmployeeNumberConflictException exception)
        {
            return Conflict(new { error = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    /// <summary>Marks an employee active or inactive without deleting their record.</summary>
    [HttpPost("employees/{id:guid}/status")]
    public async Task<ActionResult<EmployeeProfile>> SetEmployeeStatus(
        Guid id,
        [FromBody] SetEmployeeStatusRequest request,
        CancellationToken cancellationToken)
    {
        var branchId = await HrBranchAsync(cancellationToken);
        if (BranchEnabled() && branchId is null)
            return BranchNotAssigned();
        var employee = await directory.GetAsync(id, cancellationToken);
        if (employee is null || (BranchEnabled() && employee.BranchId != branchId))
            return NotFound(new { error = "The employee record does not exist in your branch." });
        try
        {
            return Ok(await directory.SetStatusAsync(
                id, request.Status, request.EndDate, Actor(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    private bool BranchEnabled() =>
        TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize);

    private Task<Guid?> HrBranchAsync(CancellationToken cancellationToken) =>
        BranchEnabled()
            ? branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken)
            : Task.FromResult<Guid?>(null);

    private ObjectResult BranchNotAssigned() => Conflict(new
    {
        error = "Your HR account has no branch assignment. Ask the Tenant Admin to assign you to a branch."
    });

    private WorkforceActor Actor() => new(
        Guid.TryParse(User.FindFirst("sub")?.Value, out var userId) ? userId : null,
        User.FindFirst("email")?.Value ?? User.Identity?.Name ?? "HR Officer");
}

public sealed record WorkforceContext(string TenantCode, string CompanySize, bool BranchEnabled);

public sealed record SetEmployeeStatusRequest(string? Status, DateTime? EndDate);
