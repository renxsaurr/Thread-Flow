namespace ThreadFlow.Domain.Modules.Payroll;

/// <summary>
/// Company-level payroll setup. These are policy choices, not statutory values. Assigned employee
/// work schedules determine scheduled days; pay frequency determines the amount per payroll run.
/// </summary>
public sealed class PayrollSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Monthly or Semi-monthly; the value used when a run's period is interpreted.</summary>
    public string PayFrequency { get; set; } = "Monthly";

    /// <summary>
    /// Legacy compatibility value retained for existing settings records and API clients. Current
    /// payroll calculations use each employee's effective-dated work schedule instead.
    /// </summary>
    public int WorkingDaysPerMonth { get; set; } = 22;

    /// <summary>Whether approved leave days are paid at the base daily rate.</summary>
    public bool PaidLeaveEnabled { get; set; } = true;

    /// <summary>Days after the period end that payroll should be released.</summary>
    public int PayDateOffsetDays { get; set; } = 5;

    /// <summary>The fiscal/legal note shown on every payroll run.</summary>
    public string PolicyNote { get; set; } = string.Empty;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string UpdatedBy { get; set; } = string.Empty;
}

public static class PayComponentKinds
{
    public const string Earning = "Earning";
    public const string Deduction = "Deduction";

    /// <summary>Paid by the company on top of net pay; never deducted from the employee.</summary>
    public const string EmployerContribution = "EmployerContribution";

    /// <summary>Informational benefit with no cash movement, such as leave credits.</summary>
    public const string NonCash = "NonCash";

    public static readonly IReadOnlyList<string> All =
        [Earning, Deduction, EmployerContribution, NonCash];

    public static bool IsKnown(string? value) =>
        All.Contains(value ?? string.Empty, StringComparer.OrdinalIgnoreCase);
}

public static class PayComponentCalculationTypes
{
    /// <summary>A percentage of the employee's gross earnings for the period.</summary>
    public const string PercentOfGross = "PercentOfGross";

    /// <summary>A percentage of the employee's basic earnings for the period.</summary>
    public const string PercentOfBasic = "PercentOfBasic";

    /// <summary>A fixed amount per payroll period.</summary>
    public const string FixedAmount = "FixedAmount";

    /// <summary>A rate per approved overtime hour.</summary>
    public const string PerOvertimeHour = "PerOvertimeHour";

    public static readonly IReadOnlyList<string> All =
        [PercentOfGross, PercentOfBasic, FixedAmount, PerOvertimeHour];
}

