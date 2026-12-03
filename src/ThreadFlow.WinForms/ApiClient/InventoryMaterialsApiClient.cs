using System.Net.Http.Json;
using ThreadFlow.WinForms.ApiClient;

namespace ThreadFlow.WinForms;

internal sealed class InventoryMaterialsApiClient
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5086/") };

    public async Task<List<MaterialDto>> GetMaterialsAsync(Guid branchId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<MaterialDto>>($"api/inventory/materials?branchId={branchId}", ct) ?? [];
    }
    public async Task<List<MaterialOfferDto>> GetOffersAsync(Guid materialId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<MaterialOfferDto>>($"api/inventory/materials/{materialId}/supplier-offers", ct) ?? [];
    }
    public Task SaveOffersAsync(Guid materialId, List<MaterialOfferRequest> offers, CancellationToken ct = default) =>
        SendNoContentAsync(() => Http.PutAsJsonAsync($"api/inventory/materials/{materialId}/supplier-offers", new ReplaceMaterialOffersRequest(offers), ct), ct);
    public Task<MaterialDto> SaveMaterialAsync(Guid? id, SaveMaterialRequest request, CancellationToken ct = default) =>
        SendAsync<MaterialDto>(() => id is Guid materialId
            ? Http.PutAsJsonAsync($"api/inventory/materials/{materialId}", request, ct)
            : Http.PostAsJsonAsync("api/inventory/materials", request, ct), ct);
    public Task SetMaterialStatusAsync(Guid id, bool active, CancellationToken ct = default) =>
        SendNoContentAsync(() => Http.PatchAsJsonAsync($"api/inventory/materials/{id}/status", new SetMaterialStatusRequest(active), ct), ct);
    public Task SetReorderLevelAsync(Guid id, Guid branchId, decimal level, CancellationToken ct = default) =>
        SendNoContentAsync(() => Http.PutAsJsonAsync($"api/inventory/materials/{id}/stock/{branchId}/reorder-level", new SetMaterialReorderLevelRequest(level), ct), ct);
    public Task<AdjustMaterialStockResponse> AdjustStockAsync(AdjustMaterialStockRequest request, CancellationToken ct = default) =>
        SendAsync<AdjustMaterialStockResponse>(() => Http.PostAsJsonAsync("api/inventory/materials/stock/adjustments", request, ct), ct);

    public async Task<List<MaterialPurchaseOrderDto>> GetOrdersAsync(Guid branchId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<MaterialPurchaseOrderDto>>($"api/inventory/materials/purchase-orders?branchId={branchId}", ct) ?? [];
    }
    public Task<MaterialPurchaseOrderDto> SaveOrderAsync(Guid? id, SaveMaterialPurchaseOrderRequest request, CancellationToken ct = default) =>
        SendAsync<MaterialPurchaseOrderDto>(() => id is Guid orderId
            ? Http.PutAsJsonAsync($"api/inventory/materials/purchase-orders/{orderId}", request, ct)
            : Http.PostAsJsonAsync("api/inventory/materials/purchase-orders", request, ct), ct);
    public Task SubmitOrderForApprovalAsync(Guid id, string note, CancellationToken ct = default) =>
        SendNoContentAsync(() => Http.PostAsJsonAsync($"api/inventory/materials/purchase-orders/{id}/submit-approval", new SubmitMaterialOrderApprovalRequest(note), ct), ct);
    public Task PlaceOrderAsync(Guid id, CancellationToken ct = default) => SendNoContentAsync(() => Http.PostAsync($"api/inventory/materials/purchase-orders/{id}/place", null, ct), ct);
    public Task CancelOrderAsync(Guid id, CancellationToken ct = default) => SendNoContentAsync(() => Http.PostAsync($"api/inventory/materials/purchase-orders/{id}/cancel", null, ct), ct);
    public Task<MaterialPurchaseOrderDto> ReceiveOrderAsync(Guid id, ReceiveMaterialPurchaseOrderRequest request, CancellationToken ct = default) =>
        SendAsync<MaterialPurchaseOrderDto>(() => Http.PostAsJsonAsync($"api/inventory/materials/purchase-orders/{id}/receive", request, ct), ct);

    public async Task<List<MaterialRequestDto>> GetRequestsAsync(Guid branchId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<MaterialRequestDto>>($"api/inventory/materials/requests?branchId={branchId}", ct) ?? [];
    }
    public Task<MaterialRequestDto> ReserveAvailableAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<MaterialRequestDto>(() => Http.PostAsync($"api/inventory/materials/requests/{id}/reserve-available", null, ct), ct);
    public Task<MaterialRequestDto> IssueReservedAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<MaterialRequestDto>(() => Http.PostAsync($"api/inventory/materials/requests/{id}/issue-reserved", null, ct), ct);
    public Task<MaterialRequestDto> ReturnUnusedAsync(Guid id, ReturnUnusedMaterialsRequest request, CancellationToken ct = default) =>
        SendAsync<MaterialRequestDto>(() => Http.PostAsJsonAsync($"api/inventory/materials/requests/{id}/return-unused", request, ct), ct);
    public Task CancelRequestAsync(Guid id, CancellationToken ct = default) =>
        SendNoContentAsync(() => Http.PostAsync($"api/inventory/materials/requests/{id}/cancel", null, ct), ct);

    private static async Task<T> SendAsync<T>(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        ApiSession.ApplyAuthorization(Http);
        using var response = await send();
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"The API returned {(int)response.StatusCode}: {body}", null, response.StatusCode);
        }
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new InvalidOperationException("The API returned an empty response.");
    }
    private static async Task SendNoContentAsync(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        ApiSession.ApplyAuthorization(Http);
        using var response = await send();
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(ct);
        throw new HttpRequestException($"The API returned {(int)response.StatusCode}: {body}", null, response.StatusCode);
    }
}

