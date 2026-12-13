using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.HumanResources;
using ThreadFlow.Domain.Modules.Payroll;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.Payroll;

public sealed record WorkScheduleTemplateRow(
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
    public string StatusText => IsActive ? "Active" : "Inactive";
}

public sealed record EmployeeWorkScheduleRow(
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

public sealed record EmployeeRosterOverrideRow(
    Guid Id,
    DateTime WorkDate,
    string StartText,
    string EndText,
    int? BreakMinutes,
    string Note,
    string CreatedBy);

public sealed record EmployeeScheduleDetail(
    Guid EmployeeId,
    string EmployeeNumber,
    string FullName,
    EmployeeWorkScheduleRow? Current,
    IReadOnlyList<EmployeeWorkScheduleRow> History,
    IReadOnlyList<EmployeeRosterOverrideRow> Overrides);

public sealed record SaveWorkScheduleTemplateCommand(
    Guid? Id,
    string? Name,
    string? WorkDays,
    TimeSpan? StartTime,
    TimeSpan? EndTime,
    int BreakMinutes,
    bool IsActive,
    string? Notes);

public sealed record AssignWorkScheduleCommand(
    Guid? TemplateId,
    IReadOnlyList<Guid>? EmployeeIds,
    DateTime? EffectiveFrom,
    DateTime? EffectiveTo,
    string? Note);

public sealed record SaveRosterOverrideCommand(
    DateTime? WorkDate,
    TimeSpan? StartTime,
    TimeSpan? EndTime,
    int? BreakMinutes,
    string? Note);

/// <summary>
/// Reusable work schedules for the HR workforce area. A template is defined once and assigned to
/// any number of employees; each assignment copies the template values so editing a template can
/// never rewrite scheduled hours that a past attendance row or payroll run already used.
/// </summary>
public sealed class WorkScheduleService(TenantDbContext db)
{
    private const int MaxBreakMinutes = 720;

    public async Task<IReadOnlyList<WorkScheduleTemplateRow>> ListAsync(
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        RequireHr(access);

        var templates = await db.WorkScheduleTemplates.AsNoTracking()
            .OrderBy(template => template.Name)
            .ToListAsync(cancellationToken);

        var assigned = await db.EmployeeWorkSchedules.AsNoTracking()
            .Where(schedule => schedule.TemplateId != null &&
                (schedule.EffectiveTo == null || schedule.EffectiveTo >= DateTime.Today))
            .GroupBy(schedule => schedule.TemplateId!.Value)
            .Select(group => new { TemplateId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.TemplateId, item => item.Count, cancellationToken);

        return templates.Select(template => new WorkScheduleTemplateRow(
            template.Id,
            template.Name,
            template.WorkDays,
            WorkScheduleDays.Describe(template.WorkDays),
            Clock(template.StartTime),
            Clock(template.EndTime),
            template.BreakMinutes,
            $"{ScheduledHours(template.StartTime, template.EndTime, template.BreakMinutes):0.##} h",
            template.IsActive,
            assigned.GetValueOrDefault(template.Id),
            template.Notes,
            template.UpdatedBy,
            template.UpdatedAtUtc)).ToList();
    }

    public async Task<WorkScheduleTemplateRow> SaveTemplateAsync(
        SaveWorkScheduleTemplateCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireHr(access);

        var name = command.Name?.Trim() ?? string.Empty;
        if (name.Length is < 2 or > 120)
            throw new ArgumentException("Enter a schedule name of 2 to 120 characters.");

        if (!WorkScheduleDays.TryParse(command.WorkDays, out var days, out var dayError))
            throw new ArgumentException(dayError ?? "Choose the working days.");

        if (command.StartTime is not TimeSpan start || command.EndTime is not TimeSpan end)
            throw new ArgumentException("Enter the scheduled start and end time.");

        if (end <= start)
            throw new ArgumentException("The scheduled end must be after the scheduled start.");

        if (command.BreakMinutes is < 0 or > MaxBreakMinutes)
            throw new ArgumentException($"Break minutes must be between 0 and {MaxBreakMinutes}.");

        if (start + (end - start) - TimeSpan.FromMinutes(command.BreakMinutes) <= TimeSpan.Zero)
            throw new ArgumentException("The break is longer than the scheduled day.");

        var notes = command.Notes?.Trim() ?? string.Empty;
        if (notes.Length > 1000)
            throw new ArgumentException("Notes must be 1000 characters or fewer.");

        var duplicate = await db.WorkScheduleTemplates.AsNoTracking().AnyAsync(
            template => template.Id != (command.Id ?? Guid.Empty) &&
                template.Name.ToLower() == name.ToLower(),
            cancellationToken);
        if (duplicate)
            throw new ArgumentException("A schedule with that name already exists. Choose another name.");

        var now = DateTime.UtcNow;
        var workDays = WorkScheduleDays.Format(days);
        WorkScheduleTemplate template;

        if (command.Id is Guid id)
        {
            template = await db.WorkScheduleTemplates
                .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                ?? throw new ArgumentException("The work schedule does not exist.");

            template.Name = name;
            template.WorkDays = workDays;
            template.StartTime = start;
            template.EndTime = end;
            template.BreakMinutes = command.BreakMinutes;
            template.IsActive = command.IsActive;
            template.Notes = notes;
            template.UpdatedAtUtc = now;
            template.UpdatedBy = ActorName(actor);
        }
        else
        {
            template = new WorkScheduleTemplate
            {
                Name = name,
                WorkDays = workDays,
                StartTime = start,
                EndTime = end,
                BreakMinutes = command.BreakMinutes,
                IsActive = command.IsActive,
                Notes = notes,
                CreatedAtUtc = now,
                CreatedBy = ActorName(actor),
                UpdatedAtUtc = now,
                UpdatedBy = ActorName(actor)
            };
            db.WorkScheduleTemplates.Add(template);
        }

        await db.SaveChangesAsync(cancellationToken);

        var rows = await ListAsync(access, cancellationToken);
        return rows.Single(row => row.Id == template.Id);
    }

    /// <summary>
    /// Assigns a template to many employees from one effective date. Any schedule that starts
    /// earlier is closed the day before so past dates keep their scheduled hours.
    /// </summary>
    public async Task<int> AssignAsync(
        Guid templateId,
        AssignWorkScheduleCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireHr(access);

        var template = await db.WorkScheduleTemplates.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken)
            ?? throw new ArgumentException("The work schedule does not exist.");

        if (!template.IsActive)
            throw new ArgumentException("This schedule is inactive. Activate it before assigning it.");

        var employeeIds = (command.EmployeeIds ?? [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        if (employeeIds.Count == 0)
            throw new ArgumentException("Choose at least one employee.");

        var effectiveFrom = (command.EffectiveFrom ?? DateTime.Today).Date;
        var effectiveTo = command.EffectiveTo?.Date;
        if (effectiveTo is DateTime end && end < effectiveFrom)
            throw new ArgumentException("The effective-to date cannot be before the effective-from date.");

        var note = command.Note?.Trim() ?? string.Empty;
        if (note.Length > 1000)
            throw new ArgumentException("Notes must be 1000 characters or fewer.");

        var employees = await db.Employees
            .Where(employee => employeeIds.Contains(employee.Id))
            .ToListAsync(cancellationToken);
        if (employees.Count != employeeIds.Count)
            throw new ArgumentException("One of the chosen employees no longer exists.");
        if (access.BranchEnabled && !access.CompanyWide && employees.Any(employee => employee.BranchId != access.BranchId))
            throw new UnauthorizedAccessException("You can only assign schedules to employees in your branch.");

        var now = DateTime.UtcNow;
        foreach (var employee in employees)
        {
            var existing = await db.EmployeeWorkSchedules
                .Where(schedule => schedule.EmployeeId == employee.Id &&
                    (schedule.EffectiveTo == null || schedule.EffectiveTo >= effectiveFrom))
                .ToListAsync(cancellationToken);

            foreach (var schedule in existing)
            {
                if (schedule.EffectiveFrom >= effectiveFrom)
                {
                    db.EmployeeWorkSchedules.Remove(schedule);
                    continue;
                }

                schedule.EffectiveTo = effectiveFrom.AddDays(-1);
            }

            db.EmployeeWorkSchedules.Add(new EmployeeWorkSchedule
            {
                EmployeeId = employee.Id,
                TemplateId = template.Id,
                TemplateName = template.Name,
                WorkDays = template.WorkDays,
                StartTime = template.StartTime,
                EndTime = template.EndTime,
                BreakMinutes = template.BreakMinutes,
                EffectiveFrom = effectiveFrom,
                EffectiveTo = effectiveTo,
                Note = note,
                CreatedAtUtc = now,
                CreatedBy = ActorName(actor)
            });

            db.EmployeeAuditEvents.Add(new EmployeeAuditEvent
            {
                EmployeeId = employee.Id,
                EventType = EmployeeAuditEventTypes.ScheduleChanged,
                Summary = $"Work schedule set to {template.Name} from {effectiveFrom:yyyy-MM-dd}" +
                    (effectiveTo is DateTime until ? $" to {until:yyyy-MM-dd}." : "."),
                ActorUserId = actor.UserId,
                Actor = ActorName(actor),
                OccurredAtUtc = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return employees.Count;
    }

    public async Task<EmployeeScheduleDetail> GetEmployeeScheduleAsync(
        Guid employeeId,
        AttendanceAccess access,
        CancellationToken cancellationToken = default)
    {
        RequireHr(access);

        var employee = await db.Employees.AsNoTracking()
            .Where(item => item.Id == employeeId)
            .Select(item => new { item.Id, item.EmployeeNumber, item.FirstName, item.LastName, item.BranchId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new ArgumentException("The employee does not exist.");
        if (access.BranchEnabled && !access.CompanyWide && employee.BranchId != access.BranchId)
            throw new UnauthorizedAccessException("This employee is outside your assigned branch.");

        var history = await db.EmployeeWorkSchedules.AsNoTracking()
            .Where(schedule => schedule.EmployeeId == employeeId)
            .OrderByDescending(schedule => schedule.EffectiveFrom)
            .ToListAsync(cancellationToken);

        var overrides = await db.EmployeeRosterOverrides.AsNoTracking()
            .Where(item => item.EmployeeId == employeeId && item.WorkDate >= DateTime.Today.AddDays(-30))
            .OrderBy(item => item.WorkDate)
            .ToListAsync(cancellationToken);

        var rows = history.Select(ToRow).ToList();
        var current = history.FirstOrDefault(schedule =>
            schedule.EffectiveFrom <= DateTime.Today &&
            (schedule.EffectiveTo == null || schedule.EffectiveTo >= DateTime.Today));

        return new EmployeeScheduleDetail(
            employee.Id,
            employee.EmployeeNumber,
            $"{employee.FirstName} {employee.LastName}".Trim(),
            current is null ? null : rows.Single(row => row.Id == current.Id),
            rows,
            overrides.Select(item => new EmployeeRosterOverrideRow(
                item.Id,
                item.WorkDate,
                item.StartTime is TimeSpan start ? Clock(start) : string.Empty,
                item.EndTime is TimeSpan end ? Clock(end) : string.Empty,
                item.BreakMinutes,
                item.Note,
                item.CreatedBy)).ToList());
    }

    /// <summary>Adds or clears a one-day roster change without touching the default schedule.</summary>
    public async Task<EmployeeScheduleDetail> SaveOverrideAsync(
        Guid employeeId,
        SaveRosterOverrideCommand command,
        AttendanceAccess access,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireHr(access);

        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == employeeId, cancellationToken)
            ?? throw new ArgumentException("The employee does not exist.");
        if (access.BranchEnabled && !access.CompanyWide && employee.BranchId != access.BranchId)
            throw new UnauthorizedAccessException("This employee is outside your assigned branch.");

        var workDate = (command.WorkDate ?? default).Date;
        if (workDate == default)
            throw new ArgumentException("Choose the day for the roster change.");
        if (workDate < DateTime.Today.AddDays(-90))
            throw new ArgumentException("A roster change can only be made for a recent or future day.");

        var hasStart = command.StartTime is not null;
        var hasEnd = command.EndTime is not null;
        if (hasStart != hasEnd)
            throw new ArgumentException("Enter both the start and end time of the roster change, or neither.");

        if (command.StartTime is TimeSpan start && command.EndTime is TimeSpan end && end <= start)
            throw new ArgumentException("The roster end must be after the roster start.");

        if (command.BreakMinutes is int breakMinutes && breakMinutes is < 0 or > MaxBreakMinutes)
            throw new ArgumentException($"Break minutes must be between 0 and {MaxBreakMinutes}.");

        var note = command.Note?.Trim() ?? string.Empty;
        if (note.Length > 1000)
            throw new ArgumentException("Notes must be 1000 characters or fewer.");

        var existing = await db.EmployeeRosterOverrides.SingleOrDefaultAsync(
            item => item.EmployeeId == employeeId && item.WorkDate == workDate,
            cancellationToken);

        var clears = !hasStart && command.BreakMinutes is null && note.Length == 0;
        if (clears)
        {
            if (existing is not null)
                db.EmployeeRosterOverrides.Remove(existing);
        }
        else if (existing is null)
        {
            db.EmployeeRosterOverrides.Add(new EmployeeRosterOverride
            {
                EmployeeId = employeeId,
                WorkDate = workDate,
                StartTime = command.StartTime,
                EndTime = command.EndTime,
                BreakMinutes = command.BreakMinutes,
                Note = note,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedBy = ActorName(actor)
            });
        }
        else
        {
            existing.StartTime = command.StartTime;
            existing.EndTime = command.EndTime;
            existing.BreakMinutes = command.BreakMinutes;
            existing.Note = note;
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetEmployeeScheduleAsync(employeeId, access, cancellationToken);
    }

    private static EmployeeWorkScheduleRow ToRow(EmployeeWorkSchedule schedule) =>
        new(
            schedule.Id,
            schedule.TemplateName,
            WorkScheduleDays.Describe(schedule.WorkDays),
            Clock(schedule.StartTime),
            Clock(schedule.EndTime),
            schedule.BreakMinutes,
            schedule.EffectiveFrom,
            schedule.EffectiveTo,
            schedule.Note,
            schedule.CreatedBy,
            schedule.CreatedAtUtc);

    private static void RequireHr(AttendanceAccess access)
    {
        if (!access.CanRecord)
            throw new UnauthorizedAccessException("Only an HR Officer can maintain work schedules.");
    }

    internal static string Clock(TimeSpan time) => time.ToString(@"hh\:mm");

    internal static decimal ScheduledHours(TimeSpan start, TimeSpan end, int breakMinutes) =>
        Math.Max(0m, (decimal)(end - start).TotalMinutes - breakMinutes) / 60m;

    private static string ActorName(PayrollActor actor) =>
        string.IsNullOrWhiteSpace(actor.Name) ? "Staff" : actor.Name.Trim();
}
