using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

public sealed class CustomerInteractionsApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    public Task<List<CustomerInteractionDto>> GetAllAsync(
        CancellationToken cancellationToken = default) =>
        GetAsync(null, null, cancellationToken);

    public async Task<List<CustomerInteractionDto>> GetAsync(
        string? search,
        string? status,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search))
            query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(status))
            query.Add($"status={Uri.EscapeDataString(status)}");

        var url = "api/customer-interactions";
        if (query.Count > 0)
            url += "?" + string.Join("&", query);

        return await Http.GetFromJsonAsync<List<CustomerInteractionDto>>(url, cancellationToken) ?? [];
    }

    public async Task<CustomerInteractionDto> CreateAsync(
        CreateCustomerInteractionRequest request,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        using var response = await Http.PostAsJsonAsync(
            "api/customer-interactions",
            request,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(
                await CustomerServiceApiClient.ReadErrorAsync(response, cancellationToken));

        return await response.Content.ReadFromJsonAsync<CustomerInteractionDto>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty response.");
    }

    public async Task<CustomerInteractionDto> UpdateStatusAsync(
        Guid id,
        string status,
        string? resolutionNotes,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        using var response = await Http.PutAsJsonAsync(
            $"api/customer-interactions/{id}/status",
            new UpdateInteractionStatusRequest(status, resolutionNotes),
            cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(
                await CustomerServiceApiClient.ReadErrorAsync(response, cancellationToken));

        return await response.Content.ReadFromJsonAsync<CustomerInteractionDto>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty response.");
    }
}

public sealed record CreateCustomerInteractionRequest(
    Guid? CustomerId,
    string Type,
    string Subject,
    string Details);

public sealed record UpdateInteractionStatusRequest(string Status, string? ResolutionNotes);

public sealed record CustomerInteractionDto(
    Guid Id,
    Guid? BranchId,
    Guid? CustomerId,
    string? CustomerName,
    string Type,
    string Status,
    string Subject,
    string Details,
    string ResolutionNotes,
    DateTime SubmittedAtUtc,
    DateTime? UpdatedAtUtc,
    DateTime? ResolvedAtUtc,
    Guid? RecordedByUserId,
    string? RecordedByName);
