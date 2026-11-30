using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.data.Tenant;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Customer service workspace: the customer directory, loyalty balances, rewards and the points
/// policy. Every request is scoped to the signed-in tenant's database and, on branch-enabled plans,
/// to the representative's assigned branch.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.CustomerServiceAgent)]
[Route("api/customer-service")]
public sealed class CustomerServiceController(
    CustomerProfiles customerProfiles,
    LoyaltyService loyaltyService,
    TenantDbContext db,
    TenantBranchAssignmentService branchAssignments,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpGet("branch")]
    public async Task<ActionResult<CustomerServiceBranchResponse>> GetWorkspaceBranch(
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        if (branch.BranchId is not Guid branchId)
            return Ok(new CustomerServiceBranchResponse("Company-wide"));

        var branchName = await db.Branches.AsNoTracking()
            .Where(item => item.Id == branchId)
            .Select(item => item.Name)
            .SingleOrDefaultAsync(cancellationToken);

        return Ok(new CustomerServiceBranchResponse(branchName ?? "Assigned branch"));
    }

    [HttpGet("customers")]
    public async Task<ActionResult<IReadOnlyList<CustomerProfileSummary>>> GetCustomers(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        return Ok(await customerProfiles.SearchAsync(search, branch.BranchId, cancellationToken));
    }

    [HttpGet("customers/{id:guid}")]
    public async Task<ActionResult<CustomerProfileDetail>> GetCustomer(
        Guid id,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        try
        {
            return Ok(await customerProfiles.GetDetailAsync(id, branch.BranchId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return NotFound(new { error = exception.Message });
        }
    }

    [HttpPost("customers")]
    public async Task<ActionResult<CustomerProfileSummary>> CreateCustomer(
        [FromBody] CustomerProfileInput request,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        try
        {
            var customer = await customerProfiles.CreateAsync(request, branch.BranchId, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, customer);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPut("customers/{id:guid}")]
    public async Task<ActionResult<CustomerProfileSummary>> UpdateCustomer(
        Guid id,
        [FromBody] CustomerProfileInput request,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        try
        {
            return Ok(await customerProfiles.UpdateAsync(id, request, branch.BranchId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("loyalty/{customerId:guid}")]
    public async Task<ActionResult<LoyaltySummary>> GetLoyalty(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        try
        {
            return Ok(await loyaltyService.GetSummaryAsync(customerId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return NotFound(new { error = exception.Message });
        }
    }

    [HttpPost("loyalty/{customerId:guid}/adjust")]
    public async Task<ActionResult<LoyaltySummary>> AdjustPoints(
        Guid customerId,
        [FromBody] AdjustPointsRequest request,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        try
        {
            return Ok(await loyaltyService.AdjustAsync(customerId, request.Points, request.Reason,
                UserId(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (DbUpdateException)
        {
            return Conflict(new
            {
                error = "The points balance changed while this adjustment was being saved. Reload the customer and try again."
            });
        }
    }

    [HttpPost("loyalty/{customerId:guid}/redeem")]
    public async Task<ActionResult<LoyaltySummary>> RedeemReward(
        Guid customerId,
        [FromBody] RedeemRewardRequest request,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        try
        {
            return Ok(await loyaltyService.RedeemAsync(customerId, request.RewardId, UserId(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (DbUpdateException)
        {
            return Conflict(new
            {
                error = "The points balance changed while this redemption was being saved. Reload the customer and try again."
            });
        }
    }

    [HttpPost("loyalty/{customerId:guid}/award-sales")]
    public async Task<ActionResult<AwardFromSalesResult>> AwardFromSales(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var branch = await ResolveBranchAsync(cancellationToken);
        if (branch.Error is not null)
            return branch.Error;

        try
        {
            return Ok(await loyaltyService.AwardFromSalesAsync(
                customerId, branch.BranchId, UserId(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("loyalty/rewards")]
    public async Task<ActionResult<IReadOnlyList<LoyaltyRewardView>>> GetRewards(
        CancellationToken cancellationToken) =>
        Ok(await loyaltyService.GetRewardsAsync(cancellationToken));

    [HttpPost("loyalty/rewards")]
    public async Task<ActionResult<LoyaltyRewardView>> CreateReward(
        [FromBody] LoyaltyRewardInput request,
        CancellationToken cancellationToken)
    {
        try
        {
            var reward = await loyaltyService.CreateRewardAsync(request, UserId(), cancellationToken);
            return StatusCode(StatusCodes.Status201Created, reward);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPut("loyalty/rewards/{id:guid}")]
    public async Task<ActionResult<LoyaltyRewardView>> UpdateReward(
        Guid id,
        [FromBody] LoyaltyRewardInput request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await loyaltyService.UpdateRewardAsync(id, request, UserId(), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet("loyalty/policy")]
    public async Task<ActionResult<LoyaltyPolicyView>> GetPolicy(CancellationToken cancellationToken) =>
        Ok(await loyaltyService.GetPolicyAsync(cancellationToken));

    [HttpPut("loyalty/policy")]
    public async Task<ActionResult<LoyaltyPolicyView>> SavePolicy(
        [FromBody] SaveLoyaltyPolicyRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await loyaltyService.SavePolicyAsync(
                request.EarningEnabled,
                request.PointsPerCurrencyUnit,
                request.MinimumSaleAmount,
                UserId(),
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    private async Task<(Guid? BranchId, ActionResult? Error)> ResolveBranchAsync(
        CancellationToken cancellationToken)
    {
        if (!IsBranchEnabled())
            return (null, null);

        var branchId = await branchAssignments.GetAssignedBranchIdAsync(User, cancellationToken);
        if (branchId is null)
        {
            return (null, Conflict(new
            {
                error = "Your account needs an active branch assignment. Contact your Tenant Admin."
            }));
        }

        return (branchId, null);
    }

    private bool IsBranchEnabled() =>
        string.Equals(currentTenant.CompanySize, "Medium", StringComparison.OrdinalIgnoreCase);

    private Guid? UserId() =>
        Guid.TryParse(User.FindFirstValue("sub"), out var userId) ? userId : null;
}

public sealed record AdjustPointsRequest(int Points, string? Reason);

public sealed record RedeemRewardRequest(Guid RewardId);

public sealed record SaveLoyaltyPolicyRequest(
    bool EarningEnabled,
    decimal PointsPerCurrencyUnit,
    decimal MinimumSaleAmount);

public sealed record CustomerServiceBranchResponse(string Name);
