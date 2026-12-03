using System.Data;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Infrastructure.Tenancy;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.ManagementApprovalsReporting;

public sealed record CreateOperationalRequestCommand(
    Guid BranchId,
    string? RequestType,
    string? Reason,
    Guid? RelatedRecordId);

public sealed record DecideOperationalRequestCommand(
    Guid RequestId,
    Guid BranchId,
    Guid DecidedByUserId,
    bool Approve,
    string? DecisionNote);

public sealed record OperationalRequestRow(
    Guid Id,
    string Number,
    Guid BranchId,
    string RequestType,
    string Status,
    string Reason,
    string Details,
    Guid? ProductId,
    string? ProductLabel,
    int Quantity,
    Guid? DestinationBranchId,
    string? DestinationBranchName,
    Guid? RelatedRecordId,
    string? RelatedRecordLabel,
    Guid RequestedByUserId,
    string RequestedBy,
    DateTime RequestedAtUtc,
    Guid? DecidedByUserId,
    string? DecidedBy,
    DateTime? DecidedAtUtc,
    string? DecisionNote,
    Guid? ResultRecordId);

public sealed record OperationalRequestEventRow(
    string EventType,
    string Actor,
    DateTime OccurredAtUtc,
    string? Note);

public sealed record OperationalRequestDetail(
    OperationalRequestRow Request,
    IReadOnlyList<OperationalRequestEventRow> Events);

public sealed record OperationalRequestTypeInfo(string Value, string Label, string Description);

public sealed record OrderApprovalLineRow(
    Guid LineId,
    string Sku,
    string ItemName,
    string UnitOfMeasure,
    decimal Quantity,
    decimal QuantityReceived,
    decimal UnitCost)
{
    public decimal LineTotal => decimal.Round(Quantity * UnitCost, 2);
}

public sealed record OrderApprovalRow(
    Guid Id,
    string Number,
    Guid BranchId,
    string BranchName,
    string RequestType,
    string Status,
    Guid OrderId,
    string OrderNumber,
    string SupplierName,
    string RequestedBy,
    DateTime RequestedAtUtc,
    string Reason,
    string? DecidedBy,
    DateTime? DecidedAtUtc,
    string? DecisionNote,
    decimal TotalCost,
    IReadOnlyList<OrderApprovalLineRow> Lines);

public sealed record OrderApprovalDetail(
    OrderApprovalRow Request,
    IReadOnlyList<OperationalRequestEventRow> Events);

