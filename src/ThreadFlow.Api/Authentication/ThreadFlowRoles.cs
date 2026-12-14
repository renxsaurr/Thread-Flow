namespace ThreadFlow.Api.Authentication;

public static class ThreadFlowRoles
{
    public const string PlatformAdmin = "PlatformAdmin";
    public const string TenantAdmin = "TenantAdmin";
    public const string TenantOwnerManager = "TenantOwnerManager";
    public const string BranchManager = "BranchManager";
    public const string SalesClerk = "SalesClerk";
    public const string CustomerServiceAgent = "CustomerServiceAgent";
    public const string InventoryPurchasingStaff = "InventoryPurchasingStaff";
    public const string Manufacturing = "Manufacturing";
    public const string HROfficer = "HROfficer";
    public const string PayrollOfficer = "PayrollOfficer";
    public const string FinanceOfficer = "FinanceOfficer";

    public const string TenantWorkspaceUsers = TenantAdmin + "," + TenantOwnerManager + "," +
        BranchManager + "," + SalesClerk + "," + CustomerServiceAgent + "," + InventoryPurchasingStaff +
        "," + Manufacturing + "," + HROfficer + "," + PayrollOfficer + "," + FinanceOfficer;

    public static readonly IReadOnlyList<string> TenantAssignableEmployeeRoles =
    [
        SalesClerk,
        CustomerServiceAgent,
        InventoryPurchasingStaff,
        Manufacturing,
        HROfficer,
        PayrollOfficer,
        FinanceOfficer,
        TenantOwnerManager,
        BranchManager
    ];

    public static bool RequiresBranchAssignment(string role) =>
        string.Equals(role, SalesClerk, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, CustomerServiceAgent, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, InventoryPurchasingStaff, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, Manufacturing, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, HROfficer, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, PayrollOfficer, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, FinanceOfficer, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role, BranchManager, StringComparison.OrdinalIgnoreCase);
}
