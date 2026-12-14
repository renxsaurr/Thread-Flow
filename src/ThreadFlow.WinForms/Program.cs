using ThreadFlow.WinForms.ApiClient;

namespace ThreadFlow.WinForms
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            using var welcomeForm = new WelcomeForm();
            if (welcomeForm.ShowDialog() != DialogResult.OK || ApiSession.Current is null)
                return;

            Application.Run(CreateWorkspaceForCurrentUser());
        }

        /// <summary>
        /// Opens the workspace that best matches the signed-in account. Sales clerks go
        /// straight to the point-of-sale screen; tenant admins get their own admin workspace.
        /// </summary>
        internal static Form CreateWorkspaceForCurrentUser()
        {
            var user = ApiSession.Current?.User
                ?? throw new InvalidOperationException("Sign in before opening the workspace.");

            if (user.IsPlatformAdmin)
                return new PlatformAdminForm();

            if (ApiSession.HasRole("TenantAdmin"))
                return new TenantAdminForm();

            // Payroll Officers get a payroll-only workspace; they never see HR records or pay
            // approval, and the API checks the same role on every payroll route.
            if (ApiSession.HasRole("PayrollOfficer"))
                return new HumanResourcesForm(payrollWorkspace: true);

            // Finance Officers get the finance workspace; the API limits them to their assigned
            // branch when the tenant has branches.
            if (ApiSession.HasRole("FinanceOfficer"))
                return new FinanceForm();

            // HR Officers have their own workforce workspace, independent of login accounts.
            if (ApiSession.HasRole("HROfficer"))
                return new HumanResourcesForm();

            // Branch Managers get their own branch-scoped workspace, never the company-wide
            // Owner/Manager shell, even when the account also holds a staff role.
            if (ApiSession.HasRole("BranchManager"))
                return new BranchManagerForm();

            if (ApiSession.HasRole("InventoryPurchasingStaff"))
                return new InventoryPurchasingForm();

            if (ApiSession.HasRole("Manufacturing"))
                return new ManufacturingForm();

            if (ApiSession.HasRole("SalesClerk") && !ApiSession.HasRole("TenantAdmin"))
                return new SalesForm();

            if (ApiSession.HasRole("CustomerServiceAgent"))
                return new CustomerServiceForm();

            return new TenantOwnerManagerForm();
        }
    }
}
