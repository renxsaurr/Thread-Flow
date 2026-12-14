using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.PlatformAdministration;
using ThreadFlow.Infrastructure.data.Master;

namespace ThreadFlow.Api.Controllers;

/// <summary>
/// Read-only platform overview for the Platform Super Admin. Every figure comes from the
/// master database (tenant registry, company applications, subscriptions and the platform
/// audit log). No tenant database is opened, so no tenant business data (sales, payroll,
/// employees) is read or totalled here.
/// </summary>
[ApiController]
[Authorize(Roles = ThreadFlowRoles.PlatformAdmin)]
[Route("api/platform/bi")]
public sealed class PlatformBiController(MasterDbContext masterDb) : ControllerBase
{
    private const int MaxRangeDays = 3 * 366;
    private const int ActivityLimit = 100;

    [HttpGet]
    [ProducesResponseType<PlatformBiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PlatformBiResponse>> Get(
        [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc,
        [FromQuery] string? plan = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        fromUtc = DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc);
        toUtc = DateTime.SpecifyKind(toUtc, DateTimeKind.Utc);
        if (fromUtc == default || toUtc == default || toUtc <= fromUtc)
            return BadRequest(new { error = "Choose a start date that is before the end date." });
        if ((toUtc - fromUtc).TotalDays > MaxRangeDays)
            return BadRequest(new { error = "Choose a date range of three years or less." });

        plan = string.IsNullOrWhiteSpace(plan) ? null : plan.Trim();
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        bool? activeFilter = status switch
        {
            null => null,
            TenantStatuses.Active => true,
            TenantStatuses.Inactive => false,
            _ => null
        };
        if (status is not null && activeFilter is null)
            return BadRequest(new { error = "Tenant status must be Active or Inactive." });

        // Summary cards: current counts across the whole platform, not limited by the filters.
        var totalTenants = await masterDb.Tenants.CountAsync(cancellationToken);
        var activeTenants = await masterDb.Tenants.CountAsync(tenant => tenant.IsActive, cancellationToken);
        var applicationStatusCounts = await masterDb.CompanyApplications.AsNoTracking()
            .GroupBy(application => application.Status)
            .Select(group => new StatusCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken);
        var subscriptionStatusCounts = await masterDb.TenantSubscriptions.AsNoTracking()
            .GroupBy(subscription => subscription.Status)
            .Select(group => new StatusCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken);

        var summary = new PlatformBiSummary(
            totalTenants,
            activeTenants,
            CountOf(applicationStatusCounts, "Pending"),
            CountOf(applicationStatusCounts, "Provisioning"),
            CountOf(subscriptionStatusCounts, "Active"),
            CountOf(subscriptionStatusCounts, "Provisioning"),
            applicationStatusCounts.OrderBy(item => item.Status).ToList(),
            subscriptionStatusCounts.OrderBy(item => item.Status).ToList());

        // Onboarding: only dates the application record keeps. Submission date always; review
        // date once a reviewer approved or rejected it. No status history is stored, so the
        // client never draws status changes over time.
        var applications = await masterDb.CompanyApplications.AsNoTracking()
            .Where(application =>
                (application.SubmittedAtUtc >= fromUtc && application.SubmittedAtUtc < toUtc) ||
                (application.ReviewedAtUtc != null && application.ReviewedAtUtc >= fromUtc && application.ReviewedAtUtc < toUtc))
            .Where(application => plan == null || application.RequestedCompanySize == plan)
            .Select(application => new PlatformBiApplicationPoint(
                application.SubmittedAtUtc,
                application.ReviewedAtUtc,
                application.RequestedCompanySize,
                application.Status))
            .ToListAsync(cancellationToken);

        // Subscriptions by plan and status, from the subscription records themselves.
        var subscriptionBreakdown = await masterDb.TenantSubscriptions.AsNoTracking()
            .Where(subscription => plan == null || subscription.PlanCode == plan)
            .GroupBy(subscription => new { subscription.PlanCode, subscription.Status })
            .Select(group => new PlatformBiSubscriptionGroup(group.Key.PlanCode, group.Key.Status, group.Count()))
            .ToListAsync(cancellationToken);
        var tenantsWithoutSubscription = await masterDb.Tenants.AsNoTracking()
            .Where(tenant => plan == null || tenant.CompanySize == plan)
            .CountAsync(tenant => !masterDb.TenantSubscriptions.Any(subscription => subscription.TenantId == tenant.Id),
                cancellationToken);

        // Tenant table: platform metadata only (no contact, employee or business data).
        var tenantRows = await masterDb.Tenants.AsNoTracking()
            .Where(tenant => tenant.CreatedAtUtc >= fromUtc && tenant.CreatedAtUtc < toUtc)
            .Where(tenant => plan == null || tenant.CompanySize == plan)
            .Where(tenant => activeFilter == null || tenant.IsActive == activeFilter)
            .OrderByDescending(tenant => tenant.CreatedAtUtc)
            .Select(tenant => new
            {
                tenant.Id,
                tenant.Name,
                tenant.Code,
                tenant.CompanySize,
                tenant.IsActive,
                tenant.CreatedAtUtc,
                Subscription = masterDb.TenantSubscriptions
                    .Where(subscription => subscription.TenantId == tenant.Id)
                    .OrderByDescending(subscription => subscription.RequestedAtUtc)
                    .Select(subscription => new { subscription.PlanCode, subscription.Status, subscription.ActivatedAtUtc, subscription.ApplicationId })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var applicationIds = tenantRows
            .Where(row => row.Subscription is not null)
            .Select(row => row.Subscription!.ApplicationId)
            .Distinct()
            .ToList();
        var applicationSubmitted = applicationIds.Count == 0
            ? new Dictionary<Guid, DateTime>()
            : await masterDb.CompanyApplications.AsNoTracking()
                .Where(application => applicationIds.Contains(application.Id))
                .ToDictionaryAsync(application => application.Id, application => application.SubmittedAtUtc, cancellationToken);

        var tenants = tenantRows.Select(row => new PlatformBiTenantRow(
            row.Name,
            row.Code,
            row.CompanySize,
            row.IsActive ? TenantStatuses.Active : TenantStatuses.Inactive,
            row.Subscription?.PlanCode,
            row.Subscription?.Status,
            row.Subscription is not null && applicationSubmitted.TryGetValue(row.Subscription.ApplicationId, out var submitted)
                ? submitted
                : null,
            row.CreatedAtUtc,
            row.Subscription?.ActivatedAtUtc)).ToList();

        // Recent platform activity: the newest audit rows in the range, described the same way
        // as the Audit Log page.
        var auditEntries = await masterDb.PlatformAuditEntries.AsNoTracking()
            .Where(entry => entry.OccurredAtUtc >= fromUtc && entry.OccurredAtUtc < toUtc)
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .Take(ActivityLimit)
            .ToListAsync(cancellationToken);
        var activityInRange = await masterDb.PlatformAuditEntries
            .CountAsync(entry => entry.OccurredAtUtc >= fromUtc && entry.OccurredAtUtc < toUtc, cancellationToken);
        var described = await PlatformAuditLogReader.DescribeAsync(masterDb, auditEntries, cancellationToken);
        var activity = described.Select(entry => new PlatformBiActivityRow(
            entry.OccurredAtUtc,
            entry.Tenant,
            entry.Action,
            entry.EntityType,
            entry.Summary)).ToList();

        var plans = await masterDb.TenantDatabaseGroups.AsNoTracking()
            .Select(group => group.CompanySize)
            .Union(masterDb.Tenants.Select(tenant => tenant.CompanySize))
            .Distinct()
            .ToListAsync(cancellationToken);

        return Ok(new PlatformBiResponse(
            DateTime.UtcNow,
            fromUtc,
            toUtc,
            summary,
            applications,
            subscriptionBreakdown.OrderBy(item => item.PlanCode).ThenBy(item => item.Status).ToList(),
            tenantsWithoutSubscription,
            tenants,
            activity,
            activityInRange,
            plans.OrderBy(item => item).ToList(),
            [TenantStatuses.Active, TenantStatuses.Inactive]));
    }

    private static int CountOf(IEnumerable<StatusCount> counts, string status) =>
        counts.Where(item => item.Status == status).Sum(item => item.Count);

    private static class TenantStatuses
    {
        public const string Active = "Active";
        public const string Inactive = "Inactive";
    }
}

public sealed record StatusCount(string Status, int Count);

public sealed record PlatformBiSummary(
    int TotalTenants,
    int ActiveTenants,
    int PendingApplications,
    int ProvisioningApplications,
    int ActiveSubscriptions,
    int ProvisioningSubscriptions,
    IReadOnlyList<StatusCount> ApplicationStatuses,
    IReadOnlyList<StatusCount> SubscriptionStatuses);

public sealed record PlatformBiApplicationPoint(
    DateTime SubmittedAtUtc,
    DateTime? ReviewedAtUtc,
    string RequestedPlan,
    string CurrentStatus);

public sealed record PlatformBiSubscriptionGroup(string PlanCode, string Status, int Count);

public sealed record PlatformBiTenantRow(
    string CompanyName,
    string TenantCode,
    string Plan,
    string Status,
    string? SubscriptionPlan,
    string? SubscriptionStatus,
    DateTime? ApplicationSubmittedAtUtc,
    DateTime CreatedAtUtc,
    DateTime? ActivatedAtUtc);

public sealed record PlatformBiActivityRow(
    DateTime OccurredAtUtc,
    string Tenant,
    string Action,
    string EntityType,
    string Summary);

public sealed record PlatformBiResponse(
    DateTime GeneratedAtUtc,
    DateTime FromUtc,
    DateTime ToUtc,
    PlatformBiSummary Summary,
    IReadOnlyList<PlatformBiApplicationPoint> Applications,
    IReadOnlyList<PlatformBiSubscriptionGroup> Subscriptions,
    int TenantsWithoutSubscription,
    IReadOnlyList<PlatformBiTenantRow> Tenants,
    IReadOnlyList<PlatformBiActivityRow> Activity,
    int ActivityInRange,
    IReadOnlyList<string> Plans,
    IReadOnlyList<string> TenantStatusOptions);
