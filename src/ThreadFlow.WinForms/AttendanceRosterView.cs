using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>A daily attendance list. HR records or edits one selected employee at a time.</summary>
internal sealed class AttendanceRosterView : Panel
{
    private static readonly Pallets Palette = new();
    private static readonly Tints Tints = new();

    private readonly PayrollApiClient _api = new();
    private readonly DateField _date = new();
    private readonly DataGridView _grid = PayrollUi.Grid();
    private readonly Label _hint = new();
    private readonly Button _refresh;
    private readonly Button _record;
    private readonly Button _finalize;
    private List<AttendanceRow> _rows = [];
    private bool _loading;

    internal AttendanceRosterView(Func<string, Button> secondary, Func<string, Button> primary)
    {
        BackColor = Palette.BackgroundSecondary.Color;
        Dock = DockStyle.Fill;
        _refresh = secondary("Refresh");
        _record = primary("Record attendance");
        _finalize = secondary("Finalize day");
        _date.MaxDate = DateTime.Today;
        _date.Value = DateTime.Today;
        BuildLayout();
        _date.ValueChanged += async (_, _) => await LoadAsync();
        _refresh.Click += async (_, _) => await LoadAsync();
        _record.Click += async (_, _) => await RecordSelectedAsync();
        _finalize.Click += async (_, _) => await FinalizeAsync();
    }

    internal async Task LoadAsync()
    {
        if (_loading)
            return;

        _loading = true;
        _record.Enabled = false;
        _finalize.Enabled = false;
        try
        {
            var roster = await _api.GetAttendanceRosterAsync(_date.Value ?? DateTime.Today);
            _rows = roster.Rows.Select(row => new AttendanceRow(row)).ToList();
            _grid.DataSource = null;
            _grid.DataSource = _rows;
            _grid.ClearSelection();
            if (_grid.Rows.Count > 0)
            {
                _grid.CurrentCell = _grid.Rows[0].Cells[0];
                _grid.Rows[0].Selected = true;
            }

            _hint.Text = _rows.Count == 0
                ? $"No employees scheduled for {_date.Value:ddd, d MMM yyyy} in {roster.ScopeLabel}."
                : $"{_rows.Count} employee(s) · {_rows.Count(row => row.Source.AttendanceId is not null)} recorded · " +
                  $"{_rows.Count(row => row.Source.AttendanceId is null)} need attendance · {roster.ScopeLabel}";
            UpdateButtons();
        }
        catch (Exception exception)
        {
            _hint.Text = exception.Message;
            _rows = [];
            _grid.DataSource = null;
            UpdateButtons();
        }
        finally
        {
            _loading = false;
            UpdateButtons();
        }
    }

