using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;

public sealed record UpdateInteractionStatusCommand(
    Guid InteractionId,
    InteractionStatus Status,
    string? ResolutionNotes,
    Guid? BranchId,
    Guid? UpdatedByUserId);

public sealed class UpdateCustomerInteractionStatus(TenantDbContext db)
{
    public async Task<CustomerInteraction> ExecuteAsync(
        UpdateInteractionStatusCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(command.Status))
            throw new ArgumentException("Choose Open, In progress, or Resolved.");

        var interaction = await db.CustomerInteractions
            .SingleOrDefaultAsync(item => item.Id == command.InteractionId, cancellationToken)
            ?? throw new ArgumentException("The selected interaction does not exist.");

        if (command.BranchId is Guid branchId && interaction.BranchId != branchId)
            throw new UnauthorizedAccessException("That interaction belongs to another branch.");

        var resolution = command.ResolutionNotes?.Trim() ?? string.Empty;
        if (resolution.Length > 2000)
            throw new ArgumentException("Resolution notes must be 2000 characters or fewer.");
        if (command.Status == InteractionStatus.Resolved && resolution.Length < 3)
            throw new ArgumentException("Record how the interaction was resolved before closing it.");
        if (interaction.Status == InteractionStatus.Resolved)
            throw new ArgumentException("This interaction is resolved and can no longer change.");

        if (interaction.Status == command.Status && command.Status != InteractionStatus.Resolved)
            throw new ArgumentException($"This interaction is already {DisplayStatus(command.Status)}.");

        interaction.Status = command.Status;
        interaction.UpdatedAtUtc = DateTime.UtcNow;
        interaction.ResolvedAtUtc = command.Status == InteractionStatus.Resolved ? DateTime.UtcNow : null;

        if (command.Status == InteractionStatus.Resolved)
            interaction.ResolutionNotes = resolution;

        await db.SaveChangesAsync(cancellationToken);
        return interaction;
    }

    public static string DisplayStatus(InteractionStatus status) => status switch
    {
        InteractionStatus.Open => "Open",
        InteractionStatus.InProgress => "In progress",
        _ => "Resolved"
    };
}
