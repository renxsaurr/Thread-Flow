using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.Payroll;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Payroll settings, effective-dated pay and payroll runs. The Payroll Officer prepares,
/// calculates, finalizes, records payment and closes; the Tenant Owner has read-only reports.
/// HR Officers and Branch Managers have no payroll routes, so rates and payslips stay out of their workspaces.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.PayrollOfficer + "," + ThreadFlowRoles.TenantOwnerManager)]
[RequireWorkforceTenantPlan]
[Route("api/payroll")]
public sealed class PayrollController(
    PayrollService payroll,
    ICurrentTenantContext currentTenant,
    TenantBranchAssignmentService branchAssignments) : ControllerBase
{
    [HttpGet("context")]
    public async Task<ActionResult<PayrollContext>> GetContext(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.GetContextAsync(
                BranchEnabled(), await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    /// <summary>Company-wide employee list for pay setup; management is Payroll Officer only.</summary>
    [HttpGet("employees")]
    public async Task<ActionResult<IReadOnlyList<PayrollEmployeeRow>>> GetEmployees(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can view employee pay setup.");

        try
        {
            return Ok(await payroll.GetEmployeesAsync(search, cancellationToken, await ActorAsync(cancellationToken)));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    [HttpGet("settings")]
    public async Task<ActionResult<PayrollSettingsDto>> GetSettings(CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can view payroll settings.");

        try
        {
            return Ok(await payroll.GetSettingsAsync(await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpPut("settings")]
    public async Task<ActionResult<PayrollSettingsDto>> SaveSettings(
        [FromBody] SavePayrollSettingsCommand command,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can change payroll settings.");

        try
        {
            return Ok(await payroll.SaveSettingsAsync(command, await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpGet("components")]
    public async Task<ActionResult<IReadOnlyList<PayComponentDto>>> GetComponents(
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can view pay rules.");

        try
        {
            return Ok(await payroll.GetComponentsAsync(await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpPost("components")]
    public async Task<ActionResult<PayComponentDto>> CreateComponent(
        [FromBody] CreatePayComponentRequest request,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can configure pay components.");

        try
        {
            return Ok(await payroll.CreateComponentAsync(
                request.Component, request.Rate, await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpPost("components/{id:guid}/rates")]
    public async Task<ActionResult<PayComponentDto>> AddComponentRate(
        Guid id,
        [FromBody] AddPayComponentRateCommand command,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can configure pay rules.");

        try
        {
            return Ok(await payroll.AddComponentRateAsync(id, command, await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpGet("employees/{employeeId:guid}/compensation")]
    public async Task<ActionResult<IReadOnlyList<CompensationHistoryRow>>> GetCompensation(
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can view employee pay history.");

        try
        {
            return Ok(await payroll.GetCompensationHistoryAsync(employeeId, cancellationToken, await ActorAsync(cancellationToken)));
        }
        catch (ArgumentException exception)
        {
            return NotFound(new { error = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpPost("employees/{employeeId:guid}/compensation")]
    public async Task<ActionResult<IReadOnlyList<CompensationHistoryRow>>> AddCompensation(
        Guid employeeId,
        [FromBody] AddCompensationHistoryCommand command,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.PayrollOfficer))
            return Forbidden("Only a Payroll Officer can record pay changes.");

        try
        {
            return Ok(await payroll.AddCompensationHistoryAsync(
                employeeId, command, await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpGet("runs")]
    public async Task<ActionResult<IReadOnlyList<PayrollRunRow>>> GetRuns(
        [FromQuery] string? status,
        [FromQuery] Guid? branchId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.GetRunsAsync(status, cancellationToken, await ActorAsync(cancellationToken), branchId));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    [HttpGet("runs/{id:guid}")]
    public async Task<ActionResult<PayrollRunDetail>> GetRun(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var detail = await payroll.GetRunAsync(id, await ActorAsync(cancellationToken), cancellationToken);
            return detail is null
                ? NotFound(new { error = "The payroll run does not exist." })
                : Ok(detail);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpGet("runs/{id:guid}/payslip/{employeeId:guid}")]
    public async Task<ActionResult<PayslipRow>> GetPayslip(
        Guid id,
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        try
        {
            var payslip = await payroll.GetPayslipAsync(id, employeeId, await ActorAsync(cancellationToken), cancellationToken);
            return payslip is null
                ? NotFound(new { error = "That employee is not part of this payroll run." })
                : Ok(payslip);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
        }
    }

    [HttpPost("runs")]
    public async Task<ActionResult<PayrollRunDetail>> CreateRun(
        [FromBody] CreatePayrollRunCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.CreateRunAsync(
                command, BranchEnabled(), await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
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

    [HttpPost("runs/{id:guid}/calculate")]
    public async Task<ActionResult<PayrollRunDetail>> CalculateRun(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.CalculateAsync(
                id, BranchEnabled(), await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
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

    [HttpPost("runs/{id:guid}/finalize")]
    public async Task<ActionResult<PayrollRunDetail>> FinalizeRun(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.SubmitRunAsync(id, await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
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

    [HttpPost("runs/{id:guid}/payment")]
    public async Task<ActionResult<PayrollRunDetail>> RecordPayment(
        Guid id,
        [FromBody] RecordPaymentCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.RecordPaymentAsync(id, command, await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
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

    [HttpPost("runs/{id:guid}/close")]
    public async Task<ActionResult<PayrollRunDetail>> CloseRun(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.CloseRunAsync(id, await ActorAsync(cancellationToken), cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return Forbidden(exception.Message);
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

    private bool BranchEnabled() => TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize);

    private async Task<PayrollActor> ActorAsync(CancellationToken cancellationToken)
    {
        var isPayroll = User.IsInRole(ThreadFlowRoles.PayrollOfficer);
        var branchId = isPayroll && BranchEnabled()
            ? await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken)
            : null;
        return new PayrollActor(
            Guid.TryParse(User.FindFirstValue("sub"), out var userId) ? userId : null,
            User.FindFirstValue("email") ?? User.Identity?.Name ?? "Payroll user",
            isPayroll ? ThreadFlowRoles.PayrollOfficer : ThreadFlowRoles.TenantOwnerManager,
            branchId,
            BranchEnabled());
    }

    private ObjectResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, new { error = message });
}

public sealed record CreatePayComponentRequest(
    SavePayComponentCommand Component,
    AddPayComponentRateCommand? Rate);
