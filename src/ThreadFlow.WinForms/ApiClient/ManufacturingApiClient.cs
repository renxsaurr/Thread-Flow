using System.Net.Http.Json;
using ThreadFlow.WinForms.ApiClient;

namespace ThreadFlow.WinForms;

internal sealed class ManufacturingApiClient
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5086/") };

    public async Task<List<ManufacturingBranchDto>> GetBranchesAsync(CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<ManufacturingBranchDto>>("api/manufacturing/branches", ct) ?? [];
    }

    public async Task<List<ManufacturingProductDto>> GetProductsAsync(Guid branchId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<ManufacturingProductDto>>(
            $"api/manufacturing/products?branchId={branchId}", ct) ?? [];
    }

    public async Task<List<ManufacturingMaterialDto>> GetMaterialsAsync(Guid branchId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<ManufacturingMaterialDto>>(
            $"api/manufacturing/materials?branchId={branchId}", ct) ?? [];
    }

    public async Task<List<ProductRecipeDto>> GetRecipesAsync(Guid branchId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<ProductRecipeDto>>(
            $"api/manufacturing/recipes?branchId={branchId}", ct) ?? [];
    }

    public Task<ProductRecipeDto> SaveRecipeAsync(Guid? id, SaveProductRecipeRequest request, CancellationToken ct = default) =>
        SendAsync<ProductRecipeDto>(() => id is Guid recipeId
            ? Http.PutAsJsonAsync($"api/manufacturing/recipes/{recipeId}", request, ct)
            : Http.PostAsJsonAsync("api/manufacturing/recipes", request, ct), ct);

    public async Task<List<MaterialRequirementPreviewDto>> PreviewRequirementsAsync(
        Guid branchId, Guid productId, int plannedQuantity, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<MaterialRequirementPreviewDto>>(
            $"api/manufacturing/recipe-preview?branchId={branchId}&productId={productId}&plannedQuantity={plannedQuantity}",
            ct) ?? [];
    }

    public async Task<List<ProductionOrderDto>> GetOrdersAsync(Guid branchId, CancellationToken ct = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await Http.GetFromJsonAsync<List<ProductionOrderDto>>(
            $"api/manufacturing/orders?branchId={branchId}", ct) ?? [];
    }

    public Task<ProductionOrderDto> CreateOrderAsync(CreateProductionOrderRequest request, CancellationToken ct = default) =>
        SendAsync<ProductionOrderDto>(() => Http.PostAsJsonAsync("api/manufacturing/orders", request, ct), ct);

    public Task<ProductionOrderDto> RequestMaterialsAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<ProductionOrderDto>(() => Http.PostAsync($"api/manufacturing/orders/{id}/request-materials", null, ct), ct);

    public Task<ProductionOrderDto> CompleteOrderAsync(Guid id, CompleteProductionOrderRequest request, CancellationToken ct = default) =>
        SendAsync<ProductionOrderDto>(() => Http.PostAsJsonAsync($"api/manufacturing/orders/{id}/complete", request, ct), ct);

    public Task CancelOrderAsync(Guid id, CancellationToken ct = default) =>
        SendNoContentAsync(() => Http.PostAsync($"api/manufacturing/orders/{id}/cancel", null, ct), ct);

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

internal sealed record ManufacturingBranchDto(Guid Id, string Code, string Name)
{
    public override string ToString() => Name;
}

internal sealed record ManufacturingProductDto(Guid Id, string Sku, string Name, string Color, string Size,
    decimal UnitPrice, int QuantityOnHand);

internal sealed record ManufacturingMaterialDto(Guid Id, string Sku, string Name, string UnitOfMeasure,
    bool IsActive, decimal QuantityOnHand, decimal QuantityReserved)
{
    public decimal QuantityAvailable => QuantityOnHand - QuantityReserved;
}

internal sealed record MaterialRequirementPreviewDto(Guid MaterialId, string Sku, string MaterialName,
    string UnitOfMeasure, decimal QuantityPerUnit, decimal RequiredQuantity, decimal QuantityOnHand,
    decimal QuantityReserved, decimal QuantityAvailable);

internal sealed record ProductRecipeLineDto(Guid Id, Guid MaterialId, string Sku, string MaterialName,
    string UnitOfMeasure, decimal QuantityPerUnit);

internal sealed record ProductRecipeDto(Guid Id, Guid ProductId, string ProductSku, string ProductName,
    int Revision, string Notes, DateTime UpdatedAtUtc, IReadOnlyList<ProductRecipeLineDto> Lines);

internal sealed record SaveRecipeLineRequest(Guid MaterialId, decimal QuantityPerUnit);

internal sealed record SaveProductRecipeRequest(Guid BranchId, Guid ProductId, string? Notes,
    List<SaveRecipeLineRequest> Lines);

internal sealed record CreateProductionOrderRequest(Guid BranchId, Guid ProductId, int PlannedQuantity, string? Notes);

internal sealed record CompleteProductionOrderRequest(int ActualQuantity, string? Notes);

internal sealed record LinkedMaterialRequestDto(Guid Id, string Number, string Status, DateTime CreatedAtUtc,
    decimal QuantityRequested, decimal QuantityReserved, decimal QuantityIssued, decimal QuantityReturned);

internal sealed record ProductionOrderRequirementDto(Guid Id, Guid MaterialId, string Sku, string MaterialName,
    string UnitOfMeasure, decimal QuantityPerUnit, decimal RequiredQuantity, decimal QuantityReserved,
    decimal QuantityIssued, decimal QuantityReturned)
{
    public decimal OutstandingToIssue => Math.Max(0m, RequiredQuantity - QuantityIssued);
}

internal sealed record ProductionOrderDto(Guid Id, string Number, Guid BranchId, string BranchName, Guid ProductId,
    string ProductSku, string ProductName, int RecipeRevision, int PlannedQuantity, int CompletedQuantity,
    string Status, DateTime CreatedAtUtc, DateTime? CompletedAtUtc, string Notes, string CompletionNotes,
    LinkedMaterialRequestDto? MaterialRequest, IReadOnlyList<ProductionOrderRequirementDto> Requirements);