/// <summary>
/// An earning or deduction category the company uses. Statutory categories are marked so the
/// screen can show them apart from company deductions and employer contributions.
/// </summary>
public sealed class PayComponent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = PayComponentKinds.Deduction;
    public bool IsStatutory { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>The agency or law the rule comes from when it is statutory.</summary>
    public string LegalReference { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}

/// <summary>
/// One effective-dated version of a component's rule. A run stores the version it used, so a
/// later change never rewrites an approved run. Values are entered by the company from current
/// official guidance; nothing is hard-coded here.
/// </summary>
public sealed class PayComponentRate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ComponentId { get; set; }
    public DateTime EffectiveFrom { get; set; }

    /// <summary>Null means this version is still in force.</summary>
    public DateTime? EffectiveTo { get; set; }

    public string CalculationType { get; set; } = PayComponentCalculationTypes.PercentOfGross;
    public decimal Rate { get; set; }

    /// <summary>Free text describing the basis, brackets or scope used for this version.</summary>
    public string BasisNote { get; set; } = string.Empty;

    /// <summary>Short, human-readable rule version, e.g. "SSS 2025 schedule v1".</summary>
    public string RuleVersion { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}

/// <summary>
/// Effective-dated pay so a past period is calculated with the rate that applied then. The
/// employee's current pay fields stay in place; this is the history payroll reads.
/// </summary>
public sealed class EmployeeCompensationHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string PayBasis { get; set; } = "Monthly";
    public decimal? PayRate { get; set; }
    public DateTime EffectiveFrom { get; set; }

    /// <summary>Null while this is the current version.</summary>
    public DateTime? EffectiveTo { get; set; }

    public string Note { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}

public static class PayrollRunStatuses
{
    public const string Draft = "Draft";
    public const string ForApproval = "ForApproval";
    public const string Returned = "Returned";
    public const string Approved = "Approved";
    public const string Finalized = "Finalized";
    public const string Paid = "Paid";
    public const string Closed = "Closed";

    public static readonly IReadOnlyList<string> All =
        [Draft, ForApproval, Returned, Approved, Finalized, Paid, Closed];

    /// <summary>Draft and Returned runs can be recalculated by the Payroll Officer.</summary>
    public static bool IsEditable(string? value) =>
        string.Equals(value, Draft, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, Returned, StringComparison.OrdinalIgnoreCase);

    /// <summary>New finalized runs and previously owner-approved runs can proceed to payment.</summary>
    public static bool IsFinalized(string? value) =>
        string.Equals(value, Finalized, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, Approved, StringComparison.OrdinalIgnoreCase);
}

public static class PayrollRunScopes
{
    public const string Company = "Company";
    public const string Branch = "Branch";

    public static readonly IReadOnlyList<string> All = [Company, Branch];
}

public static class PayrollAuditEventTypes
{
    public const string Created = "Created";
    public const string Calculated = "Calculated";
    public const string Submitted = "Submitted";
    public const string Approved = "Approved";
    public const string Finalized = "Finalized";
    public const string Returned = "Returned";
    public const string PaymentRecorded = "PaymentRecorded";
    public const string Closed = "Closed";
}

public static class PayrollEmployeeStatuses
{
    public const string Ok = "Ok";
    public const string Warning = "Warning";
    public const string Error = "Error";
}

/// <summary>A payroll period and the money it produced. Totals are stored beside the detail.</summary>
public sealed class PayrollRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public DateTime PayDate { get; set; }
    public string Scope { get; set; } = PayrollRunScopes.Company;
    public Guid? BranchId { get; set; }
    public string Status { get; set; } = PayrollRunStatuses.Draft;

    public int EmployeeCount { get; set; }
    public decimal GrossTotal { get; set; }
    public decimal DeductionTotal { get; set; }
    public decimal EmployerContributionTotal { get; set; }
    public decimal NetTotal { get; set; }
    public int ExceptionCount { get; set; }

    /// <summary>The settings and rule versions the calculation used, kept with the run.</summary>
    public string PolicySnapshot { get; set; } = string.Empty;

    public Guid CreatedByUserId { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public Guid? SubmittedByUserId { get; set; }
    public string SubmittedBy { get; set; } = string.Empty;
    public DateTime? SubmittedAtUtc { get; set; }

    public Guid? DecidedByUserId { get; set; }
    public string DecidedBy { get; set; } = string.Empty;
    public DateTime? DecidedAtUtc { get; set; }
    public string DecisionNote { get; set; } = string.Empty;

    public DateTime? PaidDate { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentReference { get; set; } = string.Empty;
    public Guid? PaidByUserId { get; set; }
    public string PaidBy { get; set; } = string.Empty;
    public DateTime? PaidAtUtc { get; set; }

    public Guid? ClosedByUserId { get; set; }
    public string ClosedBy { get; set; } = string.Empty;
    public DateTime? ClosedAtUtc { get; set; }

    /// <summary>
    /// Set when this run carries audited adjustments for an already closed run instead of
    /// editing that closed run.
    /// </summary>
    public Guid? AdjustmentForRunId { get; set; }
    public string AdjustmentNote { get; set; } = string.Empty;

    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// One employee's calculation inside a run, with the exact inputs it was based on. Keeping the
/// inputs is what makes the result traceable after compensation or attendance later changes.
/// </summary>
public sealed class PayrollRunEmployee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public Guid EmployeeId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public Guid? BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;

    public string PayBasis { get; set; } = string.Empty;
    public decimal? PayRate { get; set; }
    public DateTime? CompensationEffectiveFrom { get; set; }
    public string CompensationSource { get; set; } = string.Empty;

    public int PeriodDays { get; set; }
    public int DaysWorked { get; set; }
    public int LeaveDays { get; set; }
    public int AbsentDays { get; set; }
    public decimal HoursWorked { get; set; }
    public decimal OvertimeHours { get; set; }
    public int AttendanceRecords { get; set; }
    public decimal BasicPay { get; set; }
    public decimal OvertimePay { get; set; }
    public decimal OtherEarnings { get; set; }
    public decimal AbsenceAdjustment { get; set; }
    public decimal GrossPay { get; set; }
    public decimal Deductions { get; set; }
    public decimal EmployerContributions { get; set; }
    public decimal NetPay { get; set; }

    public string Status { get; set; } = PayrollEmployeeStatuses.Ok;
    public string Notes { get; set; } = string.Empty;
}

/// <summary>
/// One traceable line of an employee's payroll: the component, the rate version and the amount.
/// Employer contributions are kept separate from deductions by their kind.
/// </summary>
public sealed class PayrollRunItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunEmployeeId { get; set; }
    public Guid? ComponentId { get; set; }
    public Guid? ComponentRateId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = PayComponentKinds.Earning;
    public string CalculationType { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public string BasisNote { get; set; } = string.Empty;
    public string RuleVersion { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public bool IsStatutory { get; set; }
    public string Note { get; set; } = string.Empty;
}

/// <summary>One step in a payroll run's life, naming the person and the reason.</summary>
public sealed class PayrollRunEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public string EventType { get; set; } = PayrollAuditEventTypes.Created;
    public string Summary { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public Guid? ActorUserId { get; set; }
    public string Actor { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
