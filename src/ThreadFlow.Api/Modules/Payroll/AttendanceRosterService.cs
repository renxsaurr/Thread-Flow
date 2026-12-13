using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.HumanResources;
using ThreadFlow.Domain.Modules.Payroll;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.Payroll;

public sealed record AttendanceScheduleOption(
    Guid Id, string Name, string WorkDays, string WorkDaysLabel, string TimeText,
    int BreakMinutes, decimal ScheduledHours);

public sealed record AttendanceRosterRow(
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

public sealed record AttendanceRoster(
    DateTime WorkDate,
    bool BranchEnabled,
    string ScopeLabel,
    IReadOnlyList<AttendanceScheduleOption> Schedules,
    IReadOnlyList<AttendanceRosterRow> Rows);

public sealed record SaveRosterEntry(
    Guid EmployeeId,
    Guid? ScheduleId,
    string? AttendanceType,
    decimal HoursWorked,
    string? Notes);

public sealed record SaveRosterCommand(
    DateTime? WorkDate,
    Guid? BranchId,
    IReadOnlyList<SaveRosterEntry>? Entries);

public sealed record RosterRowError(Guid EmployeeId, string EmployeeNumber, string EmployeeName, string Message);
public sealed record RosterSaveResult(AttendanceRoster Roster, int Saved, IReadOnlyList<RosterRowError> Errors);
public sealed record RosterSubmitResult(AttendanceRoster Roster, int Submitted, int NotRecorded, IReadOnlyList<RosterRowError> Errors);

/// <summary>HR's one-day attendance sheet. Each row records presence and actual hours directly.</summary>
public sealed class AttendanceRosterService(TenantDbContext db)
{
    public async Task<AttendanceRoster> BuildAsync(
        DateTime? date,
        Guid? branchId,
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        RequireRecorder(access);
        var day = (date ?? DateTime.Today).Date;
        if (day > DateTime.Today)
            throw new ArgumentException("Attendance cannot be recorded for a future date.");

        var employees = db.Employees.AsNoTracking()
            .Where(employee => employee.HireDate <= day &&
                (employee.EndDate == null || employee.EndDate >= day));
        if (access.BranchEnabled)
            employees = access.CompanyWide
                ? branchId is Guid chosenBranch
                    ? employees.Where(employee => employee.BranchId == chosenBranch)
                    : employees.Where(employee => employee.BranchId != null)
                : employees.Where(employee => employee.BranchId == access.BranchId);

        var staff = await employees.OrderBy(employee => employee.LastName).ThenBy(employee => employee.FirstName)
            .Select(employee => new { employee.Id, employee.EmployeeNumber, employee.FirstName, employee.LastName, employee.JobTitle })
            .ToListAsync(cancellationToken);
        var ids = staff.Select(employee => employee.Id).ToList();
        var schedules = await db.WorkScheduleTemplates.AsNoTracking().Where(schedule => schedule.IsActive)
            .OrderBy(schedule => schedule.Name).ToListAsync(cancellationToken);
        var assignments = await db.EmployeeWorkSchedules.AsNoTracking()
            .Where(schedule => ids.Contains(schedule.EmployeeId) && schedule.EffectiveFrom <= day &&
                (schedule.EffectiveTo == null || schedule.EffectiveTo >= day))
            .ToListAsync(cancellationToken);
        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(record => record.WorkDate == day && ids.Contains(record.EmployeeId))
            .ToListAsync(cancellationToken);
        var assignmentByEmployee = assignments
            .GroupBy(item => item.EmployeeId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.EffectiveFrom).First());
        var recordByEmployee = records.ToDictionary(item => item.EmployeeId);

        var scheduleOptions = schedules.Select(schedule => new AttendanceScheduleOption(
            schedule.Id, schedule.Name, schedule.WorkDays, WorkScheduleDays.Describe(schedule.WorkDays),
            $"{WorkScheduleService.Clock(schedule.StartTime)}–{WorkScheduleService.Clock(schedule.EndTime)}",
            schedule.BreakMinutes,
            WorkScheduleService.ScheduledHours(schedule.StartTime, schedule.EndTime, schedule.BreakMinutes))).ToList();

        var rows = staff
            // Employees with a schedule are rostered only on their scheduled workdays. Keep an
            // existing entry visible even if their schedule changed after it was recorded.
            .Where(employee => recordByEmployee.ContainsKey(employee.Id) ||
                (assignmentByEmployee.TryGetValue(employee.Id, out var assignedSchedule) &&
                 WorkScheduleDays.Includes(assignedSchedule.WorkDays, day.DayOfWeek)))
            .Select(employee =>
        {
            assignmentByEmployee.TryGetValue(employee.Id, out var assignment);
            recordByEmployee.TryGetValue(employee.Id, out var record);
            var scheduleId = record?.WorkScheduleName is { Length: > 0 } savedName
                ? schedules.FirstOrDefault(item => item.Name == savedName)?.Id
                : assignment?.TemplateId;
            var scheduleName = record?.WorkScheduleName is { Length: > 0 } name
                ? name
                : assignment?.TemplateName ?? string.Empty;
            var assignedHours = assignment is null
                ? 0m
                : WorkScheduleService.ScheduledHours(assignment.StartTime, assignment.EndTime, assignment.BreakMinutes);
            var scheduledHours = assignment is not null
                ? assignedHours
                : record?.ScheduledStart is TimeSpan savedStart && record.ScheduledEnd is TimeSpan savedEnd
                    ? WorkScheduleService.ScheduledHours(savedStart, savedEnd, record.BreakMinutes)
                    : 0m;
            var hours = record is null
                ? 0m
                : AttendanceService.WorkedHours(record);
            var status = record?.Status ?? "Not recorded";
            // The daily roster workflow only has one finalized state. Older rows from the
            // submitted/reviewed workflow can still be corrected here until they are finalized.
            var editable = record is null || !string.Equals(status, AttendanceStatuses.Locked, StringComparison.OrdinalIgnoreCase);
            return new AttendanceRosterRow(
                record?.Id,
                employee.Id,
                employee.EmployeeNumber,
                $"{employee.FirstName} {employee.LastName}".Trim(),
                employee.JobTitle,
                scheduleId,
                scheduleName,
                scheduledHours,
                record?.AttendanceType ?? string.Empty,
                hours,
                record?.Notes ?? string.Empty,
                record is null ? "Not recorded" : editable ? "Draft" : "Finalized",
                editable,
                record is null ? "Not recorded" : editable ? "Draft" : "Finalized");
        }).ToList();

        return new AttendanceRoster(day, access.BranchEnabled,
            await ScopeLabelAsync(access, branchId, cancellationToken), scheduleOptions, rows);
    }

    public async Task<RosterSaveResult> SaveAsync(
        SaveRosterCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireRecorder(access);
        var day = (command.WorkDate ?? DateTime.Today).Date;
        var roster = await BuildAsync(day, command.BranchId, access, cancellationToken);
        var rows = roster.Rows.ToDictionary(row => row.EmployeeId);
        var employeeIds = rows.Keys.ToArray();
        var assignments = await db.EmployeeWorkSchedules.AsNoTracking()
            .Where(schedule => employeeIds.Contains(schedule.EmployeeId) && schedule.EffectiveFrom <= day &&
                (schedule.EffectiveTo == null || schedule.EffectiveTo >= day))
            .ToListAsync(cancellationToken);
        var assignmentByEmployee = assignments
            .GroupBy(schedule => schedule.EmployeeId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(schedule => schedule.EffectiveFrom).First());
        var errors = new List<RosterRowError>();
        var saved = 0;
        var now = DateTime.UtcNow;

        foreach (var entry in command.Entries ?? [])
        {
            if (!rows.TryGetValue(entry.EmployeeId, out var row))
            {
                errors.Add(new(entry.EmployeeId, string.Empty, "Employee", "This employee is outside your branch or not active on this date."));
                continue;
            }
            if (!row.Editable)
            {
                errors.Add(new(row.EmployeeId, row.EmployeeNumber, row.EmployeeName, "Finalized attendance cannot be edited."));
                continue;
            }

            var type = new[] { AttendanceTypes.Present, AttendanceTypes.Absent, AttendanceTypes.Leave }
                .FirstOrDefault(value => string.Equals(value, entry.AttendanceType?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (type is null)
            {
                errors.Add(new(row.EmployeeId, row.EmployeeNumber, row.EmployeeName, "Choose Present, Absent or Leave."));
                continue;
            }
            if (entry.HoursWorked is < 0m or > 24m || decimal.Round(entry.HoursWorked, 2) != entry.HoursWorked)
            {
                errors.Add(new(row.EmployeeId, row.EmployeeNumber, row.EmployeeName, "Hours worked must be between 0 and 24, with at most two decimal places."));
                continue;
            }
            if (type == AttendanceTypes.Present && entry.HoursWorked <= 0m)
            {
                errors.Add(new(row.EmployeeId, row.EmployeeNumber, row.EmployeeName, "Enter hours worked for a Present day."));
                continue;
            }
            if (type != AttendanceTypes.Present && entry.HoursWorked != 0m)
            {
                errors.Add(new(row.EmployeeId, row.EmployeeNumber, row.EmployeeName, "Absent and Leave entries must have zero worked hours."));
                continue;
            }
            var notes = entry.Notes?.Trim() ?? string.Empty;
            if (notes.Length > 1000)
            {
                errors.Add(new(row.EmployeeId, row.EmployeeNumber, row.EmployeeName, "Notes must be 1000 characters or fewer."));
                continue;
            }

            var employee = await db.Employees.AsNoTracking().SingleAsync(item => item.Id == row.EmployeeId, cancellationToken);
            var record = row.AttendanceId is Guid id
                ? await db.AttendanceRecords.SingleAsync(item => item.Id == id, cancellationToken)
                : new AttendanceRecord { EmployeeId = employee.Id, WorkDate = day, CreatedAtUtc = now, CreatedBy = actor.Name };
            record.BranchId = access.BranchEnabled ? employee.BranchId : null;
            if (assignmentByEmployee.TryGetValue(employee.Id, out var assignment))
            {
                record.WorkScheduleName = assignment.TemplateName;
                record.ScheduledStart = assignment.StartTime;
                record.ScheduledEnd = assignment.EndTime;
                record.BreakMinutes = assignment.BreakMinutes;
            }
            record.TimeIn = null;
            record.TimeOut = null;
            record.HoursWorked = type == AttendanceTypes.Present ? entry.HoursWorked : 0m;
            record.AttendanceType = type;
            record.OvertimeHours = 0m;
            record.Notes = notes;
            record.Status = AttendanceStatuses.Draft;
            record.SubmittedBy = string.Empty;
            record.SubmittedAtUtc = null;
            record.ReviewedBy = string.Empty;
            record.ReviewedAtUtc = null;
            record.ReviewNote = string.Empty;
            record.UpdatedAtUtc = now;
            record.UpdatedBy = actor.Name;
            if (row.AttendanceId is null)
                db.AttendanceRecords.Add(record);
            db.AttendanceAuditEvents.Add(new AttendanceAuditEvent
            {
                AttendanceId = record.Id,
                EventType = row.AttendanceId is null ? AttendanceAuditEventTypes.Created : AttendanceAuditEventTypes.Updated,
                Summary = $"{type} attendance saved for {day:yyyy-MM-dd}; {record.HoursWorked:0.##} hours.",
                ActorUserId = actor.UserId,
                Actor = actor.Name,
                OccurredAtUtc = now
            });
            saved++;
        }

        if (saved > 0)
            await db.SaveChangesAsync(cancellationToken);
        return new RosterSaveResult(await BuildAsync(day, command.BranchId, access, cancellationToken), saved, errors);
    }

    public async Task<RosterSubmitResult> FinalizeAsync(
        DateTime? date,
        Guid? branchId,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireRecorder(access);
        var day = (date ?? DateTime.Today).Date;
        var roster = await BuildAsync(day, branchId, access, cancellationToken);
        var missing = roster.Rows.Where(row => row.AttendanceId is null).ToList();
        var errors = missing.Select(row => new RosterRowError(
            row.EmployeeId, row.EmployeeNumber, row.EmployeeName, "Record attendance before finalizing this day.")).ToList();
        if (missing.Count > 0)
            return new RosterSubmitResult(roster, 0, missing.Count, errors);

        var ids = roster.Rows.Where(row => row.AttendanceId.HasValue).Select(row => row.AttendanceId!.Value).ToList();
        var records = await db.AttendanceRecords.Where(record => ids.Contains(record.Id)).ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var finalized = 0;
        foreach (var record in records.Where(record => AttendanceStatuses.IsEditable(record.Status)))
        {
            record.Status = AttendanceStatuses.Locked;
            record.LockedByUserId = actor.UserId;
            record.LockedBy = actor.Name;
            record.LockedAtUtc = now;
            record.UpdatedBy = actor.Name;
            record.UpdatedAtUtc = now;
            db.AttendanceAuditEvents.Add(new AttendanceAuditEvent
            {
                AttendanceId = record.Id,
                EventType = AttendanceAuditEventTypes.Locked,
                Summary = $"Attendance finalized for {day:yyyy-MM-dd}.",
                ActorUserId = actor.UserId,
                Actor = actor.Name,
                OccurredAtUtc = now
            });
            finalized++;
        }
        if (finalized > 0)
            await db.SaveChangesAsync(cancellationToken);

        return new RosterSubmitResult(await BuildAsync(day, branchId, access, cancellationToken), finalized, 0, errors);
    }

    private async Task<string> ScopeLabelAsync(AttendanceAccess access, Guid? branchId, CancellationToken cancellationToken)
    {
        if (!access.BranchEnabled)
            return "Company-wide";
        var id = access.CompanyWide ? branchId : access.BranchId;
        if (id is null)
            return "All branches";
        return await db.Branches.AsNoTracking().Where(branch => branch.Id == id)
            .Select(branch => branch.Name).SingleOrDefaultAsync(cancellationToken) ?? "Branch";
    }

    private static void RequireRecorder(AttendanceAccess access)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("Only an HR Officer can record attendance.");
    }
}
