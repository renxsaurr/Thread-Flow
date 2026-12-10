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
/// calculates, submits, records payment and closes; the Tenant Owner reads and approves or
/// returns. HR Officers and Branch Managers have no route here at all, so pay rates, deductions
/// and payslips stay out of their workspaces.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.PayrollOfficer + "," + ThreadFlowRoles.TenantOwnerManager)]
[RequireWorkforceTenantPlan]
[Route("api/payroll")]
public sealed class PayrollController(
    PayrollService payroll,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpGet("context")]
    public async Task<ActionResult<PayrollContext>> GetContext(CancellationToken cancellationToken) =>
        Ok(await payroll.GetContextAsync(BranchEnabled(), Actor(), cancellationToken));

    /// <summary>Company-wide employee list for pay setup; management is Payroll Officer only.</summary>
    [HttpGet("employees")]
    public async Task<ActionResult<IReadOnlyList<PayrollEmployeeRow>>> GetEmployees(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can view employee pay setup.");

        return Ok(await payroll.GetEmployeesAsync(search, cancellationToken));
    }

    [HttpGet("settings")]
    public async Task<ActionResult<PayrollSettingsDto>> GetSettings(CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can view payroll settings.");

        return Ok(await payroll.GetSettingsAsync(cancellationToken));
    }

    [HttpPut("settings")]
    public async Task<ActionResult<PayrollSettingsDto>> SaveSettings(
        [FromBody] SavePayrollSettingsCommand command,
        CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can change payroll settings.");

        try
        {
            return Ok(await payroll.SaveSettingsAsync(command, Actor(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("components")]
    public async Task<ActionResult<IReadOnlyList<PayComponentDto>>> GetComponents(
        CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can view pay rules.");

        return Ok(await payroll.GetComponentsAsync(cancellationToken));
    }

    [HttpPost("components")]
    public async Task<ActionResult<PayComponentDto>> CreateComponent(
        [FromBody] CreatePayComponentRequest request,
        CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can configure pay components.");

        try
        {
            return Ok(await payroll.CreateComponentAsync(
                request.Component, request.Rate, Actor(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPost("components/{id:guid}/rates")]
    public async Task<ActionResult<PayComponentDto>> AddComponentRate(
        Guid id,
        [FromBody] AddPayComponentRateCommand command,
        CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can configure pay rules.");

        try
        {
            return Ok(await payroll.AddComponentRateAsync(id, command, Actor(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("employees/{employeeId:guid}/compensation")]
    public async Task<ActionResult<IReadOnlyList<CompensationHistoryRow>>> GetCompensation(
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can view employee pay history.");

        try
        {
            return Ok(await payroll.GetCompensationHistoryAsync(employeeId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return NotFound(new { error = exception.Message });
        }
    }

    [HttpPost("employees/{employeeId:guid}/compensation")]
    public async Task<ActionResult<IReadOnlyList<CompensationHistoryRow>>> AddCompensation(
        Guid employeeId,
        [FromBody] AddCompensationHistoryCommand command,
        CancellationToken cancellationToken)
    {
        if (!Actor().IsPayroll)
            return Forbidden("Only a Payroll Officer can record pay changes.");

        try
        {
            return Ok(await payroll.AddCompensationHistoryAsync(
                employeeId, command, Actor(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("runs")]
    public async Task<ActionResult<IReadOnlyList<PayrollRunRow>>> GetRuns(
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        Ok(await payroll.GetRunsAsync(status, cancellationToken));

    [HttpGet("runs/{id:guid}")]
    public async Task<ActionResult<PayrollRunDetail>> GetRun(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var detail = await payroll.GetRunAsync(id, Actor(), cancellationToken);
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
            var payslip = await payroll.GetPayslipAsync(id, employeeId, Actor(), cancellationToken);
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
                command, BranchEnabled(), Actor(), cancellationToken));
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
                id, BranchEnabled(), Actor(), cancellationToken));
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

    [HttpPost("runs/{id:guid}/submit")]
    public async Task<ActionResult<PayrollRunDetail>> SubmitRun(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await payroll.SubmitRunAsync(id, Actor(), cancellationToken));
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

    [HttpPost("runs/{id:guid}/decision")]
    public async Task<ActionResult<PayrollRunDetail>> DecideRun(
        Guid id,
        [FromBody] ReviewAttendanceCommand request,
        CancellationToken cancellationToken)
    {
        if (!Actor().IsOwner)
            return Forbidden("Only the Tenant Owner can approve or return a payroll run.");

        try
        {
            return Ok(await payroll.DecideRunAsync(
                id, request.Approve, request.Note, Actor(), cancellationToken));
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
            return Ok(await payroll.RecordPaymentAsync(id, command, Actor(), cancellationToken));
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
            return Ok(await payroll.CloseRunAsync(id, Actor(), cancellationToken));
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

    private PayrollActor Actor() => new(
        Guid.TryParse(User.FindFirstValue("sub"), out var userId) ? userId : null,
        User.FindFirstValue("email") ?? User.Identity?.Name ?? "Payroll user",
        User.IsInRole(ThreadFlowRoles.PayrollOfficer)
            ? ThreadFlowRoles.PayrollOfficer
            : ThreadFlowRoles.TenantOwnerManager);

    private ObjectResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, new { error = message });
}

public sealed record CreatePayComponentRequest(
    SavePayComponentCommand Component,
    AddPayComponentRateCommand? Rate);
