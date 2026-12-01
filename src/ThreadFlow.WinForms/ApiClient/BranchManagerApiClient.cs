using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>Client for the Branch Manager workspace. The API derives the branch from the token.</summary>
public sealed class BranchManagerApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    public async Task<BranchManagerContextDto> GetContextAsync(CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<BranchManagerContextDto>(
            await Http.GetAsync("api/branch-manager/context", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty branch context.");
    }

    public async Task<BranchManagerOverviewDto> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<BranchManagerOverviewDto>(
            await Http.GetAsync("api/branch-manager/overview", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty overview.");
    }

    public async Task<List<BranchManagerDetailRowDto>> GetOverviewDetailsAsync(
        string metric,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<BranchManagerDetailRowDto>>(
            await Http.GetAsync(
                $"api/branch-manager/overview-details?metric={Uri.EscapeDataString(metric)}",
                cancellationToken),
            cancellationToken) ?? [];
    }

    public async Task DecideRequestAsync(
        Guid id,
        bool approve,
        string note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        await EnsureSuccessAsync(
            await Http.PostAsJsonAsync(
                $"api/branch-manager/requests/{id}/decision",
                new DecisionDto(approve, note),
                cancellationToken),
            cancellationToken);
    }

    public async Task<List<OrderApprovalDto>> GetOrderApprovalsAsync(
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/branch-manager/order-approvals";
        if (!string.IsNullOrWhiteSpace(status))
            url += $"?status={Uri.EscapeDataString(status)}";
        return await ReadAsync<List<OrderApprovalDto>>(
            await Http.GetAsync(url, cancellationToken), cancellationToken) ?? [];
    }

    public async Task<List<SaleApprovalTypeDto>> GetApprovalTypesAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<SaleApprovalTypeDto>>(
            await Http.GetAsync("api/branch-manager/approval-types", cancellationToken), cancellationToken) ?? [];
    }

    public async Task<List<SaleApprovalDto>> GetSaleApprovalsAsync(
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/branch-manager/sale-approvals";
        if (!string.IsNullOrWhiteSpace(status))
            url += $"?status={Uri.EscapeDataString(status)}";
        return await ReadAsync<List<SaleApprovalDto>>(
            await Http.GetAsync(url, cancellationToken), cancellationToken) ?? [];
    }

    public async Task<SaleApprovalDetailDto> GetSaleApprovalAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<SaleApprovalDetailDto>(
            await Http.GetAsync($"api/branch-manager/sale-approvals/{id}", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty request.");
    }

    public async Task DecideSaleApprovalAsync(
        Guid id,
        bool approve,
        string note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        await EnsureSuccessAsync(
            await Http.PostAsJsonAsync(
                $"api/branch-manager/sale-approvals/{id}/decision",
                new DecisionDto(approve, note),
                cancellationToken),
            cancellationToken);
    }

    public async Task<BranchPerformanceDto> GetPerformanceAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url =
            "api/branch-manager/performance?" +
            $"fromUtc={Uri.EscapeDataString(fromUtc.ToUniversalTime().ToString("O"))}&" +
            $"toUtcExclusive={Uri.EscapeDataString(toUtcExclusive.ToUniversalTime().ToString("O"))}";
        return await ReadAsync<BranchPerformanceDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty performance report.");
    }

    private static async Task<T?> ReadAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken);
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException(
            ApiErrorText.Extract(body, (int)response.StatusCode), null, response.StatusCode);
    }
}

/// <summary>Company-level branch manager setup used by the Tenant Owner/Manager workspace.</summary>
public sealed class BranchManagerSetupApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    public async Task<BranchManagerPreflightDto> GetPreflightAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var response = await Http.GetAsync("api/tenant/branch-managers/preflight", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                ApiErrorText.Extract(body, (int)response.StatusCode), null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<BranchManagerPreflightDto>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty preflight report.");
    }

    public async Task AssignAsync(
        Guid branchId,
        Guid managerUserId,
        string? note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var response = await Http.PutAsJsonAsync(
            $"api/tenant/branch-managers/{branchId}",
            new AssignBranchManagerDto(managerUserId, note),
            cancellationToken);
        if (response.IsSuccessStatusCode)
            return;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException(
            ApiErrorText.Extract(body, (int)response.StatusCode), null, response.StatusCode);
    }
}

