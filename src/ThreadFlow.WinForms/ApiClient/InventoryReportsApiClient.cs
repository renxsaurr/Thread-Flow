using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>Read-only inventory reporting. The API decides which branches the user may see.</summary>
public sealed class InventoryReportsApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    public async Task<List<InventoryReportBranchDto>> GetBranchesAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<InventoryReportBranchDto>>(
            await Http.GetAsync("api/reports/inventory/branches", cancellationToken), cancellationToken) ?? [];
    }

    public async Task<InventoryReportDto> GetReportAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/reports/inventory?" +
            $"fromUtc={Uri.EscapeDataString(fromUtc.ToUniversalTime().ToString("O"))}&" +
            $"toUtcExclusive={Uri.EscapeDataString(toUtcExclusive.ToUniversalTime().ToString("O"))}";
        if (branchId is Guid selectedBranchId)
            url += $"&branchId={selectedBranchId}";

        return await ReadAsync<InventoryReportDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty inventory report.");
    }

    private static async Task<T?> ReadAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                ApiErrorText.Extract(body, (int)response.StatusCode), null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken);
    }
}

public sealed record InventoryReportBranchDto(Guid Id, string Code, string Name);

public sealed record InventoryReportItemDto(
    Guid BranchId,
    string BranchName,
    string ItemType,
    string Sku,
    string ItemName,
    string Variant,
    decimal QuantityOnHand,
    decimal QuantityReserved,
    decimal ReorderLevel,
    string UnitOfMeasure);

public sealed record InventoryReportMovementDto(
    Guid Id,
    string Type,
    string ItemType,
    string Sku,
    string ItemName,
    string BranchName,
    string? DestinationBranchName,
    decimal QuantityChange,
    string Reference,
    string Notes,
    DateTime OccurredAtUtc,
    string UnitOfMeasure);

public sealed record InventoryReportDto(
    IReadOnlyList<InventoryReportBranchDto> Branches,
    IReadOnlyList<InventoryReportItemDto> Items,
    IReadOnlyList<InventoryReportMovementDto> Movements);
