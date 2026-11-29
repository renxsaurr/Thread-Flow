using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Modules.CustomerServiceAndLoyalty;

public sealed record CustomerProfileSummary(
    Guid Id,
    string Name,
    string? Email,
    string? Phone,
    int PointsBalance,
    int InteractionCount,
    int OpenInteractionCount,
    DateTime CreatedAtUtc,
    DateTime? LastInteractionAtUtc);

public sealed record CustomerProfileDetail(
    CustomerProfileSummary Profile,
    IReadOnlyList<CustomerInteractionView> Interactions);

public sealed record CustomerInteractionView(
    Guid Id,
    Guid? CustomerId,
    string? CustomerName,
    Guid? BranchId,
    InteractionType Type,
    InteractionStatus Status,
    string Subject,
    string Details,
    string ResolutionNotes,
    Guid? RecordedByUserId,
    string? RecordedBy,
    DateTime SubmittedAtUtc,
    DateTime? UpdatedAtUtc,
    DateTime? ResolvedAtUtc);

public sealed record CustomerProfileInput(string? Name, string? Email, string? Phone);

/// <summary>
/// The tenant's customer directory. A customer is one record for the whole tenant and is the same
/// record Sales selects, so the representative and the cashier always see the same person.
/// </summary>
public sealed partial class CustomerProfiles(
    TenantDbContext db,
    MasterDbContext masterDb,
    ICurrentTenantContext currentTenant)
{
    private static readonly Regex EmailPattern = new(
        @"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public async Task<List<CustomerProfileSummary>> SearchAsync(
        string? search,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(customer =>
                customer.Name.Contains(term) ||
                (customer.Email != null && customer.Email.Contains(term)) ||
                (customer.Phone != null && customer.Phone.Contains(term)));
        }

        var customers = await query
            .OrderBy(customer => customer.Name)
            .Take(500)
            .ToListAsync(cancellationToken);
        if (customers.Count == 0)
            return [];

        var ids = customers.Select(customer => customer.Id).ToArray();
        var balances = await db.LoyaltyAccounts.AsNoTracking()
            .Where(account => ids.Contains(account.CustomerId))
            .ToDictionaryAsync(account => account.CustomerId, account => account.PointsBalance,
                cancellationToken);

        var interactions = db.CustomerInteractions.AsNoTracking()
            .Where(interaction => interaction.CustomerId != null && ids.Contains(interaction.CustomerId.Value));
        if (branchId is Guid branch)
            interactions = interactions.Where(interaction => interaction.BranchId == branch);

        var stats = await interactions
            .GroupBy(interaction => interaction.CustomerId!.Value)
            .Select(group => new
            {
                CustomerId = group.Key,
                Count = group.Count(),
                Open = group.Count(interaction => interaction.Status != InteractionStatus.Resolved),
                Last = group.Max(interaction => interaction.SubmittedAtUtc)
            })
            .ToDictionaryAsync(item => item.CustomerId, item => item, cancellationToken);

        return customers.Select(customer =>
        {
            stats.TryGetValue(customer.Id, out var stat);
            return new CustomerProfileSummary(
                customer.Id,
                customer.Name,
                customer.Email,
                customer.Phone,
                balances.GetValueOrDefault(customer.Id),
                stat?.Count ?? 0,
                stat?.Open ?? 0,
                customer.CreatedAtUtc,
                stat?.Last);
        }).ToList();
    }

    public async Task<CustomerProfileDetail> GetDetailAsync(
        Guid customerId,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var customer = await db.Customers.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken)
            ?? throw new ArgumentException("The selected customer does not exist.");

        var interactionQuery = db.CustomerInteractions.AsNoTracking()
            .Where(interaction => interaction.CustomerId == customerId);
        if (branchId is Guid branch)
            interactionQuery = interactionQuery.Where(interaction => interaction.BranchId == branch);

        var accountBalance = await db.LoyaltyAccounts.AsNoTracking()
            .Where(account => account.CustomerId == customerId)
            .Select(account => (int?)account.PointsBalance)
            .SingleOrDefaultAsync(cancellationToken) ?? 0;
        var interactionStats = await interactionQuery
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Count = group.Count(),
                Open = group.Count(interaction => interaction.Status != InteractionStatus.Resolved),
                Last = group.Max(interaction => interaction.SubmittedAtUtc)
            })
            .SingleOrDefaultAsync(cancellationToken);
        var summary = new CustomerProfileSummary(
            customer.Id,
            customer.Name,
            customer.Email,
            customer.Phone,
            accountBalance,
            interactionStats?.Count ?? 0,
            interactionStats?.Open ?? 0,
            customer.CreatedAtUtc,
            interactionStats?.Last);

        var interactions = await interactionQuery
            .OrderByDescending(interaction => interaction.SubmittedAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);

        var names = await UserNamesAsync(interactions, cancellationToken);
        return new CustomerProfileDetail(
            summary,
            interactions.Select(interaction => ToView(interaction, customer.Name, names)).ToList());
    }

    public async Task<CustomerProfileSummary> CreateAsync(
        CustomerProfileInput input,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var (name, email, phone) = Normalize(input);
        await EnsureUniqueAsync(email, phone, null, cancellationToken);

        var customer = new Customer { Name = name, Email = email, Phone = phone };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);

        var summaries = await SearchAsync(customer.Name, branchId, cancellationToken);
        return summaries.First(item => item.Id == customer.Id);
    }

    public async Task<CustomerProfileSummary> UpdateAsync(
        Guid customerId,
        CustomerProfileInput input,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var (name, email, phone) = Normalize(input);

        var customer = await db.Customers
            .SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken)
            ?? throw new ArgumentException("The selected customer does not exist.");

        await EnsureUniqueAsync(email, phone, customerId, cancellationToken);

        customer.Name = name;
        customer.Email = email;
        customer.Phone = phone;
        await db.SaveChangesAsync(cancellationToken);

        var summaries = await SearchAsync(customer.Name, branchId, cancellationToken);
        return summaries.First(item => item.Id == customer.Id);
    }

    public async Task<Dictionary<Guid, string>> UserNamesAsync(
        IEnumerable<CustomerInteraction> interactions,
        CancellationToken cancellationToken)
    {
        var ids = interactions
            .Where(interaction => interaction.RecordedByUserId.HasValue)
            .Select(interaction => interaction.RecordedByUserId!.Value)
            .Distinct()
            .ToArray();

        if (ids.Length == 0)
            return [];

        return await masterDb.Users.AsNoTracking()
            .Where(user => user.TenantId == currentTenant.TenantId && ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id,
                user => user.Email ?? user.UserName ?? "Staff account", cancellationToken);
    }

    public static CustomerInteractionView ToView(
        CustomerInteraction interaction,
        string? customerName,
        IReadOnlyDictionary<Guid, string> names) =>
        new(
            interaction.Id,
            interaction.CustomerId,
            customerName,
            interaction.BranchId,
            interaction.Type,
            interaction.Status,
            interaction.Subject,
            interaction.Details,
            interaction.ResolutionNotes,
            interaction.RecordedByUserId,
            interaction.RecordedByUserId is Guid recordedBy && names.TryGetValue(recordedBy, out var name)
                ? name
                : null,
            interaction.SubmittedAtUtc,
            interaction.UpdatedAtUtc,
            interaction.ResolvedAtUtc);

    private async Task EnsureUniqueAsync(
        string? email,
        string? phone,
        Guid? excludeCustomerId,
        CancellationToken cancellationToken)
    {
        var others = await db.Customers.AsNoTracking()
            .Where(customer => excludeCustomerId == null || customer.Id != excludeCustomerId)
            .Select(customer => new { customer.Email, customer.Phone })
            .ToListAsync(cancellationToken);

        if (email is not null &&
            others.Any(customer => string.Equals(customer.Email?.Trim(), email, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Another customer already uses that email address.");

        if (phone is not null)
        {
            var digits = Digits(phone);
            if (others.Any(customer => customer.Phone is not null && Digits(customer.Phone) == digits))
                throw new ArgumentException("Another customer already uses that phone number.");
        }

        // Names are not unique identifiers: families and common names can legitimately repeat.
        // Email and phone are checked above because they are the contact identifiers used for
        // duplicate prevention; matching names remain searchable in the customer directory.
    }

    private static (string Name, string? Email, string? Phone) Normalize(CustomerProfileInput input)
    {
        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
            throw new ArgumentException("Enter the customer's name.");
        if (name.Length > 160)
            throw new ArgumentException("The customer name must be 160 characters or fewer.");

        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (email is not null)
        {
            if (email.Length > 254 || !EmailPattern.IsMatch(email))
                throw new ArgumentException("Enter a valid email address, for example name@example.com.");
        }

        var phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
        if (phone is not null)
        {
            var digits = Digits(phone);
            if (phone.Length > 32 || digits.Length is < 7 or > 20 ||
                phone.Any(character => !char.IsDigit(character) && character is not (' ' or '+' or '-' or '(' or ')' or '.')))
            {
                throw new ArgumentException("Enter a valid phone number, for example 0917 123 4567.");
            }
        }

        if (email is null && phone is null)
            throw new ArgumentException("Add an email address or a phone number so the customer can be reached.");

        return (name, email, phone);
    }

    private static string Digits(string value) =>
        new(value.Where(char.IsDigit).ToArray());
}