public sealed record BranchManagerContextDto(
    Guid BranchId,
    string BranchCode,
    string BranchName,
    string TenantCode,
    int PendingOrderApprovals,
    int PendingSaleApprovals);

public sealed record BranchManagerOverviewDto(
    Guid BranchId,
    string BranchName,
    int TodaySaleCount,
    decimal TodaySales,
    int MonthSaleCount,
    decimal MonthSales,
    int PendingOrderApprovals,
    int PendingSaleApprovals,
    int LowStockProducts,
    int OpenShifts);

public sealed record BranchManagerDetailRowDto(
    string Metric,
    string Reference,
    string Label,
    string Status,
    DateTime? OccurredAtUtc,
    decimal? Amount,
    decimal? SecondaryAmount,
    decimal? Quantity,
    decimal? ReorderLevel,
    string Detail,
    Guid? BranchId = null);

public sealed record OrderApprovalLineDto(
    Guid LineId,
    string Sku,
    string ItemName,
    string UnitOfMeasure,
    decimal Quantity,
    decimal QuantityReceived,
    decimal UnitCost,
    decimal LineTotal);

public sealed record OrderApprovalDto(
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
    IReadOnlyList<OrderApprovalLineDto> Lines);

public sealed record SaleApprovalTypeDto(string Value, string Label, string Description);

public sealed record SaleApprovalDto(
    Guid Id,
    string Number,
    Guid SaleId,
    string SaleNumber,
    decimal SaleTotal,
    string SaleStatus,
    Guid BranchId,
    string RequestType,
    string Status,
    Guid? SaleLineId,
    string? SaleLineLabel,
    int Quantity,
    decimal RequestedAmount,
    string Reason,
    Guid RequestedByUserId,
    string RequestedBy,
    DateTime RequestedAtUtc,
    Guid? DecidedByUserId,
    string? DecidedBy,
    DateTime? DecidedAtUtc,
    string? DecisionNote,
    Guid? ResultSaleReturnId,
    DateTime? AppliedAtUtc);

public sealed record SaleApprovalEventDto(string EventType, string Actor, DateTime OccurredAtUtc, string? Note);

public sealed record SaleApprovalDetailDto(SaleApprovalDto Request, IReadOnlyList<SaleApprovalEventDto> Events);

public sealed record BranchPerformanceDayDto(
    DateTime DateUtc,
    int SaleCount,
    int UnitsSold,
    decimal GrossSales,
    decimal Discounts,
    decimal Refunds);

public sealed record BranchPerformanceDto(
    Guid BranchId,
    string BranchCode,
    string BranchName,
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    int SaleCount,
    int UnitsSold,
    decimal GrossSales,
    decimal Discounts,
    int VoidCount,
    decimal VoidValue,
    int RefundCount,
    decimal RefundAmount,
    decimal NetSales,
    decimal AverageSale,
    IReadOnlyList<BranchPerformanceDayDto> Daily,
    IReadOnlyList<BranchManagerDetailRowDto> Details);

public sealed record BranchManagerPreflightDto(
    IReadOnlyList<BranchManagerRowDto> Branches,
    IReadOnlyList<BranchManagerCandidateDto> Candidates,
    int BranchesWithoutManager);

public sealed record BranchManagerRowDto(
    Guid BranchId,
    string Code,
    string Name,
    bool IsActive,
    Guid? ManagerUserId,
    string? ManagerEmail,
    DateTime? AssignedAtUtc);

public sealed record BranchManagerCandidateDto(
    Guid UserId,
    string Email,
    Guid? BranchId,
    bool HasOpenAssignment);

public sealed record AssignBranchManagerDto(Guid ManagerUserId, string? Note);

public sealed record DecisionDto(bool Approve, string? Note);

/// <summary>Pulls the API's { "error": "..." } body out for a readable dialog message.</summary>
internal static class ApiErrorText
{
    public static string Extract(string body, int statusCode)
    {
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty("error", out var error) &&
                    error.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    return error.GetString() ?? body;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // Fall through to the raw body.
            }
        }

        return $"The API returned {statusCode}: {body}";
    }
}
