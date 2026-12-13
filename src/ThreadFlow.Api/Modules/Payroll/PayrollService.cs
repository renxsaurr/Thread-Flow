using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.HumanResources;
using ThreadFlow.Domain.Modules.Payroll;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.Payroll;

public sealed record PayrollSettingsDto(
    string PayFrequency,
    int WorkingDaysPerMonth,
    bool PaidLeaveEnabled,
    int PayDateOffsetDays,
    string PolicyNote,
    DateTime UpdatedAtUtc,
    string UpdatedBy);

public sealed record SavePayrollSettingsCommand(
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
    IReadOnlyList<PayComponentRateDto> Rates);

public sealed record SavePayComponentCommand(
    string? Code,
    string? Name,
    string? Kind,
    bool IsStatutory,
    string? LegalReference,
    string? Notes);

public sealed record AddPayComponentRateCommand(
    DateTime? EffectiveFrom,
    string? CalculationType,
    decimal Rate,
    string? BasisNote,
    string? RuleVersion);

public sealed record CompensationHistoryRow(
    Guid Id,
    string PayBasis,
    decimal? PayRate,
    DateTime EffectiveFrom,
    DateTime? EffectiveTo,
    string Note,
    string CreatedBy,
    DateTime CreatedAtUtc);

public sealed record AddCompensationHistoryCommand(
    string? PayBasis,
    decimal? PayRate,
    DateTime? EffectiveFrom,
    string? Note);

public sealed record PayrollBranchOption(Guid Id, string Code, string Name);

public sealed record PayrollEmployeeRow(
    Guid Id,
    string EmployeeNumber,
    string EmployeeName,
    string JobTitle,
    string Department,
    string BranchName,
    string Status,
    string PayBasis,
    decimal? PayRate);

public sealed record PayrollContext(
    bool BranchEnabled,
    bool CanManage,
    bool CanApprove,
    IReadOnlyList<PayrollBranchOption> Branches,
    string PolicyNote);