    private void BuildLayout()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Palette.BackgroundSecondary.Color };
        var label = new Label
        {
            Text = "Work date", Font = new Font("Segoe UI Semibold", 9F), ForeColor = Palette.TextPrimary.Color,
            AutoSize = true, Location = new Point(0, 0), BackColor = Color.Transparent
        };
        _date.Location = Point.Empty;
        var dateFrame = new CardField(_date)
        {
            Location = new Point(0, 23),
            Size = new Size(Math.Max(220, _date.PreferredWidth), 38)
        };
        header.Controls.AddRange([label, dateFrame]);

        var toolbar = new Panel { Dock = DockStyle.Top, Height = 45, BackColor = Palette.BackgroundSecondary.Color };
        var help = new Label
        {
            Text = "Select an employee, then record or update attendance. Their assigned schedule supplies the expected hours.",
            Font = new Font("Segoe UI", 9F), ForeColor = Palette.TextSecondary.Color,
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            BackColor = Palette.BackgroundSecondary.Color
        };
        toolbar.Controls.Add(help);

        _grid.Dock = DockStyle.Fill;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AutoGenerateColumns = false;
        _grid.RowTemplate.Height = 38;
        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _grid.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
                UpdateButtons();
        };
        _grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await RecordSelectedAsync();
        };

        AddText(nameof(AttendanceRow.EmployeeNumber), "Employee no.", 95, 88);
        AddText(nameof(AttendanceRow.EmployeeName), "Employee", 170, 140);
        AddText(nameof(AttendanceRow.Schedule), "Work schedule", 160, 125);
        AddText(nameof(AttendanceRow.Attendance), "Attendance", 105, 95);
        AddText(nameof(AttendanceRow.Hours), "Hours worked", 100, 90);
        AddText(nameof(AttendanceRow.Status), "Status", 100, 90);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 76, BackColor = Palette.BackgroundSecondary.Color };
        var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Tints.iceBlue.Color };
        _hint.Dock = DockStyle.Fill;
        _hint.Padding = new Padding(4, 0, 12, 0);
        _hint.TextAlign = ContentAlignment.MiddleLeft;
        _hint.Font = new Font("Segoe UI", 9.5F);
        _hint.ForeColor = Palette.TextSecondary.Color;
        _hint.BackColor = Palette.BackgroundSecondary.Color;
        _hint.AutoEllipsis = true;

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft, BackColor = Palette.BackgroundSecondary.Color,
            Padding = new Padding(0, 17, 0, 17)
        };
        foreach (var button in new[] { _refresh, _finalize, _record })
        {
            button.Height = 42;
            button.Width = button == _record ? 160 : button == _finalize ? 118 : 100;
            button.Margin = new Padding(10, 0, 0, 0);
            actions.Controls.Add(button);
        }

        footer.Controls.Add(_hint);
        footer.Controls.Add(actions);
        footer.Controls.Add(divider);
        Controls.Add(_grid);
        Controls.Add(footer);
        Controls.Add(toolbar);
        Controls.Add(header);
    }

    private void AddText(string property, string header, int width, int minimumWidth)
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = property,
            DataPropertyName = property,
            HeaderText = header,
            Width = width,
            MinimumWidth = minimumWidth,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
    }

    private AttendanceRow? SelectedRow() => _grid.CurrentRow?.DataBoundItem as AttendanceRow;

    private async Task RecordSelectedAsync()
    {
        if (SelectedRow() is not { Source.Editable: true } selected)
            return;

        using var dialog = new AttendanceRecordDialog(
            selected.Source,
            _date.Value ?? DateTime.Today,
            async entry =>
            {
                var result = await _api.SaveAttendanceRosterAsync(
                    new SaveRosterDto(_date.Value, null, [entry]));
                if (result.Errors.Count > 0)
                    return result.Errors[0].Message;
                return result.Saved > 0 ? null : "Attendance was not saved.";
            });

        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            await LoadAsync();
            _hint.Text = $"Attendance saved for {selected.EmployeeName} on {_date.Value:ddd, d MMM yyyy}.";
        }
    }

    private async Task FinalizeAsync()
    {
        if (_date.Value is not DateTime day)
            return;

        try
        {
            var result = await _api.SubmitAttendanceRosterAsync(day);
            await LoadAsync();
            _hint.Text = result.NotRecorded > 0
                ? $"Record attendance for all {result.NotRecorded} employee(s) before finalizing the day."
                : $"Finalized attendance for {result.Submitted} employee(s). Payroll can now use this day.";
        }
        catch (Exception exception)
        {
            _hint.Text = exception.Message;
        }
    }

    private void UpdateButtons()
    {
        if (_loading)
            return;

        _record.Enabled = SelectedRow() is { Source.Editable: true };
        _finalize.Enabled = _rows.Count > 0 &&
            _rows.All(row => row.Source.AttendanceId is not null) &&
            _rows.Any(row => row.Source.Editable);
    }

    private sealed record AttendanceRow(AttendanceRosterRowDto Source)
    {
        public string EmployeeNumber => Source.EmployeeNumber;
        public string EmployeeName => Source.EmployeeName;
        public string Schedule => string.IsNullOrWhiteSpace(Source.ScheduleName)
            ? "No schedule assigned"
            : Source.ScheduleName;
        public string Attendance => string.IsNullOrWhiteSpace(Source.AttendanceType)
            ? "Not recorded"
            : Source.AttendanceType;
        public string Hours => Source.AttendanceId is null
            ? "—"
            : Source.HoursWorked.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        public string Status => Source.Status;
    }
}
