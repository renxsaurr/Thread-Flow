using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.FinanceAndAccounting;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Finance workspace. The Finance Officer brings in completed transactions, posts, records
/// operating expenses and adjustments, reverses, and keeps budgets. On a branch tenant the
/// officer works only on the assigned branch. The Tenant Admin reads every branch and the
/// consolidated company, and keeps the one-time setup.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.FinanceOfficer + "," + ThreadFlowRoles.TenantAdmin)]
[RequireFinanceTenantPlan]
[Route("api/finance")]
public sealed class FinanceController(
    FinanceSetupService setup,
    FinancePostingService posting,
    FinanceReportService reports,
    ICurrentTenantContext currentTenant,
    TenantBranchAssignmentService branchAssignments) : ControllerBase
{
    // ---- Workspace -----------------------------------------------------------------------

    [HttpGet("context")]
    public Task<IActionResult> GetContext(CancellationToken cancellationToken) =>
        Run(async actor => await reports.GetContextAsync(actor, cancellationToken), cancellationToken);

    [HttpGet("overview")]
    public Task<IActionResult> GetOverview(
        [FromQuery] Guid? branchId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken cancellationToken) =>
        Run(async actor => await reports.GetOverviewAsync(actor, branchId, from, to, cancellationToken), cancellationToken);

    [HttpGet("entries")]
    public Task<IActionResult> GetEntries(
        [FromQuery] Guid? branchId, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] string? status, [FromQuery] string? module, CancellationToken cancellationToken) =>
        Run(async actor => await posting.GetEntriesAsync(actor, branchId, from, to, status, module, cancellationToken), cancellationToken);

    [HttpGet("entries/{id:guid}")]
    public Task<IActionResult> GetEntry(Guid id, CancellationToken cancellationToken) =>
        Run(async actor => await posting.GetEntryAsync(actor, id, cancellationToken), cancellationToken);

    [HttpPost("sync")]
    public Task<IActionResult> Sync([FromQuery] Guid? branchId, CancellationToken cancellationToken) =>
        Run(async actor => await posting.SyncAsync(actor, branchId, cancellationToken), cancellationToken);

    [HttpPost("entries/post")]
    public Task<IActionResult> Post([FromQuery] Guid? branchId, PostEntriesCommand command, CancellationToken cancellationToken) =>
        Run(async actor => await posting.PostAsync(actor, branchId, command, cancellationToken), cancellationToken);

    [HttpPost("entries")]
    public Task<IActionResult> RecordManual(RecordManualEntryCommand command, CancellationToken cancellationToken) =>
        Run(async actor => await posting.RecordManualAsync(actor, command, cancellationToken), cancellationToken);

    [HttpPost("entries/{id:guid}/reverse")]
    public Task<IActionResult> Reverse(Guid id, ReverseEntryCommand command, CancellationToken cancellationToken) =>
        Run(async actor => await posting.ReverseAsync(actor, id, command, cancellationToken), cancellationToken);

    [HttpPost("entries/{id:guid}/discard")]
    public Task<IActionResult> Discard(Guid id, DiscardEntryCommand command, CancellationToken cancellationToken) =>
        Run(async actor =>
        {
            await posting.DiscardAsync(actor, id, command, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    [HttpGet("budgets")]
    public Task<IActionResult> GetBudgets(
        [FromQuery] Guid? branchId, [FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken) =>
        Run(async actor => await reports.GetBudgetsAsync(actor, branchId, year, month, cancellationToken), cancellationToken);

    [HttpGet("budgets/history")]
    public Task<IActionResult> GetBudgetHistory(
        [FromQuery] Guid? branchId, [FromQuery] int year, [FromQuery] int month, [FromQuery] Guid accountId,
        CancellationToken cancellationToken) =>
        Run(async actor => await reports.GetBudgetHistoryAsync(actor, year, month, accountId, branchId, cancellationToken), cancellationToken);

    [HttpPost("budgets")]
    public Task<IActionResult> SaveBudget(SaveBudgetCommand command, CancellationToken cancellationToken) =>
        Run(async actor =>
        {
            await reports.SaveBudgetAsync(actor, command, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    [HttpGet("taxes")]
    public Task<IActionResult> GetTaxSummary(
        [FromQuery] Guid? branchId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken cancellationToken) =>
        Run(async actor => await reports.GetTaxSummaryAsync(actor, branchId, from, to, cancellationToken), cancellationToken);

    [HttpGet("statements")]
    public Task<IActionResult> GetStatements(
        [FromQuery] Guid? branchId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken cancellationToken) =>
        Run(async actor => await reports.GetStatementsAsync(actor, branchId, from, to, cancellationToken), cancellationToken);

    // ---- One-time setup (Tenant Admin) ---------------------------------------------------

    [HttpGet("setup")]
    public Task<IActionResult> GetSetup(CancellationToken cancellationToken) =>
        AdminRun(async _ => await setup.GetSetupAsync(BranchEnabled(), cancellationToken), cancellationToken);

    [HttpPut("setup/settings")]
    public Task<IActionResult> SaveSettings(SaveFinanceSettingsCommand command, CancellationToken cancellationToken) =>
        AdminRun(async actor =>
        {
            await setup.SaveSettingsAsync(command, actor.Name, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    [HttpPost("setup/preset")]
    public Task<IActionResult> ApplyPreset(CancellationToken cancellationToken) =>
        AdminRun(async _ => new { added = await setup.ApplyPresetAsync(cancellationToken) }, cancellationToken);

    [HttpPut("setup/accounts")]
    public Task<IActionResult> SaveAccount(SaveFinanceAccountCommand command, CancellationToken cancellationToken) =>
        AdminRun(async _ =>
        {
            await setup.SaveAccountAsync(command, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    [HttpPut("setup/mappings")]
    public Task<IActionResult> SaveMappings(SaveFinanceMappingsCommand command, CancellationToken cancellationToken) =>
        AdminRun(async _ =>
        {
            await setup.SaveMappingsAsync(command, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    [HttpPut("setup/tax-categories")]
    public Task<IActionResult> SaveTaxCategory(SaveTaxCategoryCommand command, CancellationToken cancellationToken) =>
        AdminRun(async _ =>
        {
            await setup.SaveTaxCategoryAsync(command, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    [HttpPost("setup/tax-categories/{id:guid}/rates")]
    public Task<IActionResult> AddTaxRate(Guid id, AddTaxRateCommand command, CancellationToken cancellationToken) =>
        AdminRun(async actor =>
        {
            await setup.AddTaxRateAsync(id, command, actor.Name, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    [HttpPut("setup/opening-balances")]
    public Task<IActionResult> SaveOpeningBalances(SaveOpeningBalancesCommand command, CancellationToken cancellationToken) =>
        AdminRun(async actor =>
        {
            await setup.SaveOpeningBalancesAsync(command, BranchEnabled(), actor.Name, cancellationToken);
            return (object?)null;
        }, cancellationToken);

    // ---- Plumbing ------------------------------------------------------------------------

    private bool BranchEnabled() => TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize);

    private async Task<FinanceActor> ActorAsync(CancellationToken cancellationToken)
    {
        var isOfficer = User.IsInRole(ThreadFlowRoles.FinanceOfficer);
        var isAdmin = User.IsInRole(ThreadFlowRoles.TenantAdmin);
        var branchId = isOfficer && BranchEnabled()
            ? await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken)
            : null;
        return new FinanceActor(
            User.FindFirst("email")?.Value ?? User.Identity?.Name ?? "Finance user",
            isOfficer,
            isAdmin,
            BranchEnabled(),
            branchId);
    }

    private Task<IActionResult> AdminRun(Func<FinanceActor, Task<object?>> action, CancellationToken cancellationToken)
    {
        if (!User.IsInRole(ThreadFlowRoles.TenantAdmin))
            return Task.FromResult<IActionResult>(Forbidden("Only the Tenant Admin can change the finance setup in Company Settings."));
        return Run(action, cancellationToken);
    }

    private async Task<IActionResult> Run<T>(Func<FinanceActor, Task<T>> action, CancellationToken cancellationToken)
    {
        try
        {
            var result = await action(await ActorAsync(cancellationToken));
            return result is null ? NoContent() : Ok(result);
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

    private ObjectResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, new { error = message });
}
