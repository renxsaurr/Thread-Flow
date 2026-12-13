using System.Globalization;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>
/// Defines a reusable working-hours template. The same look as the attendance card: heading,
/// scrolling body, inline error and right-aligned actions.
/// </summary>
internal sealed class WorkScheduleEditorDialog : Form
{
    private static readonly Pallets Palette = new();

    private const int DialogWidth = 700;
    private const int RowHeight = 78;
    private const int Gap = 16;

    private readonly TextBox _name = new();
    private static readonly string[] WorkDayLabels = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
    private readonly CheckBox[] _workDays = WorkDayLabels
        .Select(day => new CheckBox
        {
            Text = day,
            AutoSize = true,
            Cursor = Cursors.Hand,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = new Padding(0, 7, 16, 0)
        })
        .ToArray();
    private readonly TextBox _start = new();
    private readonly TextBox _end = new();
    private readonly TextBox _break = new();
    private readonly CheckBox _active = new() { Text = "Active and available to assign", AutoSize = true };
    private readonly TextBox _notes = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _error = new();
    private readonly Guid? _id;
    private readonly Func<SaveWorkScheduleDto, Task<string?>> _saveAsync;

    internal WorkScheduleEditorDialog(
        WorkScheduleTemplateDto? existing,
        Func<SaveWorkScheduleDto, Task<string?>> saveAsync)
    {
        _id = existing?.Id;
        _saveAsync = saveAsync;

        ThreadFlowTheme.Apply(this);
        DoubleBuffered = true;
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        const int columnWidth = (innerWidth - Gap) / 2;
        const int bodyTop = DialogChrome.HeaderHeight + 16;
        const int bodyHeight = 5 * RowHeight + 52;

        var footerTop = bodyTop + bodyHeight + 8;
        var errorTop = footerTop + 8;
        var buttonTop = errorTop + 34;

        Text = existing is null ? "New work schedule" : "Edit work schedule";
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        var header = DialogChrome.CreateHeader(
            this,
            Text,
            "One template for many employees. Assignments copy these hours, so past attendance keeps its value.",
            DialogWidth);

        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(innerWidth, bodyHeight),
            BackColor = Palette.BackgroundSecondary.Color
        };

        _name.MaxLength = 120;
        _start.MaxLength = 5;
        _end.MaxLength = 5;
        _break.MaxLength = 4;

