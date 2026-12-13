namespace ThreadFlow.Domain.Modules.Payroll;

/// <summary>
/// The three-letter day labels used inside a work-week pattern. The text is stored, not a flag
/// set, so an administrator can read and correct it in the database without a decode table.
/// </summary>
public static class WorkScheduleDays
{
    public const int MaxLength = 32;

    public static readonly IReadOnlyList<string> All = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

    private static readonly DayOfWeek[] Order =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    ];

    public static string Label(DayOfWeek day) => All[(int)day switch
    {
        0 => 6, // Sunday sits last in the stored list
        _ => (int)day - 1
    }];

    public static string Format(IEnumerable<DayOfWeek> days)
    {
        var chosen = days.ToHashSet();
        return string.Join(',', Order.Where(chosen.Contains).Select(Label));
    }

    /// <summary>Reads a stored pattern. Unknown words are refused so a typo cannot vanish.</summary>
    public static bool TryParse(string? text, out IReadOnlyList<DayOfWeek> days, out string? error)
    {
        days = [];
        error = null;

        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            error = "Choose at least one working day.";
            return false;
        }

        var parsed = new List<DayOfWeek>();
        foreach (var part in trimmed.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var index = All.ToList().FindIndex(
                label => string.Equals(label, part, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                error = $"\"{part}\" is not a working day. Use Mon, Tue, Wed, Thu, Fri, Sat or Sun.";
                return false;
            }

            var day = All[index] switch
            {
                "Mon" => DayOfWeek.Monday,
                "Tue" => DayOfWeek.Tuesday,
                "Wed" => DayOfWeek.Wednesday,
                "Thu" => DayOfWeek.Thursday,
                "Fri" => DayOfWeek.Friday,
                "Sat" => DayOfWeek.Saturday,
                _ => DayOfWeek.Sunday
            };
            if (!parsed.Contains(day))
                parsed.Add(day);
        }

        days = Order.Where(parsed.Contains).ToList();
        return true;
    }

    public static bool Includes(string? pattern, DayOfWeek day)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return false;

        var label = Label(day);
        return pattern
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Any(part => string.Equals(part, label, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A short readable form: "Mon–Fri" when the week is contiguous, else the day list.</summary>
    public static string Describe(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return "No scheduled days";

        var parts = pattern
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => All.FirstOrDefault(label => string.Equals(label, part, StringComparison.OrdinalIgnoreCase)))
            .Where(label => label is not null)
            .Select(label => label!)
            .ToList();

        if (parts.Count == 5 &&
            parts.SequenceEqual(["Mon", "Tue", "Wed", "Thu", "Fri"]))
        {
            return "Mon–Fri";
        }

        return string.Join(", ", parts);
    }
}

/// <summary>
/// A reusable working-hours template. HR defines it once and assigns it to any number of
/// employees. The assignment copies these values, so editing a template later never rewrites
/// the scheduled hours a past attendance row or payroll run already used.
/// </summary>
public sealed class WorkScheduleTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;

    /// <summary>Comma-separated day labels: "Mon,Tue,Wed,Thu,Fri".</summary>
    public string WorkDays { get; set; } = "Mon,Tue,Wed,Thu,Fri";

    /// <summary>Local clock time on each working day.</summary>
    public TimeSpan StartTime { get; set; } = new(9, 0, 0);
    public TimeSpan EndTime { get; set; } = new(18, 0, 0);

    /// <summary>The unpaid break already counted in the scheduled day.</summary>
    public int BreakMinutes { get; set; } = 60;

    public bool IsActive { get; set; } = true;
    public string Notes { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string UpdatedBy { get; set; } = string.Empty;
}

/// <summary>
/// One employee's schedule from an effective date. A new assignment closes the previous row the
/// day before, so the history of what was expected on any past date stays intact. TemplateName
/// and the hours are copied at assignment time.
/// </summary>
public sealed class EmployeeWorkSchedule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }

    /// <summary>The template this came from; null when the schedule was entered by hand.</summary>
    public Guid? TemplateId { get; set; }
    public string TemplateName { get; set; } = string.Empty;

    public string WorkDays { get; set; } = "Mon,Tue,Wed,Thu,Fri";
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public int BreakMinutes { get; set; }

    public DateTime EffectiveFrom { get; set; } = DateTime.Today;

    /// <summary>Inclusive last day. Empty means the employee still works this schedule.</summary>
    public DateTime? EffectiveTo { get; set; }

    public string Note { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}

/// <summary>
/// A one-day change to an employee's roster, such as a swapped shift. It overrides the default
/// schedule for that date only and leaves the schedule assignment untouched.
/// </summary>
public sealed class EmployeeRosterOverride
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public DateTime WorkDate { get; set; }

    /// <summary>Empty means the employee keeps the default schedule times for the date.</summary>
    public TimeSpan? StartTime { get; set; }
    public TimeSpan? EndTime { get; set; }
    public int? BreakMinutes { get; set; }

    public string Note { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}
