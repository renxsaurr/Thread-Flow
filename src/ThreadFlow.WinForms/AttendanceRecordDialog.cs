using System.Globalization;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>Records one employee's attendance for the selected work date.</summary>
internal sealed class AttendanceRecordDialog : Form
{
    private const int DialogWidth = 650;
    private const int Gap = 16;

    private static readonly Pallets Palette = new();

    private readonly Guid _employeeId;
    private readonly DateTime _workDate;
    private readonly TextBox _schedule = new() { ReadOnly = true };
    private readonly ComboBox _type = new SelectBox();
    private readonly TextBox _hours = new();
    private readonly TextBox _notes = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _error = new();
    private readonly Func<SaveRosterEntryDto, Task<string?>> _saveAsync;

    internal AttendanceRecordDialog(
        AttendanceRosterRowDto employee,
        DateTime workDate,
        Func<SaveRosterEntryDto, Task<string?>> saveAsync)
    {
        _employeeId = employee.EmployeeId;
        _workDate = workDate.Date;
        _saveAsync = saveAsync;

        ThreadFlowTheme.Apply(this);
        DoubleBuffered = true;
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        const int columnWidth = (innerWidth - Gap) / 2;
        const int bodyTop = DialogChrome.HeaderHeight + 16;
        const int bodyHeight = 70 + 78 + 124;
        var footerTop = bodyTop + bodyHeight + 8;
        var errorTop = footerTop + 8;
        var buttonTop = errorTop + 32;

        Text = "Record attendance";
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        var header = DialogChrome.CreateHeader(
            this,
            "Record attendance",
            $"{employee.EmployeeNumber} · {employee.EmployeeName} · {_workDate:ddd, d MMM yyyy}",
            DialogWidth);

        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(innerWidth, bodyHeight),
            BackColor = Palette.BackgroundSecondary.Color
        };

        _schedule.Text = string.IsNullOrWhiteSpace(employee.ScheduleName)
            ? "No work schedule assigned"
            : employee.ScheduledHours > 0m
                ? $"{employee.ScheduleName} · expected {employee.ScheduledHours:0.##} hours"
                : employee.ScheduleName;
        _type.Items.AddRange(["Present", "Absent", "Leave"]);
        var currentType = employee.AttendanceType;
        _type.SelectedItem = _type.Items.Cast<string>().FirstOrDefault(value =>
            string.Equals(value, currentType, StringComparison.OrdinalIgnoreCase)) ?? "Present";

        var initialHours = currentType.Length == 0
            ? employee.ScheduledHours
            : employee.HoursWorked;
        _hours.Text = initialHours > 0m
            ? initialHours.ToString("0.##", CultureInfo.InvariantCulture)
            : string.Empty;
        _notes.Text = employee.Notes;
        _type.SelectedIndexChanged += (_, _) =>
        {
            if (_type.SelectedItem is "Absent" or "Leave")
                _hours.Text = "0";
            else if (decimal.TryParse(_hours.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value <= 0m)
                _hours.Text = employee.ScheduledHours > 0m
                    ? employee.ScheduledHours.ToString("0.##", CultureInfo.InvariantCulture)
                    : string.Empty;
        };

        AddField(body, "Work schedule", _schedule, 0, 0, innerWidth);
        AddField(body, "Attendance", _type, 0, 70, columnWidth);
        AddField(body, "Hours worked", _hours, columnWidth + Gap, 70, columnWidth);
        AddTallField(body, "Notes (optional)", _notes, 0, 148, innerWidth, 100);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.BackColor = Color.Transparent;
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, errorTop);
        _error.Size = new Size(innerWidth, 26);

        var save = new DialogButton("Save attendance", primary: true)
        {
            Location = new Point(DialogWidth - pad - 178, buttonTop),
            Size = new Size(178, DialogChrome.ButtonHeight)
        };
        save.Click += async (_, _) => await SaveAsync();

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(save.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Controls.AddRange([
            header, body, DialogChrome.CreateDivider(DialogWidth, footerTop), _error, save, cancel
        ]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AcceptButton = save;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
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

    private static void AddTallField(Panel body, string label, Control input, int x, int y, int width, int height)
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

    private async Task SaveAsync()
    {
        _error.Text = string.Empty;
        if (_type.SelectedItem is not string type)
        {
            _error.Text = "Choose an attendance type.";
            return;
        }

        if (!decimal.TryParse(_hours.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var hours) ||
            hours is < 0m or > 24m || decimal.Round(hours, 2) != hours)
        {
            _error.Text = "Enter hours from 0 to 24, with up to two decimal places.";
            return;
        }
        if (type == "Present" && hours <= 0m)
        {
            _error.Text = "Enter the hours worked for a Present day.";
            return;
        }
        if (type is "Absent" or "Leave")
            hours = 0m;
        if (_notes.Text.Trim().Length > 1000)
        {
            _error.Text = "Notes must be 1000 characters or fewer.";
            return;
        }

        try
        {
            var message = await _saveAsync(new SaveRosterEntryDto(
                _employeeId, null, type, hours, _notes.Text.Trim()));
            if (message is not null)
            {
                _error.Text = message;
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            _error.Text = exception.Message;
        }
    }
}
