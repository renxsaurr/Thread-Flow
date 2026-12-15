using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Domain.Modules.PlatformAdministration;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record BranchManagerRow(
    Guid BranchId,
    string Code,
    string Name,
    bool IsActive,
    Guid? ManagerUserId,
    string? ManagerEmail,
    DateTime? AssignedAtUtc);

public sealed record BranchManagerCandidate(Guid UserId, string Email, Guid? BranchId, bool HasOpenAssignment);

public sealed record BranchManagerPreflight(
    IReadOnlyList<BranchManagerRow> Branches,
    IReadOnlyList<BranchManagerCandidate> Candidates,
    int BranchesWithoutManager);

/// <summary>
/// Owns each branch's single active Branch Manager assignment. New branches may exist before the
/// Tenant Admin assigns a manager. Assignments are stored in the master database because they name
/// a tenant account; the branch id is kept as a value so no cross-database foreign key is
/// introduced. Ending the previous assignment and opening the new one happens in one
/// master-database transaction, so a manager can never be left half-replaced.
/// </summary>
public sealed class BranchManagerAssignmentService(
    MasterDbContext masterDb,
    TenantDbContext tenantDb,
    UserManager<PlatformUser> userManager,
    ICurrentTenantContext currentTenant)
{
    public async Task<BranchManagerPreflight> GetPreflightAsync(CancellationToken cancellationToken = default)
    {
        var branches = await tenantDb.Branches.AsNoTracking()
            .OrderBy(branch => branch.Name)
            .Select(branch => new { branch.Id, branch.Code, branch.Name, branch.IsActive })
            .ToListAsync(cancellationToken);

        var activeAssignments = await masterDb.BranchManagerAssignments.AsNoTracking()
            .Where(assignment => assignment.TenantId == currentTenant.TenantId &&
                assignment.EndedAtUtc == null)
            .ToListAsync(cancellationToken);

        var managerIds = activeAssignments.Select(assignment => assignment.ManagerUserId).Distinct().ToArray();
        var emails = managerIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await masterDb.Users.AsNoTracking()
                .Where(user => managerIds.Contains(user.Id))
                .ToDictionaryAsync(
                    user => user.Id,
                    user => user.Email ?? user.UserName ?? "Staff account",
                    cancellationToken);

        var branchRoles = await userManager.GetUsersInRoleAsync(ThreadFlowRoles.BranchManager);
        var candidates = branchRoles
            .Where(user => user.TenantId == currentTenant.TenantId && !user.IsPlatformAdmin)
            .Select(user => new BranchManagerCandidate(
                user.Id,
                user.Email ?? user.UserName ?? "Staff account",
                user.BranchId,
                activeAssignments.Any(assignment => assignment.ManagerUserId == user.Id)))
            .OrderBy(candidate => candidate.Email)
            .ToList();

        var rows = branches.Select(branch =>
        {
            var assignment = activeAssignments.FirstOrDefault(item => item.BranchId == branch.Id);
            return new BranchManagerRow(
                branch.Id,
                branch.Code,
                branch.Name,
                branch.IsActive,
                assignment?.ManagerUserId,
                assignment is null ? null : emails.GetValueOrDefault(assignment.ManagerUserId),
                assignment?.AssignedAtUtc);
        }).ToList();

        return new BranchManagerPreflight(
            rows,
            candidates,
            rows.Count(row => row.IsActive && row.ManagerUserId is null));
    }

    /// <summary>
    /// Appoints the manager for a branch, ending whatever assignment was there before. Both the
    /// account and the branch must exist in this tenant; the account must hold BranchManager.
    /// </summary>
    public async Task AssignAsync(
        Guid branchId,
        Guid managerUserId,
        Guid? actorUserId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var branch = await tenantDb.Branches.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == branchId, cancellationToken)
            ?? throw new ArgumentException("The selected branch does not exist in this company.");

        var manager = await userManager.Users
            .SingleOrDefaultAsync(
                user => user.Id == managerUserId && user.TenantId == currentTenant.TenantId,
                cancellationToken);
        if (manager is null || manager.IsPlatformAdmin)
            throw new ArgumentException("The selected account does not belong to this company.");
        if (!await userManager.IsInRoleAsync(manager, ThreadFlowRoles.BranchManager))
            throw new ArgumentException("The selected account does not have the Branch Manager role.");

        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is { Length: > 500 })
            throw new ArgumentException("The assignment note must be 500 characters or fewer.");

        // Moving a manager to a different branch must not strand the branch they leave behind.
        var currentAssignments = await masterDb.BranchManagerAssignments.AsNoTracking()
            .Where(assignment => assignment.TenantId == currentTenant.TenantId &&
                assignment.ManagerUserId == managerUserId &&
                assignment.EndedAtUtc == null &&
                assignment.BranchId != branchId)
            .ToListAsync(cancellationToken);
        foreach (var current in currentAssignments)
        {
            var previousBranch = await tenantDb.Branches.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == current.BranchId, cancellationToken);
            if (previousBranch is { IsActive: true })
            {
                throw new ArgumentException(
                    $"This account currently manages {previousBranch.Name}. " +
                    "Assign a replacement for that branch before moving the manager.");
            }
        }

        await using var transaction = await masterDb.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTime.UtcNow;

        var openAssignments = await masterDb.BranchManagerAssignments
            .Where(assignment => assignment.TenantId == currentTenant.TenantId &&
                assignment.EndedAtUtc == null &&
                (assignment.BranchId == branchId || assignment.ManagerUserId == managerUserId))
            .ToListAsync(cancellationToken);

        foreach (var open in openAssignments)
        {
            open.EndedAtUtc = now;
            open.EndedByUserId = actorUserId;
            open.EndReason = trimmedReason ?? "Replaced by a new branch manager assignment.";
        }

        // A manager who was moved off another branch is left without a branch rather than pointing
        // at a branch they no longer manage.
        var displacedManagerIds = openAssignments
            .Where(assignment => assignment.ManagerUserId != managerUserId)
            .Select(assignment => assignment.ManagerUserId)
            .Distinct()
            .ToArray();
        if (displacedManagerIds.Length > 0)
        {
            var displaced = await userManager.Users
                .Where(user => displacedManagerIds.Contains(user.Id))
                .ToListAsync(cancellationToken);
            foreach (var user in displaced)
            {
                user.BranchId = null;
                var update = await userManager.UpdateAsync(user);
                if (!update.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw new ArgumentException(string.Join(
                        " ",
                        update.Errors.Select(error => error.Description)));
                }
            }
        }

        masterDb.BranchManagerAssignments.Add(new BranchManagerAssignment
        {
            TenantId = currentTenant.TenantId,
            BranchId = branchId,
            ManagerUserId = managerUserId,
            AssignedAtUtc = now,
            AssignedByUserId = actorUserId
        });

        manager.BranchId = branchId;
        var managerUpdate = await userManager.UpdateAsync(manager);
        if (!managerUpdate.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ArgumentException(string.Join(
                " ",
                managerUpdate.Errors.Select(error => error.Description)));
        }

        masterDb.PlatformAuditEntries.Add(new PlatformAuditEntry
        {
            ActorUserId = actorUserId,
            TenantId = currentTenant.TenantId,
            Action = "BranchManagerAssigned",
            EntityType = "Branch",
            EntityId = branchId.ToString(),
            Summary = $"{manager.Email} was assigned as Branch Manager of {branch.Name} in {currentTenant.Code}."
        });

        await masterDb.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Removes the open assignment for a branch. Callers must replace the manager in the same
    /// operation; the branch status endpoint uses this only through <see cref="AssignAsync"/>.
    /// </summary>
    public async Task EndAssignmentAsync(
        Guid branchId,
        Guid? actorUserId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var assignment = await masterDb.BranchManagerAssignments
            .SingleOrDefaultAsync(
                item => item.TenantId == currentTenant.TenantId &&
                    item.BranchId == branchId &&
                    item.EndedAtUtc == null,
                cancellationToken);
        if (assignment is null)
            return;

        assignment.EndedAtUtc = DateTime.UtcNow;
        assignment.EndedByUserId = actorUserId;
        assignment.EndReason = reason;

        var manager = await userManager.Users
            .SingleOrDefaultAsync(user => user.Id == assignment.ManagerUserId, cancellationToken);
        if (manager is not null && manager.BranchId == branchId)
        {
            manager.BranchId = null;
            await userManager.UpdateAsync(manager);
        }

        await masterDb.SaveChangesAsync(cancellationToken);
    }

    public Task<bool> HasActiveManagerAsync(Guid branchId, CancellationToken cancellationToken = default) =>
        masterDb.BranchManagerAssignments.AsNoTracking()
            .AnyAsync(
                assignment => assignment.TenantId == currentTenant.TenantId &&
                    assignment.BranchId == branchId &&
                    assignment.EndedAtUtc == null,
                cancellationToken);

    /// <summary>
    /// The guard used when an account is deactivated or unassigned: the branch's only manager
    /// cannot be removed before a replacement is appointed.
    /// </summary>
    public async Task<string?> DescribeRemovalBlockerAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var assignment = await masterDb.BranchManagerAssignments.AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.TenantId == currentTenant.TenantId &&
                    item.ManagerUserId == userId &&
                    item.EndedAtUtc == null,
                cancellationToken);
        if (assignment is null)
            return null;

        var branch = await tenantDb.Branches.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == assignment.BranchId, cancellationToken);
        return branch is { IsActive: true }
            ? $"This account is the Branch Manager of {branch.Name}. Assign a replacement before deactivating or unassigning it."
            : null;
    }
}