internal sealed record MaterialDto(Guid Id, string Sku, string Name, string UnitOfMeasure, decimal QuantityOnHand, decimal QuantityReserved, decimal ReorderLevel, bool IsActive, int SupplierCount)
{
    public decimal QuantityAvailable => QuantityOnHand - QuantityReserved;
}
internal sealed record SaveMaterialRequest(Guid BranchId, string Sku, string Name, string UnitOfMeasure);
internal sealed record SetMaterialStatusRequest(bool IsActive);
internal sealed record MaterialOfferDto(Guid SupplierId, string SupplierName, decimal UnitCost, DateTime UpdatedAtUtc);
internal sealed record MaterialOfferRequest(Guid SupplierId, decimal UnitCost);
internal sealed record ReplaceMaterialOffersRequest(List<MaterialOfferRequest> Offers);
internal sealed record SetMaterialReorderLevelRequest(decimal ReorderLevel);
internal sealed record AdjustMaterialStockRequest(Guid BranchId, Guid MaterialId, decimal QuantityChange, string Reason);
internal sealed record AdjustMaterialStockResponse(string Reference);
internal sealed record SubmitMaterialOrderApprovalRequest(string? Note);
internal sealed record SaveMaterialPurchaseOrderLineRequest(Guid MaterialId, decimal Quantity);
internal sealed record SaveMaterialPurchaseOrderRequest(Guid BranchId, Guid SupplierId, DateTime? ExpectedAtUtc, string? Notes, List<SaveMaterialPurchaseOrderLineRequest> Lines);
internal sealed record ReceiveMaterialPurchaseOrderLineRequest(Guid PurchaseOrderLineId, decimal Quantity);
internal sealed record ReceiveMaterialPurchaseOrderRequest(string? Reference, List<ReceiveMaterialPurchaseOrderLineRequest> Lines);
internal sealed record MaterialPurchaseOrderLineDto(Guid Id, Guid MaterialId, string Sku, string MaterialName, string UnitOfMeasure, decimal QuantityOrdered, decimal QuantityReceived, decimal UnitCost);
internal sealed record MaterialPurchaseOrderDto(Guid Id, string Number, Guid BranchId, Guid SupplierId, string SupplierName, string Status, DateTime CreatedAtUtc, DateTime? ExpectedAtUtc, DateTime? OrderedAtUtc, string Notes, IReadOnlyList<MaterialPurchaseOrderLineDto> Lines);
internal sealed record ReturnUnusedMaterialLine(Guid RequestLineId, decimal Quantity);
internal sealed record ReturnUnusedMaterialsRequest(List<ReturnUnusedMaterialLine> Lines);
internal sealed record MaterialRequestLineDto(Guid Id, Guid MaterialId, string Sku, string MaterialName, string UnitOfMeasure, decimal QuantityRequested, decimal QuantityReserved, decimal QuantityIssued, decimal QuantityReturned);
internal sealed record MaterialRequestDto(Guid Id, string Number, Guid BranchId, string BranchName, string ProductionOrderReference, string Status, DateTime CreatedAtUtc, string Notes, IReadOnlyList<MaterialRequestLineDto> Lines);