        if (existing is not null)
        {
            _name.Text = existing.Name;
            var selectedDays = existing.WorkDays
                .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var day in _workDays)
                day.Checked = selectedDays.Contains(day.Text);
            _start.Text = existing.StartText;
            _end.Text = existing.EndText;
            _break.Text = existing.BreakMinutes.ToString(CultureInfo.InvariantCulture);
            _active.Checked = existing.IsActive;
            _notes.Text = existing.Notes;
        }
        else
        {
            foreach (var day in _workDays)
                day.Checked = day.Text is "Mon" or "Tue" or "Wed" or "Thu" or "Fri";
            _start.Text = "09:00";
            _end.Text = "18:00";
            _break.Text = "60";
            _active.Checked = true;
        }

        var y = 0;
        AddField(body, "Schedule name", _name, 0, y, innerWidth);
        y += RowHeight;
        AddWorkDaysField(body, y, innerWidth);
        y += RowHeight;
        AddField(body, "Start time (HH:mm)", _start, 0, y, columnWidth);
        AddField(body, "End time (HH:mm)", _end, columnWidth + Gap, y, columnWidth);
        y += RowHeight;
        AddField(body, "Break minutes", _break, 0, y, columnWidth);
        var activeCaption = PayrollUi.Caption("Status");
        activeCaption.Location = new Point(columnWidth + Gap, y);
        activeCaption.Size = new Size(columnWidth, 20);
        _active.Location = new Point(columnWidth + Gap, y + 32);
        body.Controls.AddRange([activeCaption, _active]);
        y += RowHeight;
        AddTallField(body, "Notes (optional)", _notes, 0, y, innerWidth, 96);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.BackColor = Color.Transparent;
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, errorTop);
        _error.Size = new Size(innerWidth, 30);

        var save = new DialogButton("Save schedule", primary: true)
        {
            Location = new Point(DialogWidth - pad - 170, buttonTop),
            Size = new Size(170, DialogChrome.ButtonHeight)
        };
        save.Click += async (_, _) => await SaveAsync();

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(save.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Controls.AddRange([header, body, DialogChrome.CreateDivider(DialogWidth, footerTop), _error, save, cancel]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AcceptButton = save;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }

    private async Task SaveAsync()
    {
        _error.Text = string.Empty;

        if (!decimal.TryParse(_break.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var breakValue))
        {
            _error.Text = "Enter the break in whole minutes.";
            return;
        }

        if (!TryClock(_start.Text, out var start) || !TryClock(_end.Text, out var end))
        {
            _error.Text = "Enter times as HH:mm, for example 09:00.";
            return;
        }

        var workDays = string.Join(',', WorkDayLabels
            .Where(label => _workDays.Any(day => day.Text == label && day.Checked)));
        if (workDays.Length == 0)
        {
            _error.Text = "Choose at least one working day.";
            return;
        }

        var dto = new SaveWorkScheduleDto(
            _id,
            _name.Text.Trim(),
            workDays,
            start,
            end,
            (int)breakValue,
            _active.Checked,
            _notes.Text.Trim());

        var failure = await _saveAsync(dto);
        if (failure is null)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        _error.Text = failure;
    }

    internal static bool TryClock(string text, out TimeSpan? value)
    {
        value = null;
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
            return false;

        if (!TimeSpan.TryParseExact(
                trimmed,
                [@"hh\:mm", @"h\:mm"],
                CultureInfo.InvariantCulture,
                out var time) ||
            time < TimeSpan.Zero || time >= TimeSpan.FromDays(1))
        {
            return false;
        }

        value = time;
        return true;
    }

    private static void AddField(Panel body, string label, Control input, int x, int y, int width)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);

        var field = new CardField(input)
        {
            Location = new Point(x, y + 22),
            Size = new Size(width, 38)
        };

        body.Controls.AddRange([caption, field]);
    }

    private void AddWorkDaysField(Panel body, int y, int width)
    {
        var caption = PayrollUi.Caption("Working days");
        caption.Location = new Point(0, y);
        caption.Size = new Size(width, 20);

        var days = new FlowLayoutPanel
        {
            Location = new Point(0, y + 22),
            Size = new Size(width, 38),
            BackColor = Palette.BackgroundSecondary.Color,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        days.Controls.AddRange(_workDays);
        body.Controls.AddRange([caption, days]);
    }

    private static void AddTallField(
        Panel body, string label, Control input, int x, int y, int width, int height)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);

        var field = new CardField(input, height)
        {
            Location = new Point(x, y + 22),
            Size = new Size(width, height)
        };
        body.Controls.AddRange([caption, field]);
    }
}

/// <summary>
/// Assigns one schedule to selected employees from one effective date. The table also shows each
/// employee's current assignment, and a schedule that started earlier is closed the day before so
/// past hours never change.
/// </summary>
internal sealed class AssignScheduleDialog : Form
{
    private static readonly Pallets Palette = new();

    private const int DialogWidth = 720;
    private const int RowHeight = 78;
    private const int Gap = 16;

    private readonly DataGridView _grid = PayrollUi.Grid();
    private readonly DateField _from = new();
    private readonly DateField _to = new() { AllowClear = true, EmptyText = "No end date" };
    private readonly TextBox _note = new();
    private readonly Label _error = new();
    private readonly List<SelectableEmployee> _rows;
    private readonly Func<List<Guid>, DateTime?, DateTime?, string, Task<string?>> _assignAsync;

