using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>
/// Client for the company-wide parts of the Tenant Owner/Manager workspace: approvals,
/// business performance, CRM insights, promotions and retention actions. Every endpoint derives
/// company scope from the signed-in token.
/// </summary>
public sealed class OwnerWorkspaceApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    // ---- Approvals ----

    public async Task<CompanyApprovalCountsDto> GetApprovalSummaryAsync(
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/company/approvals/summary";
        if (branchId is Guid selected)
            url += $"?branchId={selected}";
        return await ReadAsync<CompanyApprovalCountsDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? new CompanyApprovalCountsDto(0, 0);
    }

    public async Task<List<OrderApprovalDto>> GetOperationalApprovalsAsync(
        Guid? branchId = null,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<OrderApprovalDto>>(
            await Http.GetAsync(Query("api/company/approvals/operational", branchId, status),
                cancellationToken),
            cancellationToken) ?? [];
    }

    public async Task<OrderApprovalDetailDto> GetOperationalApprovalAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<OrderApprovalDetailDto>(
            await Http.GetAsync($"api/company/approvals/operational/{id}", cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty request.");
    }

    public async Task DecideOperationalAsync(
        Guid id,
        bool approve,
        string note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        await EnsureSuccessAsync(
            await Http.PostAsJsonAsync(
                $"api/company/approvals/operational/{id}/decision",
                new DecisionDto(approve, note),
                cancellationToken),
            cancellationToken);
    }

    public async Task<List<SaleApprovalDto>> GetSaleChangesAsync(
        Guid? branchId = null,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<SaleApprovalDto>>(
            await Http.GetAsync(Query("api/company/approvals/sale-changes", branchId, status),
                cancellationToken),
            cancellationToken) ?? [];
    }

    public async Task<SaleApprovalDetailDto> GetSaleChangeAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<SaleApprovalDetailDto>(
            await Http.GetAsync($"api/company/approvals/sale-changes/{id}", cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty request.");
    }

    public async Task DecideSaleChangeAsync(
        Guid id,
        bool approve,
        string note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        await EnsureSuccessAsync(
            await Http.PostAsJsonAsync(
                $"api/company/approvals/sale-changes/{id}/decision",
                new DecisionDto(approve, note),
                cancellationToken),
            cancellationToken);
    }

    // ---- Company overview ----

    public async Task<CompanyOverviewDto> GetOverviewAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        string? metric,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/company/overview" +
            $"?fromUtc={Uri.EscapeDataString(fromUtc.ToUniversalTime().ToString("O"))}" +
            $"&toUtcExclusive={Uri.EscapeDataString(toUtcExclusive.ToUniversalTime().ToString("O"))}";
        if (!string.IsNullOrWhiteSpace(metric))
            url += $"&metric={Uri.EscapeDataString(metric)}";
        return await ReadAsync<CompanyOverviewDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty company overview.");
    }

    // ---- Business performance ----

    public async Task<CompanyPerformanceDto> GetPerformanceAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/company/performance" +
            $"?fromUtc={Uri.EscapeDataString(fromUtc.ToUniversalTime().ToString("O"))}" +
            $"&toUtcExclusive={Uri.EscapeDataString(toUtcExclusive.ToUniversalTime().ToString("O"))}";
        if (branchId is Guid selected)
            url += $"&branchId={selected}";
        return await ReadAsync<CompanyPerformanceDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty performance report.");
    }

    // ---- CRM insights ----

    public async Task<CrmInsightsDto> GetCrmInsightsAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/company/crm-insights" +
            $"?fromUtc={Uri.EscapeDataString(fromUtc.ToUniversalTime().ToString("O"))}" +
            $"&toUtcExclusive={Uri.EscapeDataString(toUtcExclusive.ToUniversalTime().ToString("O"))}";
        if (branchId is Guid selected)
            url += $"&branchId={selected}";
        return await ReadAsync<CrmInsightsDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty CRM report.");
    }

    // ---- Promotions ----

    public async Task<List<PromotionDto>> GetPromotionsAsync(
        bool includeInactive = true,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = $"api/company/promotions?includeInactive={includeInactive.ToString().ToLowerInvariant()}";
        if (branchId is Guid selected)
            url += $"&branchId={selected}";
        return await ReadAsync<List<PromotionDto>>(
            await Http.GetAsync(url, cancellationToken), cancellationToken) ?? [];
    }

    public async Task<List<PromotionProductDto>> GetPromotionCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<PromotionProductDto>>(
            await Http.GetAsync("api/company/promotions/catalog", cancellationToken),
            cancellationToken) ?? [];
    }

    public async Task<PromotionDto> CreatePromotionAsync(
        SavePromotionDto request,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PromotionDto>(
            await Http.PostAsJsonAsync("api/company/promotions", request, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty promotion.");
    }

    public async Task<PromotionDto> UpdatePromotionAsync(
        Guid id,
        SavePromotionDto request,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PromotionDto>(
            await Http.PutAsJsonAsync($"api/company/promotions/{id}", request, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty promotion.");
    }

    public async Task<PromotionDto> SetPromotionStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PromotionDto>(
            await Http.PatchAsJsonAsync(
                $"api/company/promotions/{id}/status",
                new SetPromotionStatusDto(isActive),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty promotion.");
    }

    // ---- Retention actions ----

    public async Task<List<RetentionActionDto>> GetRetentionActionsAsync(
        string? status = null,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/company/retention-actions";
        var parameters = new List<string>();
        if (!string.IsNullOrWhiteSpace(status))
            parameters.Add($"status={Uri.EscapeDataString(status)}");
        if (branchId is Guid selected)
            parameters.Add($"branchId={selected}");
        if (parameters.Count > 0)
            url += "?" + string.Join("&", parameters);

        return await ReadAsync<List<RetentionActionDto>>(
            await Http.GetAsync(url, cancellationToken), cancellationToken) ?? [];
    }

    public async Task<RetentionActionDetailDto> GetRetentionActionAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<RetentionActionDetailDto>(
            await Http.GetAsync($"api/company/retention-actions/{id}", cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty retention action.");
    }

    public async Task<List<RetentionCustomerDto>> GetRetentionCustomersAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<RetentionCustomerDto>>(
            await Http.GetAsync("api/company/retention-actions/customers", cancellationToken),
            cancellationToken) ?? [];
    }

    public async Task<RetentionActionDto> CreateRetentionActionAsync(
        SaveRetentionActionDto request,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<RetentionActionDto>(
            await Http.PostAsJsonAsync("api/company/retention-actions", request, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty retention action.");
    }

    public async Task<RetentionActionDto> UpdateRetentionActionAsync(
        Guid id,
        SaveRetentionActionDto request,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<RetentionActionDto>(
            await Http.PutAsJsonAsync($"api/company/retention-actions/{id}", request, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty retention action.");
    }

    public async Task<RetentionActionDto> ChangeRetentionStatusAsync(
        Guid id,
        string status,
        string? note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<RetentionActionDto>(
            await Http.PostAsJsonAsync(
                $"api/company/retention-actions/{id}/status",
                new ChangeRetentionStatusDto(status, note),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty retention action.");
    }

    public async Task<RetentionActionDto> RecordRetentionOutcomeAsync(
        Guid id,
        string notes,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<RetentionActionDto>(
            await Http.PostAsJsonAsync(
                $"api/company/retention-actions/{id}/outcome",
                new RecordRetentionOutcomeDto(notes),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty retention action.");
    }

    private static string Query(string path, Guid? branchId, string? status)
    {
        var parameters = new List<string>();
        if (branchId is Guid selected)
            parameters.Add($"branchId={selected}");
        if (!string.IsNullOrWhiteSpace(status))
            parameters.Add($"status={Uri.EscapeDataString(status)}");
        return parameters.Count == 0 ? path : path + "?" + string.Join("&", parameters);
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

public sealed record CompanyApprovalCountsDto(int PendingOperational, int PendingSaleChanges);

public sealed record CompanyOverviewRowDto(
    Guid BranchId,
    string Branch,
    string Reference,
    string SaleNumber,
    string OrderNumber,
    string Supplier,
    string Action,
    string Requester,
    string Reason,
    string Status,
    DateTime? OccurredAtUtc,
    decimal? Gross,
    decimal? Discount,
    decimal? Refund,
    decimal? Net,
    decimal? Amount,
    int? Quantity);

public sealed record CompanyOverviewDto(
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    string? Metric,
    decimal NetSales,
    int CompletedSales,
    int PendingOrderApprovals,
    int PendingSaleChanges,
    IReadOnlyList<CompanyOverviewRowDto> Details);

public sealed record OperationalRequestEventDto(
    string EventType,
    string Actor,
    DateTime OccurredAtUtc,
    string? Note);

public sealed record OrderApprovalDetailDto(
    OrderApprovalDto Request,
    IReadOnlyList<OperationalRequestEventDto> Events);

public sealed record CompanyPerformanceBranchDto(
    Guid BranchId,
    string BranchCode,
    string BranchName,
    int SaleCount,
    int UnitsSold,
    decimal GrossSales,
    decimal Discounts,
    int VoidCount,
    decimal VoidValue,
    int RefundCount,
    decimal RefundAmount,
    decimal NetSales,
    decimal AverageSale);

public sealed record CompanyPerformanceDto(
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    Guid? BranchId,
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
    IReadOnlyList<CompanyPerformanceBranchDto> Branches,
    IReadOnlyList<BranchManagerDetailRowDto> Details);

public sealed record CrmKpiDto(string Key, string Label, string Value, string Description);

public sealed record CrmSeriesPointDto(
    string Label,
    decimal Primary,
    decimal Secondary,
    string Group = "",
    string Annotation = "");

public sealed record CrmChartDto(
    string Key,
    string Title,
    string Subtitle,
    string PrimaryLabel,
    string SecondaryLabel,
    IReadOnlyList<CrmSeriesPointDto> Points,
    string Kind = "bars",
    string ValueFormat = "count");

public sealed record CrmInsightDetailDto(
    string Metric,
    string Reference,
    string Label,
    string Status,
    DateTime? OccurredAtUtc,
    decimal? Amount,
    int? Quantity,
    string Detail);

public sealed record CrmInsightsDto(
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    Guid? BranchId,
    IReadOnlyList<CrmKpiDto> Kpis,
    IReadOnlyList<CrmChartDto> Charts,
    IReadOnlyList<CrmInsightDetailDto> Details);

public sealed record PromotionDto(
    Guid Id,
    string Name,
    string Description,
    string Scope,
    Guid? BranchId,
    string? BranchName,
    Guid? ProductId,
    string? ProductLabel,
    string DiscountType,
    decimal DiscountValue,
    string Eligibility,
    DateTime EffectiveFromUtc,
    DateTime EffectiveToUtc,
    bool IsActive,
    string Status,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record PromotionProductDto(
    Guid Id,
    string Sku,
    string Name,
    decimal UnitPrice,
    bool IsActive);

public sealed record SavePromotionDto(
    string Name,
    string Description,
    string Scope,
    Guid? BranchId,
    Guid? ProductId,
    string DiscountType,
    decimal DiscountValue,
    string Eligibility,
    DateTime EffectiveFromUtc,
    DateTime EffectiveToUtc,
    bool IsActive);

public sealed record SetPromotionStatusDto(bool IsActive);

public sealed record RetentionActionDto(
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

public sealed record RetentionActionEventDto(
    string EventType,
    string? FromStatus,
    string? ToStatus,
    string Actor,
    DateTime OccurredAtUtc,
    string? Note);

public sealed record RetentionActionDetailDto(
    RetentionActionDto Action,
    IReadOnlyList<RetentionActionEventDto> Events);

public sealed record RetentionCustomerDto(Guid Id, string Name, string? Email, string? Phone);

public sealed record SaveRetentionActionDto(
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

public sealed record ChangeRetentionStatusDto(string Status, string? Note);

public sealed record RecordRetentionOutcomeDto(string Notes);
