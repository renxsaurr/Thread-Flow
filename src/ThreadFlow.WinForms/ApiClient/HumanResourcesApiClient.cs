using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>
/// Client for the HR Officer workspace. The tenant and the plan (and therefore whether branches
/// exist) come from the token, so the client never sends a tenant id.
/// </summary>
public sealed class HumanResourcesApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    public async Task<WorkforceContextDto> GetContextAsync(CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<WorkforceContextDto>(
            await Http.GetAsync("api/hr/context", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty workforce context.");
    }

    public async Task<WorkforceOptionsDto> GetOptionsAsync(CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<WorkforceOptionsDto>(
            await Http.GetAsync("api/hr/options", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned empty workforce options.");
    }

    public async Task<WorkforceSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<WorkforceSummaryDto>(
            await Http.GetAsync("api/hr/summary", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty workforce summary.");
    }

    /// <summary>One page of the directory; search and filters run on the server.</summary>
    public async Task<EmployeePageDto> GetEmployeesAsync(
        string? search = null,
        string? status = null,
        Guid? branchId = null,
        string? department = null,
        bool unassignedDepartment = false,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var parameters = new List<string>
        {
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (!string.IsNullOrWhiteSpace(search))
            parameters.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(status))
            parameters.Add($"status={Uri.EscapeDataString(status.Trim())}");
        if (branchId is Guid selectedBranch)
            parameters.Add($"branchId={selectedBranch}");
        if (!string.IsNullOrWhiteSpace(department))
            parameters.Add($"department={Uri.EscapeDataString(department.Trim())}");
        if (unassignedDepartment)
            parameters.Add("unassignedDepartment=true");

        var url = "api/hr/employees?" + string.Join('&', parameters);
        return await ReadAsync<EmployeePageDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? new EmployeePageDto([], 1, pageSize, 0);
    }

    public async Task<EmployeeProfileDto> GetEmployeeAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<EmployeeProfileDto>(
            await Http.GetAsync($"api/hr/employees/{id}", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty employee record.");
    }

    public async Task<List<EmployeeHistoryDto>> GetHistoryAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<EmployeeHistoryDto>>(
            await Http.GetAsync($"api/hr/employees/{id}/history", cancellationToken), cancellationToken)
            ?? [];
    }

    public async Task<EmployeeProfileDto> CreateEmployeeAsync(
        SaveEmployeeDto employee,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<EmployeeProfileDto>(
            await Http.PostAsJsonAsync("api/hr/employees", employee, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty employee record.");
    }

    public async Task<EmployeeProfileDto> UpdateEmployeeAsync(
        Guid id,
        SaveEmployeeDto employee,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<EmployeeProfileDto>(
            await Http.PutAsJsonAsync($"api/hr/employees/{id}", employee, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty employee record.");
    }

    public async Task<EmployeeProfileDto> SetStatusAsync(
        Guid id,
        string status,
        DateTime? endDate = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<EmployeeProfileDto>(
            await Http.PostAsJsonAsync(
                $"api/hr/employees/{id}/status",
                new SetEmployeeStatusDto(status, endDate),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty employee record.");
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

public sealed record WorkforceContextDto(string TenantCode, string CompanySize, bool BranchEnabled);

public sealed record WorkforceBranchDto(Guid Id, string Code, string Name)
{
    public override string ToString() => Name;
}

public sealed record WorkforceOptionsDto(
    bool BranchEnabled,
    List<WorkforceBranchDto> Branches,
    List<string> Departments,
    List<string> EmploymentTypes,
    List<string> PayBases,
    List<string> Statuses,
    string SuggestedEmployeeNumber);

public sealed record DepartmentHeadcountDto(string Department, int Active, int Inactive, int Total);

public sealed record WorkforceSummaryDto(
    int Total,
    int Active,
    int Inactive,
    List<DepartmentHeadcountDto> Departments);

public sealed record EmployeePageDto(
    List<EmployeeProfileDto> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record EmployeeProfileDto(
    Guid Id,
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string Email,
    string Phone,
    string Address,
    string Department,
    string JobTitle,
    string EmploymentType,
    DateTime HireDate,
    string Status,
    DateTime? EndDate,
    Guid? BranchId,
    string? BranchName,
    string Notes,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc)
{
    public string FullName => $"{FirstName} {LastName}".Trim();

    public string DepartmentLabel => Department.Length == 0 ? "Unassigned" : Department;
}

public sealed record EmployeeHistoryDto(
    Guid Id,
    string EventType,
    string Summary,
    string Actor,
    DateTime OccurredAtUtc);

public sealed record SaveEmployeeDto(
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string Email,
    string Phone,
    string Address,
    string Department,
    string JobTitle,
    string EmploymentType,
    DateTime HireDate,
    string Status,
    DateTime? EndDate,
    Guid? BranchId,
    string Notes);

public sealed record SetEmployeeStatusDto(string Status, DateTime? EndDate);
