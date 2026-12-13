using System.Drawing.Drawing2D;
using System.Globalization;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>
/// Shared attendance and payroll cards. They follow the app's dialog chrome: heading block,
/// scrolling body, inline error line and right-aligned footer actions. The same cards are used
/// from the Payroll Officer, Branch Manager, HR and Tenant Owner workspaces.
/// </summary>
internal static class PayrollUi
{
    private static readonly Pallets Palette = new();

    internal static Label Caption(string text) => new()
    {
        Text = text,
        Font = new Font("Segoe UI Semibold", 8.5F),
        ForeColor = Palette.TextPrimary.Color,
        BackColor = Color.Transparent,
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleLeft
    };

    internal static Label Muted(string text, Font? font = null) => new()
    {
        Text = text,
        Font = font ?? new Font("Segoe UI", 9.5F),
        ForeColor = Palette.TextSecondary.Color,
        BackColor = Color.Transparent,
        AutoSize = false,
        TextAlign = ContentAlignment.TopLeft
    };

    internal static Label Value(string text) => new()
    {
        Text = text,
        Font = new Font("Segoe UI Semibold", 12F),
        ForeColor = Palette.TextPrimary.Color,
        BackColor = Color.Transparent,
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleLeft
    };

    internal static DataGridView Grid()
    {
        var grid = new DataGridView
        {
            BackgroundColor = Palette.BackgroundSecondary.Color,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(228, 231, 236),
            EnableHeadersVisualStyles = false,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoGenerateColumns = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            Font = new Font("Segoe UI", 9F),
            RowTemplate = { Height = 36 },
            ScrollBars = ScrollBars.Both
        };

        grid.ColumnHeadersDefaultCellStyle.BackColor = Palette.BackgroundSecondary.Color;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Palette.BackgroundSecondary.Color;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 9F);
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.ColumnHeadersHeight = 38;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

        grid.DefaultCellStyle.BackColor = Palette.BackgroundSecondary.Color;
        grid.DefaultCellStyle.ForeColor = Color.Black;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(224, 224, 224);
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        grid.DefaultCellStyle.Padding = new Padding(8, 6, 8, 6);
        return grid;
    }

    internal static void AddColumn(
        DataGridView grid,
        string property,
        string title,
        int fillWeight,
        int minimumWidth,
        string? format = null,
        bool alignRight = false,
        bool wrap = false)
    {
        var column = new DataGridViewTextBoxColumn
        {
            DataPropertyName = property,
            HeaderText = title,
            Name = property,
            FillWeight = fillWeight,
            MinimumWidth = minimumWidth,
            SortMode = DataGridViewColumnSortMode.Automatic,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Format = format ?? string.Empty,
                FormatProvider = format == "C2" ? TenantCurrencyFormatter.Culture : null,
                Alignment = alignRight
                    ? DataGridViewContentAlignment.MiddleRight
                    : DataGridViewContentAlignment.MiddleLeft,
                WrapMode = wrap ? DataGridViewTriState.True : DataGridViewTriState.False
            }
        };
        column.HeaderCell.Style.Alignment = column.DefaultCellStyle.Alignment;
        grid.Columns.Add(column);
    }

    internal static string Money(decimal value) => TenantCurrencyFormatter.Format(value);
}

/// <summary>A framed field in a card: raised input inside a thin rounded border.</summary>
internal sealed class CardField : Panel
{
    private static readonly Pallets Palette = new();
    private readonly Control _input;

