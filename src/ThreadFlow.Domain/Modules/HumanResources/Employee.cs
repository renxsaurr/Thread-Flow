namespace ThreadFlow.Domain.Modules.HumanResources;

/// <summary>
/// The two states an employee record can be in. Records are never deleted: an employee who
/// leaves the company is marked inactive so payroll and other history stay intact.
/// </summary>
public static class EmployeeStatus
{
    public const string Active = "Active";
    public const string Inactive = "Inactive";

    public static readonly IReadOnlyList<string> All = [Active, Inactive];

    public static bool IsKnown(string? status) =>
        All.Contains(status ?? string.Empty, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The employment arrangements offered as suggestions in the HR directory. A company can keep its
/// own wording (Seasonal, Casual, Other…), so an unknown value is stored as typed instead of being
/// folded back into "Regular".
/// </summary>
public static class EmploymentTypes
{
    public const int MaxLength = 32;

    public const string Regular = "Regular";
    public const string Probationary = "Probationary";
    public const string Contractual = "Contractual";
    public const string PartTime = "Part-time";
    public const string Intern = "Intern";
    public const string Seasonal = "Seasonal";
    public const string Casual = "Casual";

    /// <summary>The values offered in the editor; a company may still type its own.</summary>
    public static readonly IReadOnlyList<string> All =
        [Regular, Probationary, Contractual, PartTime, Intern, Seasonal, Casual];

    /// <summary>
    /// Trims the typed value and falls back to Regular only when nothing was entered. Custom
    /// wording is kept exactly as given; it is never replaced with a standard option.
    /// </summary>
    public static string Normalize(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        return trimmed.Length == 0 ? Regular : trimmed;
    }
}

/// <summary>The employee-number prefix used when the directory suggests the next staff number.</summary>
public static class EmployeeNumberFormat
{
    public const string Prefix = "EMP-";
    public const int Digits = 4;
}

/// <summary>
/// Pay basis carried on the employee record. The Payroll Officer owns these values and the
/// effective-dated pay history; processing, payslips and accounting live in the payroll module.
/// The values never appear in the HR directory or attendance screens.
/// </summary>
public static class PayBasisOptions
{
    public const string Monthly = "Monthly";
    public const string SemiMonthly = "Semi-monthly";
    public const string Daily = "Daily";
    public const string Hourly = "Hourly";

    public static readonly IReadOnlyList<string> All = [Monthly, SemiMonthly, Daily, Hourly];

    public static string Normalize(string? value) =>
        All.FirstOrDefault(option => string.Equals(option, value?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? Monthly;
}

/// <summary>The kinds of change the HR workspace records against an employee.</summary>
public static class EmployeeAuditEventTypes
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string StatusChanged = "StatusChanged";
    public const string CompensationChanged = "CompensationChanged";
    public const string ScheduleChanged = "ScheduleChanged";
}

/// <summary>
/// A person's employment record inside one tenant. Login accounts are separate: an employee can
/// exist here without ever being invited to the application.
/// Department, job title and employment type are free text owned by the company; they are not
/// tied to the application's login roles.
/// </summary>
public sealed class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The company's own staff number. Unique inside the tenant database.</summary>
    public string EmployeeNumber { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;

    /// <summary>Optional: an employee may not belong to a named department.</summary>
    public string Department { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public string EmploymentType { get; set; } = EmploymentTypes.Regular;
    public DateTime HireDate { get; set; }

    /// <summary>Active or Inactive. Inactive records are kept for history.</summary>
    public string Status { get; set; } = EmployeeStatus.Active;

    /// <summary>The effective last day of employment, set when the person becomes inactive.</summary>
    public DateTime? EndDate { get; set; }

    /// <summary>
    /// The branch the person works at. Medium-plan tenants assign every employee to a branch;
    /// Small-plan tenants have a single branch and leave this empty.
    /// </summary>
    public Guid? BranchId { get; set; }

    /// <summary>Monthly, Semi-monthly, Daily or Hourly, for a later Payroll module.</summary>
    public string PayBasis { get; set; } = PayBasisOptions.Monthly;
    public decimal? PayRate { get; set; }

    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// One notable change to an employee record: who changed what, and when. The summary names the
/// fields that changed and never repeats contact details or rates.
/// </summary>
public sealed class EmployeeAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string EventType { get; set; } = EmployeeAuditEventTypes.Updated;
    public string Summary { get; set; } = string.Empty;
    public Guid? ActorUserId { get; set; }
    public string Actor { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