    internal AssignScheduleDialog(
        WorkScheduleTemplateDto template,
        IReadOnlyList<AttendanceEmployeeDto> employees,
        Guid? preselectedEmployeeId,
        Func<List<Guid>, DateTime?, DateTime?, string, Task<string?>> assignAsync)
    {
        _assignAsync = assignAsync;
        _rows = employees
            .Select(employee => new SelectableEmployee(
                employee.Id,
                employee.EmployeeNumber,
                employee.FullName,
                employee.BranchName,
                employee.AssignedSchedule,
                employee.Id == preselectedEmployeeId))
            .ToList();

        ThreadFlowTheme.Apply(this);
        DoubleBuffered = true;
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        const int columnWidth = (innerWidth - Gap) / 2;
        const int bodyTop = DialogChrome.HeaderHeight + 16;
        const int listHeight = 220;
        const int bodyHeight = listHeight + 12 + RowHeight * 2 + 8;

        var footerTop = bodyTop + bodyHeight + 8;
        var errorTop = footerTop + 8;
        var buttonTop = errorTop + 34;

        Text = "Assign work schedule";
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        var header = DialogChrome.CreateHeader(
            this,
            "Assign work schedule",
            $"{template.Name} · {template.WorkDaysLabel}, {template.TimeText}, break {template.BreakMinutes} min",
            DialogWidth);

        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(innerWidth, bodyHeight),
            BackColor = Palette.BackgroundSecondary.Color
        };

        var listCaption = PayrollUi.Caption(
            "Assign shows their current schedule. Click employee rows to select or deselect them.");
        listCaption.Location = Point.Empty;
        listCaption.Size = new Size(innerWidth, 20);

        ConfigureGrid();
        foreach (var employee in _rows)
        {
            var rowIndex = _grid.Rows.Add(
                employee.AssignedSchedule,
                employee.EmployeeNumber,
                employee.Employee,
                employee.Branch);
            _grid.Rows[rowIndex].Tag = employee;
            _grid.Rows[rowIndex].Selected = employee.Selected;
        }
        _grid.CellClick += (_, e) =>
        {
            // Row selection is the assignment flow. The Assign column remains informational,
            // showing the schedule already assigned to each employee.
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not SelectableEmployee employee)
            {
                return;
            }

            employee.Selected = !employee.Selected;
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is SelectableEmployee item)
                    row.Selected = item.Selected;
            }
        };
        _grid.Location = new Point(0, 22);
        _grid.Size = new Size(innerWidth, listHeight);

        var y = listHeight + 34;
        _from.Value = DateTime.Today;
        AddField(body, "Effective from", _from, 0, y, columnWidth);
        AddField(body, "Effective to (optional)", _to, columnWidth + Gap, y, columnWidth);
        y += RowHeight;
        _note.MaxLength = 1000;
        AddField(body, "Note (optional)", _note, 0, y, innerWidth);

        body.Controls.AddRange([listCaption, _grid]);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.BackColor = Color.Transparent;
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, errorTop);
        _error.Size = new Size(innerWidth, 30);

        var assign = new DialogButton("Assign schedule", primary: true)
        {
            Location = new Point(DialogWidth - pad - 170, buttonTop),
            Size = new Size(170, DialogChrome.ButtonHeight)
        };
        assign.Click += async (_, _) => await AssignAsync();

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(assign.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Controls.AddRange([header, body, DialogChrome.CreateDivider(DialogWidth, footerTop), _error, assign, cancel]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AcceptButton = assign;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }

    private void ConfigureGrid()
    {
        _grid.ReadOnly = true;
        _grid.MultiSelect = true;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.Columns.Clear();

        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = nameof(SelectableEmployee.AssignedSchedule),
            DataPropertyName = nameof(SelectableEmployee.AssignedSchedule),
            HeaderText = "Assign",
            FillWeight = 130,
            MinimumWidth = 110,
            ReadOnly = true,
            DefaultCellStyle = { NullValue = string.Empty },
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        AddText(nameof(SelectableEmployee.EmployeeNumber), "Employee no.", 95, readOnly: true);
        AddText(nameof(SelectableEmployee.Employee), "Employee", 180, readOnly: true);
        AddText(nameof(SelectableEmployee.Branch), "Branch", 110, readOnly: true);
    }

    private void AddText(string property, string title, int minimumWidth, bool readOnly)
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = property,
            DataPropertyName = property,
            HeaderText = title,
            FillWeight = minimumWidth,
            MinimumWidth = minimumWidth,
            ReadOnly = readOnly,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
    }

    private async Task AssignAsync()
    {
        _error.Text = string.Empty;

        var chosen = _rows.Where(row => row.Selected).Select(row => row.Id).ToList();
        if (chosen.Count == 0)
        {
            _error.Text = "Select at least one employee by clicking its row.";
            return;
        }

        var failure = await _assignAsync(
            chosen,
            _from.Value,
            _to.Value,
            _note.Text.Trim());

        if (failure is null)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        _error.Text = failure;
    }

    private static void AddField(Panel body, string label, Control input, int x, int y, int width)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);

        var field = new CardField(input)
        {
            Location = new Point(x, y + 22),
            Size = new Size(width, 38)
        };

        body.Controls.AddRange([caption, field]);
    }

    /// <summary>A tick is the only way an employee joins the batch, so nothing is assumed.</summary>
    private sealed class SelectableEmployee(
        Guid id, string employeeNumber, string employee, string branch, string assignedSchedule, bool selected)
    {
        public Guid Id { get; } = id;
        public string EmployeeNumber { get; } = employeeNumber;
        public string Employee { get; } = employee;
        public string Branch { get; } = branch;
        public string AssignedSchedule { get; } = assignedSchedule;
        public bool Selected { get; set; } = selected;
    }
}