    internal CardField(Control input, int height = 38)
    {
        _input = input;
        BackColor = Palette.BackgroundSecondary.Color;
        Height = height;
        Padding = new Padding(10, 6, 10, 6);

        input.Dock = DockStyle.Fill;
        if (input is TextBox text)
        {
            text.BorderStyle = BorderStyle.None;
            text.BackColor = Palette.BackgroundSecondary.Color;
            text.Font = new Font("Segoe UI", 10F);
            text.Multiline = false;
        }

        input.GotFocus += (_, _) => Invalidate();
        input.LostFocus += (_, _) => Invalidate();
        if (input is DateField date)
            date.ActiveStateChanged += (_, _) => Invalidate();

        Controls.Add(input);
        Size = new Size(240, height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = DialogChrome.RoundedRect(
            new Rectangle(0, 0, Width - 1, Height - 1), 8);
        var focused = _input.ContainsFocus || _input is DateField date && date.IsActive;
        using var pen = new Pen(
            focused ? Palette.Primary.Color : Color.FromArgb(203, 210, 222),
            focused ? 2f : 1f);
        e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>Records or edits one daily attendance entry, or proposes a correction.</summary>
internal sealed class AttendanceEditorDialog : Form
{
    private const int DialogWidth = 700;
    private const int RowHeight = 78;
    private const int Gap = 16;

    private readonly ComboBox _employee = new SelectBox();
    private readonly DateField _date = new();
    private readonly TextBox _scheduledStart = new();
    private readonly TextBox _scheduledEnd = new();
    private readonly TextBox _timeIn = new();
    private readonly TextBox _timeOut = new();
    private readonly TextBox _breakMinutes = new();
    private readonly ComboBox _type = new SelectBox();
    private readonly TextBox _overtime = new();
    private readonly TextBox _notes = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly TextBox _reason = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };

    private readonly Label _error = new();
    private readonly Func<SaveAttendanceDto, string?, Task<string?>> _saveAsync;
    private readonly bool _correctionMode;

    internal AttendanceEditorDialog(
        string title,
        string subtitle,
        IReadOnlyList<AttendanceEmployeeDto> employees,
        AttendanceRowDto? existing,
        bool correctionMode,
        Func<SaveAttendanceDto, string?, Task<string?>> saveAsync)
    {
        _saveAsync = saveAsync;
        _correctionMode = correctionMode;

        ThreadFlowTheme.Apply(this);
        DoubleBuffered = true;
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        const int columnWidth = (innerWidth - Gap) / 2;
        const int bodyTop = DialogChrome.HeaderHeight + 16;

        foreach (var employee in employees)
            _employee.Items.Add(employee);

        _type.Items.AddRange([.. AttendanceTypeLabels]);
        _type.SelectedIndex = 0;

        if (existing is not null)
        {
            var match = employees.FirstOrDefault(item => item.Id == existing.EmployeeId);
            if (match is not null)
                _employee.SelectedItem = match;
            else if (_employee.Items.Count > 0)
                _employee.SelectedIndex = 0;

            _date.Value = existing.WorkDate;
            _scheduledStart.Text = existing.ScheduledStart?.ToString(@"hh\:mm") ?? string.Empty;
            _scheduledEnd.Text = existing.ScheduledEnd?.ToString(@"hh\:mm") ?? string.Empty;
            _timeIn.Text = existing.TimeIn?.ToString("HH:mm") ?? string.Empty;
            _timeOut.Text = existing.TimeOut?.ToString("HH:mm") ?? string.Empty;
            _breakMinutes.Text = existing.BreakMinutes.ToString(CultureInfo.InvariantCulture);
            _type.SelectedItem = existing.AttendanceType;
            _overtime.Text = existing.OvertimeHours.ToString("0.##", CultureInfo.InvariantCulture);
            _notes.Text = existing.Notes;
        }
        else
        {
            if (_employee.Items.Count > 0)
                _employee.SelectedIndex = 0;
            _date.Value = DateTime.Today;
            _breakMinutes.Text = "0";
            _overtime.Text = "0";
        }

        // Four two-column rows plus the overtime row, then notes and (optionally) a reason.
        var bodyContentHeight = 5 * RowHeight + 20;
        bodyContentHeight += 108; // notes
        if (_correctionMode)
            bodyContentHeight += 108; // reason

        var available = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.WorkingArea;
        var availableHeight = Math.Max(360, available.Height - 60);
        var availableBody = Math.Max(200, availableHeight - bodyTop - 120);
        var bodyHeight = Math.Min(bodyContentHeight, availableBody);

        var footerTop = bodyTop + bodyHeight + 8;
        var errorTop = footerTop + 8;
        var buttonTop = errorTop + 34;

        Text = title;
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        var header = DialogChrome.CreateHeader(this, title, subtitle, DialogWidth);
        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(innerWidth, bodyHeight),
            BackColor = Palette.BackgroundSecondary.Color,
            AutoScroll = true
        };

        var y = 0;
        AddField(body, "Employee", _employee, pad - pad, y, columnWidth);
        AddField(body, "Work date", _date, columnWidth + Gap, y, columnWidth);
        y += RowHeight;
        AddField(body, "Scheduled start (HH:mm)", _scheduledStart, 0, y, columnWidth);
        AddField(body, "Scheduled end (HH:mm)", _scheduledEnd, columnWidth + Gap, y, columnWidth);
        y += RowHeight;
        AddField(body, "Time in (HH:mm)", _timeIn, 0, y, columnWidth);
        AddField(body, "Time out (HH:mm)", _timeOut, columnWidth + Gap, y, columnWidth);
        y += RowHeight;
        AddField(body, "Break minutes", _breakMinutes, 0, y, columnWidth);
        AddField(body, "Attendance type", _type, columnWidth + Gap, y, columnWidth);
        y += RowHeight;
        AddField(body, "Overtime hours", _overtime, 0, y, columnWidth);
        y += RowHeight;
        AddTallField(body, "Notes", _notes, 0, y, innerWidth, 96);
        y += 108;

        if (_correctionMode)
            AddTallField(body, "Reason for correction", _reason, 0, y, innerWidth, 96);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.BackColor = Color.Transparent;
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, errorTop);
        _error.Size = new Size(innerWidth, 30);

        var save = new DialogButton(_correctionMode ? "Request correction" : "Save entry", primary: true)
        {
            Location = new Point(DialogWidth - pad - 200, buttonTop),
            Size = new Size(200, DialogChrome.ButtonHeight)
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

    internal static readonly string[] AttendanceTypeLabels =
    [
        "Present", "Late", "Absent", "Leave", "Holiday"
    ];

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

    private static void AddTallField(
        Panel body, string label, Control input, int x, int y, int width, int height)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);

        var field = new CardField(input, height) { Location = new Point(x, y + 22), Size = new Size(width, height) };
        body.Controls.AddRange([caption, field]);
    }

