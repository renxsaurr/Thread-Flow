using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// The Branch Manager's attendance page. Every request is scoped by the API to the manager's
/// assigned branch, so this page never sends a branch id and never shows pay or payroll data.
/// </summary>
public sealed partial class BranchManagerForm
{
    private readonly PayrollApiClient _attendanceApi = new();
    private readonly Panel _attendancePage = new();
    private readonly DataGridView _attendanceGrid = new();
    private readonly ThreadFlow.WinForms.Theme.DateField _attendanceFrom = new();
    private readonly ThreadFlow.WinForms.Theme.DateField _attendanceTo = new();
    private readonly ComboBox _attendanceStatus = new SelectBox();
    private readonly Label _attendanceHint = new();
    private readonly RoundedButton _newAttendance = MakePrimaryButton("New entry");
    private readonly RoundedButton _editAttendance = MakeSecondaryButton("Edit");
    private readonly RoundedButton _submitAttendance = MakeSecondaryButton("Submit");
    private readonly RoundedButton _submitPeriod = MakeSecondaryButton("Submit period");
    private readonly RoundedButton _correctAttendance = MakeSecondaryButton("Correction");
    private AttendanceOptionsDto? _attendanceOptions;
    private bool _attendanceReady;

    private void BuildAttendancePage()
    {
        PreparePage(_attendancePage);

        _attendanceFrom.Value = DateTime.Today.AddDays(-6);
        _attendanceTo.Value = DateTime.Today;
        _attendanceStatus.Items.Add("All statuses");
        _attendanceStatus.Items.AddRange(["Draft", "Submitted", "Returned", "Approved", "Locked"]);
        _attendanceStatus.SelectedIndex = 0;

        var filters = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = Palette.BackgroundSecondary.Color
        };
        filters.Controls.AddRange(AttendanceField("From", _attendanceFrom, new Point(0, 0), 140));
        filters.Controls.AddRange(AttendanceField("To", _attendanceTo, new Point(156, 0), 140));
        filters.Controls.AddRange(AttendanceField("Status", _attendanceStatus, new Point(312, 0), 180));

        _attendanceFrom.ValueChanged += async (_, _) => await RefreshAttendanceAsync();
        _attendanceTo.ValueChanged += async (_, _) => await RefreshAttendanceAsync();
        _attendanceStatus.SelectedIndexChanged += async (_, _) => await RefreshAttendanceAsync();

        StyleGrid(_attendanceGrid);
        ConfigureAttendanceGrid();
        _attendanceGrid.SelectionChanged += (_, _) => UpdateAttendanceActions();

        _newAttendance.Size = new Size(110, ButtonHeight);
        _editAttendance.Size = new Size(80, ButtonHeight);
        _submitAttendance.Size = new Size(96, ButtonHeight);
        _submitPeriod.Size = new Size(130, ButtonHeight);
        _correctAttendance.Size = new Size(110, ButtonHeight);

        _newAttendance.Click += async (_, _) => await EditAttendanceAsync(null);
        _editAttendance.Click += async (_, _) => await EditSelectedAttendanceAsync();
        _submitAttendance.Click += async (_, _) => await SubmitSelectedAsync();
        _submitPeriod.Click += async (_, _) => await SubmitPeriodAsync();
        _correctAttendance.Click += async (_, _) => await EditSelectedAttendanceAsync(correction: true);

        _attendanceHint.Text = "Loading attendance…";

        AddPage(
            _attendancePage,
            MakeGridCard(_attendanceGrid),
            MakeFooter(
                _attendanceHint,
                _newAttendance,
                _editAttendance,
                _submitAttendance,
                _submitPeriod,
                _correctAttendance));

