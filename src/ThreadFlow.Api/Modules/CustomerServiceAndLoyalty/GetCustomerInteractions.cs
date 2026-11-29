using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;

public sealed class GetCustomerInteractions(TenantDbContext db)
{
    public Task<List<CustomerInteraction>> ExecuteAsync(
        Guid? branchId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(branchId, null, null, null, cancellationToken);

    public Task<List<CustomerInteraction>> ExecuteAsync(
        Guid? branchId,
        InteractionStatus? status,
        Guid? customerId,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var query = db.CustomerInteractions.AsNoTracking();
        if (branchId is Guid selectedBranchId)
            query = query.Where(interaction => interaction.BranchId == selectedBranchId);
        if (status is InteractionStatus selectedStatus)
            query = query.Where(interaction => interaction.Status == selectedStatus);
        if (customerId is Guid selectedCustomerId)
            query = query.Where(interaction => interaction.CustomerId == selectedCustomerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(interaction =>
                interaction.Subject.Contains(term) ||
                interaction.Details.Contains(term) ||
                (interaction.ResolutionNotes != null && interaction.ResolutionNotes.Contains(term)));
        }

        return query
            .OrderByDescending(interaction => interaction.SubmittedAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);
    }
}