    private async Task SaveAsync()
    {
        _error.Text = string.Empty;

        if (_employee.SelectedItem is not AttendanceEmployeeDto employee)
        {
            _error.Text = "Choose an employee.";
            return;
        }

        if (_date.Value is not DateTime workDate)
        {
            _error.Text = "Choose the work date.";
            return;
        }

        if (!TryTime(_timeIn.Text, workDate, out var timeIn, out var error) ||
            !TryTime(_timeOut.Text, workDate, out var timeOut, out error))
        {
            _error.Text = error;
            return;
        }

        if (!TryOptionalTime(_scheduledStart.Text, out var scheduledStart, out error) ||
            !TryOptionalTime(_scheduledEnd.Text, out var scheduledEnd, out error))
        {
            _error.Text = error;
            return;
        }

        if (!int.TryParse(_breakMinutes.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var breakMinutes))
        {
            _error.Text = "Enter the break in whole minutes.";
            return;
        }

        if (!decimal.TryParse(
            _overtime.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var overtime))
        {
            _error.Text = "Enter the overtime hours as a number, or 0.";
            return;
        }

        var reason = _reason.Text.Trim();
        if (_correctionMode && reason.Length == 0)
        {
            _error.Text = "Describe why this reviewed entry needs correcting.";
            return;
        }

        var dto = new SaveAttendanceDto(
            employee.Id,
            workDate,
            timeIn,
            timeOut,
            scheduledStart,
            scheduledEnd,
            breakMinutes,
            _type.SelectedItem as string ?? "Present",
            overtime,
            _notes.Text.Trim());

        var failure = await _saveAsync(dto, _correctionMode ? reason : null);
        if (failure is null)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        _error.Text = failure;
    }

