using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record CompanyApprovalCounts(int PendingOperational, int PendingSaleChanges);

/// <summary>
/// The single definition of "waiting" used by the company overview and the approvals page. Only
/// order-approval requests (product and material orders) and sale changes still marked Pending are
/// counted; decided, cancelled and unrelated operational requests never inflate the numbers.
/// </summary>
public sealed class CompanyApprovalSummaryService(TenantDbContext db)
{
    public async Task<CompanyApprovalCounts> ExecuteAsync(
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        var operationalQuery = db.BranchOperationalRequests.AsNoTracking()
            .Where(item => item.Status == BranchOperationalRequest.PendingStatus &&
                (item.RequestType == BranchOperationalRequest.PurchaseOrderApprovalType ||
                 item.RequestType == BranchOperationalRequest.MaterialOrderApprovalType));
        var saleQuery = db.SaleApprovalRequests.AsNoTracking()
            .Where(item => item.Status == SaleApprovalRequest.PendingStatus);
        if (branchId is Guid selected)
        {
            operationalQuery = operationalQuery.Where(item => item.BranchId == selected);
            saleQuery = saleQuery.Where(item => item.BranchId == selected);
        }

        return new CompanyApprovalCounts(
            await operationalQuery.CountAsync(cancellationToken),
            await saleQuery.CountAsync(cancellationToken));
    }
}