/// <summary>
/// Branch-scoped approval requests for supplier orders. Small tenants route them to the Tenant
/// Owner because they have no Branch Manager; Medium tenants route them to the Branch Manager while
/// keeping the same company-wide owner approval queue available. Raising one only records the
/// request and moves the draft to PendingApproval; approval does not place the order or move stock.
/// </summary>
public sealed class OperationalRequestService(
    TenantDbContext db,
    MasterDbContext masterDb,
    ICurrentTenantContext currentTenant)
{
    public static readonly IReadOnlyList<OperationalRequestTypeInfo> RequestTypes =
    [
        new(BranchOperationalRequest.PurchaseOrderApprovalType, "Product order approval",
            "Approve a ready-to-sell product purchase order draft so it can be placed with its supplier."),
        new(BranchOperationalRequest.MaterialOrderApprovalType, "Material order approval",
            "Approve a raw-material purchase order draft so it can be placed with its supplier.")
    ];

    public async Task<BranchOperationalRequest> CreateAsync(
        CreateOperationalRequestCommand command,
        Guid requestedByUserId,
        CancellationToken cancellationToken = default)
    {
        var type = NormalizeType(command.RequestType);
        var reason = command.Reason?.Trim() ?? string.Empty;
        var approver = TenantPlanFeatures.SupportsBranches(currentTenant.CompanySize)
            ? "Branch Manager"
            : "Tenant Owner";
        if (reason.Length < 3 || reason.Length > 500)
            throw new ArgumentException($"Enter a note of 3 to 500 characters for the {approver}.");
        if (command.RelatedRecordId is not Guid orderId)
            throw new ArgumentException("Choose the draft purchase order to submit.");

        await using var transaction = await db.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var request = new BranchOperationalRequest
        {
            Number = $"BR-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}".ToUpperInvariant(),
            BranchId = command.BranchId,
            RequestType = type,
            Reason = reason,
            RequestedByUserId = requestedByUserId,
            RelatedRecordId = orderId,
            Quantity = 0
        };

        if (type == BranchOperationalRequest.PurchaseOrderApprovalType)
        {
            var order = await db.PurchaseOrders.Include(item => item.Lines)
                .SingleOrDefaultAsync(item => item.Id == orderId, cancellationToken)
                ?? throw new ArgumentException("The selected purchase order does not exist.");
            if (order.BranchId != command.BranchId)
                throw new UnauthorizedAccessException("The purchase order belongs to another branch.");
            if (order.Status is not ("Draft" or "Rejected"))
                throw new InvalidOperationException(
                    "Only a draft or rejected purchase order can be submitted for approval.");
            if (order.Lines.Count == 0)
                throw new ArgumentException("Add at least one line before submitting the order.");

            order.Status = "PendingApproval";
            request.RelatedRecordLabel = order.Number;
        }
        else
        {
            var order = await db.MaterialPurchaseOrders.Include(item => item.Lines)
                .SingleOrDefaultAsync(item => item.Id == orderId, cancellationToken)
                ?? throw new ArgumentException("The selected material purchase order does not exist.");
            if (order.BranchId != command.BranchId)
                throw new UnauthorizedAccessException("The material purchase order belongs to another branch.");
            if (order.Status is not ("Draft" or "Rejected"))
                throw new InvalidOperationException(
                    "Only a draft or rejected material order can be submitted for approval.");
            if (order.Lines.Count == 0)
                throw new ArgumentException("Add at least one line before submitting the order.");

            order.Status = "PendingApproval";
            request.RelatedRecordLabel = order.Number;
        }

        db.BranchOperationalRequests.Add(request);
        db.BranchOperationalRequestEvents.Add(new BranchOperationalRequestEvent
        {
            RequestId = request.Id,
            EventType = BranchOperationalRequestEvent.SubmittedEvent,
            ActorUserId = requestedByUserId,
            Note = reason
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException(
                "This order already has a pending approval request. Refresh the orders before submitting again.");
        }

        await transaction.CommitAsync(cancellationToken);
        return request;
    }

    /// <summary>
    /// Approves or rejects one pending order approval. Approval only marks the order Approved and
    /// records the revision that was reviewed; it never places the order or moves stock. The
    /// conditional status update makes a repeated or concurrent decision a conflict.
    /// </summary>
    public async Task<BranchOperationalRequest> DecideAsync(
        DecideOperationalRequestCommand command,
        CancellationToken cancellationToken = default)
    {
        var note = command.DecisionNote?.Trim() ?? string.Empty;
        if (command.Approve && note.Length < 3)
            throw new ArgumentException("Record a decision note before approving the order.");
        if (note.Length > 1000)
            throw new ArgumentException("The decision note must be 1,000 characters or fewer.");

        await using var transaction = await db.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var request = await db.BranchOperationalRequests
            .SingleOrDefaultAsync(item => item.Id == command.RequestId, cancellationToken)
            ?? throw new ArgumentException("The request does not exist.");
        if (request.BranchId != command.BranchId)
            throw new UnauthorizedAccessException("This request belongs to another branch.");
        if (request.Status != BranchOperationalRequest.PendingStatus)
            throw new InvalidOperationException("This request has already been decided.");

        if (request.RequestType == BranchOperationalRequest.PurchaseOrderApprovalType)
        {
            var order = await db.PurchaseOrders
                .SingleOrDefaultAsync(item => item.Id == request.RelatedRecordId, cancellationToken)
                ?? throw new ArgumentException("The purchase order no longer exists. Reject this request.");
            if (order.BranchId != command.BranchId)
                throw new UnauthorizedAccessException("The purchase order belongs to another branch.");
            if (order.Status != "PendingApproval")
                throw new InvalidOperationException(
                    "The order was edited or cancelled after it was submitted. Refresh the queue.");

            if (command.Approve)
            {
                request.ApprovedRevision = order.Revision;
                order.Status = "Approved";
            }
            else
            {
                order.Status = "Rejected";
            }

            request.ResultRecordId = order.Id;
        }
        else if (request.RequestType == BranchOperationalRequest.MaterialOrderApprovalType)
        {
            var order = await db.MaterialPurchaseOrders
                .SingleOrDefaultAsync(item => item.Id == request.RelatedRecordId, cancellationToken)
                ?? throw new ArgumentException("The material order no longer exists. Reject this request.");
            if (order.BranchId != command.BranchId)
                throw new UnauthorizedAccessException("The material order belongs to another branch.");
            if (order.Status != "PendingApproval")
                throw new InvalidOperationException(
                    "The order was edited or cancelled after it was submitted. Refresh the queue.");

            if (command.Approve)
            {
                request.ApprovedRevision = order.Revision;
                order.Status = "Approved";
            }
            else
            {
                order.Status = "Rejected";
            }

            request.ResultRecordId = order.Id;
        }
        else
        {
            throw new InvalidOperationException("This request type is no longer supported.");
        }

        var newStatus = command.Approve
            ? BranchOperationalRequest.ApprovedStatus
            : BranchOperationalRequest.RejectedStatus;
        var claimed = await db.BranchOperationalRequests
            .Where(item => item.Id == request.Id &&
                item.Status == BranchOperationalRequest.PendingStatus)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.Status, newStatus),
                cancellationToken);
        if (claimed != 1)
            throw new InvalidOperationException("This request was decided by another user. Refresh the queue.");

        request.Status = newStatus;
        request.DecidedByUserId = command.DecidedByUserId;
        request.DecidedAtUtc = DateTime.UtcNow;
        request.DecisionNote = note;
        db.BranchOperationalRequestEvents.Add(new BranchOperationalRequestEvent
        {
            RequestId = request.Id,
            EventType = command.Approve
                ? BranchOperationalRequestEvent.ApprovedEvent
                : BranchOperationalRequestEvent.RejectedEvent,
            ActorUserId = command.DecidedByUserId,
            Note = note
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return request;
    }

    /// <summary>
    /// Called when a draft's contents change. Any pending or approved request for that order is
    /// withdrawn and the order revision advances, so an old approval can never authorise the new
    /// contents even if the caller keeps the request row.
    /// </summary>
    public async Task InvalidateForEditAsync(
        Guid orderId,
        string requestType,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var open = await db.BranchOperationalRequests
            .Where(item => item.RelatedRecordId == orderId &&
                item.RequestType == requestType &&
                (item.Status == BranchOperationalRequest.PendingStatus ||
                 item.Status == BranchOperationalRequest.ApprovedStatus))
            .ToListAsync(cancellationToken);

        foreach (var request in open)
        {
            request.Status = BranchOperationalRequest.CancelledStatus;
            db.BranchOperationalRequestEvents.Add(new BranchOperationalRequestEvent
            {
                RequestId = request.Id,
                EventType = BranchOperationalRequestEvent.InvalidatedEvent,
                ActorUserId = actorUserId,
                Note = reason
            });
        }
    }

    /// <summary>True when the order's current revision has an approved request at its branch.</summary>
    public Task<bool> HasCurrentApprovalAsync(
        Guid orderId,
        Guid branchId,
        string requestType,
        int revision,
        CancellationToken cancellationToken = default) =>
        db.BranchOperationalRequests.AsNoTracking().AnyAsync(
            item => item.RelatedRecordId == orderId &&
                item.BranchId == branchId &&
                item.RequestType == requestType &&
                item.Status == BranchOperationalRequest.ApprovedStatus &&
                item.ApprovedRevision == revision,
            cancellationToken);

    public async Task<IReadOnlyList<OperationalRequestRow>> GetAsync(
        Guid branchId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var query = db.BranchOperationalRequests.AsNoTracking().Where(item => item.BranchId == branchId);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(item => item.Status == status.Trim());

        var rows = await query.OrderByDescending(item => item.RequestedAtUtc)
            .Take(300)
            .ToListAsync(cancellationToken);
        return await ToRowsAsync(rows, cancellationToken);
    }

    public async Task<OperationalRequestDetail?> GetDetailAsync(
        Guid requestId,
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        var request = await db.BranchOperationalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId && item.BranchId == branchId, cancellationToken);
        if (request is null)
            return null;

        var rows = await ToRowsAsync([request], cancellationToken);
        var events = await EventRowsAsync(requestId, cancellationToken);
        return new OperationalRequestDetail(rows[0], events);
    }

    /// <summary>Pending (or filtered) order approvals for the manager's branch, with their lines.</summary>
    public async Task<IReadOnlyList<OrderApprovalRow>> GetOrderApprovalsAsync(
        Guid branchId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var types = new[]
        {
            BranchOperationalRequest.PurchaseOrderApprovalType,
            BranchOperationalRequest.MaterialOrderApprovalType
        };
        var query = db.BranchOperationalRequests.AsNoTracking()
            .Where(item => item.BranchId == branchId && types.Contains(item.RequestType));
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(item => item.Status == status.Trim());

        var requests = await query.OrderByDescending(item => item.RequestedAtUtc)
            .Take(300)
            .ToListAsync(cancellationToken);
        return await ToOrderApprovalRowsAsync(requests, cancellationToken);
    }

    public async Task<OrderApprovalDetail?> GetOrderApprovalDetailAsync(
        Guid requestId,
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        var request = await db.BranchOperationalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId && item.BranchId == branchId, cancellationToken);
        if (request is null)
            return null;

        var rows = await ToOrderApprovalRowsAsync([request], cancellationToken);
        return new OrderApprovalDetail(rows[0], await EventRowsAsync(requestId, cancellationToken));
    }

    /// <summary>
    /// Company-wide operational request queue for the Tenant Owner/Manager. An optional branch
    /// filter is applied on the server; the caller cannot widen it beyond the tenant database.
    /// </summary>
    public async Task<IReadOnlyList<OperationalRequestRow>> GetCompanyAsync(
        Guid? branchId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var query = db.BranchOperationalRequests.AsNoTracking().AsQueryable();
        if (branchId is Guid selectedBranch)
            query = query.Where(item => item.BranchId == selectedBranch);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(item => item.Status == status.Trim());

        var rows = await query.OrderByDescending(item => item.RequestedAtUtc)
            .Take(500)
            .ToListAsync(cancellationToken);
        return await ToRowsAsync(rows, cancellationToken);
    }

    public async Task<OperationalRequestDetail?> GetAnyDetailAsync(
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var request = await db.BranchOperationalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null)
            return null;

        return await GetDetailAsync(requestId, request.BranchId, cancellationToken);
    }

    /// <summary>Order approvals across every branch, optionally narrowed to one branch.</summary>
    public async Task<IReadOnlyList<OrderApprovalRow>> GetCompanyOrderApprovalsAsync(
        Guid? branchId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var types = new[]
        {
            BranchOperationalRequest.PurchaseOrderApprovalType,
            BranchOperationalRequest.MaterialOrderApprovalType
        };
        var query = db.BranchOperationalRequests.AsNoTracking()
            .Where(item => types.Contains(item.RequestType));
        if (branchId is Guid selectedBranch)
            query = query.Where(item => item.BranchId == selectedBranch);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(item => item.Status == status.Trim());

        var requests = await query.OrderByDescending(item => item.RequestedAtUtc)
            .Take(500)
            .ToListAsync(cancellationToken);
        return await ToOrderApprovalRowsAsync(requests, cancellationToken);
    }

    public async Task<OrderApprovalDetail?> GetAnyOrderApprovalDetailAsync(
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var request = await db.BranchOperationalRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null)
            return null;

        return await GetOrderApprovalDetailAsync(requestId, request.BranchId, cancellationToken);
    }

    /// <summary>The branch a request belongs to, so a company-wide decision can name it.</summary>
    public Task<Guid?> FindBranchIdAsync(
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        db.BranchOperationalRequests.AsNoTracking()
            .Where(item => item.Id == requestId)
            .Select(item => (Guid?)item.BranchId)
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<List<OperationalRequestRow>> ToRowsAsync(
        IReadOnlyList<BranchOperationalRequest> requests,
        CancellationToken cancellationToken)
    {
        var actorIds = requests.Select(item => item.RequestedByUserId)
            .Concat(requests.Where(item => item.DecidedByUserId.HasValue)
                .Select(item => item.DecidedByUserId!.Value))
            .Distinct().ToArray();
        var names = await StaffNamesAsync(actorIds, cancellationToken);

        return requests.Select(item => new OperationalRequestRow(
            item.Id,
            item.Number,
            item.BranchId,
            item.RequestType,
            item.Status,
            item.Reason,
            item.Details,
            item.ProductId,
            null,
            item.Quantity,
            item.DestinationBranchId,
            null,
            item.RelatedRecordId,
            item.RelatedRecordLabel,
            item.RequestedByUserId,
            names.GetValueOrDefault(item.RequestedByUserId, "Staff account"),
            item.RequestedAtUtc,
            item.DecidedByUserId,
            item.DecidedByUserId is Guid decidedById ? names.GetValueOrDefault(decidedById) : null,
            item.DecidedAtUtc,
            item.DecisionNote,
            item.ResultRecordId)).ToList();
    }

    private async Task<List<OrderApprovalRow>> ToOrderApprovalRowsAsync(
        IReadOnlyList<BranchOperationalRequest> requests,
        CancellationToken cancellationToken)
    {
        if (requests.Count == 0)
            return [];

        var productOrderIds = requests
            .Where(item => item.RequestType == BranchOperationalRequest.PurchaseOrderApprovalType &&
                item.RelatedRecordId.HasValue)
            .Select(item => item.RelatedRecordId!.Value).Distinct().ToArray();
        var materialOrderIds = requests
            .Where(item => item.RequestType == BranchOperationalRequest.MaterialOrderApprovalType &&
                item.RelatedRecordId.HasValue)
            .Select(item => item.RelatedRecordId!.Value).Distinct().ToArray();

        var productOrders = productOrderIds.Length == 0
            ? new Dictionary<Guid, PurchaseOrder>()
            : await db.PurchaseOrders.AsNoTracking()
                .Where(order => productOrderIds.Contains(order.Id))
                .ToDictionaryAsync(order => order.Id, cancellationToken);
        var materialOrders = materialOrderIds.Length == 0
            ? new Dictionary<Guid, MaterialPurchaseOrder>()
            : await db.MaterialPurchaseOrders.AsNoTracking()
                .Where(order => materialOrderIds.Contains(order.Id))
                .ToDictionaryAsync(order => order.Id, cancellationToken);

        var productLines = productOrderIds.Length == 0
            ? []
            : await (from line in db.PurchaseOrderLines.AsNoTracking()
                     join product in db.Products.AsNoTracking() on line.ProductId equals product.Id
                     where productOrderIds.Contains(line.PurchaseOrderId)
                     select new
                     {
                         line.PurchaseOrderId,
                         Row = new OrderApprovalLineRow(line.Id, product.Sku, product.Name, "unit",
                             line.QuantityOrdered, line.QuantityReceived, line.UnitCost)
                     }).ToListAsync(cancellationToken);
        var materialLines = materialOrderIds.Length == 0
            ? []
            : await (from line in db.MaterialPurchaseOrderLines.AsNoTracking()
                     join material in db.InventoryMaterials.AsNoTracking() on line.MaterialId equals material.Id
                     where materialOrderIds.Contains(line.PurchaseOrderId)
                     select new
                     {
                         line.PurchaseOrderId,
                         Row = new OrderApprovalLineRow(line.Id, material.Sku, material.Name,
                             material.UnitOfMeasure, line.QuantityOrdered, line.QuantityReceived, line.UnitCost)
                     }).ToListAsync(cancellationToken);

        var supplierNames = await db.Suppliers.AsNoTracking()
            .ToDictionaryAsync(supplier => supplier.Id, supplier => supplier.Name, cancellationToken);
        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);

        var actorIds = requests.Select(item => item.RequestedByUserId)
            .Concat(requests.Where(item => item.DecidedByUserId.HasValue)
                .Select(item => item.DecidedByUserId!.Value))
            .Distinct().ToArray();
        var names = await StaffNamesAsync(actorIds, cancellationToken);

        return requests.Select(item =>
        {
            var isProduct = item.RequestType == BranchOperationalRequest.PurchaseOrderApprovalType;
            var orderId = item.RelatedRecordId ?? Guid.Empty;
            var orderNumber = "Order removed";
            var supplierId = Guid.Empty;
            IReadOnlyList<OrderApprovalLineRow> lines = [];

            if (isProduct && productOrders.TryGetValue(orderId, out var productOrder))
            {
                orderNumber = productOrder.Number;
                supplierId = productOrder.SupplierId;
                lines = productLines.Where(entry => entry.PurchaseOrderId == orderId)
                    .Select(entry => entry.Row).ToList();
            }
            else if (!isProduct && materialOrders.TryGetValue(orderId, out var materialOrder))
            {
                orderNumber = materialOrder.Number;
                supplierId = materialOrder.SupplierId;
                lines = materialLines.Where(entry => entry.PurchaseOrderId == orderId)
                    .Select(entry => entry.Row).ToList();
            }

            return new OrderApprovalRow(
                item.Id,
                item.Number,
                item.BranchId,
                branchNames.GetValueOrDefault(item.BranchId, "Branch"),
                item.RequestType,
                item.Status,
                orderId,
                orderNumber,
                supplierNames.GetValueOrDefault(supplierId, "(supplier removed)"),
                names.GetValueOrDefault(item.RequestedByUserId, "Staff account"),
                item.RequestedAtUtc,
                item.Reason,
                item.DecidedByUserId is Guid decidedById ? names.GetValueOrDefault(decidedById) : null,
                item.DecidedAtUtc,
                item.DecisionNote,
                lines.Sum(line => line.LineTotal),
                lines);
        }).ToList();
    }

    private async Task<IReadOnlyList<OperationalRequestEventRow>> EventRowsAsync(
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var events = await db.BranchOperationalRequestEvents.AsNoTracking()
            .Where(item => item.RequestId == requestId)
            .OrderBy(item => item.OccurredAtUtc)
            .ToListAsync(cancellationToken);
        var names = await StaffNamesAsync(
            events.Select(item => item.ActorUserId).Distinct().ToArray(), cancellationToken);

        return events.Select(item => new OperationalRequestEventRow(
            item.EventType,
            names.GetValueOrDefault(item.ActorUserId, "Staff account"),
            item.OccurredAtUtc,
            item.Note)).ToList();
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

    private static string NormalizeType(string? requestType)
    {
        var allowed = RequestTypes.FirstOrDefault(item =>
            string.Equals(item.Value, requestType?.Trim(), StringComparison.OrdinalIgnoreCase));
        return allowed?.Value
            ?? throw new ArgumentException("Choose a product order or material order approval.");
    }
}