        _attendancePage.Controls.Add(filters);
    }

    private void ConfigureAttendanceGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.WorkDateText), "Work date", fit, 120, 110);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.EmployeeName), "Employee", fill, 200, 150, wrap: true);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.AttendanceType), "Type", fit, 90, 80);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.TimeInText), "In", fit, 70, 60);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.TimeOutText), "Out", fit, 70, 60);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.WorkedHours), "Hours", fit, 70, 65, "N2", alignRight: true);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.OvertimeHours), "Overtime", fit, 80, 70, "N2", alignRight: true);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.Status), "Status", fit, 90, 80);
    }

    private async Task RefreshAttendanceAsync()
    {
        try
        {
            _attendanceOptions ??= await _attendanceApi.GetAttendanceOptionsAsync();
            _attendanceReady = true;

            var rows = await _attendanceApi.GetAttendanceAsync(
                _attendanceFrom.Value ?? DateTime.Today.AddDays(-6),
                _attendanceTo.Value ?? DateTime.Today,
                status: _attendanceStatus.SelectedItem?.ToString());

            _attendanceGrid.DataSource = null;
            _attendanceGrid.DataSource = rows;

            var drafts = rows.Count(row => row.Status is "Draft" or "Returned");
            var returned = rows.Count(row => row.Status == "Returned");
            _attendanceHint.Text = rows.Count == 0
                ? "No attendance recorded for these dates yet."
                : $"{rows.Count} entr{(rows.Count == 1 ? "y" : "ies")} · {drafts} ready to submit" +
                  (returned > 0 ? $" · {returned} returned for correction" : string.Empty);
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
            _attendanceGrid.DataSource = null;
        }

        UpdateAttendanceActions();
    }

    private async Task EditSelectedAttendanceAsync(bool correction = false)
    {
        if (SelectedAttendance() is { } row)
            await EditAttendanceAsync(row, correction);
    }

    private async Task EditAttendanceAsync(AttendanceRowDto? existing, bool correction = false)
    {
        try
        {
            _attendanceOptions ??= await _attendanceApi.GetAttendanceOptionsAsync();
            if (_attendanceOptions.Employees.Count == 0)
            {
                SetHint(_attendanceHint, "No active employees are assigned to your branch.", isError: true);
                return;
            }

            using var dialog = new AttendanceEditorDialog(
                correction
                    ? "Request attendance correction"
                    : existing is null ? "Record attendance" : "Edit attendance",
                correction
                    ? "Reviewed entries are never edited directly. HR applies or rejects the change."
                    : "Daily entry for your branch. Submit it for HR review when the times are final.",
                _attendanceOptions.Employees,
                existing,
                correctionMode: correction,
                async (entry, reason) =>
                {
                    try
                    {
                        if (existing is null)
                            await _attendanceApi.CreateAttendanceAsync(entry);
                        else if (correction)
                            await _attendanceApi.RequestAttendanceCorrectionAsync(
                                existing.Id, reason ?? string.Empty, entry);
                        else
                            await _attendanceApi.UpdateAttendanceAsync(existing.Id, entry);
                        return null;
                    }
                    catch (Exception exception)
                    {
                        return exception.Message;
                    }
                });

            if (dialog.ShowDialog(this) == DialogResult.OK)
                await RefreshAttendanceAsync();
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
        }
    }

    private async Task SubmitSelectedAsync()
    {
        if (SelectedAttendance() is not { } row)
            return;

        try
        {
            await _attendanceApi.SubmitAttendanceAsync(row.Id);
            await RefreshAttendanceAsync();
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
        }
    }

    private async Task SubmitPeriodAsync()
    {
        var from = _attendanceFrom.Value ?? DateTime.Today.AddDays(-6);
        var to = _attendanceTo.Value ?? DateTime.Today;

        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Submit attendance",
            $"Submit every draft or returned entry from {from:MMM d} to {to:MMM d} for HR review?",
            "Submit period"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        try
        {
            var submitted = await _attendanceApi.SubmitAttendancePeriodAsync(from, to);
            await RefreshAttendanceAsync();
            SetHint(
                _attendanceHint,
                submitted == 0
                    ? "There were no draft entries to submit."
                    : $"{submitted} entr{(submitted == 1 ? "y" : "ies")} submitted for review.",
                isError: false);
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
        }
    }

    private static Control[] AttendanceField(string label, Control input, Point location, int width) =>
    [
        new Label
        {
            Text = label,
            Font = GridHeaderFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = location
        },
        new FieldFrame(input)
        {
            Location = new Point(location.X, location.Y + 22),
            Size = new Size(width, ButtonHeight)
        }
    ];

    private AttendanceRowDto? SelectedAttendance() =>
        _attendanceGrid.CurrentRow?.DataBoundItem as AttendanceRowDto;

    private void UpdateAttendanceActions()
    {
        var row = SelectedAttendance();
        var editable = row?.Status is "Draft" or "Returned";
        var reviewed = row?.Status is "Approved" or "Locked";
        _editAttendance.Enabled = editable;
        _submitAttendance.Enabled = editable;
        _correctAttendance.Enabled = reviewed && row is { HasPendingCorrection: false };
        _newAttendance.Enabled = _attendanceReady;
    }
}