/// <summary>
/// The Work schedule section of an employee record: the current schedule, its history, a new
/// assignment and a one-day roster change. History rows are never edited, so past dates keep the
/// hours that were used.
/// </summary>
internal sealed class EmployeeScheduleDialog : Form
{
    private static readonly Pallets Palette = new();

    private const int DialogWidth = 780;
    private const int RowHeight = 74;
    private const int Gap = 16;
    private const int HistoryHeight = 150;

    private readonly PayrollApiClient _api;
    private readonly Guid _employeeId;
    private readonly IReadOnlyList<WorkScheduleTemplateDto> _templates;

    private readonly Label _current = new();
    private readonly DataGridView _history = PayrollUi.Grid();
    private readonly ComboBox _template = new SelectBox();
    private readonly DateField _from = new();
    private readonly DateField _to = new() { AllowClear = true, EmptyText = "No end date" };
    private readonly TextBox _assignNote = new();
    private readonly DateField _overrideDate = new();
    private readonly TextBox _overrideStart = new();
    private readonly TextBox _overrideEnd = new();
    private readonly TextBox _overrideBreak = new();
    private readonly TextBox _overrideNote = new();
    private readonly Label _overrides = new();
    private readonly Label _error = new();

    internal EmployeeScheduleDialog(
        PayrollApiClient api,
        Guid employeeId,
        string employeeName,
        IReadOnlyList<WorkScheduleTemplateDto> templates)
    {
        _api = api;
        _employeeId = employeeId;
        _templates = templates;

        ThreadFlowTheme.Apply(this);
        DoubleBuffered = true;
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        const int columnWidth = (innerWidth - Gap) / 2;
        const int bodyTop = DialogChrome.HeaderHeight + 16;

        // Current (48) + history caption and grid + two side-by-side sections.
        var bodyContentHeight = 74 + HistoryHeight + 42 + RowHeight * 4 + 44 + 42 + 8;
        var available = Screen.FromPoint(Cursor.Position).WorkingArea;
        var availableHeight = Math.Max(420, available.Height - 60);
        var bodyHeight = Math.Min(bodyContentHeight, Math.Max(300, availableHeight - bodyTop - 120));

        var footerTop = bodyTop + bodyHeight + 8;
        var errorTop = footerTop + 6;
        var buttonTop = errorTop + 30;

        Text = "Work schedule";
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        var header = DialogChrome.CreateHeader(
            this,
            "Work schedule",
            $"{employeeName} · the default hours, their history and any one-day change.",
            DialogWidth);

        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(innerWidth, bodyHeight),
            BackColor = Palette.BackgroundSecondary.Color,
            AutoScroll = true
        };

        _current.Font = new Font("Segoe UI", 9.5F);
        _current.ForeColor = Palette.TextPrimary.Color;
        _current.BackColor = Color.Transparent;
        _current.AutoSize = false;
        _current.TextAlign = ContentAlignment.TopLeft;
        _current.Location = Point.Empty;
        _current.Size = new Size(innerWidth, 48);
        _current.Text = "Loading the schedule…";

