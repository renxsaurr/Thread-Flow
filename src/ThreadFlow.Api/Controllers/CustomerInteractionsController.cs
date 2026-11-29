using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Controllers;

[ApiController]
[Authorize(Roles = ThreadFlowRoles.CustomerServiceAgent)]
[Route("api/customer-interactions")]
public sealed class CustomerInteractionsController(
    CreateCustomerInteraction createCustomerInteraction,
    GetCustomerInteractions getCustomerInteractions,
    UpdateCustomerInteractionStatus updateCustomerInteractionStatus,
    CustomerProfiles customerProfiles,
    TenantDbContext db,
    TenantBranchAssignmentService branchAssignments,
    ICurrentTenantContext currentTenant) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CustomerInteractionResponse>> Create(
        [FromBody] CreateCustomerInteractionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var (branchId, branchError) = await ResolveBranchAsync(cancellationToken);
            if (branchError is not null)
                return branchError;

            var interaction = await createCustomerInteraction.ExecuteAsync(
                new CreateCustomerInteractionCommand(
                    branchId,
                    request.CustomerId,
                    request.Type,
                    request.Subject,
                    request.Details,
                    UserId()),
                cancellationToken);

            var response = await ToResponseAsync(interaction, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, response);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CustomerInteractionResponse>>> GetAll(
        [FromQuery] InteractionStatus? status,
        [FromQuery] Guid? customerId,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var (branchId, branchError) = await ResolveBranchAsync(cancellationToken);
        if (branchError is not null)
            return branchError;

        var interactions = await getCustomerInteractions.ExecuteAsync(
            branchId, status, customerId, search, cancellationToken);

        var customerNames = await CustomerNamesAsync(interactions, cancellationToken);
        var staffNames = await customerProfiles.UserNamesAsync(interactions, cancellationToken);

        var response = interactions
            .Select(interaction => new CustomerInteractionResponse(
                interaction.Id,
                interaction.BranchId,
                interaction.CustomerId,
                interaction.CustomerId is Guid id ? customerNames.GetValueOrDefault(id) : null,
                interaction.Type,
                interaction.Status,
                interaction.Subject,
                interaction.Details,
                interaction.ResolutionNotes,
                interaction.SubmittedAtUtc,
                interaction.UpdatedAtUtc,
                interaction.ResolvedAtUtc,
                interaction.RecordedByUserId,
                interaction.RecordedByUserId is Guid recordedBy
                    ? staffNames.GetValueOrDefault(recordedBy)
                    : null))
            .ToList();

        return Ok(response);
    }

    [HttpPut("{id:guid}/status")]
    public async Task<ActionResult<CustomerInteractionResponse>> UpdateStatus(
        Guid id,
        [FromBody] UpdateInteractionStatusRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var (branchId, branchError) = await ResolveBranchAsync(cancellationToken);
            if (branchError is not null)
                return branchError;

            var interaction = await updateCustomerInteractionStatus.ExecuteAsync(
                new UpdateInteractionStatusCommand(
                    id,
                    request.Status,
                    request.ResolutionNotes,
                    branchId,
                    UserId()),
                cancellationToken);

            return Ok(await ToResponseAsync(interaction, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    private async Task<CustomerInteractionResponse> ToResponseAsync(
        CustomerInteraction interaction,
        CancellationToken cancellationToken)
    {
        var customerNames = await CustomerNamesAsync([interaction], cancellationToken);
        var staffNames = await customerProfiles.UserNamesAsync([interaction], cancellationToken);

        return new CustomerInteractionResponse(
            interaction.Id,
            interaction.BranchId,
            interaction.CustomerId,
            interaction.CustomerId is Guid id ? customerNames.GetValueOrDefault(id) : null,
            interaction.Type,
            interaction.Status,
            interaction.Subject,
            interaction.Details,
            interaction.ResolutionNotes,
            interaction.SubmittedAtUtc,
            interaction.UpdatedAtUtc,
            interaction.ResolvedAtUtc,
            interaction.RecordedByUserId,
            interaction.RecordedByUserId is Guid recordedBy
                ? staffNames.GetValueOrDefault(recordedBy)
                : null);
    }

    private async Task<Dictionary<Guid, string>> CustomerNamesAsync(
        IReadOnlyCollection<CustomerInteraction> interactions,
        CancellationToken cancellationToken)
    {
        var ids = interactions
            .Where(interaction => interaction.CustomerId.HasValue)
            .Select(interaction => interaction.CustomerId!.Value)
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
            return [];

        return await db.Customers.AsNoTracking()
            .Where(customer => ids.Contains(customer.Id))
            .ToDictionaryAsync(customer => customer.Id, customer => customer.Name, cancellationToken);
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

public sealed record CreateCustomerInteractionRequest(
    Guid? CustomerId,
    InteractionType Type,
    string Subject,
    string Details);

public sealed record UpdateInteractionStatusRequest(
    InteractionStatus Status,
    string? ResolutionNotes);

public sealed record CustomerInteractionResponse(
    Guid Id,
    Guid? BranchId,
    Guid? CustomerId,
    string? CustomerName,
    InteractionType Type,
    InteractionStatus Status,
    string Subject,
    string Details,
    string ResolutionNotes,
    DateTime SubmittedAtUtc,
    DateTime? UpdatedAtUtc,
    DateTime? ResolvedAtUtc,
    Guid? RecordedByUserId,
    string? RecordedByName);