    private static bool TryTime(
        string text, DateTime date, out DateTime? value, out string? error)
    {
        value = null;
        error = null;
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
            return true;

        if (!TimeSpan.TryParseExact(trimmed, [@"hh\:mm", @"h\:mm"], CultureInfo.InvariantCulture, out var time) ||
            time < TimeSpan.Zero || time >= TimeSpan.FromDays(1))
        {
            error = "Enter times as HH:mm, for example 09:00.";
            return false;
        }

        value = date.Date + time;
        return true;
    }

    private static bool TryOptionalTime(string text, out TimeSpan? value, out string? error)
    {
        value = null;
        error = null;
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
            return true;

        if (!TimeSpan.TryParseExact(trimmed, [@"hh\:mm", @"h\:mm"], CultureInfo.InvariantCulture, out var time) ||
            time < TimeSpan.Zero || time >= TimeSpan.FromDays(1))
        {
            error = "Enter times as HH:mm, for example 09:00.";
            return false;
        }

        value = time;
        return true;
    }

    private static readonly Pallets Palette = new();
}

/// <summary>Collects a reason for returning or rejecting something.</summary>
internal sealed class ReasonDialog : Form
{
    private const int DialogWidth = 480;
    private readonly TextBox _reason = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _error = new();

    internal string Reason => _reason.Text.Trim();

    internal ReasonDialog(string title, string subtitle, string confirmText, bool required = true)
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        var innerWidth = DialogWidth - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 16;
        const int fieldHeight = 96;
        var buttonTop = bodyTop + 22 + fieldHeight + 16;

        Text = title;
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        var caption = PayrollUi.Caption("Reason");
        caption.Location = new Point(pad, bodyTop);
        caption.Size = new Size(innerWidth, 20);

        var field = new CardField(_reason, fieldHeight)
        {
            Location = new Point(pad, bodyTop + 22),
            Size = new Size(innerWidth, fieldHeight)
        };

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Location = new Point(pad, bodyTop + 22 + fieldHeight);
        _error.Size = new Size(innerWidth, 16);

