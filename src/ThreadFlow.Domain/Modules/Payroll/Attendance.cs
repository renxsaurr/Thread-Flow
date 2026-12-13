namespace ThreadFlow.Domain.Modules.Payroll;

/// <summary>
/// The attendance types a recorder can choose. Present and Late mean the person worked;
/// Absent and Leave mean no work happened, and Holiday is a paid company holiday.
/// </summary>
public static class AttendanceTypes
{
    public const string Present = "Present";
    public const string Late = "Late";
    public const string Absent = "Absent";
    public const string Leave = "Leave";
    public const string Holiday = "Holiday";

    public static readonly IReadOnlyList<string> All = [Present, Late, Absent, Leave, Holiday];

    public static bool IsKnown(string? value) =>
        All.Contains(value ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    /// <summary>Types that count towards a worked day and base earnings.</summary>
    public static bool IsWorked(string? value) =>
        string.Equals(value, Present, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, Late, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, Holiday, StringComparison.OrdinalIgnoreCase);

    public static bool IsPaidLeave(string? value) =>
        string.Equals(value, Leave, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The review states of one daily attendance entry. Draft and Returned are the only editable
/// states; Submitted waits for HR, Approved is accepted, and Locked belongs to payroll and can
/// only change through the audited correction flow.
/// </summary>
public static class AttendanceStatuses
{
    public const string Draft = "Draft";
    public const string Submitted = "Submitted";
    public const string Returned = "Returned";
    public const string Approved = "Approved";
    public const string Locked = "Locked";

    public static readonly IReadOnlyList<string> All = [Draft, Submitted, Returned, Approved, Locked];

    public static bool IsKnown(string? value) =>
        All.Contains(value ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    public static bool IsEditable(string? value) =>
        string.Equals(value, Draft, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, Returned, StringComparison.OrdinalIgnoreCase);
}

public static class AttendanceAuditEventTypes
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Submitted = "Submitted";
    public const string Returned = "Returned";
    public const string Approved = "Approved";
    public const string Locked = "Locked";
    public const string CorrectionRequested = "CorrectionRequested";
    public const string CorrectionApplied = "CorrectionApplied";
    public const string CorrectionRejected = "CorrectionRejected";
}

public static class AttendanceCorrectionStatuses
{
    public const string Pending = "Pending";
    public const string Applied = "Applied";
    public const string Rejected = "Rejected";
}

/// <summary>
/// One person's attendance for one work date. Times are stored as clock times on that date so a
/// night shift can still be read; the calculator turns them into hours with the break removed.
/// </summary>
public sealed class AttendanceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }

    /// <summary>
    /// The branch the entry belongs to. Set from the employee for Tenant C and left null for
    /// plans without branches.
    /// </summary>
    public Guid? BranchId { get; set; }

    public DateTime WorkDate { get; set; }

    /// <summary>Selected reusable schedule name, copied onto the attendance record for history.</summary>
    public string WorkScheduleName { get; set; } = string.Empty;

    /// <summary>Actual hours entered by HR; avoids requiring clock-in/out hardware or manual times.</summary>
    public decimal HoursWorked { get; set; }

    /// <summary>The rostered shift, used to spot exceptions; both may be empty.</summary>
    public TimeSpan? ScheduledStart { get; set; }
    public TimeSpan? ScheduledEnd { get; set; }

    /// <summary>Actual clock-in and clock-out. Recorded manually; no biometric clock here.</summary>
    public DateTime? TimeIn { get; set; }
    public DateTime? TimeOut { get; set; }

    public int BreakMinutes { get; set; }
    public string AttendanceType { get; set; } = AttendanceTypes.Present;
    public decimal OvertimeHours { get; set; }
    public string Notes { get; set; } = string.Empty;

    public string Status { get; set; } = AttendanceStatuses.Draft;

    public Guid? SubmittedByUserId { get; set; }
    public string SubmittedBy { get; set; } = string.Empty;
    public DateTime? SubmittedAtUtc { get; set; }

    public Guid? ReviewedByUserId { get; set; }
    public string ReviewedBy { get; set; } = string.Empty;
    public DateTime? ReviewedAtUtc { get; set; }
    public string ReviewNote { get; set; } = string.Empty;

    public Guid? LockedByUserId { get; set; }
    public string LockedBy { get; set; } = string.Empty;
    public DateTime? LockedAtUtc { get; set; }

    /// <summary>The payroll run that took this entry; kept so a paid run can be traced back.</summary>
    public Guid? PayrollRunId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string UpdatedBy { get; set; } = string.Empty;

    /// <summary>Changed on every write so two reviewers cannot lock stale values.</summary>
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// A proposed correction to a locked entry. The locked row itself is never edited: the values
/// live here, HR decides, and payroll reads the latest applied correction.
/// </summary>
public sealed class AttendanceCorrection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AttendanceId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid? BranchId { get; set; }

    public DateTime WorkDate { get; set; }
    public DateTime? TimeIn { get; set; }
    public DateTime? TimeOut { get; set; }
    public TimeSpan? ScheduledStart { get; set; }
    public TimeSpan? ScheduledEnd { get; set; }
    public int BreakMinutes { get; set; }
    public string AttendanceType { get; set; } = AttendanceTypes.Present;
    public decimal OvertimeHours { get; set; }
    public string Notes { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    public string Status { get; set; } = AttendanceCorrectionStatuses.Pending;
    public Guid RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? DecidedByUserId { get; set; }
    public string DecidedBy { get; set; } = string.Empty;
    public DateTime? DecidedAtUtc { get; set; }
    public string DecisionNote { get; set; } = string.Empty;
    public DateTime? AppliedAtUtc { get; set; }
}

/// <summary>One step in an attendance record's review and correction history.</summary>
public sealed class AttendanceAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AttendanceId { get; set; }
    public string EventType { get; set; } = AttendanceAuditEventTypes.Updated;
    public string Summary { get; set; } = string.Empty;
    public Guid? ActorUserId { get; set; }
    public string Actor { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