        var historyCaption = PayrollUi.Caption("SCHEDULE HISTORY — PAST ROWS KEEP THEIR HOURS");
        historyCaption.Location = new Point(0, 52);
        historyCaption.Size = new Size(innerWidth, 20);

        ConfigureHistory();
        _history.Location = new Point(0, 74);
        _history.Size = new Size(innerWidth, HistoryHeight);

        var assignHeading = PayrollUi.Caption("DEFAULT SCHEDULE");
        assignHeading.Location = new Point(0, 74 + HistoryHeight + 16);
        assignHeading.Size = new Size(columnWidth, 20);

        var overrideHeading = PayrollUi.Caption("ONE-DAY ROSTER CHANGE");
        overrideHeading.Location = new Point(columnWidth + Gap, 74 + HistoryHeight + 16);
        overrideHeading.Size = new Size(columnWidth, 20);

        var y = 74 + HistoryHeight + 42;

        _template.Location = Point.Empty;
        _template.Width = columnWidth;
        foreach (var template in _templates)
            _template.Items.Add(template);
        if (_template.Items.Count > 0)
            _template.SelectedIndex = 0;

        AddField(body, "Schedule template", _template, 0, y, columnWidth);
        AddField(body, "Effective from", _from, 0, y + RowHeight, columnWidth);
        AddField(body, "Effective to (optional)", _to, 0, y + RowHeight * 2, columnWidth);
        AddField(body, "Note (optional)", _assignNote, 0, y + RowHeight * 3, columnWidth);

        _from.Value = DateTime.Today;
        _overrideDate.Value = DateTime.Today;

        AddField(body, "Day", _overrideDate, columnWidth + Gap, y, columnWidth);
        AddField(body, "Start (HH:mm)", _overrideStart, columnWidth + Gap, y + RowHeight, columnWidth);
        AddField(body, "End (HH:mm)", _overrideEnd, columnWidth + Gap, y + RowHeight * 2, columnWidth);
        AddField(body, "Break minutes (optional)", _overrideBreak, columnWidth + Gap, y + RowHeight * 3, columnWidth);

        _overrides.Font = new Font("Segoe UI", 9F);
        _overrides.ForeColor = Palette.TextSecondary.Color;
        _overrides.BackColor = Color.Transparent;
        _overrides.AutoSize = false;
        _overrides.TextAlign = ContentAlignment.TopLeft;
        _overrides.Location = new Point(columnWidth + Gap, y + RowHeight * 4);
        _overrides.Size = new Size(columnWidth, 44);

        var assign = new DialogButton("Assign to employee", primary: false)
        {
            Location = new Point(0, y + RowHeight * 4 + 44),
            Size = new Size(180, DialogChrome.ButtonHeight)
        };
        assign.Click += async (_, _) => await AssignAsync();

        var saveDay = new DialogButton("Save day change", primary: false)
        {
            Location = new Point(columnWidth + Gap, y + RowHeight * 4 + 44),
            Size = new Size(170, DialogChrome.ButtonHeight)
        };
        saveDay.Click += async (_, _) => await SaveDayChangeAsync();

        var close = new DialogButton("Close", primary: true)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(DialogWidth - pad - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        body.Controls.AddRange([
            _current, historyCaption, _history, assignHeading, overrideHeading,
            _overrides, assign, saveDay
        ]);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.BackColor = Color.Transparent;
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, errorTop);
        _error.Size = new Size(innerWidth, 26);

        Controls.AddRange([header, body, DialogChrome.CreateDivider(DialogWidth, footerTop), _error, close]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        CancelButton = close;

        ResumeLayout(false);
        PerformLayout();

        Shown += async (_, _) => await ReloadAsync();
    }

    private void ConfigureHistory()
    {
        _history.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        PayrollUi.AddColumn(_history, nameof(EmployeeWorkScheduleDto.TemplateName), "Schedule", 130, 110);
        PayrollUi.AddColumn(_history, nameof(EmployeeWorkScheduleDto.WorkDaysLabel), "Days", 110, 95);
        PayrollUi.AddColumn(_history, nameof(EmployeeWorkScheduleDto.HoursText), "Hours", 150, 120);
        PayrollUi.AddColumn(_history, nameof(EmployeeWorkScheduleDto.RangeText), "Effective", 180, 150);
    }

