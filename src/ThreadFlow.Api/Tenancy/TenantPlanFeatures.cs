using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Infrastructure.Tenancy;

namespace ThreadFlow.Api.Tenancy;

/// <summary>
/// Cumulative feature rules for the Micro (Tenant A), Small (Tenant B), and Medium (Tenant C)
/// plans. Keep these checks shared by role assignment and API feature gates.
/// </summary>
public static class TenantPlanFeatures
{
    public static bool SupportsSupplyChain(string? companySize) =>
        IsSmallOrAbove(companySize);

    public static bool SupportsManufacturing(string? companySize) =>
        IsSmallOrAbove(companySize);

    public static bool SupportsBranches(string? companySize) =>
        string.Equals(companySize, "Medium", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> AssignableRoles(string? companySize) =>
        ThreadFlowRoles.TenantAssignableEmployeeRoles
            .Where(role => SupportsRole(companySize, role))
            .ToArray();

    public static bool SupportsRole(string? companySize, string role)
    {
        if (string.Equals(role, ThreadFlowRoles.BranchManager, StringComparison.OrdinalIgnoreCase))
            return SupportsBranches(companySize);

        if (string.Equals(role, ThreadFlowRoles.Manufacturing, StringComparison.OrdinalIgnoreCase))
            return SupportsManufacturing(companySize);

        return ThreadFlowRoles.TenantAssignableEmployeeRoles.Contains(
            role, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsSmallOrAbove(string? companySize) =>
        string.Equals(companySize, "Small", StringComparison.OrdinalIgnoreCase) ||
        SupportsBranches(companySize);
}

/// <summary>Restricts an endpoint to Small and Medium tenant plans.</summary>
public sealed class RequireSmallTenantPlanAttribute : TypeFilterAttribute
{
    public RequireSmallTenantPlanAttribute() : base(typeof(RequireSmallTenantPlanFilter)) { }
}

public sealed class RequireSmallTenantPlanFilter(ICurrentTenantContext currentTenant) : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (TenantPlanFeatures.SupportsSupplyChain(currentTenant.CompanySize))
            return;

        context.Result = new ObjectResult(new
        {
            error = "This feature is available on Small and Medium tenant plans."
        }) { StatusCode = StatusCodes.Status403Forbidden };
    }
}

/// <summary>Restricts branch-manager workspace endpoints to plans that support branches.</summary>
public sealed class RequireBranchTenantPlanAttribute : TypeFilterAttribute
{
    public RequireBranchTenantPlanAttribute() : base(typeof(RequireBranchTenantPlanFilter)) { }
}

public sealed class RequireBranchTenantPlanFilter(ICurrentTenantContext currentTenant) : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize))
            return;

        context.Result = new ObjectResult(new
        {
            error = "The Branch Manager workspace is available only on Medium tenant plans with branches."
        }) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