        var confirm = new DialogButton(confirmText, primary: true)
        {
            Location = new Point(DialogWidth - pad - 130, buttonTop),
            Size = new Size(130, DialogChrome.ButtonHeight)
        };
        confirm.Click += (_, _) =>
        {
            if (required && Reason.Length == 0)
            {
                _error.Text = "A reason is required.";
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(confirm.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Controls.AddRange([
            DialogChrome.CreateHeader(this, title, subtitle, DialogWidth),
            caption, field, _error, confirm, cancel,
            DialogChrome.CreateDivider(DialogWidth, buttonTop - 12)
        ]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        AcceptButton = confirm;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }
}

/// <summary>Creates a draft payroll run for a period and scope.</summary>
internal sealed class PayrollRunDialog : Form
{
    private const int DialogWidth = 620;
    private readonly DateField _start = new();
    private readonly DateField _end = new();
    private readonly DateField _payDate = new() { AllowClear = true, EmptyText = "Period end + policy days" };
    private readonly ComboBox _scope = new SelectBox();
    private readonly ComboBox _branch = new SelectBox();
    private readonly ComboBox _adjustmentRun = new SelectBox();
    private readonly TextBox _adjustment = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _error = new();
    private readonly bool _branchEnabled;
    private readonly bool _branchLocked;

    internal CreatePayrollRunDto? Result { get; private set; }

    internal PayrollRunDialog(
        bool branchEnabled,
        IReadOnlyList<PayrollBranchDto> branches,
        IReadOnlyList<PayrollRunRowDto>? closedRuns = null)
    {
        _branchEnabled = branchEnabled;
        _branchLocked = branchEnabled && branches.Count == 1;

        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        const int columnWidth = (innerWidth - 16) / 2;
        var bodyTop = DialogChrome.HeaderHeight + 16;

        _start.Value = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        _end.Value = DateTime.Today;

        _scope.Items.Add(PayrollScopeLabel("Company"));
        if (branchEnabled)
            _scope.Items.Add(PayrollScopeLabel("Branch"));
        _scope.SelectedItem = _branchLocked ? PayrollScopeLabel("Branch") : PayrollScopeLabel("Company");

        foreach (var branch in branches)
            _branch.Items.Add(branch);
        if (_branch.Items.Count > 0)
            _branch.SelectedIndex = 0;

        _branch.Enabled = _branchLocked;
        _scope.Enabled = !_branchLocked;
        _scope.SelectedIndexChanged += (_, _) =>
        {
            var branchScope = _scope.SelectedItem?.ToString() == PayrollScopeLabel("Branch");
            _branch.Enabled = branchScope;

            // Choosing a branch scope keeps the whole block visible so nothing jumps.
            _branch.BackColor = branchScope ? _branch.BackColor : Color.FromArgb(241, 243, 247);
        };

        var y = bodyTop;
        AddField("Period start", _start, pad, y, columnWidth);
        AddField("Period end", _end, pad + columnWidth + 16, y, columnWidth);
        y += 78;
        AddField("Pay date (optional)", _payDate, pad, y, columnWidth);
        AddField("Scope", _scope, pad + columnWidth + 16, y, columnWidth);
        y += 78;

        var branchCaption = PayrollUi.Caption(_branchLocked ? "Assigned branch" : "Branch (branch scope only)");
        branchCaption.Location = new Point(pad, y);
        branchCaption.Size = new Size(innerWidth, 20);
        var branchField = new CardField(_branch)
        {
            Location = new Point(pad, y + 22),
            Size = new Size(columnWidth, 38)
        };
        Controls.AddRange([branchCaption, branchField]);

        y += 78;

        _adjustmentRun.Items.Add(new AdjustmentTarget(null, "Not an adjustment run"));
        foreach (var closed in closedRuns ?? [])
            _adjustmentRun.Items.Add(new AdjustmentTarget(closed.Id, $"{closed.Number} · {closed.PeriodEnd:MMM d, yyyy}"));
        _adjustmentRun.SelectedIndex = 0;

        var adjustmentRunCaption = PayrollUi.Caption("Adjustment for a closed run (optional)");
        adjustmentRunCaption.Location = new Point(pad, y);
        adjustmentRunCaption.Size = new Size(innerWidth, 20);
        var adjustmentRunField = new CardField(_adjustmentRun)
        {
            Location = new Point(pad, y + 22),
            Size = new Size(columnWidth, 38)
        };
        Controls.AddRange([adjustmentRunCaption, adjustmentRunField]);
        y += 78;

        var adjustCaption = PayrollUi.Caption("Adjustment note (required for an adjustment run)");
        adjustCaption.Location = new Point(pad, y);
        adjustCaption.Size = new Size(innerWidth, 20);
        var adjustField = new CardField(_adjustment, 88)
        {
            Location = new Point(pad, y + 22),
            Size = new Size(innerWidth, 88)
        };
        y += 22 + 88 + 14;

        var buttonTop = y;
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Location = new Point(pad, buttonTop - 22);
        _error.Size = new Size(innerWidth, 18);

        var create = new DialogButton("Create and calculate", primary: true)
        {
            Location = new Point(DialogWidth - pad - 190, buttonTop),
            Size = new Size(190, DialogChrome.ButtonHeight)
        };
        create.Click += (_, _) => Create();

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(create.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Controls.AddRange([
            DialogChrome.CreateHeader(
                this,
                "New payroll run",
                "Choose the period. The run is calculated from locked attendance and effective-dated pay.",
                DialogWidth),
            adjustCaption, adjustField, _error, create, cancel,
            DialogChrome.CreateDivider(DialogWidth, buttonTop - 28)
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        AcceptButton = create;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }

    internal static string PayrollScopeLabel(string scope) => scope == "Branch" ? "Branch" : "Company";

    private void AddField(string label, Control input, int x, int y, int width)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);
        var field = new CardField(input) { Location = new Point(x, y + 22), Size = new Size(width, 38) };
        Controls.AddRange([caption, field]);
    }

    private void Create()
    {
        _error.Text = string.Empty;

        if (_start.Value is not DateTime start || _end.Value is not DateTime end)
        {
            _error.Text = "Enter the payroll period start and end dates.";
            return;
        }

        if (end < start)
        {
            _error.Text = "The period end cannot be before the period start.";
            return;
        }

        var branchScope = _scope.SelectedItem?.ToString() == PayrollScopeLabel("Branch");
        var branchId = branchScope && _branch.SelectedItem is PayrollBranchDto branch ? branch.Id : (Guid?)null;
        if (branchScope && branchId is null)
        {
            _error.Text = "Choose the branch for a branch payroll run.";
            return;
        }

        var adjustmentFor = (_adjustmentRun.SelectedItem as AdjustmentTarget)?.Id;
        var adjustmentNote = _adjustment.Text.Trim();
        if (adjustmentFor is not null && adjustmentNote.Length == 0)
        {
            _error.Text = "Describe the adjustment this run carries.";
            return;
        }

        Result = new CreatePayrollRunDto(
            start,
            end,
            _payDate.Value,
            branchScope ? "Branch" : "Company",
            branchId,
            adjustmentFor,
            adjustmentNote);

        DialogResult = DialogResult.OK;
        Close();
    }

    private sealed record AdjustmentTarget(Guid? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private static readonly Pallets Palette = new();
}

/// <summary>Records the date, method and reference of an approved run's payment.</summary>
internal sealed class PaymentDialog : Form
{
    private const int DialogWidth = 520;
    private readonly DateField _date = new();
    private readonly ComboBox _method = new SelectBox();
    private readonly TextBox _reference = new();
    private readonly Label _error = new();

    internal RecordPaymentDto? Result { get; private set; }

    internal PaymentDialog()
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        var innerWidth = DialogWidth - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 16;

        _date.Value = DateTime.Today;
        _method.Items.AddRange(["Bank transfer", "Cash", "Check", "Other"]);
        _method.SelectedIndex = 0;

        const int columnWidth = 220;
        var dateCaption = PayrollUi.Caption("Payment date");
        dateCaption.Location = new Point(pad, bodyTop);
        dateCaption.Size = new Size(columnWidth, 20);
        var dateField = new CardField(_date) { Location = new Point(pad, bodyTop + 22), Size = new Size(columnWidth, 38) };

        var methodCaption = PayrollUi.Caption("Method");
        methodCaption.Location = new Point(pad + columnWidth + 16, bodyTop);
        methodCaption.Size = new Size(columnWidth, 20);
        var methodField = new CardField(_method)
        {
            Location = new Point(pad + columnWidth + 16, bodyTop + 22),
            Size = new Size(columnWidth, 38)
        };

        var refCaption = PayrollUi.Caption("Reference (optional)");
        refCaption.Location = new Point(pad, bodyTop + 78);
        refCaption.Size = new Size(innerWidth, 20);
        var refField = new CardField(_reference)
        {
            Location = new Point(pad, bodyTop + 100),
            Size = new Size(innerWidth, 38)
        };

        var buttonTop = bodyTop + 100 + 38 + 26;
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Location = new Point(pad, buttonTop - 22);
        _error.Size = new Size(innerWidth, 18);

        var record = new DialogButton("Record payment", primary: true)
        {
            Location = new Point(DialogWidth - pad - 160, buttonTop),
            Size = new Size(160, DialogChrome.ButtonHeight)
        };
        record.Click += (_, _) =>
        {
            if (_date.Value is not DateTime date)
            {
                _error.Text = "Choose the payment date.";
                return;
            }

            Result = new RecordPaymentDto(
                date,
                _method.SelectedItem?.ToString() ?? "Bank transfer",
                _reference.Text.Trim());

            DialogResult = DialogResult.OK;
            Close();
        };

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(record.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Controls.AddRange([
            DialogChrome.CreateHeader(
                this, "Record payment", "The run becomes Paid; closing it afterwards makes it immutable.", DialogWidth),
            dateCaption, dateField, methodCaption, methodField, refCaption, refField,
            _error, record, cancel,
            DialogChrome.CreateDivider(DialogWidth, buttonTop - 28)
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        AcceptButton = record;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }
}

/// <summary>The run summary, branch breakdown, employee rows and per-employee line items.</summary>
internal sealed class PayrollRunDetailsDialog : Form
{
    private readonly DataGridView _employees = PayrollUi.Grid();
    private readonly DataGridView _items = PayrollUi.Grid();
    private readonly Label _notes = PayrollUi.Muted(string.Empty);
    private readonly Label _summary = PayrollUi.Muted(string.Empty);
    private readonly PayrollRunDetailDto _detail;

    internal PayrollRunDetailsDialog(PayrollRunDetailDto detail)
    {
        _detail = detail;

        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int width = 980;
        const int pad = DialogChrome.Pad;
        var innerWidth = width - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 14;

        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.EmployeeNumber), "Employee no.", 90, 80);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.EmployeeName), "Employee", 150, 130);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.BranchName), "Branch", 100, 90);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.PayBasisLabel), "Rate basis", 130, 110);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.DaysWorked), "Days", 65, 55, "N0", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.OvertimeHours), "OT hrs", 75, 65, "N2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.GrossPay), "Gross", 90, 80, "C2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.Deductions), "Deductions", 90, 80, "C2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.NetPay), "Net pay", 90, 80, "C2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.Status), "Status", 80, 70);

        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Code), "Code", 60, 55);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Name), "Component", 130, 100);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.KindLabel), "Kind", 80, 70);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.CalculationType), "Rule", 90, 80);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Rate), "Rate", 70, 60, "N4", alignRight: true);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Amount), "Amount", 80, 70, "C2", alignRight: true);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RuleVersion), "Rule version", 140, 100);

        _employees.DataSource = detail.Employees;
        _employees.SelectionChanged += (_, _) => ShowItems();
        _employees.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _employees.Rows[e.RowIndex].DataBoundItem is PayrollRunEmployeeDto employee)
            {
                using var payslip = new PayslipDialog(detail, employee);
                payslip.ShowDialog(this);
            }
        };

        var run = detail.Run;
        Text = $"Payroll {run.Number}";
        ClientSize = new Size(width, 720);
        WindowState = FormWindowState.Normal;

        var summaryText =
            $"{run.PeriodStart:MMM d} – {run.PeriodEnd:MMM d, yyyy}   ·   Pay date {run.PayDate:MMM d, yyyy}   ·   " +
            $"{run.Status}   ·   {run.EmployeeCount} employee(s)   ·   Gross {PayrollUi.Money(run.GrossTotal)}   ·   " +
            $"Deductions {PayrollUi.Money(run.DeductionTotal)}   ·   Net {PayrollUi.Money(run.NetTotal)}" +
            (run.ExceptionCount > 0 ? $"   ·   {run.ExceptionCount} exception(s)" : string.Empty) +
            (run.DecisionNote.Length > 0 ? $"   ·   Owner note: {run.DecisionNote}" : string.Empty) +
            (run.AdjustmentNote.Length > 0 ? $"   ·   Adjustment: {run.AdjustmentNote}" : string.Empty);

        _summary.Text = summaryText;
        _summary.Font = new Font("Segoe UI", 9.5F);
        _summary.AutoEllipsis = true;
        _summary.Location = new Point(pad, bodyTop);
        _summary.Size = new Size(innerWidth, 22);

        var employeeCaption = PayrollUi.Caption("EMPLOYEES");
        employeeCaption.Location = new Point(pad, bodyTop + 26);
        employeeCaption.Size = new Size(innerWidth, 20);

        _employees.Location = new Point(pad, bodyTop + 48);
        _employees.Size = new Size(innerWidth, 250);
        _employees.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var itemCaption = PayrollUi.Caption("PAY BREAKDOWN FOR THE SELECTED EMPLOYEE");
        itemCaption.Location = new Point(pad, bodyTop + 304);
        itemCaption.Size = new Size(innerWidth, 20);

        _items.Location = new Point(pad, bodyTop + 328);
        _items.Size = new Size(innerWidth, 140);
        _items.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _notes.Location = new Point(pad, bodyTop + 486);
        _notes.Size = new Size(innerWidth, 48);
        _notes.AutoEllipsis = true;

        var close = new DialogButton("Close", primary: true)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(width - pad - 110, 640),
            Size = new Size(110, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };

        var branchSummary = detail.Branches.Count == 0
            ? string.Empty
            : "Branch totals: " + string.Join(
                "   ·   ",
                detail.Branches.Select(branch =>
                    $"{branch.BranchName}: {PayrollUi.Money(branch.Net)} net ({branch.EmployeeCount})"));

        var branchLabel = PayrollUi.Muted(branchSummary);
        branchLabel.Location = new Point(pad, bodyTop + 466);
        branchLabel.Size = new Size(innerWidth, 20);
        branchLabel.AutoEllipsis = true;

        Controls.AddRange([
            DialogChrome.CreateHeader(
                this,
                $"Payroll {run.Number}",
                "Totals, branch split and stored inputs. Double-click an employee for their private payslip.",
                width),
            _summary, employeeCaption, _employees, itemCaption, _items, branchLabel, _notes, close,
            DialogChrome.CreateDivider(width, 628)
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        CancelButton = close;

        ResumeLayout(false);
        PerformLayout();

        ShowItems();
    }

    private void ShowItems()
    {
        if (_employees.CurrentRow?.DataBoundItem is not PayrollRunEmployeeDto employee)
        {
            _items.DataSource = null;
            _notes.Text = string.Empty;
            return;
        }

        _items.DataSource = employee.Items;
        _notes.Text = string.IsNullOrWhiteSpace(employee.Notes)
            ? $"Trace: {employee.CompensationSource}; {employee.AttendanceRecords} locked attendance entr{(employee.AttendanceRecords == 1 ? "y" : "ies")}."
            : $"{employee.Notes}  Trace: {employee.CompensationSource}; {employee.AttendanceRecords} locked attendance entr{(employee.AttendanceRecords == 1 ? "y" : "ies")}.";
    }
}

