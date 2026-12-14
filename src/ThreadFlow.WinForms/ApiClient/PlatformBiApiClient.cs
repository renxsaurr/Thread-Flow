using System.Globalization;
using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>Reads the read-only Platform BI overview (master database metadata only).</summary>
public sealed class PlatformBiApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    public async Task<PlatformBiDto> GetAsync(
        DateTime fromUtc,
        DateTime toUtc,
        string? plan,
        string? status,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var query = $"api/platform/bi?fromUtc={Uri.EscapeDataString(fromUtc.ToString("o", CultureInfo.InvariantCulture))}" +
                    $"&toUtc={Uri.EscapeDataString(toUtc.ToString("o", CultureInfo.InvariantCulture))}";
        if (!string.IsNullOrWhiteSpace(plan))
            query += $"&plan={Uri.EscapeDataString(plan)}";
        if (!string.IsNullOrWhiteSpace(status))
            query += $"&status={Uri.EscapeDataString(status)}";

        using var response = await Http.GetAsync(query, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                ApiErrorText.Extract(body, (int)response.StatusCode), null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<PlatformBiDto>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty response.");
    }
}

public sealed record PlatformBiStatusCountDto(string Status, int Count);

public sealed record PlatformBiSummaryDto(
    int TotalTenants,
    int ActiveTenants,
    int PendingApplications,
    int ProvisioningApplications,
    int ActiveSubscriptions,
    int ProvisioningSubscriptions,
    List<PlatformBiStatusCountDto> ApplicationStatuses,
    List<PlatformBiStatusCountDto> SubscriptionStatuses);

public sealed record PlatformBiApplicationPointDto(
    DateTime SubmittedAtUtc,
    DateTime? ReviewedAtUtc,
    string RequestedPlan,
    string CurrentStatus);

public sealed record PlatformBiSubscriptionGroupDto(string PlanCode, string Status, int Count);

public sealed record PlatformBiTenantDto(
    string CompanyName,
    string TenantCode,
    string Plan,
    string Status,
    string? SubscriptionPlan,
    string? SubscriptionStatus,
    DateTime? ApplicationSubmittedAtUtc,
    DateTime CreatedAtUtc,
    DateTime? ActivatedAtUtc);

public sealed record PlatformBiActivityDto(
    DateTime OccurredAtUtc,
    string Tenant,
    string Action,
    string EntityType,
    string Summary);

public sealed record PlatformBiDto(
    DateTime GeneratedAtUtc,
    DateTime FromUtc,
    DateTime ToUtc,
    PlatformBiSummaryDto Summary,
    List<PlatformBiApplicationPointDto> Applications,
    List<PlatformBiSubscriptionGroupDto> Subscriptions,
    int TenantsWithoutSubscription,
    List<PlatformBiTenantDto> Tenants,
    List<PlatformBiActivityDto> Activity,
    int ActivityInRange,
    List<string> Plans,
    List<string> TenantStatusOptions);
