using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.HumanResources;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Modules.HumanResources;

/// <summary>One row of the employee directory, with the branch name already resolved.</summary>
public sealed record EmployeeProfile(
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

    /// <summary>The directory shows blank departments as Unassigned instead of an empty cell.</summary>
    public string DepartmentLabel => Department.Length == 0 ? "Unassigned" : Department;
}

/// <summary>One page of the directory plus the totals the header and footer need.</summary>
public sealed record EmployeePage(
    IReadOnlyList<EmployeeProfile> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record EmployeeDirectoryQuery(
    string? Search,
    string? Status,
    Guid? BranchId,
    string? Department,
    bool UnassignedDepartment,
    int Page,
    int PageSize);

public sealed record SaveEmployeeCommand(
    string? EmployeeNumber,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? Address,
    string? Department,
    string? JobTitle,
    string? EmploymentType,
    DateTime? HireDate,
    string? Status,
    DateTime? EndDate,
    Guid? BranchId,
    string? Notes);

public sealed record EmployeeAuditEntry(
    Guid Id,
    string EventType,
    string Summary,
    string Actor,
    DateTime OccurredAtUtc);

public sealed record DepartmentHeadcount(string Department, int Active, int Inactive, int Total);

public sealed record WorkforceSummary(
    int Total,
    int Active,
    int Inactive,
    IReadOnlyList<DepartmentHeadcount> Departments);

public sealed record WorkforceBranchOption(Guid Id, string Code, string Name);

public sealed record WorkforceOptions(
    bool BranchEnabled,
    IReadOnlyList<WorkforceBranchOption> Branches,
    IReadOnlyList<string> Departments,
    IReadOnlyList<string> EmploymentTypes,
    IReadOnlyList<string> PayBases,
    IReadOnlyList<string> Statuses,
    string SuggestedEmployeeNumber);

/// <summary>Who made a change, so the audit trail can name them without reading the Master DB.</summary>
public sealed record WorkforceActor(Guid? UserId, string Name);

internal sealed record NormalizedEmployee(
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

/// <summary>
/// The employee directory for one tenant. The tenant database is already isolated per tenant, so
/// nothing here accepts a tenant id; the branch rules come from the caller's plan instead of the
/// request body, and employee numbers stay unique inside the company.
/// Login accounts are a separate record and are never created from here.
/// </summary>
public sealed class EmployeeDirectoryService(TenantDbContext db)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    public async Task<WorkforceOptions> GetOptionsAsync(
        bool branchEnabled,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        var branchesQuery = db.Branches.AsNoTracking().Where(branch => branch.IsActive);
        if (branchEnabled && branchId is Guid assignedBranch)
            branchesQuery = branchesQuery.Where(branch => branch.Id == assignedBranch);
        var branches = branchEnabled
            ? await branchesQuery
                .OrderBy(branch => branch.Name)
                .Select(branch => new WorkforceBranchOption(branch.Id, branch.Code, branch.Name))
                .ToListAsync(cancellationToken)
            : [];

        var scopedEmployees = db.Employees.AsNoTracking().AsQueryable();
        if (branchEnabled && branchId is Guid employeeBranch)
            scopedEmployees = scopedEmployees.Where(employee => employee.BranchId == employeeBranch);
        var departments = await scopedEmployees
            .Where(employee => employee.Department != string.Empty)
            .Select(employee => employee.Department)
            .Distinct()
            .OrderBy(department => department)
            .ToListAsync(cancellationToken);

        // A company's own employment wording (Seasonal, Casual…) is suggested back to them.
        var usedTypes = await scopedEmployees
            .Select(employee => employee.EmploymentType)
            .Distinct()
            .ToListAsync(cancellationToken);

        var employmentTypes = EmploymentTypes.All
            .Concat(usedTypes
                .Where(type => type.Length > 0 &&
                    !EmploymentTypes.All.Contains(type, StringComparer.OrdinalIgnoreCase))
                .OrderBy(type => type, StringComparer.OrdinalIgnoreCase))
            .ToList();

        return new WorkforceOptions(
            branchEnabled,
            branches,
            departments,
            employmentTypes,
            PayBasisOptions.All,
            EmployeeStatus.All,
            await SuggestEmployeeNumberAsync(cancellationToken));
    }

    /// <summary>The next free staff number, offered as a starting point that HR can overwrite.</summary>
    public async Task<string> SuggestEmployeeNumberAsync(CancellationToken cancellationToken = default)
    {
        var prefix = EmployeeNumberFormat.Prefix;
        var numbers = await db.Employees.AsNoTracking()
            .Where(employee => employee.EmployeeNumber.StartsWith(prefix))
            .Select(employee => employee.EmployeeNumber)
            .ToListAsync(cancellationToken);

        var highest = 0;
        foreach (var number in numbers)
        {
            var suffix = number[prefix.Length..];
            if (int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
                value > highest)
            {
                highest = value;
            }
        }

        return prefix + (highest + 1).ToString($"D{EmployeeNumberFormat.Digits}", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// One page of the directory. Search, status, department and branch are applied in the
    /// database, so a large workforce is never truncated by a fixed row cap.
    /// </summary>
    public async Task<EmployeePage> GetPageAsync(
        EmployeeDirectoryQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

        var employees = db.Employees.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            employees = employees.Where(employee => employee.Status == status);
        }

        if (query.BranchId is Guid branchId)
            employees = employees.Where(employee => employee.BranchId == branchId);

        if (query.UnassignedDepartment)
            employees = employees.Where(employee => employee.Department == string.Empty);
        else if (!string.IsNullOrWhiteSpace(query.Department))
        {
            var department = query.Department.Trim();
            employees = employees.Where(employee => employee.Department == department);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            employees = employees.Where(employee =>
                employee.EmployeeNumber.Contains(search) ||
                employee.FirstName.Contains(search) ||
                employee.LastName.Contains(search) ||
                employee.Email.Contains(search) ||
                employee.Phone.Contains(search) ||
                employee.Department.Contains(search) ||
                employee.JobTitle.Contains(search) ||
                employee.EmploymentType.Contains(search));
        }

        var totalCount = await employees.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);
        if (page > totalPages)
            page = totalPages;

        var rows = await employees
            .OrderBy(employee => employee.LastName)
            .ThenBy(employee => employee.FirstName)
            .ThenBy(employee => employee.EmployeeNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new EmployeePage(await ToProfilesAsync(rows, cancellationToken), page, pageSize, totalCount);
    }

    /// <summary>Company-wide headcount for the overview page, independent of the directory page.</summary>
    public async Task<WorkforceSummary> GetSummaryAsync(
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        var employees = db.Employees.AsNoTracking().AsQueryable();
        if (branchId is Guid assignedBranch)
            employees = employees.Where(employee => employee.BranchId == assignedBranch);
        var rows = await employees
            .Select(employee => new { employee.Department, employee.Status })
            .ToListAsync(cancellationToken);

        var active = rows.Count(row =>
            string.Equals(row.Status, EmployeeStatus.Active, StringComparison.OrdinalIgnoreCase));

        var departments = rows
            .GroupBy(row => row.Department, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var activeCount = group.Count(row =>
                    string.Equals(row.Status, EmployeeStatus.Active, StringComparison.OrdinalIgnoreCase));
                var label = group.Key.Length == 0 ? "Unassigned" : group.Key;
                return new DepartmentHeadcount(label, activeCount, group.Count() - activeCount, group.Count());
            })
            .OrderByDescending(department => department.Total)
            .ThenBy(department => department.Department, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new WorkforceSummary(rows.Count, active, rows.Count - active, departments);
    }

    public async Task<EmployeeProfile?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (employee is null)
            return null;

        return (await ToProfilesAsync([employee], cancellationToken))[0];
    }

    public async Task<IReadOnlyList<EmployeeAuditEntry>> GetHistoryAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var exists = await db.Employees.AsNoTracking()
            .AnyAsync(employee => employee.Id == id, cancellationToken);
        if (!exists)
            throw new ArgumentException("The employee record does not exist.");

        return await db.EmployeeAuditEvents.AsNoTracking()
            .Where(entry => entry.EmployeeId == id)
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .Select(entry => new EmployeeAuditEntry(
                entry.Id,
                entry.EventType,
                entry.Summary,
                entry.Actor,
                entry.OccurredAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<EmployeeProfile> CreateAsync(
        SaveEmployeeCommand command,
        bool branchEnabled,
        WorkforceActor actor,
        CancellationToken cancellationToken = default)
    {
        var normalized = await NormalizeAsync(command, existingId: null, branchEnabled, cancellationToken);

        var now = DateTime.UtcNow;
        var employee = new Employee
        {
            EmployeeNumber = normalized.EmployeeNumber,
            FirstName = normalized.FirstName,
            LastName = normalized.LastName,
            Email = normalized.Email,
            Phone = normalized.Phone,
            Address = normalized.Address,
            Department = normalized.Department,
            JobTitle = normalized.JobTitle,
            EmploymentType = normalized.EmploymentType,
            HireDate = normalized.HireDate,
            Status = normalized.Status,
            EndDate = normalized.EndDate,
            BranchId = normalized.BranchId,
            Notes = normalized.Notes,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.Employees.Add(employee);
        AddAudit(employee.Id, EmployeeAuditEventTypes.Created, "Employee record created.", actor, now);
        await SaveChangesAsync(cancellationToken);

        return await GetAsync(employee.Id, cancellationToken)
            ?? throw new InvalidOperationException("The employee record could not be read back.");
    }

    public async Task<EmployeeProfile> UpdateAsync(
        Guid id,
        SaveEmployeeCommand command,
        bool branchEnabled,
        WorkforceActor actor,
        CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The employee record does not exist.");

        var normalized = await NormalizeAsync(command, existingId: id, branchEnabled, cancellationToken);
        var changes = DescribeChanges(employee, normalized);

        employee.EmployeeNumber = normalized.EmployeeNumber;
        employee.FirstName = normalized.FirstName;
        employee.LastName = normalized.LastName;
        employee.Email = normalized.Email;
        employee.Phone = normalized.Phone;
        employee.Address = normalized.Address;
        employee.Department = normalized.Department;
        employee.JobTitle = normalized.JobTitle;
        employee.EmploymentType = normalized.EmploymentType;
        employee.HireDate = normalized.HireDate;
        employee.Status = normalized.Status;
        employee.EndDate = normalized.EndDate;
        employee.BranchId = normalized.BranchId;
        employee.Notes = normalized.Notes;

        var now = DateTime.UtcNow;
        employee.UpdatedAtUtc = now;
        if (changes.Count > 0)
            AddAudit(id, EmployeeAuditEventTypes.Updated, $"Changed: {string.Join(", ", changes)}.", actor, now);

        await SaveChangesAsync(cancellationToken);

        return await GetAsync(employee.Id, cancellationToken)
            ?? throw new InvalidOperationException("The employee record could not be read back.");
    }

    /// <summary>
    /// Active or Inactive. Inactive records stay in the directory for history and carry the
    /// effective last day; reactivating clears it. Records are never deleted.
    /// </summary>
    public async Task<EmployeeProfile> SetStatusAsync(
        Guid id,
        string? status,
        DateTime? endDate,
        WorkforceActor actor,
        CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ArgumentException("The employee record does not exist.");

        var normalizedStatus = EmployeeStatus.All.FirstOrDefault(
            option => string.Equals(option, status?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (normalizedStatus is null)
            throw new ArgumentException($"Status must be {EmployeeStatus.Active} or {EmployeeStatus.Inactive}.");

        if (normalizedStatus == EmployeeStatus.Active && endDate is not null)
            throw new ArgumentException("An active employee cannot have an end date.");

        var effectiveEnd = normalizedStatus == EmployeeStatus.Inactive
            ? (endDate?.Date ?? DateTime.UtcNow.Date)
            : (DateTime?)null;

        if (effectiveEnd is DateTime end && end < employee.HireDate.Date)
            throw new ArgumentException("The end date cannot be before the hire date.");

        if (string.Equals(employee.Status, normalizedStatus, StringComparison.Ordinal) &&
            employee.EndDate?.Date == effectiveEnd)
        {
            return await GetAsync(employee.Id, cancellationToken)
                ?? throw new InvalidOperationException("The employee record could not be read back.");
        }

        employee.Status = normalizedStatus;
        employee.EndDate = effectiveEnd;
        var now = DateTime.UtcNow;
        employee.UpdatedAtUtc = now;

        AddAudit(
            employee.Id,
            EmployeeAuditEventTypes.StatusChanged,
            normalizedStatus == EmployeeStatus.Inactive
                ? $"Marked inactive, effective {effectiveEnd:yyyy-MM-dd}."
                : "Reactivated.",
            actor,
            now);

        await SaveChangesAsync(cancellationToken);

        return await GetAsync(employee.Id, cancellationToken)
            ?? throw new InvalidOperationException("The employee record could not be read back.");
    }

    private void AddAudit(
        Guid employeeId,
        string eventType,
        string summary,
        WorkforceActor actor,
        DateTime occurredAtUtc)
    {
        // Names of the fields only: never contact details, addresses, notes or rates.
        db.EmployeeAuditEvents.Add(new EmployeeAuditEvent
        {
            EmployeeId = employeeId,
            EventType = eventType,
            Summary = summary,
            ActorUserId = actor.UserId,
            Actor = string.IsNullOrWhiteSpace(actor.Name) ? "HR Officer" : actor.Name.Trim(),
            OccurredAtUtc = occurredAtUtc
        });
    }

    private static List<string> DescribeChanges(Employee current, NormalizedEmployee normalized)
    {
        var changes = new List<string>();

        if (!string.Equals(current.EmployeeNumber, normalized.EmployeeNumber, StringComparison.Ordinal))
            changes.Add("Employee number");
        if (!string.Equals(current.FirstName, normalized.FirstName, StringComparison.Ordinal) ||
            !string.Equals(current.LastName, normalized.LastName, StringComparison.Ordinal))
            changes.Add("Name");
        if (!string.Equals(current.Email, normalized.Email, StringComparison.Ordinal))
            changes.Add("Email");
        if (!string.Equals(current.Phone, normalized.Phone, StringComparison.Ordinal))
            changes.Add("Phone");
        if (!string.Equals(current.Address, normalized.Address, StringComparison.Ordinal))
            changes.Add("Address");
        if (!string.Equals(current.Department, normalized.Department, StringComparison.Ordinal))
            changes.Add("Department");
        if (!string.Equals(current.JobTitle, normalized.JobTitle, StringComparison.Ordinal))
            changes.Add("Job title");
        if (!string.Equals(current.EmploymentType, normalized.EmploymentType, StringComparison.Ordinal))
            changes.Add("Employment type");
        if (current.HireDate.Date != normalized.HireDate)
            changes.Add("Hire date");
        if (!string.Equals(current.Status, normalized.Status, StringComparison.Ordinal))
            changes.Add("Status");
        if (current.EndDate?.Date != normalized.EndDate)
            changes.Add("End date");
        if (current.BranchId != normalized.BranchId)
            changes.Add("Branch");
        if (!string.Equals(current.Notes, normalized.Notes, StringComparison.Ordinal))
            changes.Add("Notes");

        return changes;
    }

    private async Task<IReadOnlyList<EmployeeProfile>> ToProfilesAsync(
        IReadOnlyList<Employee> employees,
        CancellationToken cancellationToken)
    {
        if (employees.Count == 0)
            return [];

        var branchIds = employees
            .Where(employee => employee.BranchId.HasValue)
            .Select(employee => employee.BranchId!.Value)
            .Distinct()
            .ToArray();
        var branchNames = branchIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Branches.AsNoTracking()
                .Where(branch => branchIds.Contains(branch.Id))
                .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);

        return employees
            .Select(employee => new EmployeeProfile(
                employee.Id,
                employee.EmployeeNumber,
                employee.FirstName,
                employee.LastName,
                employee.Email,
                employee.Phone,
                employee.Address,
                employee.Department,
                employee.JobTitle,
                employee.EmploymentType,
                employee.HireDate,
                employee.Status,
                employee.EndDate,
                employee.BranchId,
                employee.BranchId is Guid id
                    ? branchNames.GetValueOrDefault(id, "Branch removed")
                    : null,
                employee.Notes,
                employee.CreatedAtUtc,
                employee.UpdatedAtUtc))
            .ToList();
    }

    private async Task<NormalizedEmployee> NormalizeAsync(
        SaveEmployeeCommand command,
        Guid? existingId,
        bool branchEnabled,
        CancellationToken cancellationToken)
    {
        var employeeNumber = command.EmployeeNumber?.Trim().ToUpperInvariant() ?? string.Empty;
        if (employeeNumber.Length is 0 or > 32)
            throw new ArgumentException("Enter an employee number of up to 32 characters.");

        var duplicate = await db.Employees.AsNoTracking().AnyAsync(
            employee => employee.EmployeeNumber == employeeNumber &&
                (existingId == null || employee.Id != existingId.Value),
            cancellationToken);
        if (duplicate)
            throw new EmployeeNumberConflictException(
                $"Employee number {employeeNumber} is already used by another employee.");

        var firstName = command.FirstName?.Trim() ?? string.Empty;
        if (firstName.Length is 0 or > 80)
            throw new ArgumentException("Enter the employee's first name.");

        var lastName = command.LastName?.Trim() ?? string.Empty;
        if (lastName.Length is 0 or > 80)
            throw new ArgumentException("Enter the employee's last name.");

        var email = command.Email?.Trim() ?? string.Empty;
        if (email.Length > 254)
            throw new ArgumentException("The email address is too long.");
        if (email.Length > 0 && (!email.Contains('@') || email.StartsWith('@') || email.EndsWith('@')))
            throw new ArgumentException("Enter a valid email address, or leave it blank.");

        var phone = command.Phone?.Trim() ?? string.Empty;
        if (phone.Length > 32)
            throw new ArgumentException("The phone number must be 32 characters or fewer.");

        var address = command.Address?.Trim() ?? string.Empty;
        if (address.Length > 300)
            throw new ArgumentException("The address must be 300 characters or fewer.");

        // Departments are the company's own wording, and an employee may have none.
        var department = command.Department?.Trim() ?? string.Empty;
        if (department.Length > 80)
            throw new ArgumentException("The department must be 80 characters or fewer.");

        // Job titles are free text and are never checked against the login roles.
        var jobTitle = command.JobTitle?.Trim() ?? string.Empty;
        if (jobTitle.Length is 0 or > 120)
            throw new ArgumentException("Enter the employee's job title.");

        var employmentType = EmploymentTypes.Normalize(command.EmploymentType);
        if (employmentType.Length > EmploymentTypes.MaxLength)
            throw new ArgumentException(
                $"The employment type must be {EmploymentTypes.MaxLength} characters or fewer.");

        var hireDate = (command.HireDate ?? default).Date;
        if (hireDate == default)
            throw new ArgumentException("Choose the employee's hire date.");
        if (hireDate < new DateTime(1950, 1, 1) || hireDate > DateTime.UtcNow.Date.AddYears(1))
            throw new ArgumentException("Enter a hire date within the last century and the coming year.");

        var status = EmployeeStatus.All.FirstOrDefault(
            option => string.Equals(option, command.Status?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? EmployeeStatus.Active;

        // Only an inactive employee carries the effective last day; the rule is checked here as
        // well as in the editor so a direct request cannot store an end date on an active record.
        if (!string.Equals(status, EmployeeStatus.Inactive, StringComparison.Ordinal) &&
            command.EndDate is not null)
        {
            throw new ArgumentException("An active employee cannot have an end date.");
        }

        DateTime? endDate = null;
        if (string.Equals(status, EmployeeStatus.Inactive, StringComparison.Ordinal))
        {
            endDate = (command.EndDate ?? DateTime.UtcNow.Date).Date;
            if (endDate < hireDate)
                throw new ArgumentException("The end date cannot be before the hire date.");
        }

        Guid? branchId = null;
        if (branchEnabled)
        {
            if (command.BranchId is not Guid selectedBranch)
                throw new ArgumentException("Choose the employee's branch.");

            var branchExists = await db.Branches.AsNoTracking().AnyAsync(
                branch => branch.Id == selectedBranch && branch.IsActive,
                cancellationToken);
            if (!branchExists)
                throw new ArgumentException("Choose an active branch in this company.");

            branchId = selectedBranch;
        }

        var notes = command.Notes?.Trim() ?? string.Empty;
        if (notes.Length > 1000)
            throw new ArgumentException("Notes must be 1000 characters or fewer.");

        return new NormalizedEmployee(
            employeeNumber,
            firstName,
            lastName,
            email,
            phone,
            address,
            department,
            jobTitle,
            employmentType,
            hireDate,
            status,
            endDate,
            branchId,
            notes);
    }

    /// <summary>
    /// Two HR officers can add people at the same moment; the database's unique index is the
    /// final word, so a duplicate number becomes the same friendly conflict the check produces.
    /// </summary>
    private async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw new EmployeeNumberConflictException(
                "That employee number was just taken by someone else. Choose another number.");
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException sql &&
        sql.Number is 2601 or 2627;
}

/// <summary>Raised when a staff number would be duplicated inside the tenant.</summary>
public sealed class EmployeeNumberConflictException(string message) : Exception(message);