/// <summary>A private, per-employee statement of the run's line items.</summary>
internal sealed class PayslipDialog : Form
{
    private readonly DataGridView _items = PayrollUi.Grid();

    internal PayslipDialog(PayrollRunDetailDto detail, PayrollRunEmployeeDto employee)
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int width = 640;
        const int pad = DialogChrome.Pad;
        var innerWidth = width - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 14;

        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Name), "Component", 140, 110);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.KindLabel), "Kind", 80, 70);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Amount), "Amount", 80, 70, "C2", alignRight: true);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RuleVersion), "Rule version", 130, 90);
        _items.DataSource = employee.Items;

        var run = detail.Run;
        var header = PayrollUi.Muted(
            $"{run.Number} · {run.PeriodStart:MMM d} – {run.PeriodEnd:MMM d, yyyy} · {run.Status}\n" +
            $"{employee.EmployeeName} ({employee.EmployeeNumber}) · {employee.JobTitle} · {employee.BranchName}\n" +
            $"Gross {PayrollUi.Money(employee.GrossPay)} · Deductions {PayrollUi.Money(employee.Deductions)} · " +
            $"Net {PayrollUi.Money(employee.NetPay)} · Employer contributions {PayrollUi.Money(employee.EmployerContributions)}");
        header.Location = new Point(pad, bodyTop);
        header.Size = new Size(innerWidth, 58);

        _items.Location = new Point(pad, bodyTop + 66);
        _items.Size = new Size(innerWidth, 280);

        var close = new DialogButton("Close", primary: true)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(width - pad - 110, bodyTop + 360),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Text = $"Payslip · {employee.EmployeeName}";
        ClientSize = new Size(width, bodyTop + 360 + DialogChrome.ButtonHeight + pad);

        Controls.AddRange([
            DialogChrome.CreateHeader(this, "Payroll statement", "Private to the Payroll Officer and the Tenant Owner.", width),
            header, _items, close,
            DialogChrome.CreateDivider(width, bodyTop + 352)
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        CancelButton = close;

        ResumeLayout(false);
        PerformLayout();
    }
}
