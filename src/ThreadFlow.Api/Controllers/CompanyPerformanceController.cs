using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.ManagementApprovalsReporting;

namespace ThreadFlow.Api.Controllers;

[ApiController]
[Authorize(Roles = ThreadFlowRoles.TenantOwnerManager)]
[Route("api/company")]
public sealed class CompanyPerformanceController(
    CompanyPerformanceService companyPerformance,
    CompanyOverviewService companyOverview,
    CrmInsightsService crmInsights) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<CompanyOverviewReport>> GetOverview(
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtcExclusive,
        [FromQuery] string? metric,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await companyOverview.ExecuteAsync(
                new CompanyOverviewQuery(fromUtc, toUtcExclusive, metric),
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("performance")]
    public async Task<ActionResult<CompanyPerformanceReport>> GetPerformance(
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtcExclusive,
        [FromQuery] Guid? branchId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await companyPerformance.ExecuteAsync(
                new CompanyPerformanceQuery(fromUtc, toUtcExclusive, branchId),
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("crm-insights")]
    public async Task<ActionResult<CrmInsightsReport>> GetCrmInsights(
        [FromQuery] DateTimeOffset fromUtc,
        [FromQuery] DateTimeOffset toUtcExclusive,
        [FromQuery] Guid? branchId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await crmInsights.ExecuteAsync(
                new CrmInsightsQuery(fromUtc, toUtcExclusive, branchId),
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }
}