    private async Task ReloadAsync()
    {
        try
        {
            var detail = await _api.GetEmployeeScheduleAsync(_employeeId);
            Apply(detail);
        }
        catch (Exception exception)
        {
            _error.Text = exception.Message;
        }
    }

    private void Apply(EmployeeScheduleDetailDto detail)
    {
        _current.Text = detail.Current is null
            ? $"{detail.FullName} has no schedule yet. Assign a template so attendance can prefill the expected hours."
            : $"CURRENT: {detail.Current.TemplateName} · {detail.Current.WorkDaysLabel} · " +
              $"{detail.Current.HoursText} · from {detail.Current.EffectiveFrom:MMM d, yyyy}";

        _history.DataSource = null;
        _history.DataSource = detail.History;

        _overrides.Text = detail.Overrides.Count == 0
            ? "No one-day changes in the last 30 days."
            : "One-day changes: " + string.Join("; ", detail.Overrides
                .Take(3)
                .Select(item => $"{item.WorkDate:MMM d} {item.HoursText}")) +
              (detail.Overrides.Count > 3 ? $" (+{detail.Overrides.Count - 3} more)" : string.Empty);
    }

    private async Task AssignAsync()
    {
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Text = string.Empty;

        if (_template.SelectedItem is not WorkScheduleTemplateDto template)
        {
            _error.Text = "Choose a schedule template first.";
            return;
        }

        try
        {
            var count = await _api.AssignWorkScheduleAsync(
                template.Id,
                new AssignWorkScheduleDto([_employeeId], _from.Value, _to.Value, _assignNote.Text.Trim()));

            await ReloadAsync();
            _error.ForeColor = Color.FromArgb(22, 101, 52);
            _error.Text = $"{template.Name} assigned from {_from.Value:MMM d, yyyy}.";
            _ = count;
        }
        catch (Exception exception)
        {
            _error.ForeColor = Color.FromArgb(185, 28, 28);
            _error.Text = exception.Message;
        }
    }

    private async Task SaveDayChangeAsync()
    {
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Text = string.Empty;

        var hasStart = _overrideStart.Text.Trim().Length > 0;
        var hasEnd = _overrideEnd.Text.Trim().Length > 0;
        if (hasStart != hasEnd)
        {
            _error.Text = "Enter both the start and end time of the day change, or neither.";
            return;
        }

        TimeSpan? start = null;
        TimeSpan? end = null;
        if (hasStart)
        {
            if (!WorkScheduleEditorDialog.TryClock(_overrideStart.Text, out start) ||
                !WorkScheduleEditorDialog.TryClock(_overrideEnd.Text, out end))
            {
                _error.Text = "Enter times as HH:mm, for example 13:00.";
                return;
            }
        }

        int? breakMinutes = null;
        if (_overrideBreak.Text.Trim().Length > 0)
        {
            if (!int.TryParse(_overrideBreak.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                _error.Text = "Enter the break in whole minutes, or leave it empty.";
                return;
            }

            breakMinutes = value;
        }

        try
        {
            var detail = await _api.SaveRosterOverrideAsync(
                _employeeId,
                new SaveRosterOverrideDto(
                    _overrideDate.Value,
                    start,
                    end,
                    breakMinutes,
                    _overrideNote.Text.Trim()));

            Apply(detail);
            _error.ForeColor = Color.FromArgb(22, 101, 52);
            _error.Text = start is null && breakMinutes is null
                ? "Day change cleared."
                : $"Day change saved for {_overrideDate.Value:MMM d, yyyy}.";
        }
        catch (Exception exception)
        {
            _error.ForeColor = Color.FromArgb(185, 28, 28);
            _error.Text = exception.Message;
        }
    }

    private static void AddField(Panel body, string label, Control input, int x, int y, int width)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);

        var field = new CardField(input)
        {
            Location = new Point(x, y + 22),
            Size = new Size(width, 38)
        };

        body.Controls.AddRange([caption, field]);
    }
}
