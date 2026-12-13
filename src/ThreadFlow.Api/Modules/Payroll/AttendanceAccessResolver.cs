using System.Security.Claims;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Modules.Payroll;

/// <summary>HR records attendance in its assigned scope; the owner can only read attendance.</summary>
public static class AttendanceAccessResolver
{
    public static async Task<AttendanceAccess?> ResolveAsync(
        ClaimsPrincipal user,
        ICurrentTenantContext currentTenant,
        TenantBranchAssignmentService branchAssignments,
        CancellationToken cancellationToken = default)
    {
        var branchEnabled = TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize);
        var isHr = user.IsInRole(ThreadFlowRoles.HROfficer);
        var isOwner = user.IsInRole(ThreadFlowRoles.TenantOwnerManager);

        if (!isHr && !isOwner)
            return null;

        if (isOwner || !branchEnabled)
        {
            return new AttendanceAccess(
                branchEnabled,
                CompanyWide: true,
                BranchId: null,
                CanRecord: isHr);
        }

        var branchId = await branchAssignments.GetAssignedBranchIdAsync(user, cancellationToken);
        if (branchId is null)
            return null;

        return new AttendanceAccess(
            branchEnabled,
            CompanyWide: false,
            BranchId: branchId,
            CanRecord: true);
    }

    public static PayrollActor Actor(ClaimsPrincipal user, Guid? branchId = null)
    {
        var role = user.IsInRole(ThreadFlowRoles.HROfficer)
            ? ThreadFlowRoles.HROfficer
            : user.IsInRole(ThreadFlowRoles.PayrollOfficer)
                ? ThreadFlowRoles.PayrollOfficer
                : user.IsInRole(ThreadFlowRoles.TenantOwnerManager)
                    ? ThreadFlowRoles.TenantOwnerManager
                    : ThreadFlowRoles.BranchManager;

        return new PayrollActor(
            Guid.TryParse(user.FindFirstValue("sub"), out var userId) ? userId : null,
            user.FindFirstValue("email") ?? user.Identity?.Name ?? "Staff",
            role,
            branchId);
    }
}
