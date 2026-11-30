using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record SaveRetentionActionCommand(
    string? Name,
    string? TargetSegment,
    string? TargetDescription,
    string? Scope,
    Guid? BranchId,
    IReadOnlyList<Guid>? CustomerIds,
    string? SourceInsight,
    string? PlannedAction,
    DateTime StartDateUtc,
    DateTime DueDateUtc,
    string? ResponsibleTeam,
    string? OutcomeNotes);

public sealed record RetentionActionEventRow(
    string EventType,
    string? FromStatus,
    string? ToStatus,
    string Actor,
    DateTime OccurredAtUtc,
    string? Note);

public sealed record RetentionActionRow(
    Guid Id,
    string Name,
    string TargetSegment,
    string TargetDescription,
    string Scope,
    Guid? BranchId,
    string? BranchName,
    int CustomerCount,
    IReadOnlyList<Guid> CustomerIds,
    string SourceInsight,
    string PlannedAction,
    DateTime StartDateUtc,
    DateTime DueDateUtc,
    string ResponsibleTeam,
    string Status,
    string OutcomeNotes,
    Guid? CreatedByUserId,
    string CreatedBy,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record RetentionActionDetail(
    RetentionActionRow Action,
    IReadOnlyList<RetentionActionEventRow> Events);

public sealed record RetentionCustomerRow(Guid Id, string Name, string? Email, string? Phone);

internal sealed record NormalizedRetentionAction(
    string Name,
    string TargetSegment,
    string TargetDescription,
    string Scope,
    Guid? BranchId,
    IReadOnlyList<Guid> CustomerIds,
    string SourceInsight,
    string PlannedAction,
    DateTime StartDateUtc,
    DateTime DueDateUtc,
    string ResponsibleTeam,
    string OutcomeNotes);

/// <summary>
/// Retention plans built from CRM insights. Creating or editing a plan is the Owner/Manager's
/// job; Customer Service can read the plans for its branch and record progress and outcomes.
/// Nothing here sends a message or grants a reward.
/// </summary>
public sealed class RetentionActionService(
    TenantDbContext db,
    MasterDbContext masterDb,
    ICurrentTenantContext currentTenant)
{
    private static readonly string[] OpenStatuses =
        [RetentionAction.PlannedStatus, RetentionAction.InProgressStatus];

    public async Task<IReadOnlyList<RetentionActionRow>> GetAsync(
        string? status,
        Guid? branchId,
        CancellationToken cancellationToken = default,
        bool companyOnly = false)
    {
        var query = db.RetentionActions.AsNoTracking().AsQueryable();
        if (companyOnly)
            query = query.Where(action => action.Scope == RetentionAction.CompanyScope);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var wanted = NormalizeStatus(status, allowTransition: false);
            query = query.Where(action => action.Status == wanted);
        }

        if (branchId is Guid selected)
            query = query.Where(action =>
                action.Scope == RetentionAction.CompanyScope || action.BranchId == selected);

        var actions = await query
            .Include(action => action.Customers)
            .OrderBy(action => action.Status == RetentionAction.CompletedStatus ||
                action.Status == RetentionAction.CancelledStatus)
            .ThenBy(action => action.DueDateUtc)
            .Take(400)
            .ToListAsync(cancellationToken);

        return await ToRowsAsync(actions, cancellationToken);
    }

    public async Task<RetentionActionDetail?> GetDetailAsync(
        Guid id,
        Guid? branchScope,
        CancellationToken cancellationToken = default,
        bool companyOnly = false)
    {
        var action = await db.RetentionActions.AsNoTracking()
            .Include(item => item.Customers)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (action is null)
            return null;
        if (companyOnly && action.Scope != RetentionAction.CompanyScope)
            return null;
        if (branchScope is Guid branchId &&
            action.Scope != RetentionAction.CompanyScope &&
            action.BranchId != branchId)
            return null;

        var rows = await ToRowsAsync([action], cancellationToken);
        var events = await db.RetentionActionEvents.AsNoTracking()
            .Where(item => item.RetentionActionId == id)
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync(cancellationToken);
        var names = await StaffNamesAsync(
            events.Select(item => item.ActorUserId).Distinct().ToArray(), cancellationToken);

        return new RetentionActionDetail(
            rows[0],
            events.Select(item => new RetentionActionEventRow(
                item.EventType,
                item.FromStatus,
                item.ToStatus,
                names.GetValueOrDefault(item.ActorUserId, "Staff account"),
                item.OccurredAtUtc,
                item.Note)).ToList());
    }

    public async Task<IReadOnlyList<RetentionCustomerRow>> GetCustomersAsync(
        CancellationToken cancellationToken = default) =>
        await db.Customers.AsNoTracking()
            .OrderBy(customer => customer.Name)
            .Take(500)
            .Select(customer => new RetentionCustomerRow(
                customer.Id, customer.Name, customer.Email, customer.Phone))
            .ToListAsync(cancellationToken);

    public async Task<RetentionActionRow> CreateAsync(
        SaveRetentionActionCommand command,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var normalized = await NormalizeAsync(command, cancellationToken);
        var now = DateTime.UtcNow;
        var action = new RetentionAction
        {
            Name = normalized.Name,
            TargetSegment = normalized.TargetSegment,
            TargetDescription = normalized.TargetDescription,
            Scope = normalized.Scope,
            BranchId = normalized.BranchId,
            SourceInsight = normalized.SourceInsight,
            PlannedAction = normalized.PlannedAction,
            StartDateUtc = normalized.StartDateUtc,
            DueDateUtc = normalized.DueDateUtc,
            ResponsibleTeam = normalized.ResponsibleTeam,
            Status = RetentionAction.PlannedStatus,
            OutcomeNotes = normalized.OutcomeNotes,
            CreatedByUserId = actorUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Customers = normalized.CustomerIds
                .Distinct()
                .Select(customerId => new RetentionActionCustomer { CustomerId = customerId })
                .ToList(),
            Events =
            [
                new RetentionActionEvent
                {
                    EventType = RetentionActionEvent.CreatedEvent,
                    ToStatus = RetentionAction.PlannedStatus,
                    ActorUserId = actorUserId,
                    OccurredAtUtc = now,
                    Note = "Retention action created."
                }
            ]
        };

        db.RetentionActions.Add(action);
        await db.SaveChangesAsync(cancellationToken);
        return (await ToRowsAsync([action], cancellationToken))[0];
    }

    public async Task<RetentionActionRow> UpdateAsync(
        Guid id,
        SaveRetentionActionCommand command,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var action = await db.RetentionActions
            .Include(item => item.Customers)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The retention action does not exist.");
        if (action.Status is RetentionAction.CompletedStatus or RetentionAction.CancelledStatus)
            throw new InvalidOperationException(
                "A completed or cancelled retention action can no longer be edited.");

        var normalized = await NormalizeAsync(command, cancellationToken);
        action.Name = normalized.Name;
        action.TargetSegment = normalized.TargetSegment;
        action.TargetDescription = normalized.TargetDescription;
        action.Scope = normalized.Scope;
        action.BranchId = normalized.BranchId;
        action.SourceInsight = normalized.SourceInsight;
        action.PlannedAction = normalized.PlannedAction;
        action.StartDateUtc = normalized.StartDateUtc;
        action.DueDateUtc = normalized.DueDateUtc;
        action.ResponsibleTeam = normalized.ResponsibleTeam;
        action.OutcomeNotes = normalized.OutcomeNotes;
        action.UpdatedAtUtc = DateTime.UtcNow;

        var wanted = normalized.CustomerIds.Distinct().ToHashSet();
        action.Customers.RemoveAll(item => !wanted.Contains(item.CustomerId));
        foreach (var customerId in wanted.Where(customerId =>
                     action.Customers.All(item => item.CustomerId != customerId)))
        {
            action.Customers.Add(new RetentionActionCustomer { CustomerId = customerId });
        }

        db.RetentionActionEvents.Add(new RetentionActionEvent
        {
            RetentionActionId = action.Id,
            EventType = RetentionActionEvent.UpdatedEvent,
            FromStatus = action.Status,
            ToStatus = action.Status,
            ActorUserId = actorUserId,
            OccurredAtUtc = DateTime.UtcNow,
            Note = "Plan details updated."
        });

        await db.SaveChangesAsync(cancellationToken);
        return (await ToRowsAsync([action], cancellationToken))[0];
    }

    /// <summary>
    /// Moves a plan along its lifecycle. Only the documented transitions are accepted, and a
    /// repeated or racing change is rejected instead of writing twice.
    /// </summary>
    public async Task<RetentionActionRow> ChangeStatusAsync(
        Guid id,
        string? status,
        string? note,
        Guid actorUserId,
        Guid? branchScope,
        CancellationToken cancellationToken = default,
        bool companyOnly = false)
    {
        var next = NormalizeStatus(status, allowTransition: true);
        var trimmedNote = note?.Trim() ?? string.Empty;
        if (next == RetentionAction.CompletedStatus && trimmedNote.Length < 3)
            throw new ArgumentException("Record an outcome note before completing the action.");
        if (trimmedNote.Length > 1000)
            throw new ArgumentException("The note must be 1,000 characters or fewer.");

        var action = await db.RetentionActions
            .Include(item => item.Customers)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The retention action does not exist.");
        if (companyOnly && action.Scope != RetentionAction.CompanyScope)
            throw new UnauthorizedAccessException("This retention action belongs to another branch.");
        if (branchScope is Guid branchId &&
            action.Scope != RetentionAction.CompanyScope &&
            action.BranchId != branchId)
            throw new UnauthorizedAccessException("This retention action belongs to another branch.");
        if (action.Status == next)
            throw new InvalidOperationException($"This action is already {StatusLabel(next)}.");

        var allowed = action.Status switch
        {
            RetentionAction.PlannedStatus => next is RetentionAction.InProgressStatus
                or RetentionAction.CompletedStatus or RetentionAction.CancelledStatus,
            RetentionAction.InProgressStatus => next is RetentionAction.CompletedStatus
                or RetentionAction.CancelledStatus,
            _ => false
        };
        if (!allowed)
            throw new InvalidOperationException(
                $"A {StatusLabel(action.Status)} action cannot move to {StatusLabel(next)}.");

        var previous = action.Status;
        var now = DateTime.UtcNow;
        var claimed = await db.RetentionActions
            .Where(item => item.Id == id && item.Status == previous)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(item => item.Status, next)
                    .SetProperty(item => item.UpdatedAtUtc, now)
                    .SetProperty(item => item.CompletedAtUtc,
                        next == RetentionAction.CompletedStatus ? (DateTime?)now : null),
                cancellationToken);
        if (claimed != 1)
            throw new InvalidOperationException(
                "This action was changed by another user. Refresh it before trying again.");

        action.Status = next;
        action.UpdatedAtUtc = now;
        if (next == RetentionAction.CompletedStatus)
        {
            action.CompletedAtUtc = now;
            if (trimmedNote.Length > 0)
                action.OutcomeNotes = trim(trimmedNote, 2000);
        }

        db.RetentionActionEvents.Add(new RetentionActionEvent
        {
            RetentionActionId = action.Id,
            EventType = RetentionActionEvent.StatusChangedEvent,
            FromStatus = previous,
            ToStatus = next,
            ActorUserId = actorUserId,
            OccurredAtUtc = now,
            Note = trimmedNote.Length == 0 ? null : trim(trimmedNote, 1000)
        });

        await db.SaveChangesAsync(cancellationToken);
        return (await ToRowsAsync([action], cancellationToken))[0];
    }

    public async Task<RetentionActionRow> RecordOutcomeAsync(
        Guid id,
        string? notes,
        Guid actorUserId,
        Guid? branchScope,
        CancellationToken cancellationToken = default,
        bool companyOnly = false)
    {
        var text = notes?.Trim() ?? string.Empty;
        if (text.Length is < 3 or > 2000)
            throw new ArgumentException("The outcome note must be 3 to 2,000 characters.");

        var action = await db.RetentionActions
            .Include(item => item.Customers)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The retention action does not exist.");
        if (companyOnly && action.Scope != RetentionAction.CompanyScope)
            throw new UnauthorizedAccessException("This retention action belongs to another branch.");
        if (branchScope is Guid branchId &&
            action.Scope != RetentionAction.CompanyScope &&
            action.BranchId != branchId)
            throw new UnauthorizedAccessException("This retention action belongs to another branch.");

        action.OutcomeNotes = text;
        action.UpdatedAtUtc = DateTime.UtcNow;
        db.RetentionActionEvents.Add(new RetentionActionEvent
        {
            RetentionActionId = action.Id,
            EventType = RetentionActionEvent.UpdatedEvent,
            FromStatus = action.Status,
            ToStatus = action.Status,
            ActorUserId = actorUserId,
            OccurredAtUtc = DateTime.UtcNow,
            Note = trim(text, 1000)
        });

        await db.SaveChangesAsync(cancellationToken);
        return (await ToRowsAsync([action], cancellationToken))[0];
    }

    private async Task<List<RetentionActionRow>> ToRowsAsync(
        IReadOnlyList<RetentionAction> actions,
        CancellationToken cancellationToken)
    {
        if (actions.Count == 0)
            return [];

        var ids = actions.Select(action => action.Id).ToArray();
        var customerCounts = await db.RetentionActionCustomers.AsNoTracking()
            .Where(item => ids.Contains(item.RetentionActionId))
            .GroupBy(item => item.RetentionActionId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Key, item => item.Count, cancellationToken);
        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);
        var creatorIds = actions
            .Where(action => action.CreatedByUserId.HasValue)
            .Select(action => action.CreatedByUserId!.Value)
            .Distinct()
            .ToArray();
        var creatorNames = await StaffNamesAsync(creatorIds, cancellationToken);

        return actions.Select(action => new RetentionActionRow(
            action.Id,
            action.Name,
            action.TargetSegment,
            action.TargetDescription,
            action.Scope,
            action.BranchId,
            action.BranchId is Guid branchId
                ? branchNames.GetValueOrDefault(branchId, "Branch removed")
                : null,
            customerCounts.GetValueOrDefault(action.Id),
            action.Customers.Select(item => item.CustomerId).ToArray(),
            action.SourceInsight,
            action.PlannedAction,
            action.StartDateUtc,
            action.DueDateUtc,
            action.ResponsibleTeam,
            action.Status,
            action.OutcomeNotes,
            action.CreatedByUserId,
            action.CreatedByUserId is Guid creatorId
                ? creatorNames.GetValueOrDefault(creatorId, "Staff account")
                : "Staff account",
            action.CreatedAtUtc,
            action.UpdatedAtUtc,
            action.CompletedAtUtc)).ToList();
    }

    private async Task<NormalizedRetentionAction> NormalizeAsync(
        SaveRetentionActionCommand command,
        CancellationToken cancellationToken)
    {
        var name = command.Name?.Trim() ?? string.Empty;
        if (name.Length is < 3 or > 120)
            throw new ArgumentException("The action name must be 3 to 120 characters.");

        var segment = command.TargetSegment?.Trim() ?? string.Empty;
        if (segment.Length is < 3 or > 200)
            throw new ArgumentException("Describe the target segment in 3 to 200 characters.");

        var targetDescription = command.TargetDescription?.Trim() ?? string.Empty;
        if (targetDescription.Length > 500)
            throw new ArgumentException("The target description must be 500 characters or fewer.");

        var scope = string.Equals(command.Scope?.Trim(), RetentionAction.BranchScope,
            StringComparison.OrdinalIgnoreCase)
            ? RetentionAction.BranchScope
            : RetentionAction.CompanyScope;
        Guid? branchId = null;
        if (scope == RetentionAction.BranchScope)
        {
            if (command.BranchId is not Guid selectedBranch)
                throw new ArgumentException("Choose the branch this action runs at.");
            if (!await db.Branches.AnyAsync(branch => branch.Id == selectedBranch, cancellationToken))
                throw new ArgumentException("The selected branch does not exist.");
            branchId = selectedBranch;
        }

        var source = command.SourceInsight?.Trim() ?? string.Empty;
        if (source.Length is < 3 or > 1000)
            throw new ArgumentException("Record the source insight in 3 to 1,000 characters.");

        var planned = command.PlannedAction?.Trim() ?? string.Empty;
        if (planned.Length is < 3 or > 2000)
            throw new ArgumentException("Describe the planned action in 3 to 2,000 characters.");

        var start = command.StartDateUtc.Date;
        var due = command.DueDateUtc.Date;
        if (due < start)
            throw new ArgumentException("The due date cannot be before the start date.");

        var responsible = command.ResponsibleTeam?.Trim() ?? string.Empty;
        if (responsible.Length is < 2 or > 160)
            throw new ArgumentException("Name the responsible person or team (2 to 160 characters).");

        var outcome = command.OutcomeNotes?.Trim() ?? string.Empty;
        if (outcome.Length > 2000)
            throw new ArgumentException("Outcome notes must be 2,000 characters or fewer.");

        var customerIds = (command.CustomerIds ?? [])
            .Where(customerId => customerId != Guid.Empty)
            .Distinct()
            .ToArray();
        if (customerIds.Length > 200)
            throw new ArgumentException("Choose at most 200 customers for one action.");
        if (customerIds.Length > 0)
        {
            var known = await db.Customers.AsNoTracking()
                .CountAsync(customer => customerIds.Contains(customer.Id), cancellationToken);
            if (known != customerIds.Length)
                throw new ArgumentException("One of the selected customers no longer exists.");
        }

        return new NormalizedRetentionAction(
            name, segment, targetDescription, scope, branchId, customerIds, source, planned,
            start, due, responsible, outcome);
    }

    private async Task<Dictionary<Guid, string>> StaffNamesAsync(
        Guid[] userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Length == 0)
            return [];
        return await masterDb.Users.AsNoTracking()
            .Where(user => user.TenantId == currentTenant.TenantId && userIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.Email ?? user.UserName ?? "Staff account",
                cancellationToken);
    }

    private static string NormalizeStatus(string? status, bool allowTransition)
    {
        var normalized = status?.Trim() ?? string.Empty;
        var allowed = allowTransition
            ? new[]
            {
                RetentionAction.PlannedStatus, RetentionAction.InProgressStatus,
                RetentionAction.CompletedStatus, RetentionAction.CancelledStatus
            }
            : new[]
            {
                RetentionAction.PlannedStatus, RetentionAction.InProgressStatus,
                RetentionAction.CompletedStatus, RetentionAction.CancelledStatus
            };

        var match = allowed.FirstOrDefault(value =>
            string.Equals(value, normalized, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ArgumentException(
            "Choose Planned, In progress, Completed or Cancelled.");
    }

    private static string StatusLabel(string status) => status switch
    {
        RetentionAction.PlannedStatus => "planned",
        RetentionAction.InProgressStatus => "in progress",
        RetentionAction.CompletedStatus => "completed",
        RetentionAction.CancelledStatus => "cancelled",
        _ => status.ToLowerInvariant()
    };

    private static string trim(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
