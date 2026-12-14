using System.Net.Http.Json;

namespace ThreadFlow.WinForms.ApiClient;

/// <summary>Attendance and payroll calls, scoped by the authenticated role and branch assignment.</summary>
public sealed class PayrollApiClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("http://localhost:5086/")
    };

    // ---- Attendance -------------------------------------------------------------------------

    public async Task<AttendanceContextDto> GetAttendanceContextAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceContextDto>(
            await Http.GetAsync("api/attendance/context", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance context.");
    }

    public async Task<AttendanceOptionsDto> GetAttendanceOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceOptionsDto>(
            await Http.GetAsync("api/attendance/options", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned empty attendance options.");
    }

    public async Task<List<AttendanceRowDto>> GetAttendanceAsync(
        DateTime from,
        DateTime to,
        Guid? branchId = null,
        Guid? employeeId = null,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/attendance" + BuildAttendanceQuery(from, to, branchId, employeeId, status);
        return await ReadAsync<List<AttendanceRowDto>>(
            await Http.GetAsync(url, cancellationToken), cancellationToken) ?? [];
    }

    public async Task<AttendanceDetailDto> GetAttendanceDetailAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.GetAsync($"api/attendance/{id}", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    public async Task<AttendanceDetailDto> CreateAttendanceAsync(
        SaveAttendanceDto entry,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.PostAsJsonAsync("api/attendance", entry, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    public async Task<AttendanceDetailDto> UpdateAttendanceAsync(
        Guid id,
        SaveAttendanceDto entry,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.PutAsJsonAsync($"api/attendance/{id}", entry, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    public async Task<AttendanceDetailDto> SubmitAttendanceAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.PostAsync($"api/attendance/{id}/submit", null, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    public async Task<int> SubmitAttendancePeriodAsync(
        DateTime from,
        DateTime to,
        Guid? branchId = null,
        Guid? employeeId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var response = await Http.PostAsJsonAsync(
            "api/attendance/submit-period",
            new AttendanceQueryDto(from, to, branchId, employeeId, null),
            cancellationToken);
        var result = await ReadAsync<SubmitPeriodResultDto>(response, cancellationToken);
        return result?.Submitted ?? 0;
    }

    public async Task<AttendanceDetailDto> ReviewAttendanceAsync(
        Guid id,
        bool approve,
        string? note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.PostAsJsonAsync(
                $"api/attendance/{id}/review",
                new ReviewDto(approve, note),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    public async Task<AttendanceDetailDto> LockAttendanceAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.PostAsync($"api/attendance/{id}/lock", null, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    public async Task<AttendanceDetailDto> RequestAttendanceCorrectionAsync(
        Guid id,
        string reason,
        SaveAttendanceDto values,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.PostAsJsonAsync(
                $"api/attendance/{id}/corrections",
                new AttendanceCorrectionRequestDto(reason, values),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    public async Task<AttendanceDetailDto> DecideAttendanceCorrectionAsync(
        Guid correctionId,
        bool approve,
        string? note,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<AttendanceDetailDto>(
            await Http.PostAsJsonAsync(
                $"api/attendance/corrections/{correctionId}/decision",
                new ReviewDto(approve, note),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty attendance entry.");
    }

    // ---- Work schedules and the daily roster ------------------------------------------------

    public async Task<List<WorkScheduleTemplateDto>> GetWorkSchedulesAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<WorkScheduleTemplateDto>>(
            await Http.GetAsync("api/attendance/schedules", cancellationToken), cancellationToken) ?? [];
    }

    public async Task<WorkScheduleTemplateDto> SaveWorkScheduleAsync(
        SaveWorkScheduleDto schedule,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<WorkScheduleTemplateDto>(
            await Http.PostAsJsonAsync("api/attendance/schedules", schedule, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty work schedule.");
    }

    public async Task<int> AssignWorkScheduleAsync(
        Guid templateId,
        AssignWorkScheduleDto assignment,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var response = await Http.PostAsJsonAsync(
            $"api/attendance/schedules/{templateId}/assign", assignment, cancellationToken);
        var result = await ReadAsync<AssignResultDto>(response, cancellationToken);
        return result?.Assigned ?? 0;
    }

    public async Task<EmployeeScheduleDetailDto> GetEmployeeScheduleAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<EmployeeScheduleDetailDto>(
            await Http.GetAsync($"api/attendance/schedules/employees/{employeeId}", cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty employee schedule.");
    }

    public async Task<EmployeeScheduleDetailDto> SaveRosterOverrideAsync(
        Guid employeeId,
        SaveRosterOverrideDto rosterChange,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<EmployeeScheduleDetailDto>(
            await Http.PostAsJsonAsync(
                $"api/attendance/schedules/employees/{employeeId}/overrides",
                rosterChange,
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty employee schedule.");
    }

    public async Task<AttendanceRosterDto> GetAttendanceRosterAsync(
        DateTime date,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = $"api/attendance/roster?date={date:yyyy-MM-dd}";
        if (branchId is Guid branch)
            url += $"&branchId={branch}";

        return await ReadAsync<AttendanceRosterDto>(
            await Http.GetAsync(url, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty roster.");
    }

    public async Task<RosterSaveResultDto> SaveAttendanceRosterAsync(
        SaveRosterDto command,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<RosterSaveResultDto>(
            await Http.PostAsJsonAsync("api/attendance/roster", command, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty roster result.");
    }

    public async Task<RosterSubmitResultDto> SubmitAttendanceRosterAsync(
        DateTime date,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var command = new SaveRosterDto(date, branchId, null);
        return await ReadAsync<RosterSubmitResultDto>(
            await Http.PostAsJsonAsync("api/attendance/roster/finalize", command, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty roster result.");
    }

    // ---- Payroll ----------------------------------------------------------------------------

    public async Task<List<PayrollEmployeeDto>> GetPayEmployeesAsync(
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/payroll/employees";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"?search={Uri.EscapeDataString(search.Trim())}";

        return await ReadAsync<List<PayrollEmployeeDto>>(
            await Http.GetAsync(url, cancellationToken), cancellationToken) ?? [];
    }

    public async Task<List<CompensationHistoryDto>> GetCompensationHistoryAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<CompensationHistoryDto>>(
            await Http.GetAsync($"api/payroll/employees/{employeeId}/compensation", cancellationToken),
            cancellationToken) ?? [];
    }

    public async Task<List<CompensationHistoryDto>> AddCompensationHistoryAsync(
        Guid employeeId,
        AddCompensationHistoryDto version,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<CompensationHistoryDto>>(
            await Http.PostAsJsonAsync(
                $"api/payroll/employees/{employeeId}/compensation", version, cancellationToken),
            cancellationToken) ?? [];
    }

    public async Task<PayrollContextDto> GetPayrollContextAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollContextDto>(
            await Http.GetAsync("api/payroll/context", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payroll context.");
    }

    public async Task<PayrollSettingsDto> GetPayrollSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollSettingsDto>(
            await Http.GetAsync("api/payroll/settings", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned empty payroll settings.");
    }

    public async Task<PayrollSettingsDto> SavePayrollSettingsAsync(
        SavePayrollSettingsDto settings,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollSettingsDto>(
            await Http.PutAsJsonAsync("api/payroll/settings", settings, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned empty payroll settings.");
    }

    public async Task<List<PayComponentDto>> GetPayComponentsAsync(
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<List<PayComponentDto>>(
            await Http.GetAsync("api/payroll/components", cancellationToken), cancellationToken) ?? [];
    }

    public async Task<PayComponentDto> AddPayComponentAsync(
        SavePayComponentDto component,
        AddPayComponentRateDto? rate,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayComponentDto>(
            await Http.PostAsJsonAsync(
                "api/payroll/components",
                new CreatePayComponentDto(component, rate),
                cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty pay component.");
    }

    public async Task<PayComponentDto> AddPayComponentRateAsync(
        Guid componentId,
        AddPayComponentRateDto rate,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayComponentDto>(
            await Http.PostAsJsonAsync(
                $"api/payroll/components/{componentId}/rates", rate, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty pay component.");
    }

    public async Task<List<PayrollRunRowDto>> GetPayrollRunsAsync(
        string? status = null,
        CancellationToken cancellationToken = default,
        Guid? branchId = null)
    {
        ApiSession.ApplyAuthorization(Http);
        var url = "api/payroll/runs";
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(status) && status != "All statuses")
            query.Add($"status={Uri.EscapeDataString(status)}");
        if (branchId is Guid branch)
            query.Add($"branchId={branch}");
        if (query.Count > 0)
            url += "?" + string.Join("&", query);

        return await ReadAsync<List<PayrollRunRowDto>>(
            await Http.GetAsync(url, cancellationToken), cancellationToken) ?? [];
    }

    public async Task<PayrollRunDetailDto> GetPayrollRunAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollRunDetailDto>(
            await Http.GetAsync($"api/payroll/runs/{id}", cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payroll run.");
    }

    public async Task<PayrollRunDetailDto> CreatePayrollRunAsync(
        CreatePayrollRunDto run,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollRunDetailDto>(
            await Http.PostAsJsonAsync("api/payroll/runs", run, cancellationToken), cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payroll run.");
    }

    public async Task<PayrollRunDetailDto> CalculatePayrollRunAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollRunDetailDto>(
            await Http.PostAsync($"api/payroll/runs/{id}/calculate", null, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payroll run.");
    }

    public async Task<PayrollRunDetailDto> FinalizePayrollRunAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollRunDetailDto>(
            await Http.PostAsync($"api/payroll/runs/{id}/finalize", null, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payroll run.");
    }

    public async Task<PayrollRunDetailDto> RecordPayrollPaymentAsync(
        Guid id,
        RecordPaymentDto payment,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollRunDetailDto>(
            await Http.PostAsJsonAsync($"api/payroll/runs/{id}/payment", payment, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payroll run.");
    }

    public async Task<PayrollRunDetailDto> ClosePayrollRunAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayrollRunDetailDto>(
            await Http.PostAsync($"api/payroll/runs/{id}/close", null, cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payroll run.");
    }

    public async Task<PayslipDto> GetPayslipAsync(
        Guid runId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        ApiSession.ApplyAuthorization(Http);
        return await ReadAsync<PayslipDto>(
            await Http.GetAsync(
                $"api/payroll/runs/{runId}/payslip/{employeeId}", cancellationToken),
            cancellationToken)
            ?? throw new InvalidOperationException("The API returned an empty payslip.");
    }

    private static string BuildAttendanceQuery(
        DateTime from,
        DateTime to,
        Guid? branchId,
        Guid? employeeId,
        string? status)
    {
        var parameters = new List<string>
        {
            $"from={from:yyyy-MM-dd}",
            $"to={to:yyyy-MM-dd}"
        };
        if (branchId is Guid branch)
            parameters.Add($"branchId={branch}");
        if (employeeId is Guid employee)
            parameters.Add($"employeeId={employee}");
        if (!string.IsNullOrWhiteSpace(status) && status != "All statuses")
            parameters.Add($"status={Uri.EscapeDataString(status.Trim())}");
        return "?" + string.Join('&', parameters);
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

// ---- Attendance DTOs ------------------------------------------------------------------------

public sealed record AttendanceContextDto(
    bool BranchEnabled, bool CanRecord, string ScopeLabel, string BranchName);

public sealed record AttendanceBranchDto(Guid Id, string Code, string Name)
{
    public override string ToString() => Name;
}

public sealed record AttendanceEmployeeDto(
    Guid Id, string EmployeeNumber, string FullName, Guid? BranchId, string BranchName, string AssignedSchedule)
{
    public override string ToString() => $"{FullName} ({EmployeeNumber})";
}

public sealed record AttendanceOptionsDto(
    bool BranchEnabled,
    List<AttendanceBranchDto> Branches,
    List<AttendanceEmployeeDto> Employees,
    List<string> Statuses,
    List<string> Types);

public sealed record AttendanceRowDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string JobTitle,
    Guid? BranchId,
    string? BranchName,
    DateTime WorkDate,
    TimeSpan? ScheduledStart,
    TimeSpan? ScheduledEnd,
    DateTime? TimeIn,
    DateTime? TimeOut,
    int BreakMinutes,
    string AttendanceType,
    decimal OvertimeHours,
    string Notes,
    string Status,
    string SubmittedBy,
    DateTime? SubmittedAtUtc,
    string ReviewedBy,
    DateTime? ReviewedAtUtc,
    string ReviewNote,
    bool Locked,
    bool HasPendingCorrection,
    decimal WorkedHours)
{
    public string TimeInText => TimeIn?.ToString("HH:mm") ?? "—";
    public string TimeOutText => TimeOut?.ToString("HH:mm") ?? "—";
    public string WorkDateText => WorkDate.ToString("ddd, MMM d");
    public string CorrectionLabel => HasPendingCorrection ? "Correction pending" : string.Empty;
}

public sealed record AttendanceAuditDto(string EventType, string Summary, string Actor, DateTime OccurredAtUtc);

public sealed record AttendanceCorrectionDto(
    Guid Id,
    DateTime WorkDate,
    DateTime? TimeIn,
    DateTime? TimeOut,
    int BreakMinutes,
    string AttendanceType,
    decimal OvertimeHours,
    string Notes,
    string Reason,
    string Status,
    string RequestedBy,
    DateTime RequestedAtUtc,
    string DecidedBy,
    DateTime? DecidedAtUtc,
    string DecisionNote)
{
    public string AboutText =>
        $"{TimeIn?.ToString("HH:mm") ?? "—"}–{TimeOut?.ToString("HH:mm") ?? "—"}, break {BreakMinutes} min, OT {OvertimeHours:0.##}h";

    public override string ToString() =>
        $"{WorkDate:MMM d} · {AttendanceType} · {Status} · {RequestedBy}";
}

public sealed record AttendanceDetailDto(
    AttendanceRowDto Row,
    List<AttendanceAuditDto> History,
    List<AttendanceCorrectionDto> Corrections);

public sealed record SaveAttendanceDto(
    Guid EmployeeId,
    DateTime? WorkDate,
    DateTime? TimeIn,
    DateTime? TimeOut,
    TimeSpan? ScheduledStart,
    TimeSpan? ScheduledEnd,
    int BreakMinutes,
    string? AttendanceType,
    decimal OvertimeHours,
    string? Notes);

public sealed record AttendanceCorrectionRequestDto(string? Reason, SaveAttendanceDto? Values);

public sealed record AttendanceQueryDto(
    DateTime? From, DateTime? To, Guid? BranchId, Guid? EmployeeId, string? Status);

public sealed record SubmitPeriodResultDto(int Submitted);

public sealed record ReviewDto(bool Approve, string? Note);

// ---- Work schedule and roster DTOs ----------------------------------------------------------

public sealed record WorkScheduleTemplateDto(
    Guid Id,
    string Name,
    string WorkDays,
    string WorkDaysLabel,
    string StartText,
    string EndText,
    int BreakMinutes,
    string ScheduledHoursText,
    bool IsActive,
    int AssignedEmployees,
    string Notes,
    string UpdatedBy,
    DateTime UpdatedAtUtc)
{
    public string TimeText => $"{StartText}–{EndText}";
    public string BreakText => $"{BreakMinutes} min";
    public string StatusText => IsActive ? "Active" : "Inactive";
    public string AssignmentText => AssignedEmployees == 0 ? "Not assigned" : $"{AssignedEmployees} employee(s)";
    public override string ToString() => $"{Name} ({WorkDaysLabel}, {TimeText})";
}

public sealed record SaveWorkScheduleDto(
    Guid? Id,
    string? Name,
    string? WorkDays,
    TimeSpan? StartTime,
    TimeSpan? EndTime,
    int BreakMinutes,
    bool IsActive,
    string? Notes);

public sealed record AssignWorkScheduleDto(
    List<Guid>? EmployeeIds,
    DateTime? EffectiveFrom,
    DateTime? EffectiveTo,
    string? Note);

public sealed record AssignResultDto(int Assigned);

public sealed record EmployeeWorkScheduleDto(
    Guid Id,
    string TemplateName,
    string WorkDaysLabel,
    string StartText,
    string EndText,
    int BreakMinutes,
    DateTime EffectiveFrom,
    DateTime? EffectiveTo,
    string Note,
    string CreatedBy,
    DateTime CreatedAtUtc)
{
    public string RangeText => EffectiveTo is DateTime end
        ? $"{EffectiveFrom:MMM d, yyyy} – {end:MMM d, yyyy}"
        : $"{EffectiveFrom:MMM d, yyyy} – current";

    public string HoursText => $"{StartText}–{EndText}, break {BreakMinutes} min";
}

public sealed record EmployeeRosterOverrideDto(
    Guid Id, DateTime WorkDate, string StartText, string EndText, int? BreakMinutes, string Note, string CreatedBy)
{
    public string HoursText => StartText.Length == 0
        ? "Break / note only"
        : $"{StartText}–{EndText}";
}

public sealed record EmployeeScheduleDetailDto(
    Guid EmployeeId,
    string EmployeeNumber,
    string FullName,
    EmployeeWorkScheduleDto? Current,
    List<EmployeeWorkScheduleDto> History,
    List<EmployeeRosterOverrideDto> Overrides);

public sealed record SaveRosterOverrideDto(
    DateTime? WorkDate, TimeSpan? StartTime, TimeSpan? EndTime, int? BreakMinutes, string? Note);

public sealed record AttendanceRosterRowDto(
    Guid? AttendanceId,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string JobTitle,
    Guid? ScheduleId,
    string ScheduleName,
    decimal ScheduledHours,
    string AttendanceType,
    decimal HoursWorked,
    string Notes,
    string Status,
    bool Editable,
    string Flag);

public sealed record AttendanceRosterDto(
    DateTime WorkDate,
    bool BranchEnabled,
    string ScopeLabel,
    List<AttendanceScheduleOptionDto> Schedules,
    List<AttendanceRosterRowDto> Rows);

public sealed record AttendanceScheduleOptionDto(
    Guid Id, string Name, string WorkDays, string WorkDaysLabel, string TimeText,
    int BreakMinutes, decimal ScheduledHours)
{
    public override string ToString() => $"{Name} · {WorkDaysLabel} · {TimeText}";
}

public sealed record SaveRosterEntryDto(
    Guid EmployeeId,
    Guid? ScheduleId,
    string? AttendanceType,
    decimal HoursWorked,
    string? Notes);

public sealed record SaveRosterDto(
    DateTime? WorkDate,
    Guid? BranchId,
    List<SaveRosterEntryDto>? Entries);

public sealed record RosterRowErrorDto(
    Guid EmployeeId, string EmployeeNumber, string EmployeeName, string Message);

public sealed record RosterSaveResultDto(
    AttendanceRosterDto Roster, int Saved, List<RosterRowErrorDto> Errors);

public sealed record RosterSubmitResultDto(
    AttendanceRosterDto Roster, int Submitted, int NotRecorded, List<RosterRowErrorDto> Errors);

// ---- Payroll DTOs ---------------------------------------------------------------------------

public sealed record PayrollContextDto(
    bool BranchEnabled,
    bool CanManage,
    bool CanApprove,
    List<PayrollBranchDto> Branches,
    string PolicyNote);

public sealed record PayrollBranchDto(Guid Id, string Code, string Name)
{
    public override string ToString() => Name;
}

public sealed record PayrollEmployeeDto(
    Guid Id,
    string EmployeeNumber,
    string EmployeeName,
    string JobTitle,
    string Department,
    string BranchName,
    string Status,
    string PayBasis,
    decimal? PayRate)
{
    public string PayBasisLabel => PayrollLabels.PayBasis(PayBasis);
}

public sealed record CompensationHistoryDto(
    Guid Id,
    string PayBasis,
    decimal? PayRate,
    DateTime EffectiveFrom,
    DateTime? EffectiveTo,
    string Note,
    string CreatedBy,
    DateTime CreatedAtUtc)
{
    public string PayBasisLabel => PayrollLabels.PayBasis(PayBasis);
}

public static class PayrollLabels
{
    public static string PayBasis(string? value) => value?.ToLowerInvariant() switch
    {
        "monthly" => "Monthly salary",
        "semi-monthly" => "Semi-monthly per run",
        "daily" => "Daily rate",
        "hourly" => "Hourly rate",
        _ => value ?? string.Empty
    };

    /// <summary>A rule's calculation type in plain words, for tables and messages.</summary>
    public static string Calculation(string? value) => value switch
    {
        "PercentOfGross" => "Percent of gross",
        "PercentOfBasic" => "Percent of basic",
        "FixedAmount" => "Fixed amount",
        "PerOvertimeHour" => "Per overtime hour",
        "ScheduledDay" => "Per scheduled day",
        "Monthly" => "Monthly salary",
        "Semi-monthly" => "Semi-monthly amount",
        "Daily" => "Daily rate",
        "Hourly" => "Hourly rate",
        _ => value ?? string.Empty
    };
}

public sealed record AddCompensationHistoryDto(
    DateTime? EffectiveFrom,
    string? PayBasis,
    decimal? PayRate,
    string? Note);

public sealed record PayrollSettingsDto(
    string PayFrequency,
    int WorkingDaysPerMonth,
    bool PaidLeaveEnabled,
    int PayDateOffsetDays,
    string PolicyNote,
    DateTime UpdatedAtUtc,
    string UpdatedBy);

public sealed record SavePayrollSettingsDto(
    string? PayFrequency,
    int WorkingDaysPerMonth,
    bool PaidLeaveEnabled,
    int PayDateOffsetDays,
    string? PolicyNote);

public sealed record PayComponentRateDto(
    Guid Id,
    DateTime EffectiveFrom,
    DateTime? EffectiveTo,
    string CalculationType,
    decimal Rate,
    string BasisNote,
    string RuleVersion);

public sealed record PayComponentDto(
    Guid Id,
    string Code,
    string Name,
    string Kind,
    bool IsStatutory,
    bool IsActive,
    int SortOrder,
    string LegalReference,
    string Notes,
    PayComponentRateDto? CurrentRate,
    List<PayComponentRateDto> Rates)
{
    public string KindLabel => Kind switch
    {
        "EmployerContribution" => "Employer contribution",
        "NonCash" => "Non-cash",
        _ => Kind
    };

    public string CurrentRateText => CurrentRate is null
        ? "No rule version"
        : $"{PayrollLabels.Calculation(CurrentRate.CalculationType)}: " +
          TenantCurrencyFormatter.FormatRuleRate(CurrentRate.Rate, CurrentRate.CalculationType);
}

public sealed record SavePayComponentDto(
    string? Code,
    string? Name,
    string? Kind,
    bool IsStatutory,
    string? LegalReference,
    string? Notes);

public sealed record AddPayComponentRateDto(
    DateTime? EffectiveFrom,
    string? CalculationType,
    decimal Rate,
    string? BasisNote,
    string? RuleVersion);

public sealed record CreatePayComponentDto(
    SavePayComponentDto Component, AddPayComponentRateDto? Rate);

public sealed record PayrollRunRowDto(
    Guid Id,
    string Number,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    DateTime PayDate,
    string Scope,
    string? BranchName,
    string Status,
    int EmployeeCount,
    decimal GrossTotal,
    decimal DeductionTotal,
    decimal NetTotal,
    int ExceptionCount,
    string CreatedBy,
    DateTime CreatedAtUtc,
    string DecisionNote,
    DateTime? PaidDate,
    string PaymentMethod,
    string PaymentReference,
    Guid? AdjustmentForRun,
    string AdjustmentNote);

public sealed record PayrollRunItemDto(
    string Code,
    string Name,
    string Kind,
    string CalculationType,
    decimal Rate,
    string BasisNote,
    string RuleVersion,
    decimal Amount,
    bool IsStatutory,
    string Note)
{
    public string KindLabel => Kind switch
    {
        "EmployerContribution" => "Employer",
        "NonCash" => "Non-cash",
        _ => Kind
    };

    /// <summary>The rule name in plain words, so the table does not show a raw option name.</summary>
    public string RuleLabel => PayrollLabels.Calculation(CalculationType);

    /// <summary>The rate shown by its calculation type: pesos, or a percentage.</summary>
    public string RateText => TenantCurrencyFormatter.FormatRuleRate(Rate, CalculationType);
}

public sealed record PayrollRunEmployeeDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string JobTitle,
    string BranchName,
    string PayBasis,
    decimal? PayRate,
    DateTime? CompensationEffectiveFrom,
    string CompensationSource,
    int DaysWorked,
    int LeaveDays,
    int AbsentDays,
    decimal HoursWorked,
    decimal OvertimeHours,
    int AttendanceRecords,
    decimal BasicPay,
    decimal OvertimePay,
    decimal OtherEarnings,
    decimal AbsenceAdjustment,
    decimal GrossPay,
    decimal Deductions,
    decimal EmployerContributions,
    decimal NetPay,
    string Status,
    string Notes,
    List<PayrollRunItemDto> Items)
{
    public string PayBasisLabel => PayrollLabels.PayBasis(PayBasis);

    public bool IsError => string.Equals(Status, "Error", StringComparison.Ordinal);
    public bool IsWarning => string.Equals(Status, "Warning", StringComparison.Ordinal);

    /// <summary>Plain words for the row, so "Error" is never shown on its own.</summary>
    public string StatusLabel => Status switch
    {
        "Error" => "Error - blocks finalizing",
        "Warning" => "Warning - review",
        "Ok" => "Ready",
        _ => Status
    };
}

public sealed record PayrollBranchSummaryDto(
    Guid? BranchId,
    string BranchName,
    int EmployeeCount,
    decimal Gross,
    decimal Deductions,
    decimal Net);

public sealed record PayrollRunEventDto(
    string EventType, string Summary, string Note, string Actor, DateTime OccurredAtUtc);

public sealed record PayrollRunDetailDto(
    PayrollRunRowDto Run,
    string PolicySnapshot,
    List<PayrollRunEmployeeDto> Employees,
    List<PayrollBranchSummaryDto> Branches,
    List<PayrollRunEventDto> Events);

public sealed record CreatePayrollRunDto(
    DateTime? PeriodStart,
    DateTime? PeriodEnd,
    DateTime? PayDate,
    string? Scope,
    Guid? BranchId,
    Guid? AdjustmentForRunId,
    string? AdjustmentNote);

public sealed record RecordPaymentDto(DateTime? PaidDate, string? Method, string? Reference);

public sealed record PayslipDto(
    string Number,
    string EmployeeName,
    string EmployeeNumber,
    string BranchName,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    string Status,
    decimal GrossPay,
    decimal Deductions,
    decimal NetPay,
    List<PayrollRunItemDto> Items);