public sealed record PayrollRunRow(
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

public sealed record PayrollRunItemRow(
    string Code,
    string Name,
    string Kind,
    string CalculationType,
    decimal Rate,
    string BasisNote,
    string RuleVersion,
    decimal Amount,
    bool IsStatutory,
    string Note);

public sealed record PayrollRunEmployeeRow(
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
    IReadOnlyList<PayrollRunItemRow> Items);

public sealed record PayrollBranchSummary(
    Guid? BranchId,
    string BranchName,
    int EmployeeCount,
    decimal Gross,
    decimal Deductions,
    decimal Net);

public sealed record PayrollRunEventRow(string EventType, string Summary, string Note, string Actor, DateTime OccurredAtUtc);

public sealed record PayrollRunDetail(
    PayrollRunRow Run,
    string PolicySnapshot,
    IReadOnlyList<PayrollRunEmployeeRow> Employees,
    IReadOnlyList<PayrollBranchSummary> Branches,
    IReadOnlyList<PayrollRunEventRow> Events);

public sealed record CreatePayrollRunCommand(
    DateTime? PeriodStart,
    DateTime? PeriodEnd,
    DateTime? PayDate,
    string? Scope,
    Guid? BranchId,
    Guid? AdjustmentForRunId,
    string? AdjustmentNote);

public sealed record RecordPaymentCommand(DateTime? PaidDate, string? Method, string? Reference);

public sealed record PayslipRow(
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
    IReadOnlyList<PayrollRunItemRow> Items);

/// <summary>
/// Payroll settings, components, effective-dated pay and payroll runs. The Payroll Officer owns
/// preparation, finalization, payment and closure; the Tenant Owner has read-only reports. Every calculation
/// stores the inputs and rule versions it used, nothing is hard-coded as a statutory value, and no
/// request carries a tenant id because the tenant database already isolates one company.
/// </summary>
public sealed class PayrollService(TenantDbContext db)
{
    private const decimal MaxRate = 100_000_000m;

    // ---- Settings ---------------------------------------------------------------------------

    public async Task<PayrollSettingsDto> GetSettingsAsync(
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireAssignedBranch(actor);
        var settings = await EnsureSettingsAsync(cancellationToken);
        return ToSettings(settings);
    }

    public async Task<PayrollSettingsDto> SaveSettingsAsync(
        SavePayrollSettingsCommand command,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can change payroll settings.");
        RequireAssignedBranch(actor);

        var settings = await EnsureSettingsAsync(cancellationToken);

        var frequency = string.Equals(command.PayFrequency?.Trim(), "Semi-monthly", StringComparison.OrdinalIgnoreCase)
            ? "Semi-monthly"
            : "Monthly";

        if (command.WorkingDaysPerMonth is < 1 or > 31)
            throw new ArgumentException("Working days per month must be between 1 and 31.");
        if (command.PayDateOffsetDays is < 0 or > 60)
            throw new ArgumentException("The pay date offset must be between 0 and 60 days.");

        var note = command.PolicyNote?.Trim() ?? string.Empty;
        if (note.Length > 1000)
            throw new ArgumentException("The policy note must be 1000 characters or fewer.");

        settings.PayFrequency = frequency;
        settings.WorkingDaysPerMonth = command.WorkingDaysPerMonth;
        settings.PaidLeaveEnabled = command.PaidLeaveEnabled;
        settings.PayDateOffsetDays = command.PayDateOffsetDays;
        settings.PolicyNote = note;
        settings.UpdatedAtUtc = DateTime.UtcNow;
        settings.UpdatedBy = Actor(actor);

        await db.SaveChangesAsync(cancellationToken);
        return ToSettings(settings);
    }

    public async Task<IReadOnlyList<PayComponentDto>> GetComponentsAsync(
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireAssignedBranch(actor);
        var components = await db.PayComponents.AsNoTracking()
            .OrderBy(component => component.SortOrder)
            .ThenBy(component => component.Name)
            .ToListAsync(cancellationToken);
        var rates = await db.PayComponentRates.AsNoTracking()
            .OrderByDescending(rate => rate.EffectiveFrom)
            .ToListAsync(cancellationToken);

        return components.Select(component =>
        {
            var versions = rates
                .Where(rate => rate.ComponentId == component.Id)
                .Select(ToRateDto)
                .ToList();
            return new PayComponentDto(
                component.Id,
                component.Code,
                component.Name,
                component.Kind,
                component.IsStatutory,
                component.IsActive,
                component.SortOrder,
                component.LegalReference,
                component.Notes,
                versions.FirstOrDefault(),
                versions);
        }).ToList();
    }

    public async Task<PayComponentDto> CreateComponentAsync(
        SavePayComponentCommand command,
        AddPayComponentRateCommand? rate,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can configure pay components.");
        RequireAssignedBranch(actor);

        var code = command.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (code.Length is 0 or > 32)
            throw new ArgumentException("Enter a short component code of up to 32 characters.");
        if (await db.PayComponents.AsNoTracking().AnyAsync(c => c.Code == code, cancellationToken))
            throw new ArgumentException($"The component code {code} is already used.");

        var name = command.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a component name of up to 120 characters.");

        var kind = PayComponentKinds.All.FirstOrDefault(
            option => string.Equals(option, command.Kind?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Choose a valid component kind.");

        var legalReference = command.LegalReference?.Trim() ?? string.Empty;
        if (legalReference.Length > 300)
            throw new ArgumentException("The legal reference must be 300 characters or fewer.");
        var notes = command.Notes?.Trim() ?? string.Empty;
        if (notes.Length > 1000)
            throw new ArgumentException("Notes must be 1000 characters or fewer.");

        var component = new PayComponent
        {
            Code = code,
            Name = name,
            Kind = kind,
            IsStatutory = command.IsStatutory,
            LegalReference = legalReference,
            Notes = notes,
            SortOrder = (await db.PayComponents.MaxAsync(
                item => (int?)item.SortOrder, cancellationToken) ?? 0) + 10,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = Actor(actor)
        };

        db.PayComponents.Add(component);

        if (rate is not null)
            db.PayComponentRates.Add(NewRate(component.Id, rate, actor));

        await db.SaveChangesAsync(cancellationToken);

        var all = await GetComponentsAsync(actor, cancellationToken);
        return all.Single(item => item.Id == component.Id);
    }

    public async Task<PayComponentDto> AddComponentRateAsync(
        Guid componentId,
        AddPayComponentRateCommand command,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can configure pay rules.");
        RequireAssignedBranch(actor);

        var component = await db.PayComponents
            .SingleOrDefaultAsync(item => item.Id == componentId, cancellationToken)
            ?? throw new ArgumentException("The pay component does not exist.");

        var newRate = NewRate(component.Id, command, actor);

        // A new effective-dated version closes the previous one the day before it starts, so a
        // past run keeps reading the version that applied to its period.
        var previous = await db.PayComponentRates
            .Where(rate => rate.ComponentId == componentId &&
                (rate.EffectiveTo == null || rate.EffectiveTo >= newRate.EffectiveFrom))
            .ToListAsync(cancellationToken);
        foreach (var rate in previous)
            rate.EffectiveTo = newRate.EffectiveFrom.AddDays(-1);

        db.PayComponentRates.Add(newRate);
        await db.SaveChangesAsync(cancellationToken);

        var all = await GetComponentsAsync(actor, cancellationToken);
        return all.Single(item => item.Id == component.Id);
    }

    // ---- Employee pay list ------------------------------------------------------------------

    /// <summary>Employee pay setup, narrowed to the Payroll Officer's assigned branch when scoped.</summary>
    public async Task<IReadOnlyList<PayrollEmployeeRow>> GetEmployeesAsync(
        string? search,
        CancellationToken cancellationToken = default,
        PayrollActor? actor = null)
    {
        if (actor is not null)
            RequireAssignedBranch(actor);
        var employees = db.Employees.AsNoTracking().AsQueryable();
        if (actor?.BranchId is Guid branchScope)
            employees = employees.Where(employee => employee.BranchId == branchScope);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            employees = employees.Where(employee =>
                employee.EmployeeNumber.Contains(term) ||
                employee.FirstName.Contains(term) ||
                employee.LastName.Contains(term) ||
                employee.JobTitle.Contains(term) ||
                employee.Department.Contains(term));
        }

        var rows = await employees
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .Take(500)
            .ToListAsync(cancellationToken);

        var branchIds = rows
            .Where(employee => employee.BranchId.HasValue)
            .Select(employee => employee.BranchId!.Value)
            .Distinct()
            .ToArray();
        var branchNames = branchIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Branches.AsNoTracking()
                .Where(branch => branchIds.Contains(branch.Id))
                .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);

        return rows.Select(employee => new PayrollEmployeeRow(
            employee.Id,
            employee.EmployeeNumber,
            $"{employee.FirstName} {employee.LastName}".Trim(),
            employee.JobTitle,
            employee.Department.Length == 0 ? "Unassigned" : employee.Department,
            employee.BranchId is Guid branch ? branchNames.GetValueOrDefault(branch, "Branch removed") : string.Empty,
            employee.Status,
            employee.PayBasis,
            employee.PayRate)).ToList();
    }

    // ---- Effective-dated compensation -------------------------------------------------------

    public async Task<IReadOnlyList<CompensationHistoryRow>> GetCompensationHistoryAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default,
        PayrollActor? actor = null)
    {
        await RequireEmployeeScopeAsync(employeeId, actor, cancellationToken);

        await EnsureCompensationHistoryAsync(employeeId, null, cancellationToken);

        return await db.EmployeeCompensationHistories.AsNoTracking()
            .Where(row => row.EmployeeId == employeeId)
            .OrderByDescending(row => row.EffectiveFrom)
            .Select(row => new CompensationHistoryRow(
                row.Id,
                row.PayBasis,
                row.PayRate,
                row.EffectiveFrom,
                row.EffectiveTo,
                row.Note,
                row.CreatedBy,
                row.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CompensationHistoryRow>> AddCompensationHistoryAsync(
        Guid employeeId,
        AddCompensationHistoryCommand command,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can change employee pay.");

        var employee = await db.Employees
            .SingleOrDefaultAsync(item => item.Id == employeeId, cancellationToken)
            ?? throw new ArgumentException("The employee record does not exist.");
        await RequireEmployeeScopeAsync(employeeId, actor, cancellationToken);

        var basis = PayBasisOptions.Normalize(command.PayBasis);
        if (command.PayRate is not decimal submittedRate || submittedRate > MaxRate)
            throw new ArgumentException("Enter a positive pay rate no greater than 100,000,000.");
        var rate = decimal.Round(submittedRate, 2);
        if (rate <= 0m)
            throw new ArgumentException("Enter a positive pay rate no greater than 100,000,000.");

        var effectiveFrom = (command.EffectiveFrom ?? DateTime.UtcNow).Date;
        if (effectiveFrom < employee.HireDate.Date)
            throw new ArgumentException("A pay change cannot start before the employee's hire date.");
        if (effectiveFrom > DateTime.UtcNow.Date.AddYears(1))
            throw new ArgumentException("A pay change cannot start more than a year ahead.");

        var note = command.Note?.Trim() ?? string.Empty;
        if (note.Length > 500)
            throw new ArgumentException("The note must be 500 characters or fewer.");

        await EnsureCompensationHistoryAsync(employeeId, actor, cancellationToken);

        var overlapping = await db.EmployeeCompensationHistories
            .Where(row => row.EmployeeId == employeeId && row.EffectiveFrom == effectiveFrom)
            .ToListAsync(cancellationToken);
        db.EmployeeCompensationHistories.RemoveRange(overlapping);

        foreach (var row in await db.EmployeeCompensationHistories
            .Where(item => item.EmployeeId == employeeId && item.EffectiveFrom < effectiveFrom &&
                (item.EffectiveTo == null || item.EffectiveTo >= effectiveFrom))
            .ToListAsync(cancellationToken))
        {
            row.EffectiveTo = effectiveFrom.AddDays(-1);
        }

        var nextEffectiveFrom = await db.EmployeeCompensationHistories
            .Where(row => row.EmployeeId == employeeId && row.EffectiveFrom > effectiveFrom)
            .OrderBy(row => row.EffectiveFrom)
            .Select(row => (DateTime?)row.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        db.EmployeeCompensationHistories.Add(new EmployeeCompensationHistory
        {
            EmployeeId = employeeId,
            PayBasis = basis,
            PayRate = rate,
            EffectiveFrom = effectiveFrom,
            EffectiveTo = nextEffectiveFrom?.Date.AddDays(-1),
            Note = note,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = Actor(actor)
        });

        // The employee's current pay fields mirror the newest version so the directory and the
        // payroll history never disagree about what the person earns today.
        var newest = await db.EmployeeCompensationHistories.AsNoTracking()
            .Where(row => row.EmployeeId == employeeId)
            .OrderByDescending(row => row.EffectiveFrom)
            .FirstAsync(cancellationToken);
        if (newest.EffectiveFrom <= DateTime.UtcNow.Date)
        {
            employee.PayBasis = basis;
            employee.PayRate = rate;
            employee.UpdatedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetCompensationHistoryAsync(employeeId, cancellationToken, actor);
    }

    /// <summary>
    /// Called whenever the compensation screen saves a rate, so the history stays complete. The
    /// first call backfills from the employee record instead of inventing figures.
    /// </summary>
    public async Task EnsureCompensationHistoryAsync(
        Guid employeeId,
        PayrollActor? actor,
        CancellationToken cancellationToken = default)
    {
        if (await db.EmployeeCompensationHistories.AnyAsync(
            row => row.EmployeeId == employeeId, cancellationToken))
        {
            return;
        }

        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == employeeId, cancellationToken);
        if (employee is null)
            return;

        db.EmployeeCompensationHistories.Add(new EmployeeCompensationHistory
        {
            EmployeeId = employee.Id,
            PayBasis = employee.PayBasis,
            PayRate = employee.PayRate,
            EffectiveFrom = employee.HireDate.Date,
            Note = "Starting rate recorded when payroll history began.",
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = actor is null ? "System" : Actor(actor)
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Records a new pay version when the compensation screen changes the current rate.</summary>
    public async Task RecordCompensationChangeAsync(
        Guid employeeId,
        string payBasis,
        decimal? payRate,
        string actorName,
        CancellationToken cancellationToken = default)
    {
        await EnsureCompensationHistoryAsync(employeeId, null, cancellationToken);

        var effectiveFrom = DateTime.UtcNow.Date;
        var today = await db.EmployeeCompensationHistories
            .Where(row => row.EmployeeId == employeeId && row.EffectiveFrom == effectiveFrom)
            .ToListAsync(cancellationToken);
        db.EmployeeCompensationHistories.RemoveRange(today);

        foreach (var row in await db.EmployeeCompensationHistories
            .Where(row => row.EmployeeId == employeeId && row.EffectiveFrom < effectiveFrom &&
                (row.EffectiveTo == null || row.EffectiveTo >= effectiveFrom))
            .ToListAsync(cancellationToken))
        {
            row.EffectiveTo = effectiveFrom.AddDays(-1);
        }

        db.EmployeeCompensationHistories.Add(new EmployeeCompensationHistory
        {
            EmployeeId = employeeId,
            PayBasis = payBasis,
            PayRate = payRate,
            EffectiveFrom = effectiveFrom,
            Note = "Recorded from the employee compensation screen.",
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = actorName
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    // ---- Runs -------------------------------------------------------------------------------

    public async Task<PayrollContext> GetContextAsync(
        bool branchEnabled,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        RequireAssignedBranch(actor);
        var branches = branchEnabled
            ? await db.Branches.AsNoTracking()
                .Where(branch => branch.IsActive && (actor.BranchId == null || branch.Id == actor.BranchId))
                .OrderBy(branch => branch.Name)
                .Select(branch => new PayrollBranchOption(branch.Id, branch.Code, branch.Name))
                .ToListAsync(cancellationToken)
            : [];

        var policyNote = actor.IsPayroll
            ? (await EnsureSettingsAsync(cancellationToken)).PolicyNote
            : await db.PayrollSettings.AsNoTracking()
                .Select(settings => settings.PolicyNote)
                .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
        return new PayrollContext(
            branchEnabled,
            actor.IsPayroll,
            false,
            branches,
            policyNote);
    }

    public async Task<IReadOnlyList<PayrollRunRow>> GetRunsAsync(
        string? status,
        CancellationToken cancellationToken = default,
        PayrollActor? actor = null,
        Guid? selectedBranchId = null)
    {
        if (actor is not null)
            RequireAssignedBranch(actor);
        var runs = db.PayrollRuns.AsNoTracking().AsQueryable();
        if (actor?.IsPayroll == true && actor.BranchId is Guid ownBranch)
            runs = runs.Where(run => run.BranchId == ownBranch);
        else if (actor?.IsOwner == true && selectedBranchId is Guid selectedBranch)
            runs = runs.Where(run => run.BranchId == selectedBranch);
        if (!string.IsNullOrWhiteSpace(status) && PayrollRunStatuses.All.Contains(status.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var wanted = status.Trim();
            runs = runs.Where(run => run.Status == wanted);
        }

        var rows = await (
            from run in runs
            join branch in db.Branches.AsNoTracking() on run.BranchId equals branch.Id into branches
            from branch in branches.DefaultIfEmpty()
            orderby run.PeriodEnd descending, run.CreatedAtUtc descending
            select new { run, branchName = (string?)branch.Name }).ToListAsync(cancellationToken);

        return rows.Select(row => ToRunRow(row.run, row.branchName)).ToList();
    }

    public async Task<PayrollRunDetail?> GetRunAsync(
        Guid id,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll && !actor.IsOwner)
            throw new UnauthorizedAccessException("Payroll is available to a Payroll Officer and the Tenant Owner.");

        var run = await db.PayrollRuns.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (run is null)
            return null;
        EnsureRunScope(run, actor);

        var branchName = run.BranchId is Guid branchId
            ? await db.Branches.AsNoTracking()
                .Where(branch => branch.Id == branchId)
                .Select(branch => branch.Name)
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        var employees = await db.PayrollRunEmployees.AsNoTracking()
            .Where(employee => employee.RunId == id)
            .OrderBy(employee => employee.EmployeeName)
            .ToListAsync(cancellationToken);

        var employeeIds = employees.Select(employee => employee.Id).ToArray();
        List<PayrollRunItem> items = employeeIds.Length == 0
            ? []
            : await db.PayrollRunItems.AsNoTracking()
                .Where(item => employeeIds.Contains(item.RunEmployeeId))
                .OrderBy(item => item.Kind)
                .ThenBy(item => item.Name)
                .ToListAsync(cancellationToken);

        var events = await db.PayrollRunEvents.AsNoTracking()
            .Where(entry => entry.RunId == id)
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .Select(entry => new PayrollRunEventRow(
                entry.EventType, entry.Summary, entry.Note, entry.Actor, entry.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        var employeeRows = employees.Select(employee => ToEmployeeRow(
            employee,
            items.Where(item => item.RunEmployeeId == employee.Id)
                .Select(ToItemRow).ToList())).ToList();

        var branches = employeeRows
            .GroupBy(employee => employee.BranchName.Length == 0 ? "Company" : employee.BranchName)
            .Select(group => new PayrollBranchSummary(
                employees.First(employee => (employee.BranchName.Length == 0 ? "Company" : employee.BranchName) == group.Key).BranchId,
                group.Key,
                group.Count(),
                decimal.Round(group.Sum(employee => employee.GrossPay), 2),
                decimal.Round(group.Sum(employee => employee.Deductions), 2),
                decimal.Round(group.Sum(employee => employee.NetPay), 2)))
            .OrderBy(summary => summary.BranchName)
            .ToList();

        return new PayrollRunDetail(
            ToRunRow(run, branchName),
            run.PolicySnapshot,
            employeeRows,
            branches,
            events);
    }

    public async Task<PayslipRow?> GetPayslipAsync(
        Guid runId,
        Guid employeeId,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (actor.IsBranchManager)
            throw new UnauthorizedAccessException("Payslips are private to the Payroll Officer and the Tenant Owner.");

        var detail = await GetRunAsync(runId, actor, cancellationToken);
        if (detail is null)
            return null;

        var employee = detail.Employees.FirstOrDefault(item => item.EmployeeId == employeeId);
        if (employee is null)
            return null;

        return new PayslipRow(
            detail.Run.Number,
            employee.EmployeeName,
            employee.EmployeeNumber,
            employee.BranchName,
            detail.Run.PeriodStart,
            detail.Run.PeriodEnd,
            detail.Run.Status,
            employee.GrossPay,
            employee.Deductions,
            employee.NetPay,
            employee.Items);
    }

    public async Task<PayrollRunDetail> CreateRunAsync(
        CreatePayrollRunCommand command,
        bool branchEnabled,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can prepare payroll runs.");

        var start = (command.PeriodStart ?? default).Date;
        var end = (command.PeriodEnd ?? default).Date;
        if (start == default || end == default)
            throw new ArgumentException("Enter the payroll period start and end dates.");
        if (end < start)
            throw new ArgumentException("The period end cannot be before the period start.");
        if ((end - start).TotalDays + 1 > 62)
            throw new ArgumentException("A payroll period cannot be longer than 62 days.");
        if (end > DateTime.UtcNow.Date.AddDays(1))
            throw new ArgumentException("Payroll cannot be prepared for a future period.");
        if (start < new DateTime(2000, 1, 1))
            throw new ArgumentException("Enter a valid payroll period.");

        var scope = PayrollRunScopes.All.FirstOrDefault(
            option => string.Equals(option, command.Scope?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? PayrollRunScopes.Company;

        Guid? branchId = null;
        if (branchEnabled && actor.BranchId is Guid assignedBranch)
        {
            if (!await db.Branches.AsNoTracking().AnyAsync(
                    branch => branch.Id == assignedBranch && branch.IsActive, cancellationToken))
                throw new UnauthorizedAccessException("The Payroll Officer branch assignment is no longer active.");
            branchId = assignedBranch;
            scope = PayrollRunScopes.Branch;
        }
        else if (branchEnabled && actor.BranchId is null)
        {
            throw new UnauthorizedAccessException("A Payroll Officer must be assigned to a branch in this tenant.");
        }
        else if (branchEnabled && scope == PayrollRunScopes.Branch)
        {
            if (command.BranchId is not Guid selected ||
                !await db.Branches.AsNoTracking().AnyAsync(
                    branch => branch.Id == selected && branch.IsActive, cancellationToken))
            {
                throw new ArgumentException("Choose an active branch for a branch payroll run.");
            }

            branchId = selected;
        }
        else if (!branchEnabled)
        {
            scope = PayrollRunScopes.Company;
        }

        Guid? adjustmentFor = null;
        var adjustmentNote = string.Empty;
        if (command.AdjustmentForRunId is Guid closedRunId)
        {
            var closed = await db.PayrollRuns.AsNoTracking()
                .SingleOrDefaultAsync(run => run.Id == closedRunId, cancellationToken)
                ?? throw new ArgumentException("The payroll run being adjusted does not exist.");
            if (!string.Equals(closed.Status, PayrollRunStatuses.Closed, StringComparison.Ordinal) &&
                !string.Equals(closed.Status, PayrollRunStatuses.Paid, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Adjustments are only needed for paid or closed runs. Edit this run instead.");
            }

            adjustmentFor = closed.Id;
            adjustmentNote = command.AdjustmentNote?.Trim() ?? string.Empty;
            if (adjustmentNote.Length == 0)
                throw new ArgumentException("Describe the adjustment this run carries.");
        }

        if (adjustmentNote.Length > 1000)
            throw new ArgumentException("The adjustment note must be 1000 characters or fewer.");

        var now = DateTime.UtcNow;
        var run = new PayrollRun
        {
            Number = await NextRunNumberAsync(start, cancellationToken),
            PeriodStart = start,
            PeriodEnd = end,
            PayDate = command.PayDate?.Date ?? await DefaultPayDateAsync(end, cancellationToken),
            Scope = scope,
            BranchId = branchId,
            Status = PayrollRunStatuses.Draft,
            CreatedByUserId = actor.UserId ?? Guid.Empty,
            CreatedBy = Actor(actor),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            AdjustmentForRunId = adjustmentFor,
            AdjustmentNote = adjustmentNote
        };

        db.PayrollRuns.Add(run);
        db.PayrollRunEvents.Add(new PayrollRunEvent
        {
            RunId = run.Id,
            EventType = PayrollAuditEventTypes.Created,
            Summary = $"Draft run created for {start:yyyy-MM-dd} to {end:yyyy-MM-dd}.",
            Note = adjustmentNote,
            ActorUserId = actor.UserId,
            Actor = Actor(actor),
            OccurredAtUtc = now
        });

        await SaveAsync(cancellationToken);

        // A new run always starts from a calculation so HR never sees placeholder zero totals.
        return await CalculateAsync(run.Id, branchEnabled, actor, cancellationToken);
    }

    public async Task<PayrollRunDetail> CalculateAsync(
        Guid runId,
        bool branchEnabled,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can calculate payroll.");

        var run = await db.PayrollRuns
            .SingleOrDefaultAsync(item => item.Id == runId, cancellationToken)
            ?? throw new ArgumentException("The payroll run does not exist.");
        EnsureRunScope(run, actor);

        if (!PayrollRunStatuses.IsEditable(run.Status))
            throw new InvalidOperationException("Only draft or returned runs can be recalculated.");

        var settings = await EnsureSettingsAsync(cancellationToken);
        var components = await LoadRuleBookAsync(run.PeriodStart, run.PeriodEnd, cancellationToken);

        var existing = await db.PayrollRunEmployees.Where(item => item.RunId == runId).ToListAsync(cancellationToken);
        var existingIds = existing.Select(item => item.Id).ToArray();
        if (existingIds.Length > 0)
        {
            var existingItems = await db.PayrollRunItems
                .Where(item => existingIds.Contains(item.RunEmployeeId))
                .ToListAsync(cancellationToken);
            db.PayrollRunItems.RemoveRange(existingItems);
            db.PayrollRunEmployees.RemoveRange(existing);
        }

        var employees = await db.Employees.AsNoTracking()
            .Where(employee => employee.HireDate <= run.PeriodEnd &&
                (employee.EndDate == null || employee.EndDate >= run.PeriodStart))
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .ToListAsync(cancellationToken);

        if (run.BranchId is Guid branchId)
            employees = employees.Where(employee => employee.BranchId == branchId).ToList();

        var branchNames = await db.Branches.AsNoTracking()
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);
        var compensation = await db.EmployeeCompensationHistories.AsNoTracking()
            .Where(row => row.EffectiveFrom <= run.PeriodEnd &&
                (row.EffectiveTo == null || row.EffectiveTo >= run.PeriodStart))
            .ToListAsync(cancellationToken);
        var employeeIds = employees.Select(employee => employee.Id).ToArray();
        var schedules = await db.EmployeeWorkSchedules.AsNoTracking()
            .Where(schedule => employeeIds.Contains(schedule.EmployeeId) &&
                schedule.EffectiveFrom <= run.PeriodEnd &&
                (schedule.EffectiveTo == null || schedule.EffectiveTo >= run.PeriodStart))
            .ToListAsync(cancellationToken);
        var attendance = await db.AttendanceRecords.AsNoTracking()
            .Where(record => record.WorkDate >= run.PeriodStart && record.WorkDate <= run.PeriodEnd)
            .ToListAsync(cancellationToken);
        var corrections = await db.AttendanceCorrections.AsNoTracking()
            .Where(correction => correction.Status == AttendanceCorrectionStatuses.Applied)
            .ToListAsync(cancellationToken);
        var correctionByRecord = corrections
            .GroupBy(correction => correction.AttendanceId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(c => c.DecidedAtUtc).First());

        var now = DateTime.UtcNow;
        var runEmployees = new List<PayrollRunEmployee>();
        var runItems = new List<PayrollRunItem>();
        var exceptionCount = 0;

        foreach (var employee in employees)
        {
            var result = CalculateEmployee(
                employee,
                run,
                settings,
                components,
                compensation.Where(row => row.EmployeeId == employee.Id).ToList(),
                schedules.Where(schedule => schedule.EmployeeId == employee.Id).ToList(),
                attendance.Where(record => record.EmployeeId == employee.Id).ToList(),
                correctionByRecord,
                branchNames);

            runEmployees.Add(result.Employee);
            runItems.AddRange(result.Items);
            if (!string.Equals(result.Employee.Status, PayrollEmployeeStatuses.Ok, StringComparison.Ordinal))
                exceptionCount++;
        }

        db.PayrollRunEmployees.AddRange(runEmployees);
        db.PayrollRunItems.AddRange(runItems);

        run.EmployeeCount = runEmployees.Count;
        run.GrossTotal = decimal.Round(runEmployees.Sum(item => item.GrossPay), 2);
        run.DeductionTotal = decimal.Round(runEmployees.Sum(item => item.Deductions), 2);
        run.EmployerContributionTotal = decimal.Round(runEmployees.Sum(item => item.EmployerContributions), 2);
        run.NetTotal = decimal.Round(runEmployees.Sum(item => item.NetPay), 2);
        run.ExceptionCount = exceptionCount;
        run.PolicySnapshot = BuildPolicySnapshot(settings, components, run);
        run.UpdatedAtUtc = now;
        run.Status = PayrollRunStatuses.Draft;

        db.PayrollRunEvents.Add(new PayrollRunEvent
        {
            RunId = run.Id,
            EventType = PayrollAuditEventTypes.Calculated,
            Summary =
                $"Calculated {run.EmployeeCount} employee(s): gross {run.GrossTotal:N2}, " +
                $"deductions {run.DeductionTotal:N2}, net {run.NetTotal:N2}, {exceptionCount} exception(s).",
            ActorUserId = actor.UserId,
            Actor = Actor(actor),
            OccurredAtUtc = now
        });

        await SaveAsync(cancellationToken);
        _ = branchEnabled;

        return await GetRunAsync(run.Id, actor, cancellationToken)
            ?? throw new InvalidOperationException("The payroll run could not be read back.");
    }

    public async Task<PayrollRunDetail> SubmitRunAsync(
        Guid runId,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can finalize payroll runs.");

        var run = await db.PayrollRuns
            .SingleOrDefaultAsync(item => item.Id == runId, cancellationToken)
            ?? throw new ArgumentException("The payroll run does not exist.");
        EnsureRunScope(run, actor);

        if (!PayrollRunStatuses.IsEditable(run.Status))
            throw new InvalidOperationException("Only draft or returned runs can be submitted.");

        var employees = await db.PayrollRunEmployees.AsNoTracking()
            .Where(item => item.RunId == runId)
            .ToListAsync(cancellationToken);
        if (employees.Count == 0)
            throw new InvalidOperationException("Calculate the run before submitting it.");

        var errors = employees
            .Where(item => string.Equals(item.Status, PayrollEmployeeStatuses.Error, StringComparison.Ordinal))
            .Select(item => item.EmployeeName)
            .ToList();
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Fix these employees before submitting: " + string.Join(", ", errors) + ".");
        }

        var now = DateTime.UtcNow;
        run.Status = PayrollRunStatuses.Finalized;
        run.SubmittedByUserId = actor.UserId;
        run.SubmittedBy = Actor(actor);
        run.SubmittedAtUtc = now;
        run.UpdatedAtUtc = now;

        // Tie the locked attendance to the run so payroll can be traced back from a date.
        var start = run.PeriodStart;
        var end = run.PeriodEnd;
        var employeeIds = employees.Select(item => item.EmployeeId).ToArray();
        var records = await db.AttendanceRecords
            .Where(record => record.WorkDate >= start && record.WorkDate <= end &&
                record.Status == AttendanceStatuses.Locked &&
                employeeIds.Contains(record.EmployeeId))
            .ToListAsync(cancellationToken);
        foreach (var record in records)
            record.PayrollRunId = run.Id;

        db.PayrollRunEvents.Add(new PayrollRunEvent
        {
            RunId = run.Id,
            EventType = PayrollAuditEventTypes.Finalized,
            Summary = $"Payroll finalized by the Payroll Officer with {employees.Count} employee(s).",
            ActorUserId = actor.UserId,
            Actor = Actor(actor),
            OccurredAtUtc = now
        });

        await SaveAsync(cancellationToken);
        return await GetRunAsync(run.Id, actor, cancellationToken)
            ?? throw new InvalidOperationException("The payroll run could not be read back.");
    }

    public async Task<PayrollRunDetail> RecordPaymentAsync(
        Guid runId,
        RecordPaymentCommand command,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can record payroll payment.");

        var run = await db.PayrollRuns
            .SingleOrDefaultAsync(item => item.Id == runId, cancellationToken)
            ?? throw new ArgumentException("The payroll run does not exist.");
        EnsureRunScope(run, actor);

        if (!PayrollRunStatuses.IsFinalized(run.Status))
            throw new InvalidOperationException("Finalize the payroll run before recording payment.");

        var paidDate = (command.PaidDate ?? DateTime.UtcNow).Date;
        if (paidDate > DateTime.UtcNow.Date.AddDays(1))
            throw new ArgumentException("The payment date cannot be in the future.");
        if (paidDate < run.PeriodStart)
            throw new ArgumentException("The payment date cannot be before the payroll period.");

        var method = command.Method?.Trim() ?? string.Empty;
        if (method.Length is 0 or > 64)
            throw new ArgumentException("Enter the payment method, for example bank transfer or cash.");
        var reference = command.Reference?.Trim() ?? string.Empty;
        if (reference.Length > 120)
            throw new ArgumentException("The payment reference must be 120 characters or fewer.");

        var now = DateTime.UtcNow;
        run.PaidDate = paidDate;
        run.PaymentMethod = method;
        run.PaymentReference = reference;
        run.PaidByUserId = actor.UserId;
        run.PaidBy = Actor(actor);
        run.PaidAtUtc = now;
        run.Status = PayrollRunStatuses.Paid;
        run.UpdatedAtUtc = now;

        db.PayrollRunEvents.Add(new PayrollRunEvent
        {
            RunId = run.Id,
            EventType = PayrollAuditEventTypes.PaymentRecorded,
            Summary = $"Payment recorded for {paidDate:yyyy-MM-dd} via {method} ({reference}).",
            ActorUserId = actor.UserId,
            Actor = Actor(actor),
            OccurredAtUtc = now
        });

        await SaveAsync(cancellationToken);
        return await GetRunAsync(run.Id, actor, cancellationToken)
            ?? throw new InvalidOperationException("The payroll run could not be read back.");
    }

    /// <summary>
    /// Closes a paid run. From here the run is immutable; a later correction is a new run that
    /// points back at this one instead of editing it.
    /// </summary>
    public async Task<PayrollRunDetail> CloseRunAsync(
        Guid runId,
        PayrollActor actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsPayroll)
            throw new UnauthorizedAccessException("Only a Payroll Officer can close payroll runs.");

        var run = await db.PayrollRuns
            .SingleOrDefaultAsync(item => item.Id == runId, cancellationToken)
            ?? throw new ArgumentException("The payroll run does not exist.");
        EnsureRunScope(run, actor);

        if (string.Equals(run.Status, PayrollRunStatuses.Closed, StringComparison.Ordinal))
            return await GetRunAsync(run.Id, actor, cancellationToken)
                ?? throw new InvalidOperationException("The payroll run could not be read back.");

        if (!string.Equals(run.Status, PayrollRunStatuses.Paid, StringComparison.Ordinal))
            throw new InvalidOperationException("Record the payment before closing the run.");

        var now = DateTime.UtcNow;
        run.Status = PayrollRunStatuses.Closed;
        run.ClosedByUserId = actor.UserId;
        run.ClosedBy = Actor(actor);
        run.ClosedAtUtc = now;
        run.UpdatedAtUtc = now;

        db.PayrollRunEvents.Add(new PayrollRunEvent
        {
            RunId = run.Id,
            EventType = PayrollAuditEventTypes.Closed,
            Summary = "Run closed and locked. Later corrections belong to a new adjustment run.",
            ActorUserId = actor.UserId,
            Actor = Actor(actor),
            OccurredAtUtc = now
        });

        await SaveAsync(cancellationToken);
        return await GetRunAsync(run.Id, actor, cancellationToken)
            ?? throw new InvalidOperationException("The payroll run could not be read back.");
    }

    // ---- Calculation ------------------------------------------------------------------------

    private async Task<Employee> RequireEmployeeScopeAsync(
        Guid employeeId,
        PayrollActor? actor,
        CancellationToken cancellationToken)
    {
        if (actor?.IsPayroll == true && actor.BranchEnabled && actor.BranchId is null)
            throw new UnauthorizedAccessException("The Payroll Officer must be assigned to a branch.");
        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == employeeId, cancellationToken)
            ?? throw new ArgumentException("The employee record does not exist.");
        if (actor?.BranchId is Guid branchId && employee.BranchId != branchId)
            throw new UnauthorizedAccessException("This employee is outside your assigned payroll branch.");
        return employee;
    }

    private static void EnsureRunScope(PayrollRun run, PayrollActor actor)
    {
        RequireAssignedBranch(actor);
        if (actor.IsPayroll && actor.BranchId is Guid branchId && run.BranchId != branchId)
            throw new UnauthorizedAccessException("This payroll run is outside your assigned branch.");
    }

    private static void RequireAssignedBranch(PayrollActor actor)
    {
        if (actor.IsPayroll && actor.BranchEnabled && actor.BranchId is null)
            throw new UnauthorizedAccessException("The Payroll Officer must be assigned to a branch.");
    }

    private sealed record ScheduleCoverage(
        IReadOnlyList<DateTime> ExpectedWorkdays,
        IReadOnlyDictionary<DateTime, EmployeeWorkSchedule> ScheduleByDate,
        int ScheduleGapDays,
        int PeriodScheduledDays,
        decimal PeriodScheduledHours);

    private sealed record EmployeePayVersion(string PayBasis, decimal? PayRate, DateTime EffectiveFrom, string Source);

    private sealed class PayrollLineAccumulator(EmployeePayVersion version)
    {
        public EmployeePayVersion Version { get; } = version;
        public decimal Amount { get; set; }
        public int Days { get; set; }
        public decimal Hours { get; set; }
    }

    private (PayrollRunEmployee Employee, List<PayrollRunItem> Items) CalculateEmployee(
        Employee employee, PayrollRun run, PayrollSettings settings, RuleBook components,
        IReadOnlyList<EmployeeCompensationHistory> compensation,
        IReadOnlyList<EmployeeWorkSchedule> schedules,
        IReadOnlyList<AttendanceRecord> attendance,
        IReadOnlyDictionary<Guid, AttendanceCorrection> corrections,
        IReadOnlyDictionary<Guid, string> branchNames)
    {
        var notes = new List<string>();
        var items = new List<PayrollRunItem>();
        var record = new PayrollRunEmployee
        {
            RunId = run.Id, EmployeeId = employee.Id, EmployeeNumber = employee.EmployeeNumber,
            EmployeeName = $"{employee.FirstName} {employee.LastName}".Trim(), JobTitle = employee.JobTitle,
            BranchId = employee.BranchId,
            BranchName = employee.BranchId is Guid branchId
                ? branchNames.GetValueOrDefault(branchId, "Branch removed")
                : (run.BranchId is null ? "Company" : "Unassigned"),
            PayBasis = employee.PayBasis, PayRate = employee.PayRate
        };

        var coverage = BuildScheduleCoverage(employee, run, schedules);
        var employedStart = employee.HireDate.Date > run.PeriodStart.Date ? employee.HireDate.Date : run.PeriodStart.Date;
        var employedEnd = employee.EndDate?.Date is DateTime endDate && endDate < run.PeriodEnd.Date ? endDate : run.PeriodEnd.Date;
        var periodRecords = attendance.Where(item =>
            item.WorkDate.Date >= run.PeriodStart.Date && item.WorkDate.Date <= run.PeriodEnd.Date).ToList();
        var employedRecords = periodRecords.Where(item =>
            item.WorkDate.Date >= employedStart && item.WorkDate.Date <= employedEnd).ToList();
        var locked = employedRecords.Where(item =>
            string.Equals(item.Status, AttendanceStatuses.Locked, StringComparison.Ordinal)).ToList();
        var unlocked = employedRecords.Count - locked.Count;
        if (unlocked > 0)
            notes.Add($"{unlocked} attendance entr{(unlocked == 1 ? "y is" : "ies are")} not finalized.");

        var lockedByDate = locked.GroupBy(item => item.WorkDate.Date)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.UpdatedAtUtc).First());
        var missingDates = coverage.ExpectedWorkdays.Where(day => !lockedByDate.ContainsKey(day)).OrderBy(day => day).ToList();
        var errors = new List<string>();
        if (coverage.ScheduleGapDays > 0)
            errors.Add($"{coverage.ScheduleGapDays} employed calendar day(s) have no assigned work schedule.");
        if (coverage.PeriodScheduledDays == 0)
            errors.Add("The assigned work schedule has no working days in this payroll period.");
        if (missingDates.Count > 0)
        {
            var dates = string.Join(", ", missingDates.Take(5).Select(day => day.ToString("d MMM")));
            var more = missingDates.Count > 5 ? $" and {missingDates.Count - 5} more" : string.Empty;
            errors.Add($"{missingDates.Count} scheduled workday(s) need finalized attendance: {dates}{more}.");
        }

        var valuesByDate = new Dictionary<DateTime, (AttendanceRecord Entry, string Type, decimal Hours, decimal Overtime)>();
        var daysWorked = 0;
        var leaveDays = 0;
        var absentDays = 0;
        var hoursWorked = 0m;
        var overtimeHours = 0m;
        foreach (var entry in locked)
        {
            var values = corrections.TryGetValue(entry.Id, out var correction)
                ? (Type: correction.AttendanceType,
                   Hours: AttendanceService.WorkedHours(correction.TimeIn, correction.TimeOut, correction.BreakMinutes),
                   Overtime: correction.OvertimeHours)
                : (Type: entry.AttendanceType, Hours: AttendanceService.WorkedHours(entry), Overtime: entry.OvertimeHours);
            valuesByDate[entry.WorkDate.Date] = (entry, values.Type, values.Hours, values.Overtime);
            if (AttendanceTypes.IsWorked(values.Type))
            {
                daysWorked++;
                hoursWorked += values.Hours;
            }
            else if (AttendanceTypes.IsPaidLeave(values.Type))
                leaveDays++;
            else
                absentDays++;
            overtimeHours += values.Overtime;
        }

        record.PeriodDays = Math.Max(1, (int)(run.PeriodEnd.Date - run.PeriodStart.Date).TotalDays + 1);
        record.DaysWorked = daysWorked;
        record.LeaveDays = leaveDays;
        record.AbsentDays = absentDays;
        record.HoursWorked = decimal.Round(hoursWorked, 2);
        record.OvertimeHours = decimal.Round(overtimeHours, 2);
        record.AttendanceRecords = locked.Count;

        var datesNeedingPay = coverage.ExpectedWorkdays
            .Concat(valuesByDate.Where(pair => AttendanceTypes.IsWorked(pair.Value.Type) ||
                    pair.Value.Overtime > 0m ||
                    (AttendanceTypes.IsPaidLeave(pair.Value.Type) && settings.PaidLeaveEnabled))
                .Select(pair => pair.Key))
            .Distinct().OrderBy(day => day).ToList();
        var versionByDate = new Dictionary<DateTime, EmployeePayVersion>();
        var missingPayVersionDates = new List<DateTime>();
        var missingPositiveRateDates = new List<DateTime>();
        foreach (var day in datesNeedingPay)
        {
            var version = ResolvePayVersion(employee, compensation, day);
            if (version is null)
                missingPayVersionDates.Add(day);
            else if (version.PayRate is null or <= 0m)
                missingPositiveRateDates.Add(day);
            else
                versionByDate[day] = version;
        }

        if (missingPayVersionDates.Count > 0)
        {
            errors.Add(
                $"No pay version covers {missingPayVersionDates.Count} scheduled workday(s) " +
                $"from {missingPayVersionDates[0]:d MMM} to {missingPayVersionDates[^1]:d MMM yyyy}. " +
                "Add a version in Payroll Officer > Employees & pay, then recalculate.");
        }
        if (missingPositiveRateDates.Count > 0)
        {
            errors.Add(
                $"No positive pay rate covers {missingPositiveRateDates.Count} scheduled workday(s) " +
                $"from {missingPositiveRateDates[0]:d MMM} to {missingPositiveRateDates[^1]:d MMM yyyy}. " +
                $"In Employees & pay, record a positive rate effective by {missingPositiveRateDates[0]:d MMM yyyy}, then recalculate.");
        }

        if (errors.Count > 0)
        {
            record.Status = PayrollEmployeeStatuses.Error;
            record.Notes = string.Join(" ", errors.Concat(notes));
            return (record, items);
        }

        var usedVersions = versionByDate.Values.DistinctBy(version =>
                (version.PayBasis, version.PayRate, version.EffectiveFrom))
            .OrderBy(version => version.EffectiveFrom).ToList();
        var latestVersion = usedVersions.LastOrDefault();
        if (latestVersion is not null)
        {
            record.PayBasis = latestVersion.PayBasis;
            record.PayRate = latestVersion.PayRate;
            record.CompensationEffectiveFrom = latestVersion.EffectiveFrom;
            record.CompensationSource = usedVersions.Count > 1
                ? "Effective-dated compensation history (multiple versions)"
                : latestVersion.Source;
        }
        else
            record.CompensationSource = "No pay version used";
        foreach (var version in usedVersions.Where(item => item.Source.StartsWith("Backfilled", StringComparison.Ordinal)))
            notes.Add($"The starting rate was backfilled effective {version.EffectiveFrom:yyyy-MM-dd}.");

        var baseLines = new Dictionary<string, PayrollLineAccumulator>(StringComparer.Ordinal);
        var absenceDeduction = 0m;
        var unpaidAbsenceDays = 0;
        void AddBase(EmployeePayVersion version, decimal amount, int days, decimal hours)
        {
            var key = $"{version.EffectiveFrom:yyyyMMdd}|{version.PayBasis}|{version.PayRate:0.####}";
            if (!baseLines.TryGetValue(key, out var line))
                baseLines[key] = line = new PayrollLineAccumulator(version);
            line.Amount += amount;
            line.Days += days;
            line.Hours += hours;
        }

        foreach (var day in coverage.ExpectedWorkdays)
        {
            var version = versionByDate[day];
            var basis = PayBasisOptions.Normalize(version.PayBasis);
            var scheduledHours = coverage.ScheduleByDate.TryGetValue(day, out var schedule)
                ? WorkScheduleService.ScheduledHours(schedule.StartTime, schedule.EndTime, schedule.BreakMinutes)
                : 0m;
            if (basis is not (PayBasisOptions.Monthly or PayBasisOptions.SemiMonthly))
                continue;

            var perDay = PayPeriodAmount(basis, version.PayRate!.Value, settings) / coverage.PeriodScheduledDays;
            AddBase(version, perDay, 1, scheduledHours);
            var attendanceValue = valuesByDate[day];
            if (string.Equals(attendanceValue.Type, AttendanceTypes.Absent, StringComparison.OrdinalIgnoreCase) ||
                (AttendanceTypes.IsPaidLeave(attendanceValue.Type) && !settings.PaidLeaveEnabled))
            {
                absenceDeduction += perDay;
                unpaidAbsenceDays++;
            }
        }

        foreach (var pair in valuesByDate.OrderBy(pair => pair.Key))
        {
            var day = pair.Key;
            var values = pair.Value;
            if (!AttendanceTypes.IsWorked(values.Type) &&
                !(AttendanceTypes.IsPaidLeave(values.Type) && settings.PaidLeaveEnabled))
                continue;

            var version = versionByDate[day];
            var basis = PayBasisOptions.Normalize(version.PayBasis);
            var rate = version.PayRate!.Value;
            var schedule = coverage.ScheduleByDate.GetValueOrDefault(day);
            var scheduledHours = schedule is null ? 0m :
                WorkScheduleService.ScheduledHours(schedule.StartTime, schedule.EndTime, schedule.BreakMinutes);

            if (basis == PayBasisOptions.Hourly)
            {
                var payableHours = AttendanceTypes.IsPaidLeave(values.Type) ? scheduledHours : values.Hours;
                AddBase(version, rate * payableHours, AttendanceTypes.IsWorked(values.Type) ? 1 : 0, payableHours);
            }
            else if (basis == PayBasisOptions.Daily)
                AddBase(version, rate, AttendanceTypes.IsWorked(values.Type) ? 1 : 0, values.Hours);

            if (AttendanceTypes.IsWorked(values.Type) && schedule is not null && scheduledHours > 0m &&
                WorkScheduleDays.Includes(schedule.WorkDays, day.DayOfWeek))
            {
                if (values.Hours + 0.01m < scheduledHours)
                    notes.Add($"{day:d MMM}: {values.Hours:0.##} hours recorded against {scheduledHours:0.##} scheduled; review the short hours.");
                else if (values.Hours > scheduledHours + 0.01m && values.Overtime <= 0m)
                    notes.Add($"{day:d MMM}: hours exceed the schedule; review whether overtime should be recorded.");
            }
        }

        var overtimePay = 0m;
        var overtimeRule = components.Find(PayComponentCalculationTypes.PerOvertimeHour, PayComponentKinds.Earning);
        if (overtimeHours > 0m && overtimeRule is null)
            notes.Add("Overtime hours exist but no overtime rule is configured for this period.");
        else if (overtimeHours > 0m && overtimeRule is not null)
        {
            foreach (var pair in valuesByDate.Where(pair => pair.Value.Overtime > 0m).OrderBy(pair => pair.Key))
            {
                var version = versionByDate[pair.Key];
                var basis = PayBasisOptions.Normalize(version.PayBasis);
                var rate = version.PayRate!.Value;
                var schedule = coverage.ScheduleByDate.GetValueOrDefault(pair.Key);
                var scheduledHours = schedule is null ? 0m :
                    WorkScheduleService.ScheduledHours(schedule.StartTime, schedule.EndTime, schedule.BreakMinutes);
                var hourly = basis switch
                {
                    PayBasisOptions.Hourly => rate,
                    PayBasisOptions.Daily => scheduledHours > 0m ? rate / scheduledHours : 0m,
                    _ => coverage.PeriodScheduledHours > 0m
                        ? PayPeriodAmount(basis, rate, settings) / coverage.PeriodScheduledHours
                        : 0m
                };
                overtimePay += hourly * (overtimeRule.Rate / 100m) * pair.Value.Overtime;
            }

            overtimePay = decimal.Round(overtimePay, 2);
            items.Add(ToItem(record.Id, overtimeRule, overtimePay,
                $"{overtimeHours:0.##} overtime hour(s) at {overtimeRule.Rate:0.##}% of the effective hourly rate."));
        }

        var basicPay = decimal.Round(baseLines.Values.Sum(line => line.Amount), 2);
        foreach (var line in baseLines.Values.OrderBy(line => line.Version.EffectiveFrom))
        {
            var basis = PayBasisOptions.Normalize(line.Version.PayBasis);
            var note = basis is PayBasisOptions.Monthly or PayBasisOptions.SemiMonthly
                ? $"{PayBasisDescription(basis)} {line.Version.PayRate!.Value:N2}; allocated across " +
                  $"{coverage.PeriodScheduledDays} scheduled day(s), including {line.Days} employed day(s)."
                : basis == PayBasisOptions.Daily
                    ? $"{line.Days} paid day(s) at the daily rate."
                    : $"{line.Hours:0.##} paid hour(s) at the hourly rate.";
            items.Add(new PayrollRunItem
            {
                RunEmployeeId = record.Id, Code = "BASE", Name = "Basic pay",
                Kind = PayComponentKinds.Earning, CalculationType = basis,
                Rate = line.Version.PayRate!.Value, BasisNote = note,
                RuleVersion = $"{line.Version.Source}; effective {line.Version.EffectiveFrom:yyyy-MM-dd}",
                Amount = decimal.Round(line.Amount, 2)
            });
        }

        absenceDeduction = decimal.Round(absenceDeduction, 2);
        if (unpaidAbsenceDays > 0)
            items.Add(new PayrollRunItem
            {
                RunEmployeeId = record.Id, Code = "ABSENCE", Name = "Unpaid absence",
                Kind = PayComponentKinds.Deduction, CalculationType = "ScheduledDay",
                Rate = decimal.Round(absenceDeduction / unpaidAbsenceDays, 4),
                BasisNote = $"{unpaidAbsenceDays} scheduled day(s) marked absent or unpaid leave.",
                RuleVersion = $"Schedule-based proration; {coverage.PeriodScheduledDays} scheduled day(s) in the period.",
                Amount = absenceDeduction,
                Note = "Deduction uses the effective pay rate and assigned schedule for each date."
            });

        var otherEarnings = 0m;
        foreach (var rule in components.Earnings.Where(rule =>
            !string.Equals(rule.CalculationType, PayComponentCalculationTypes.PerOvertimeHour, StringComparison.Ordinal)))
        {
            var amount = Apply(rule, basicPay, basicPay, 0m);
            if (amount == 0m)
                continue;
            otherEarnings += amount;
            items.Add(ToItem(record.Id, rule, amount, rule.BasisNote));
        }

        var gross = decimal.Round(basicPay + overtimePay + otherEarnings, 2);
        if (gross < 0m)
            gross = 0m;
        var deductions = absenceDeduction;
        var employer = 0m;
        foreach (var rule in components.Deductions)
        {
            var amount = Apply(rule, basicPay, gross, overtimeHours);
            if (amount == 0m)
                continue;
            deductions += amount;
            items.Add(ToItem(record.Id, rule, amount, rule.BasisNote));
        }
        foreach (var rule in components.EmployerContributions)
        {
            var amount = Apply(rule, basicPay, gross, overtimeHours);
            if (amount == 0m)
                continue;
            employer += amount;
            items.Add(ToItem(record.Id, rule, amount,
                "Employer contribution: paid by the company, not deducted from the employee."));
        }
        foreach (var rule in components.NonCash)
        {
            var amount = Apply(rule, basicPay, gross, overtimeHours);
            if (amount != 0m)
                items.Add(ToItem(record.Id, rule, amount, "Non-cash information; does not affect net pay."));
        }

        if (components.StatutoryMissing)
            notes.Add("No statutory deduction rule is configured for this period; nothing was withheld.");
        record.BasicPay = basicPay;
        record.OvertimePay = overtimePay;
        record.OtherEarnings = otherEarnings;
        record.AbsenceAdjustment = absenceDeduction;
        record.GrossPay = gross;
        record.Deductions = decimal.Round(deductions, 2);
        record.EmployerContributions = decimal.Round(employer, 2);
        record.NetPay = decimal.Round(gross - deductions, 2);
        record.Status = notes.Count == 0 ? PayrollEmployeeStatuses.Ok : PayrollEmployeeStatuses.Warning;
        record.Notes = string.Join(" ", notes.Distinct(StringComparer.Ordinal));
        return (record, items);
    }

    private static ScheduleCoverage BuildScheduleCoverage(
        Employee employee, PayrollRun run, IReadOnlyList<EmployeeWorkSchedule> assignments)
    {
        var expected = new List<DateTime>();
        var byDate = new Dictionary<DateTime, EmployeeWorkSchedule>();
        var gaps = 0;
        var scheduledDays = 0;
        var scheduledHours = 0m;
        var hireDate = employee.HireDate.Date;
        var lastEmploymentDate = employee.EndDate?.Date;

        for (var day = run.PeriodStart.Date; day <= run.PeriodEnd.Date; day = day.AddDays(1))
        {
            var employed = day >= hireDate && (lastEmploymentDate is null || day <= lastEmploymentDate.Value);
            var assignment = assignments
                .Where(item => item.EffectiveFrom.Date <= day &&
                    (item.EffectiveTo is null || item.EffectiveTo.Value.Date >= day))
                .OrderByDescending(item => item.EffectiveFrom).FirstOrDefault();
            if (assignment is null && day < hireDate)
                assignment = assignments.OrderBy(item => item.EffectiveFrom).FirstOrDefault();
            else if (assignment is null && lastEmploymentDate is DateTime end && day > end)
                assignment = assignments.OrderByDescending(item => item.EffectiveFrom).FirstOrDefault();

            if (assignment is null)
            {
                if (employed)
                    gaps++;
                continue;
            }

            byDate[day] = assignment;
            if (!WorkScheduleDays.Includes(assignment.WorkDays, day.DayOfWeek))
                continue;
            scheduledDays++;
            scheduledHours += WorkScheduleService.ScheduledHours(assignment.StartTime, assignment.EndTime, assignment.BreakMinutes);
            if (employed)
                expected.Add(day);
        }

        return new ScheduleCoverage(expected, byDate, gaps, scheduledDays, scheduledHours);
    }

    private static EmployeePayVersion? ResolvePayVersion(
        Employee employee, IReadOnlyList<EmployeeCompensationHistory> compensation, DateTime day)
    {
        var row = compensation
            .Where(item => item.EffectiveFrom.Date <= day.Date &&
                (item.EffectiveTo is null || item.EffectiveTo.Value.Date >= day.Date))
            .OrderByDescending(item => item.EffectiveFrom).FirstOrDefault();
        if (row is not null)
        {
            var source = row.Note.StartsWith("Starting rate", StringComparison.Ordinal)
                ? "Backfilled starting rate"
                : "Effective-dated compensation history";
            return new EmployeePayVersion(row.PayBasis, row.PayRate, row.EffectiveFrom.Date, source);
        }

        return compensation.Count == 0
            ? new EmployeePayVersion(employee.PayBasis, employee.PayRate, employee.HireDate.Date,
                "Current employee record; no effective-dated history")
            : null;
    }

    private static decimal PayPeriodAmount(string basis, decimal rate, PayrollSettings settings)
    {
        var periodsPerMonth = string.Equals(settings.PayFrequency, "Semi-monthly", StringComparison.OrdinalIgnoreCase)
            ? 2m : 1m;
        if (string.Equals(basis, PayBasisOptions.Monthly, StringComparison.OrdinalIgnoreCase))
            return rate / periodsPerMonth;
        if (string.Equals(basis, PayBasisOptions.SemiMonthly, StringComparison.OrdinalIgnoreCase))
            return rate * 2m / periodsPerMonth;
        return rate;
    }

    private static string PayBasisDescription(string basis) =>
        string.Equals(basis, PayBasisOptions.Monthly, StringComparison.OrdinalIgnoreCase)
            ? "Monthly salary"
            : "Semi-monthly amount per semi-monthly run";
    private static decimal Apply(PayComponentRule rule, decimal basic, decimal gross, decimal overtimeHours) =>
        rule.CalculationType switch
        {
            PayComponentCalculationTypes.PercentOfGross => decimal.Round(gross * (rule.Rate / 100m), 2),
            PayComponentCalculationTypes.PercentOfBasic => decimal.Round(basic * (rule.Rate / 100m), 2),
            PayComponentCalculationTypes.FixedAmount => decimal.Round(rule.Rate, 2),
            PayComponentCalculationTypes.PerOvertimeHour => decimal.Round(rule.Rate * overtimeHours, 2),
            _ => 0m
        };

    private async Task<RuleBook> LoadRuleBookAsync(
        DateTime periodStart,
        DateTime periodEnd,
        CancellationToken cancellationToken)
    {
        var components = await db.PayComponents.AsNoTracking()
            .Where(component => component.IsActive)
            .OrderBy(component => component.SortOrder)
            .ToListAsync(cancellationToken);
        var rates = await db.PayComponentRates.AsNoTracking()
            .Where(rate => rate.EffectiveFrom <= periodEnd &&
                (rate.EffectiveTo == null || rate.EffectiveTo >= periodStart))
            .OrderByDescending(rate => rate.EffectiveFrom)
            .ToListAsync(cancellationToken);

        var rules = new List<PayComponentRule>();
        foreach (var component in components)
        {
            var rate = rates.FirstOrDefault(item => item.ComponentId == component.Id);
            if (rate is null)
                continue;

            rules.Add(new PayComponentRule(
                component.Id,
                component.Code,
                component.Name,
                component.Kind,
                component.IsStatutory,
                rate.Id,
                rate.CalculationType,
                rate.Rate,
                rate.BasisNote,
                string.IsNullOrWhiteSpace(rate.RuleVersion) ? $"v {rate.EffectiveFrom:yyyy-MM-dd}" : rate.RuleVersion,
                rate.EffectiveFrom));
        }

        return new RuleBook(rules);
    }

    private static PayComponentRate NewRate(
        Guid componentId,
        AddPayComponentRateCommand command,
        PayrollActor actor)
    {
        var type = PayComponentCalculationTypes.All.FirstOrDefault(
            option => string.Equals(option, command.CalculationType?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Choose a calculation type.");
        if (command.Rate is < 0 or > MaxRate)
            throw new ArgumentException("The rate must be between 0 and 100,000,000.");
        if (type is PayComponentCalculationTypes.PercentOfGross or PayComponentCalculationTypes.PercentOfBasic &&
            command.Rate > 100)
        {
            throw new ArgumentException("A percentage rate cannot exceed 100.");
        }

        var effectiveFrom = (command.EffectiveFrom ?? DateTime.UtcNow).Date;
        if (effectiveFrom < new DateTime(2000, 1, 1))
            throw new ArgumentException("Choose a valid effective date.");

        var basis = command.BasisNote?.Trim() ?? string.Empty;
        if (basis.Length > 1000)
            throw new ArgumentException("The basis note must be 1000 characters or fewer.");
        var version = command.RuleVersion?.Trim() ?? string.Empty;
        if (version.Length > 80)
            throw new ArgumentException("The rule version must be 80 characters or fewer.");

        return new PayComponentRate
        {
            ComponentId = componentId,
            EffectiveFrom = effectiveFrom,
            CalculationType = type,
            Rate = decimal.Round(command.Rate, 4),
            BasisNote = basis,
            RuleVersion = version.Length == 0 ? $"v {effectiveFrom:yyyy-MM-dd}" : version,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = Actor(actor)
        };
    }

    /// <summary>
    /// A second user may have locked or submitted the same run. The row version makes that an
    /// explicit conflict instead of silently overwriting their work.
    /// </summary>
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidOperationException(
                "This payroll run was changed by someone else. Reload it and try again.");
        }
    }

    private async Task<PayrollSettings> EnsureSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await db.PayrollSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
            return settings;

        settings = new PayrollSettings();
        db.PayrollSettings.Add(settings);
        await db.SaveChangesAsync(cancellationToken);
        return settings;
    }

    private async Task<DateTime> DefaultPayDateAsync(DateTime periodEnd, CancellationToken cancellationToken)
    {
        var settings = await EnsureSettingsAsync(cancellationToken);
        return periodEnd.AddDays(settings.PayDateOffsetDays);
    }

    private async Task<string> NextRunNumberAsync(DateTime periodStart, CancellationToken cancellationToken)
    {
        var prefix = $"PR-{periodStart:yyyyMM}-";
        var numbers = await db.PayrollRuns.AsNoTracking()
            .Where(run => run.Number.StartsWith(prefix))
            .Select(run => run.Number)
            .ToListAsync(cancellationToken);

        var highest = 0;
        foreach (var number in numbers)
        {
            if (int.TryParse(number[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                highest = Math.Max(highest, value);
        }

        return prefix + (highest + 1).ToString("D3", CultureInfo.InvariantCulture);
    }

    private static string BuildPolicySnapshot(PayrollSettings settings, RuleBook book, PayrollRun run)
    {
        var text = new StringBuilder();
        text.AppendLine($"Pay frequency: {settings.PayFrequency}");
        text.AppendLine("Fixed pay proration: assigned work schedule; finalized attendance is required for every scheduled workday.");
        text.AppendLine($"Paid leave: {(settings.PaidLeaveEnabled ? "Yes" : "No")}");
        text.AppendLine($"Pay date rule: period end + {settings.PayDateOffsetDays} day(s)");
        if (settings.PolicyNote.Length > 0)
            text.AppendLine($"Policy note: {settings.PolicyNote}");
        text.AppendLine($"Period: {run.PeriodStart:yyyy-MM-dd} to {run.PeriodEnd:yyyy-MM-dd}");
        foreach (var rule in book.All)
        {
            text.AppendLine(
                $"{rule.Code} {rule.Name} [{rule.Kind}] {rule.CalculationType} " +
                $"{rule.Rate.ToString("0.####", CultureInfo.InvariantCulture)} " +
                $"({rule.RuleVersion}, effective {rule.EffectiveFrom:yyyy-MM-dd})");
        }

        if (book.StatutoryMissing)
            text.AppendLine("Statutory deductions: no effective rule configured for this period.");
        return text.ToString();
    }

    // ---- Mapping ----------------------------------------------------------------------------

    private static PayrollSettingsDto ToSettings(PayrollSettings settings) => new(
        settings.PayFrequency,
        settings.WorkingDaysPerMonth,
        settings.PaidLeaveEnabled,
        settings.PayDateOffsetDays,
        settings.PolicyNote,
        settings.UpdatedAtUtc,
        settings.UpdatedBy);

    private static PayComponentRateDto ToRateDto(PayComponentRate rate) => new(
        rate.Id,
        rate.EffectiveFrom,
        rate.EffectiveTo,
        rate.CalculationType,
        rate.Rate,
        rate.BasisNote,
        rate.RuleVersion);

    private static PayrollRunRow ToRunRow(PayrollRun run, string? branchName) => new(
        run.Id,
        run.Number,
        run.PeriodStart,
        run.PeriodEnd,
        run.PayDate,
        run.Scope,
        branchName,
        run.Status,
        run.EmployeeCount,
        run.GrossTotal,
        run.DeductionTotal,
        run.NetTotal,
        run.ExceptionCount,
        run.CreatedBy,
        run.CreatedAtUtc,
        run.DecisionNote,
        run.PaidDate,
        run.PaymentMethod,
        run.PaymentReference,
        run.AdjustmentForRunId,
        run.AdjustmentNote);

    private static PayrollRunEmployeeRow ToEmployeeRow(
        PayrollRunEmployee employee,
        IReadOnlyList<PayrollRunItemRow> items) => new(
        employee.Id,
        employee.EmployeeId,
        employee.EmployeeNumber,
        employee.EmployeeName,
        employee.JobTitle,
        employee.BranchName,
        employee.PayBasis,
        employee.PayRate,
        employee.CompensationEffectiveFrom,
        employee.CompensationSource,
        employee.DaysWorked,
        employee.LeaveDays,
        employee.AbsentDays,
        employee.HoursWorked,
        employee.OvertimeHours,
        employee.AttendanceRecords,
        employee.BasicPay,
        employee.OvertimePay,
        employee.OtherEarnings,
        employee.AbsenceAdjustment,
        employee.GrossPay,
        employee.Deductions,
        employee.EmployerContributions,
        employee.NetPay,
        employee.Status,
        employee.Notes,
        items);

    private static PayrollRunItemRow ToItemRow(PayrollRunItem item) => new(
        item.Code,
        item.Name,
        item.Kind,
        item.CalculationType,
        item.Rate,
        item.BasisNote,
        item.RuleVersion,
        item.Amount,
        item.IsStatutory,
        item.Note);

    private static PayrollRunItem ToItem(Guid runEmployeeId, PayComponentRule rule, decimal amount, string note) => new()
    {
        RunEmployeeId = runEmployeeId,
        ComponentId = rule.ComponentId,
        ComponentRateId = rule.RateId,
        Code = rule.Code,
        Name = rule.Name,
        Kind = rule.Kind,
        CalculationType = rule.CalculationType,
        Rate = rule.Rate,
        BasisNote = rule.BasisNote,
        RuleVersion = rule.RuleVersion,
        Amount = amount,
        IsStatutory = rule.IsStatutory,
        Note = note
    };

    private static string Actor(PayrollActor actor) =>
        string.IsNullOrWhiteSpace(actor.Name) ? "Payroll user" : actor.Name.Trim();

    private sealed record PayComponentRule(
        Guid ComponentId,
        string Code,
        string Name,
        string Kind,
        bool IsStatutory,
        Guid RateId,
        string CalculationType,
        decimal Rate,
        string BasisNote,
        string RuleVersion,
        DateTime EffectiveFrom);

    private sealed class RuleBook(IReadOnlyList<PayComponentRule> rules)
    {
        public IReadOnlyList<PayComponentRule> All => rules;

        public IReadOnlyList<PayComponentRule> Earnings =>
            rules.Where(rule => rule.Kind == PayComponentKinds.Earning).ToList();

        public IReadOnlyList<PayComponentRule> Deductions =>
            rules.Where(rule => rule.Kind == PayComponentKinds.Deduction).ToList();

        public IReadOnlyList<PayComponentRule> EmployerContributions =>
            rules.Where(rule => rule.Kind == PayComponentKinds.EmployerContribution).ToList();

        public IReadOnlyList<PayComponentRule> NonCash =>
            rules.Where(rule => rule.Kind == PayComponentKinds.NonCash).ToList();

        /// <summary>True when the company has not configured any statutory deduction yet.</summary>
        public bool StatutoryMissing =>
            !rules.Any(rule => rule.IsStatutory && rule.Kind == PayComponentKinds.Deduction);

        public PayComponentRule? Find(string calculationType, string kind) =>
            rules.FirstOrDefault(rule =>
                string.Equals(rule.CalculationType, calculationType, StringComparison.Ordinal) &&
                string.Equals(rule.Kind, kind, StringComparison.Ordinal));
    }
}
