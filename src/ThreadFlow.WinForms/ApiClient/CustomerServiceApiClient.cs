using System.Net.Http.Json;
using System.Text.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>Customer profiles, loyalty balances and rewards for the customer service workspace.</summary>
internal sealed class CustomerServiceApiClient
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5086/") };

    public async Task<string> GetBranchNameAsync(CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var response = await Http.GetFromJsonAsync<CustomerServiceBranchDto>(
            "api/customer-service/branch", cancellationToken);
        return response?.Name ?? "Assigned branch";
    }

    public async Task<List<CustomerProfileSummaryDto>> GetCustomersAsync(
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/customer-service/customers";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"?search={Uri.EscapeDataString(search.Trim())}";

        return await Http.GetFromJsonAsync<List<CustomerProfileSummaryDto>>(url, cancellationToken) ?? [];
    }

    public async Task<CustomerProfileDetailDto> GetCustomerAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<CustomerProfileDetailDto>(
            $"api/customer-service/customers/{id}", cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty response.");
    }

    public Task<CustomerProfileSummaryDto> CreateCustomerAsync(
        CustomerProfileInput request,
        CancellationToken cancellationToken = default) =>
        SendAsync<CustomerProfileSummaryDto>(
            () => Http.PostAsJsonAsync("api/customer-service/customers", request, cancellationToken),
            cancellationToken);

    public Task<CustomerProfileSummaryDto> UpdateCustomerAsync(
        Guid id,
        CustomerProfileInput request,
        CancellationToken cancellationToken = default) =>
        SendAsync<CustomerProfileSummaryDto>(
            () => Http.PutAsJsonAsync($"api/customer-service/customers/{id}", request, cancellationToken),
            cancellationToken);

    public Task<LoyaltySummaryDto> GetLoyaltyAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        SendAsync<LoyaltySummaryDto>(
            () => Http.GetAsync($"api/customer-service/loyalty/{customerId}", cancellationToken),
            cancellationToken);

    public Task<LoyaltySummaryDto> AdjustPointsAsync(
        Guid customerId,
        int points,
        string reason,
        CancellationToken cancellationToken = default) =>
        SendAsync<LoyaltySummaryDto>(
            () => Http.PostAsJsonAsync(
                $"api/customer-service/loyalty/{customerId}/adjust",
                new AdjustPointsRequest(points, reason),
                cancellationToken),
            cancellationToken);

    public Task<LoyaltySummaryDto> RedeemRewardAsync(
        Guid customerId,
        Guid rewardId,
        CancellationToken cancellationToken = default) =>
        SendAsync<LoyaltySummaryDto>(
            () => Http.PostAsJsonAsync(
                $"api/customer-service/loyalty/{customerId}/redeem",
                new RedeemRewardRequest(rewardId),
                cancellationToken),
            cancellationToken);

    public Task<AwardFromSalesDto> AwardFromSalesAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        SendAsync<AwardFromSalesDto>(
            () => Http.PostAsync(
                $"api/customer-service/loyalty/{customerId}/award-sales",
                null,
                cancellationToken),
            cancellationToken);

    public Task<List<LoyaltyRewardDto>> GetRewardsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<LoyaltyRewardDto>>(
            () => Http.GetAsync("api/customer-service/loyalty/rewards", cancellationToken),
            cancellationToken);

    public Task<LoyaltyRewardDto> CreateRewardAsync(
        SaveLoyaltyRewardRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync<LoyaltyRewardDto>(
            () => Http.PostAsJsonAsync("api/customer-service/loyalty/rewards", request, cancellationToken),
            cancellationToken);

    public Task<LoyaltyRewardDto> UpdateRewardAsync(
        Guid id,
        SaveLoyaltyRewardRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync<LoyaltyRewardDto>(
            () => Http.PutAsJsonAsync($"api/customer-service/loyalty/rewards/{id}", request, cancellationToken),
            cancellationToken);

    public Task<LoyaltyPolicyDto> GetPolicyAsync(CancellationToken cancellationToken = default) =>
        SendAsync<LoyaltyPolicyDto>(
            () => Http.GetAsync("api/customer-service/loyalty/policy", cancellationToken),
            cancellationToken);

    public Task<LoyaltyPolicyDto> SavePolicyAsync(
        SaveLoyaltyPolicyRequest request,
        CancellationToken cancellationToken = default) =>
        SendAsync<LoyaltyPolicyDto>(
            () => Http.PutAsJsonAsync("api/customer-service/loyalty/policy", request, cancellationToken),
            cancellationToken);

    private static async Task<T> SendAsync<T>(
        Func<Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken)
    {
        ApiSession.ApplyAuthorization(Http);
        using var response = await send();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(await ReadErrorAsync(response, cancellationToken));

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty response.");
    }

    internal static async Task<string> ReadErrorAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.String)
            {
                return error.GetString() ?? $"The request failed ({(int)response.StatusCode}).";
            }
        }
        catch (JsonException)
        {
            // Fall through to the status-based message below.
        }

        return response.StatusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized =>
                "Your session has ended. Sign in again to continue.",
            System.Net.HttpStatusCode.Forbidden =>
                "You do not have access to that request.",
            System.Net.HttpStatusCode.Conflict =>
                $"The request could not be completed ({(int)response.StatusCode}).",
            _ => $"The request failed ({(int)response.StatusCode}). {body}".Trim()
        };
    }
}

internal sealed record CustomerProfileSummaryDto(
    Guid Id,
    string Name,
    string? Email,
    string? Phone,
    int PointsBalance,
    int InteractionCount,
    int OpenInteractionCount,
    DateTime CreatedAtUtc,
    DateTime? LastInteractionAtUtc);

internal sealed record CustomerServiceBranchDto(string Name);

internal sealed record CustomerProfileDetailDto(
    CustomerProfileSummaryDto Profile,
    List<CustomerInteractionDto> Interactions);

internal sealed record CustomerProfileInput(string Name, string? Email, string? Phone);

internal sealed record LoyaltyTransactionDto(
    Guid Id,
    string Type,
    int Points,
    int BalanceAfter,
    string Source,
    string Reference,
    string? Reason,
    DateTime OccurredAtUtc,
    string? PerformedBy);

internal sealed record LoyaltyRewardDto(
    Guid Id,
    string Name,
    string? Description,
    int PointsCost,
    decimal DiscountAmount,
    bool IsActive,
    DateTime UpdatedAtUtc);

internal sealed record LoyaltyPolicyDto(
    bool EarningEnabled,
    decimal PointsPerCurrencyUnit,
    decimal MinimumSaleAmount,
    DateTime? UpdatedAtUtc,
    string? UpdatedBy);

internal sealed record LoyaltySummaryDto(
    Guid CustomerId,
    string CustomerName,
    int Balance,
    LoyaltyPolicyDto Policy,
    List<LoyaltyTransactionDto> Transactions,
    List<LoyaltyRewardDto> Rewards);

internal sealed record AwardFromSalesDto(int AwardedPoints, int SalesCount, int Balance);
internal sealed record AdjustPointsRequest(int Points, string Reason);
internal sealed record RedeemRewardRequest(Guid RewardId);
internal sealed record SaveLoyaltyRewardRequest(
    string Name,
    string? Description,
    int PointsCost,
    decimal DiscountAmount,
    bool IsActive);
internal sealed record SaveLoyaltyPolicyRequest(
    bool EarningEnabled,
    decimal PointsPerCurrencyUnit,
    decimal MinimumSaleAmount);
