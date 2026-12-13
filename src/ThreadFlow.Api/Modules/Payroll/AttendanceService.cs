using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.HumanResources;
using ThreadFlow.Domain.Modules.Payroll;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.Payroll;

/// <summary>Who is calling and what they may do, resolved from the authenticated token.</summary>
public sealed record PayrollActor(
    Guid? UserId,
    string Name,
    string Role,
    Guid? BranchId = null,
    bool BranchEnabled = false)
{
    public bool IsHr => string.Equals(Role, "HROfficer", StringComparison.OrdinalIgnoreCase);
    public bool IsPayroll => string.Equals(Role, "PayrollOfficer", StringComparison.OrdinalIgnoreCase);
    public bool IsOwner => string.Equals(Role, "TenantOwnerManager", StringComparison.OrdinalIgnoreCase);
    public bool IsBranchManager => string.Equals(Role, "BranchManager", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The attendance window a caller may see. HR is limited to its assigned branch in Tenant C;
/// the Tenant Owner can read the whole company or choose a branch.
/// </summary>
public sealed record AttendanceAccess(
    bool BranchEnabled,
    bool CompanyWide,
    Guid? BranchId,
    bool CanRecord)
{
    public bool AllowsBranch(Guid? branchId) =>
        CompanyWide || (BranchId is Guid own && branchId == own);
}

public sealed record AttendanceBranchOption(Guid Id, string Code, string Name);
public sealed record AttendanceEmployeeOption(
    Guid Id, string EmployeeNumber, string FullName, Guid? BranchId, string BranchName, string AssignedSchedule);
public sealed record AttendanceContext(
    bool BranchEnabled, bool CanRecord, string ScopeLabel, string BranchName);
public sealed record AttendanceOptions(
    bool BranchEnabled,
    IReadOnlyList<AttendanceBranchOption> Branches,
    IReadOnlyList<AttendanceEmployeeOption> Employees,
    IReadOnlyList<string> Statuses,
    IReadOnlyList<string> Types);
public sealed record AttendanceQuery(DateTime From, DateTime To, Guid? BranchId, Guid? EmployeeId, string? Status);
public sealed record AttendanceRow(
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
    decimal WorkedHours);
public sealed record AttendanceAuditEntry(string EventType, string Summary, string Actor, DateTime OccurredAtUtc);
public sealed record AttendanceCorrectionRow(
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
    string DecisionNote);
public sealed record AttendanceDetail(
    AttendanceRow Row,
    IReadOnlyList<AttendanceAuditEntry> History,
    IReadOnlyList<AttendanceCorrectionRow> Corrections);
public sealed record SaveAttendanceCommand(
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
public sealed record ReviewAttendanceCommand(bool Approve, string? Note);
public sealed record AttendanceCorrectionCommand(string? Reason, SaveAttendanceCommand? Values);

/// <summary>
/// Daily attendance and its review. The tenant database is already isolated per tenant, so
/// nothing here accepts a tenant id; branch scope is enforced from the caller's access record
/// before any row is read or written.
/// </summary>
public sealed class AttendanceService(TenantDbContext db)
{
    public const int MaxPeriodDays = 62;
    private const int MaxBreakMinutes = 720;
    private const decimal MaxOvertimeHours = 24m;

    public async Task<AttendanceContext> GetContextAsync(
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        var branchName = access.BranchEnabled
            ? access.BranchId is Guid branchId
                ? await db.Branches.AsNoTracking()
                    .Where(branch => branch.Id == branchId)
                    .Select(branch => branch.Name)
                    .SingleOrDefaultAsync(cancellationToken) ?? "Assigned branch"
                : "All branches"
            : "Company";

        return new AttendanceContext(
            access.BranchEnabled,
            access.CanRecord,
            access.CompanyWide ? "Company-wide" : branchName,
            branchName);
    }

    public async Task<AttendanceOptions> GetOptionsAsync(
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        var branches = access.BranchEnabled && access.CompanyWide
            ? await db.Branches.AsNoTracking()
                .Where(branch => branch.IsActive)
                .OrderBy(branch => branch.Name)
                .Select(branch => new AttendanceBranchOption(branch.Id, branch.Code, branch.Name))
                .ToListAsync(cancellationToken)
            : [];

        var employees = db.Employees.AsNoTracking()
            .Where(employee => employee.Status == EmployeeStatus.Active);

        if (access.BranchEnabled && !access.CompanyWide)
            employees = employees.Where(employee => employee.BranchId == access.BranchId);

        var rows = await employees
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .Select(employee => new
            {
                employee.Id,
                employee.EmployeeNumber,
                employee.FirstName,
                employee.LastName,
                employee.BranchId
            })
            .ToListAsync(cancellationToken);

        var names = await BranchNamesAsync(cancellationToken);
        var employeeIds = rows.Select(row => row.Id).ToArray();
        var today = DateTime.Today;
        var currentAssignments = await db.EmployeeWorkSchedules.AsNoTracking()
            .Where(schedule => employeeIds.Contains(schedule.EmployeeId) &&
                schedule.EffectiveFrom <= today && (schedule.EffectiveTo == null || schedule.EffectiveTo >= today))
            .OrderByDescending(schedule => schedule.EffectiveFrom)
            .Select(schedule => new { schedule.EmployeeId, schedule.TemplateName })
            .ToListAsync(cancellationToken);
        var assignedScheduleByEmployee = currentAssignments
            .GroupBy(schedule => schedule.EmployeeId)
            .ToDictionary(group => group.Key, group => group.First().TemplateName);

        return new AttendanceOptions(
            access.BranchEnabled,
            branches,
            rows.Select(row => new AttendanceEmployeeOption(
                row.Id,
                row.EmployeeNumber,
                $"{row.FirstName} {row.LastName}".Trim(),
                row.BranchId,
                row.BranchId is Guid id ? names.GetValueOrDefault(id, "Branch removed") : "Company",
                assignedScheduleByEmployee.GetValueOrDefault(row.Id, string.Empty)))
                .ToList(),
            AttendanceStatuses.All,
            AttendanceTypes.All);
    }

    public async Task<IReadOnlyList<AttendanceRow>> GetPageAsync(
        AttendanceQuery query,
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = NormalizePeriod(query.From, query.To);

        var records = db.AttendanceRecords.AsNoTracking()
            .Where(record => record.WorkDate >= from && record.WorkDate <= to);

        records = ApplyScope(records, access, query.BranchId);

        if (query.EmployeeId is Guid employeeId)
            records = records.Where(record => record.EmployeeId == employeeId);

        if (!string.IsNullOrWhiteSpace(query.Status) && AttendanceStatuses.IsKnown(query.Status))
        {
            var status = query.Status.Trim();
            records = records.Where(record => record.Status == status);
        }

        var rows = await (
            from record in records
            join employee in db.Employees.AsNoTracking() on record.EmployeeId equals employee.Id
            orderby record.WorkDate descending, employee.LastName, employee.FirstName
            select new
            {
                record,
                employee.EmployeeNumber,
                employee.FirstName,
                employee.LastName,
                employee.JobTitle
            }).ToListAsync(cancellationToken);

        var branchNames = await BranchNamesAsync(cancellationToken);
        var pending = await db.AttendanceCorrections.AsNoTracking()
            .Where(correction => correction.Status == AttendanceCorrectionStatuses.Pending)
            .Select(correction => correction.AttendanceId)
            .ToListAsync(cancellationToken);
        var pendingIds = pending.ToHashSet();

        return rows.Select(row => ToRow(
            row.record,
            row.EmployeeNumber,
            $"{row.FirstName} {row.LastName}".Trim(),
            row.JobTitle,
            branchNames,
            pendingIds.Contains(row.record.Id))).ToList();
    }

    public async Task<AttendanceDetail?> GetAsync(
        Guid id,
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        var detail = await (
            from record in db.AttendanceRecords.AsNoTracking()
            join employee in db.Employees.AsNoTracking() on record.EmployeeId equals employee.Id
            where record.Id == id
            select new
            {
                record,
                employee.EmployeeNumber,
                employee.FirstName,
                employee.LastName,
                employee.JobTitle
            }).SingleOrDefaultAsync(cancellationToken);

        if (detail is null || !access.AllowsBranch(detail.record.BranchId))
            return null;

        var history = await db.AttendanceAuditEvents.AsNoTracking()
            .Where(entry => entry.AttendanceId == id)
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .Select(entry => new AttendanceAuditEntry(
                entry.EventType, entry.Summary, entry.Actor, entry.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        var corrections = await db.AttendanceCorrections.AsNoTracking()
            .Where(correction => correction.AttendanceId == id)
            .OrderByDescending(correction => correction.RequestedAtUtc)
            .Select(correction => new AttendanceCorrectionRow(
                correction.Id,
                correction.WorkDate,
                correction.TimeIn,
                correction.TimeOut,
                correction.BreakMinutes,
                correction.AttendanceType,
                correction.OvertimeHours,
                correction.Notes,
                correction.Reason,
                correction.Status,
                correction.RequestedBy,
                correction.RequestedAtUtc,
                correction.DecidedBy,
                correction.DecidedAtUtc,
                correction.DecisionNote))
            .ToListAsync(cancellationToken);

        var pending = corrections.Any(correction => correction.Status == AttendanceCorrectionStatuses.Pending);
        var names = await BranchNamesAsync(cancellationToken);

        return new AttendanceDetail(
            ToRow(
                detail.record,
                detail.EmployeeNumber,
                $"{detail.FirstName} {detail.LastName}".Trim(),
                detail.JobTitle,
                names,
                pending),
            history,
            corrections);
    }

    public async Task<IReadOnlyList<AttendanceAuditEntry>> GetHistoryAsync(
        Guid id,
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        var record = await db.AttendanceRecords.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (record is null || !access.AllowsBranch(record.BranchId))
            return [];

        return await db.AttendanceAuditEvents.AsNoTracking()
            .Where(entry => entry.AttendanceId == id)
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .Select(entry => new AttendanceAuditEntry(
                entry.EventType, entry.Summary, entry.Actor, entry.OccurredAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<AttendanceDetail> CreateAsync(
        SaveAttendanceCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("You are not allowed to record attendance.");

        var normalized = await NormalizeAsync(command, access, existing: null, cancellationToken);
        var duplicate = await db.AttendanceRecords.AsNoTracking().AnyAsync(
            record => record.EmployeeId == normalized.EmployeeId &&
                record.WorkDate == normalized.WorkDate,
            cancellationToken);
        if (duplicate)
        {
            throw new ArgumentException(
                "An attendance entry already exists for this employee on that date. Edit the existing entry.");
        }

        var now = DateTime.UtcNow;
        var record = new AttendanceRecord
        {
            EmployeeId = normalized.EmployeeId,
            BranchId = normalized.BranchId,
            WorkDate = normalized.WorkDate,
            HoursWorked = WorkedHours(normalized.TimeIn, normalized.TimeOut, normalized.BreakMinutes),
            ScheduledStart = command.ScheduledStart,
            ScheduledEnd = command.ScheduledEnd,
            TimeIn = normalized.TimeIn,
            TimeOut = normalized.TimeOut,
            BreakMinutes = normalized.BreakMinutes,
            AttendanceType = normalized.AttendanceType,
            OvertimeHours = normalized.OvertimeHours,
            Notes = normalized.Notes,
            Status = AttendanceStatuses.Draft,
            CreatedAtUtc = now,
            CreatedBy = ActorName(actor),
            UpdatedAtUtc = now,
            UpdatedBy = ActorName(actor)
        };

        db.AttendanceRecords.Add(record);
        AddAudit(record.Id, AttendanceAuditEventTypes.Created,
            $"Draft entry for {record.WorkDate:yyyy-MM-dd} ({record.AttendanceType}).", actor, now);
        await SaveAsync(cancellationToken);

        return await GetAsync(record.Id, access, cancellationToken)
            ?? throw new InvalidOperationException("The attendance entry could not be read back.");
    }

    public async Task<AttendanceDetail> UpdateAsync(
        Guid id,
        SaveAttendanceCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("You are not allowed to edit attendance.");

        var record = await db.AttendanceRecords
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The attendance entry does not exist.");

        if (!access.AllowsBranch(record.BranchId))
            throw new UnauthorizedAccessException("That attendance entry belongs to another branch.");

        if (string.Equals(record.Status, AttendanceStatuses.Locked, StringComparison.Ordinal) ||
            string.Equals(record.Status, AttendanceStatuses.Approved, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Reviewed attendance cannot be edited. Use the correction flow instead.");
        }

        if (!AttendanceStatuses.IsEditable(record.Status))
            throw new InvalidOperationException("Only draft or returned entries can be edited.");

        var normalized = await NormalizeAsync(command, access, record, cancellationToken);
        if (record.EmployeeId != normalized.EmployeeId || record.WorkDate != normalized.WorkDate)
        {
            var duplicate = await db.AttendanceRecords.AsNoTracking().AnyAsync(
                other => other.Id != id &&
                    other.EmployeeId == normalized.EmployeeId &&
                    other.WorkDate == normalized.WorkDate,
                cancellationToken);
            if (duplicate)
                throw new ArgumentException("Another entry already exists for that employee and date.");
        }

        record.EmployeeId = normalized.EmployeeId;
        record.BranchId = normalized.BranchId;
        record.WorkDate = normalized.WorkDate;
        record.HoursWorked = WorkedHours(normalized.TimeIn, normalized.TimeOut, normalized.BreakMinutes);
        record.ScheduledStart = command.ScheduledStart;
        record.ScheduledEnd = command.ScheduledEnd;
        record.TimeIn = normalized.TimeIn;
        record.TimeOut = normalized.TimeOut;
        record.BreakMinutes = normalized.BreakMinutes;
        record.AttendanceType = normalized.AttendanceType;
        record.OvertimeHours = normalized.OvertimeHours;
        record.Notes = normalized.Notes;
        record.Status = AttendanceStatuses.Draft;
        record.ReviewNote = string.Empty;
        record.UpdatedAtUtc = DateTime.UtcNow;
        record.UpdatedBy = ActorName(actor);

        AddAudit(id, AttendanceAuditEventTypes.Updated,
            $"Entry changed for {record.WorkDate:yyyy-MM-dd} ({record.AttendanceType}).", actor,
            record.UpdatedAtUtc);
        await SaveAsync(cancellationToken);

        return await GetAsync(id, access, cancellationToken)
            ?? throw new InvalidOperationException("The attendance entry could not be read back.");
    }

    public async Task<AttendanceDetail> SubmitAsync(
        Guid id,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("You are not allowed to submit attendance.");

        var record = await LoadForWriteAsync(id, access, cancellationToken);
        if (!AttendanceStatuses.IsEditable(record.Status))
        {
            throw new InvalidOperationException(
                string.Equals(record.Status, AttendanceStatuses.Submitted, StringComparison.Ordinal)
                    ? "This entry is already waiting for review."
                    : "This entry is already reviewed and cannot be resubmitted.");
        }

        RequireSubmittable(record);

        var now = DateTime.UtcNow;
        record.Status = AttendanceStatuses.Submitted;
        record.SubmittedByUserId = actor.UserId;
        record.SubmittedBy = ActorName(actor);
        record.SubmittedAtUtc = now;
        record.UpdatedAtUtc = now;
        record.UpdatedBy = ActorName(actor);

        AddAudit(id, AttendanceAuditEventTypes.Submitted,
            $"Submitted for review ({record.WorkDate:yyyy-MM-dd}).", actor, now);
        await SaveAsync(cancellationToken);

        return await GetAsync(id, access, cancellationToken)
            ?? throw new InvalidOperationException("The attendance entry could not be read back.");
    }

    /// <summary>Submits every draft or returned entry for a period in one audited action.</summary>
    public async Task<int> SubmitPeriodAsync(
        AttendanceQuery query,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("You are not allowed to submit attendance.");

        var (from, to) = NormalizePeriod(query.From, query.To);
        var records = db.AttendanceRecords
            .Where(record => record.WorkDate >= from && record.WorkDate <= to &&
                (record.Status == AttendanceStatuses.Draft || record.Status == AttendanceStatuses.Returned));

        records = ApplyScope(records, access, query.BranchId);
        if (query.EmployeeId is Guid employeeId)
            records = records.Where(record => record.EmployeeId == employeeId);

        var rows = await records.ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var submitted = 0;

        foreach (var record in rows)
        {
            try
            {
                RequireSubmittable(record);
            }
            catch (ArgumentException)
            {
                continue;
            }

            record.Status = AttendanceStatuses.Submitted;
            record.SubmittedByUserId = actor.UserId;
            record.SubmittedBy = ActorName(actor);
            record.SubmittedAtUtc = now;
            record.UpdatedAtUtc = now;
            record.UpdatedBy = ActorName(actor);
            AddAudit(record.Id, AttendanceAuditEventTypes.Submitted,
                $"Submitted for review ({record.WorkDate:yyyy-MM-dd}).", actor, now);
            submitted++;
        }

        await SaveAsync(cancellationToken);
        return submitted;
    }

    /// <summary>HR accepts or returns one submitted entry, always with an audit entry.</summary>
    public async Task<AttendanceDetail> ReviewAsync(
        Guid id,
        ReviewAttendanceCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("Only an HR Officer can review attendance.");

        var record = await LoadForWriteAsync(id, access, cancellationToken);
        if (!string.Equals(record.Status, AttendanceStatuses.Submitted, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only submitted entries can be reviewed.");
        }

        var note = command.Note?.Trim() ?? string.Empty;
        if (note.Length > 1000)
            throw new ArgumentException("The review note must be 1000 characters or fewer.");
        if (!command.Approve && note.Length == 0)
            throw new ArgumentException("Enter a reason so the recorder knows what to correct.");

        var now = DateTime.UtcNow;
        record.ReviewedByUserId = actor.UserId;
        record.ReviewedBy = ActorName(actor);
        record.ReviewedAtUtc = now;
        record.ReviewNote = note;
        record.UpdatedAtUtc = now;
        record.UpdatedBy = ActorName(actor);

        if (command.Approve)
        {
            record.Status = AttendanceStatuses.Approved;
            AddAudit(id, AttendanceAuditEventTypes.Approved,
                $"Approved for {record.WorkDate:yyyy-MM-dd}.", actor, now, note);
        }
        else
        {
            record.Status = AttendanceStatuses.Returned;
            AddAudit(id, AttendanceAuditEventTypes.Returned,
                $"Returned for correction ({record.WorkDate:yyyy-MM-dd}).", actor, now, note);
        }

        await SaveAsync(cancellationToken);
        return await GetAsync(id, access, cancellationToken)
            ?? throw new InvalidOperationException("The attendance entry could not be read back.");
    }

    /// <summary>Locks approved attendance so payroll can use it; the values stop changing here.</summary>
    public async Task<AttendanceDetail> LockAsync(
        Guid id,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("Only an HR Officer can lock attendance.");

        var record = await LoadForWriteAsync(id, access, cancellationToken);
        if (string.Equals(record.Status, AttendanceStatuses.Locked, StringComparison.Ordinal))
            return await GetAsync(id, access, cancellationToken)
                ?? throw new InvalidOperationException("The attendance entry could not be read back.");

        if (!string.Equals(record.Status, AttendanceStatuses.Approved, StringComparison.Ordinal))
            throw new InvalidOperationException("Only approved attendance can be locked.");

        var now = DateTime.UtcNow;
        record.Status = AttendanceStatuses.Locked;
        record.LockedByUserId = actor.UserId;
        record.LockedBy = ActorName(actor);
        record.LockedAtUtc = now;
        record.UpdatedAtUtc = now;
        record.UpdatedBy = ActorName(actor);
        AddAudit(id, AttendanceAuditEventTypes.Locked,
            $"Locked for payroll ({record.WorkDate:yyyy-MM-dd}).", actor, now);

        await SaveAsync(cancellationToken);
        return await GetAsync(id, access, cancellationToken)
            ?? throw new InvalidOperationException("The attendance entry could not be read back.");
    }

    /// <summary>
    /// Asks for a change to reviewed or locked attendance. The original row is never edited; a
    /// correction record holds the proposed values until HR decides.
    /// </summary>
    public async Task<AttendanceDetail> RequestCorrectionAsync(
        Guid id,
        AttendanceCorrectionCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("You are not allowed to request attendance corrections.");

        var record = await LoadForWriteAsync(id, access, cancellationToken);
        if (!string.Equals(record.Status, AttendanceStatuses.Locked, StringComparison.Ordinal) &&
            !string.Equals(record.Status, AttendanceStatuses.Approved, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Only approved or locked attendance needs the correction flow; edit the entry instead.");
        }

        var pending = await db.AttendanceCorrections.AnyAsync(
            correction => correction.AttendanceId == id &&
                correction.Status == AttendanceCorrectionStatuses.Pending,
            cancellationToken);
        if (pending)
            throw new InvalidOperationException("A correction for this entry is already waiting for review.");

        var reason = command.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > 1000)
            throw new ArgumentException("Describe why the attendance needs correcting.");

        var values = command.Values ?? throw new ArgumentException("Enter the corrected attendance values.");
        var normalized = await NormalizeAsync(values, access, record, cancellationToken);

        // A correction fixes the times or type of one existing day; it never moves the entry to
        // another person or date, which would be a new entry instead.
        if (normalized.EmployeeId != record.EmployeeId || normalized.WorkDate != record.WorkDate)
            throw new ArgumentException("A correction keeps the same employee and work date.");

        var now = DateTime.UtcNow;
        var correction = new AttendanceCorrection
        {
            AttendanceId = id,
            EmployeeId = record.EmployeeId,
            BranchId = record.BranchId,
            WorkDate = normalized.WorkDate,
            TimeIn = normalized.TimeIn,
            TimeOut = normalized.TimeOut,
            ScheduledStart = values.ScheduledStart,
            ScheduledEnd = values.ScheduledEnd,
            BreakMinutes = normalized.BreakMinutes,
            AttendanceType = normalized.AttendanceType,
            OvertimeHours = normalized.OvertimeHours,
            Notes = normalized.Notes,
            Reason = reason,
            Status = AttendanceCorrectionStatuses.Pending,
            RequestedByUserId = actor.UserId ?? Guid.Empty,
            RequestedBy = ActorName(actor),
            RequestedAtUtc = now
        };

        db.AttendanceCorrections.Add(correction);
        AddAudit(id, AttendanceAuditEventTypes.CorrectionRequested,
            $"Correction requested for {normalized.WorkDate:yyyy-MM-dd}: {reason}", actor, now);
        await SaveAsync(cancellationToken);

        return await GetAsync(id, access, cancellationToken)
            ?? throw new InvalidOperationException("The attendance entry could not be read back.");
    }

    /// <summary>HR applies or rejects a pending correction. Applying is what payroll will read.</summary>
    public async Task<AttendanceDetail> DecideCorrectionAsync(
        Guid correctionId,
        ReviewAttendanceCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("Only an HR Officer can decide attendance corrections.");

        var correction = await db.AttendanceCorrections
            .SingleOrDefaultAsync(item => item.Id == correctionId, cancellationToken)
            ?? throw new ArgumentException("The correction request does not exist.");

        var record = await LoadForWriteAsync(correction.AttendanceId, access, cancellationToken);
        if (!string.Equals(correction.Status, AttendanceCorrectionStatuses.Pending, StringComparison.Ordinal))
            throw new InvalidOperationException("This correction has already been decided.");

        var note = command.Note?.Trim() ?? string.Empty;
        if (note.Length > 1000)
            throw new ArgumentException("The decision note must be 1000 characters or fewer.");
        if (!command.Approve && note.Length == 0)
            throw new ArgumentException("Enter a reason for rejecting the correction.");

        var now = DateTime.UtcNow;
        correction.DecidedByUserId = actor.UserId;
        correction.DecidedBy = ActorName(actor);
        correction.DecidedAtUtc = now;
        correction.DecisionNote = note;

        if (command.Approve)
        {
            correction.Status = AttendanceCorrectionStatuses.Applied;
            correction.AppliedAtUtc = now;
            AddAudit(record.Id, AttendanceAuditEventTypes.CorrectionApplied,
                $"Correction applied for {correction.WorkDate:yyyy-MM-dd}.", actor, now, note);
        }
        else
        {
            correction.Status = AttendanceCorrectionStatuses.Rejected;
            AddAudit(record.Id, AttendanceAuditEventTypes.CorrectionRejected,
                $"Correction rejected for {correction.WorkDate:yyyy-MM-dd}.", actor, now, note);
        }

        record.UpdatedAtUtc = now;
        record.UpdatedBy = ActorName(actor);
        await SaveAsync(cancellationToken);

        return await GetAsync(record.Id, access, cancellationToken)
            ?? throw new InvalidOperationException("The attendance entry could not be read back.");
    }

    private IQueryable<AttendanceRecord> ApplyScope(
        IQueryable<AttendanceRecord> records,
        AttendanceAccess access,
        Guid? requestedBranch)
    {
        if (!access.BranchEnabled)
            return records;

        if (!access.CompanyWide)
            return access.BranchId is Guid own ? records.Where(r => r.BranchId == own) : records.Where(_ => false);

        return requestedBranch is Guid branchId ? records.Where(r => r.BranchId == branchId) : records;
    }

    private async Task<AttendanceRecord> LoadForWriteAsync(
        Guid id,
        AttendanceAccess access,
        CancellationToken cancellationToken)
    {
        var record = await db.AttendanceRecords
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The attendance entry does not exist.");
        if (!access.AllowsBranch(record.BranchId))
            throw new UnauthorizedAccessException("That attendance entry belongs to another branch.");
        return record;
    }

    private static void RequireSubmittable(AttendanceRecord record)
    {
        if (AttendanceTypes.IsWorked(record.AttendanceType))
        {
            if (record.TimeIn is null || record.TimeOut is null)
                throw new ArgumentException("A worked day needs both time-in and time-out before it can be submitted.");
            if (record.TimeOut <= record.TimeIn)
                throw new ArgumentException("Time-out must be after time-in.");
        }

        if (!AttendanceTypes.IsKnown(record.AttendanceType))
            throw new ArgumentException("Choose a valid attendance type.");
    }

    private async Task<NormalizedAttendance> NormalizeAsync(
        SaveAttendanceCommand command,
        AttendanceAccess access,
        AttendanceRecord? existing,
        CancellationToken cancellationToken)
    {
        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == command.EmployeeId, cancellationToken)
            ?? throw new ArgumentException("Choose an employee in this company.");

        if (access.BranchEnabled && !access.CompanyWide && employee.BranchId != access.BranchId)
            throw new UnauthorizedAccessException("You can only record attendance for your branch.");

        if (access.BranchEnabled && access.CompanyWide && employee.BranchId is Guid employeeBranchId &&
            !await db.Branches.AnyAsync(branch => branch.Id == employeeBranchId, cancellationToken))
        {
            throw new ArgumentException("The employee's branch no longer exists.");
        }

        var workDate = (command.WorkDate ?? default).Date;
        if (workDate == default)
            throw new ArgumentException("Choose the work date.");
        if (workDate > DateTime.UtcNow.Date)
            throw new ArgumentException("Attendance cannot be recorded for a future date.");
        if (employee.HireDate.Date > workDate)
            throw new ArgumentException("Attendance cannot be recorded before the employee's hire date.");
        if (employee.EndDate is DateTime endDate && endDate.Date < workDate)
            throw new ArgumentException("Attendance cannot be recorded after the employee's last day.");

        var type = AttendanceTypes.All.FirstOrDefault(
            option => string.Equals(option, command.AttendanceType?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (type is null)
            throw new ArgumentException("Choose an attendance type.");

        if (command.BreakMinutes is < 0 or > MaxBreakMinutes)
            throw new ArgumentException($"Break minutes must be between 0 and {MaxBreakMinutes}.");
        if (command.OvertimeHours is < 0 or > MaxOvertimeHours)
            throw new ArgumentException($"Overtime hours must be between 0 and {MaxOvertimeHours}.");

        var notes = command.Notes?.Trim() ?? string.Empty;
        if (notes.Length > 1000)
            throw new ArgumentException("Notes must be 1000 characters or fewer.");

        DateTime? timeIn = command.TimeIn;
        DateTime? timeOut = command.TimeOut;

        if (AttendanceTypes.IsWorked(type))
        {
            if (timeIn is null || timeOut is null)
                throw new ArgumentException("Enter both time-in and time-out for a worked day.");
            if (timeOut <= timeIn)
                throw new ArgumentException("Time-out must be after time-in.");

            var workedMinutes = (timeOut.Value - timeIn.Value).TotalMinutes - command.BreakMinutes;
            if (workedMinutes <= 0)
                throw new ArgumentException("The break is longer than the worked time.");
            if (workedMinutes > 24 * 60)
                throw new ArgumentException("A single attendance entry cannot exceed 24 hours.");

            if (command.OvertimeHours > (decimal)workedMinutes / 60m)
                throw new ArgumentException("Overtime hours cannot exceed the hours actually worked.");
        }
        else
        {
            // Absent, leave and holiday entries carry no clock times.
            timeIn = null;
            timeOut = null;
            if (command.OvertimeHours > 0)
                throw new ArgumentException("Overtime only applies to days the employee worked.");
        }

        if (timeIn is DateTime actualIn && actualIn.Date != workDate)
            throw new ArgumentException("Time-in must fall on the work date.");
        if (timeOut is DateTime actualOut && actualOut.Date != workDate)
            throw new ArgumentException("Time-out must fall on the work date.");

        if (command.ScheduledStart is TimeSpan start &&
            command.ScheduledEnd is TimeSpan end && end <= start)
        {
            throw new ArgumentException("The scheduled end must be after the scheduled start.");
        }

        Guid? branchId = access.BranchEnabled ? employee.BranchId : null;
        if (access.BranchEnabled && employee.BranchId is null)
            throw new ArgumentException("Assign the employee to a branch before recording attendance.");

        _ = existing;
        return new NormalizedAttendance(
            employee.Id, branchId, workDate, timeIn, timeOut,
            command.BreakMinutes, type, decimal.Round(command.OvertimeHours, 2), notes);
    }

    private static (DateTime From, DateTime To) NormalizePeriod(DateTime from, DateTime to)
    {
        var start = from == default ? DateTime.UtcNow.Date.AddDays(-6) : from.Date;
        var end = to == default ? DateTime.UtcNow.Date : to.Date;
        if (end < start)
            (start, end) = (end, start);
        if ((end - start).TotalDays + 1 > MaxPeriodDays)
            start = end.AddDays(-(MaxPeriodDays - 1));
        return (start, end);
    }

    private async Task<Dictionary<Guid, string>> BranchNamesAsync(CancellationToken cancellationToken) =>
        await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);

    private static AttendanceRow ToRow(
        AttendanceRecord record,
        string employeeNumber,
        string employeeName,
        string jobTitle,
        IReadOnlyDictionary<Guid, string> branchNames,
        bool hasPendingCorrection) =>
        new(
            record.Id,
            record.EmployeeId,
            employeeNumber,
            employeeName,
            jobTitle,
            record.BranchId,
            record.BranchId is Guid branchId
                ? branchNames.GetValueOrDefault(branchId, "Branch removed")
                : null,
            record.WorkDate,
            record.ScheduledStart,
            record.ScheduledEnd,
            record.TimeIn,
            record.TimeOut,
            record.BreakMinutes,
            record.AttendanceType,
            record.OvertimeHours,
            record.Notes,
            record.Status,
            record.SubmittedBy,
            record.SubmittedAtUtc,
            record.ReviewedBy,
            record.ReviewedAtUtc,
            record.ReviewNote,
            string.Equals(record.Status, AttendanceStatuses.Locked, StringComparison.Ordinal),
            hasPendingCorrection,
            WorkedHours(record));

    internal static decimal WorkedHours(AttendanceRecord record)
    {
        if (record.HoursWorked > 0m)
            return decimal.Round(record.HoursWorked, 2);

        if (record.TimeIn is not DateTime start || record.TimeOut is not DateTime end || end <= start)
            return 0m;

        return WorkedHours(start, end, record.BreakMinutes);
    }

    internal static decimal WorkedHours(DateTime? timeIn, DateTime? timeOut, int breakMinutes)
    {
        if (timeIn is not DateTime start || timeOut is not DateTime end || end <= start)
            return 0m;

        var minutes = (end - start).TotalMinutes - breakMinutes;
        return minutes <= 0 ? 0m : decimal.Round((decimal)minutes / 60m, 2);
    }

    private void AddAudit(
        Guid attendanceId,
        string eventType,
        string summary,
        PayrollActor actor,
        DateTime occurredAtUtc,
        string? note = null)
    {
        db.AttendanceAuditEvents.Add(new AttendanceAuditEvent
        {
            AttendanceId = attendanceId,
            EventType = eventType,
            Summary = note is { Length: > 0 } ? $"{summary} Note: {note}" : summary,
            ActorUserId = actor.UserId,
            Actor = ActorName(actor),
            OccurredAtUtc = occurredAtUtc
        });
    }

    private static string ActorName(PayrollActor actor) =>
        string.IsNullOrWhiteSpace(actor.Name) ? "Staff" : actor.Name.Trim();

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidOperationException(
                "This attendance entry was changed by someone else. Reload it and try again.");
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException sql && sql.Number is 2601 or 2627)
        {
            throw new ArgumentException(
                "An attendance entry already exists for this employee on that date.");
        }
    }

    private sealed record NormalizedAttendance(
        Guid EmployeeId,
        Guid? BranchId,
        DateTime WorkDate,
        DateTime? TimeIn,
        DateTime? TimeOut,
        int BreakMinutes,
        string AttendanceType,
        decimal OvertimeHours,
        string Notes);
}
