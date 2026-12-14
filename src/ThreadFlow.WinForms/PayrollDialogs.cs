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
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            ShowCellToolTips = true,
            Font = new Font("Segoe UI", 9F),
            RowTemplate = { Height = 36 },
            ScrollBars = ScrollBars.Both
        };

        // Every table sizes its columns to its header and its longest value, so nothing is cut
        // off. When the table is narrower than that, it scrolls sideways instead of truncating.
        grid.DataBindingComplete += (_, _) => FitColumnsToContent(grid);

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
        if (wrap)
            column.HeaderCell.Style.WrapMode = DataGridViewTriState.True;
        grid.Columns.Add(column);
    }

    /// <summary>
    /// Grows every column to its header and its longest value, and lets the table scroll when the
    /// space is smaller than that. A value is never shortened to fit.
    /// </summary>
    internal static void FitColumnsToContent(DataGridView grid)
    {
        if (grid.IsDisposed || grid.Columns.Count == 0)
            return;

        var scale = grid.DeviceDpi > 0 ? grid.DeviceDpi / 96f : 1f;
        var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
        var cellFont = grid.DefaultCellStyle.Font ?? grid.Font;
        var cellPadding = grid.DefaultCellStyle.Padding.Horizontal;
        var headerPadding = grid.ColumnHeadersDefaultCellStyle.Padding.Horizontal;
        var sortGlyph = (int)Math.Round(14 * scale);
        var slack = (int)Math.Round(16 * scale);
        var wrappedCap = (int)Math.Round(320 * scale);
        var singleLineCap = (int)Math.Round(480 * scale);
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var unlimited = new Size(int.MaxValue, int.MaxValue);

        foreach (DataGridViewColumn column in grid.Columns)
        {
            var wraps = column.DefaultCellStyle.WrapMode == DataGridViewTriState.True;
            var headerWidth = TextRenderer.MeasureText(column.HeaderText, headerFont, unlimited, flags).Width
                + headerPadding + sortGlyph;

            var longestLine = 0;
            var longestWord = 0;
            foreach (DataGridViewRow row in grid.Rows)
            {
                var text = row.Cells[column.Index].FormattedValue?.ToString() ?? string.Empty;
                if (text.Length == 0)
                    continue;

                longestLine = Math.Max(longestLine, TextRenderer.MeasureText(text, cellFont, unlimited, flags).Width);
                foreach (var word in text.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
                    longestWord = Math.Max(longestWord, TextRenderer.MeasureText(word, cellFont, unlimited, flags).Width);
            }

            var contentMinimum = (wraps ? longestWord : longestLine) + cellPadding + slack;
            var idealWidth = Math.Max(headerWidth, longestLine + cellPadding + slack);
            var cap = wraps ? wrappedCap : singleLineCap;

            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column.MinimumWidth = Math.Min(cap, Math.Max(headerWidth, contentMinimum));
            column.FillWeight = Math.Max(1, Math.Min(idealWidth, cap));
        }
    }

    internal static string Money(decimal value) => TenantCurrencyFormatter.Format(value);

    internal static string Rate(decimal rate, string? calculationType) =>
        TenantCurrencyFormatter.FormatRuleRate(rate, calculationType);

    /// <summary>One sentence per issue, so a stored note block reads as a list.</summary>
    internal static IReadOnlyList<string> SplitIssues(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var parts = text
            .Split(". ", StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Trim())
            .Where(part => part.Length > 0)
            .Select(part => part.EndsWith('.') ? part : part + ".")
            .ToList();

        return parts.Count == 0 ? [text.Trim()] : parts;
    }

    /// <summary>
    /// Where the user fixes a payroll issue. The text comes from the calculation, so the actual
    /// dates and missing inputs stay in front of the user; this only adds the destination.
    /// </summary>
    internal static string FixHint(string notes)
    {
        var text = notes.ToLowerInvariant();
        if (text.Contains("need finalized attendance") || text.Contains("not finalized"))
            return "Where to fix: Attendance - finalize the dates above, then calculate this run again.";
        if (text.Contains("pay version") || text.Contains("pay rate"))
            return "Where to fix: Payroll Officer > Employees & pay - add a rate from the date above, then calculate this run again.";
        if (text.Contains("work schedule") || text.Contains("scheduled workday"))
            return "Where to fix: Work schedules - assign a schedule that covers these dates, then calculate this run again.";
        if (text.Contains("overtime rule") || text.Contains("statutory"))
            return "Where to fix: Pay rules - add the missing rule for this period, then calculate this run again.";
        if (text.Contains("hours recorded") || text.Contains("exceed the schedule"))
            return "Where to review: Attendance - compare the recorded hours with the assigned schedule.";
        return "Where to fix: review the item above, then calculate this run again.";
    }

    /// <summary>
    /// The message shown when a run cannot be finalized: the pay period, each blocking employee,
    /// the exact issue from the calculation, and where to fix it.
    /// </summary>
    internal static string BlockingIssuesMessage(
        PayrollRunRowDto run, IReadOnlyList<PayrollRunEmployeeDto> employees)
    {
        var text = new System.Text.StringBuilder();
        text.AppendLine(
            $"Run {run.Number} covers {run.PeriodStart:d MMM yyyy} to {run.PeriodEnd:d MMM yyyy}.");
        text.AppendLine(
            $"{employees.Count} employee(s) block finalizing. Their pay is not calculated until the " +
            "items below are fixed.");

        foreach (var employee in employees)
        {
            text.AppendLine();
            text.AppendLine($"{employee.EmployeeName} ({employee.EmployeeNumber}) · {employee.BranchName}");
            foreach (var issue in SplitIssues(employee.Notes))
                text.AppendLine("  • " + issue);
            text.AppendLine("  " + FixHint(employee.Notes));
        }

        text.AppendLine();
        text.AppendLine("After the fixes, calculate this run again, then finalize it.");
        return text.ToString();
    }

    /// <summary>A read-only box that shows a full message and scrolls when it is long.</summary>
    internal static TextBox IssueBox(bool tall = false)
    {
        var box = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(248, 249, 252),
            ForeColor = Palette.TextPrimary.Color,
            Font = new Font("Segoe UI", 9.5F)
        };

        if (tall)
            box.Font = new Font("Segoe UI", 10F);
        return box;
    }

    /// <summary>A card that shows a long payroll problem in full, with a scrolling text box.</summary>
    internal static void ShowIssues(IWin32Window? owner, string title, string message)
    {
        using var dialog = new PayrollIssuesDialog(title, message);
        var parent = owner as Form ?? Form.ActiveForm;
        if (parent is null || parent.IsDisposed || ReferenceEquals(parent, dialog))
            dialog.ShowDialog();
        else
            dialog.ShowDialog(parent);
    }
}

/// <summary>
/// A plain-language payroll problem. The full text is readable and scrollable, so no part of it
/// is hidden behind an ellipsis. Errors say that they block finalizing; warnings do not.
/// </summary>
internal sealed class PayrollIssuesDialog : Form
{
    private const int DialogWidth = 620;

    internal PayrollIssuesDialog(string title, string message)
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        var pad = DialogChrome.Pad;
        var innerWidth = DialogWidth - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 16;

        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var maxHeight = Math.Max(420, (int)((workingArea.Height - 48) / scale));
        var bodyHeight = Math.Max(
            140, Math.Min(320, maxHeight - bodyTop - DialogChrome.ButtonHeight - pad - 30));

        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(innerWidth, bodyHeight),
            BackColor = Color.FromArgb(248, 249, 252),
            Padding = new Padding(10),
            AutoScroll = true
        };
        var text = PayrollUi.IssueBox();
        text.Dock = DockStyle.Fill;
        text.Text = message;
        body.Controls.Add(text);

        var buttonTop = bodyTop + bodyHeight + 20;
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        var close = new DialogButton("Close", primary: true)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(DialogWidth - pad - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Controls.AddRange([
            DialogChrome.CreateHeader(this, title, "Read the full message, then fix the item it names.", DialogWidth),
            body, close,
            DialogChrome.CreateDivider(DialogWidth, buttonTop - 12)
        ]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        CancelButton = close;

        ResumeLayout(false);
        PerformLayout();
    }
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
    private const int PreferredDialogWidth = 520;
    private readonly DateField _date = new();
    private readonly ComboBox _method = new SelectBox();
    private readonly TextBox _reference = new();
    private readonly Label _error = new();

    internal RecordPaymentDto? Result { get; private set; }

    /// <param name="loadRun">
    /// Reads the run's saved results for the payslip preview. It never recalculates the run or
    /// records anything. Without it, the dialog has no preview action.
    /// </param>
    /// <param name="companyName">Shown at the top of each payslip.</param>
    internal PaymentDialog(Func<Task<PayrollRunDetailDto>>? loadRun = null, string? companyName = null)
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var maxWidth = Math.Max(330, (int)((workingArea.Width - 48) / scale));
        var maxHeight = Math.Max(260, (int)((workingArea.Height - 48) / scale));
        var width = Math.Min(PreferredDialogWidth, maxWidth);
        var innerWidth = width - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 16;

        _date.Value = DateTime.Today;
        _method.Items.AddRange(["Bank transfer", "Cash", "Check", "Other"]);
        _method.SelectedIndex = 0;

        const int columnGap = 16;
        var useTwoColumns = innerWidth >= 456 && maxHeight >= 386;
        var bodyWidth = innerWidth;
        var scrollSafeWidth = Math.Max(1, bodyWidth - 24);
        var columnWidth = useTwoColumns
            ? (scrollSafeWidth - columnGap) / 2
            : scrollSafeWidth;

        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(bodyWidth, 160),
            BackColor = DialogChrome.SurfaceColor,
            AutoScroll = true
        };

        var dateCaption = PayrollUi.Caption("Payment date");
        dateCaption.Location = Point.Empty;
        dateCaption.Size = new Size(columnWidth, 20);
        var dateField = new CardField(_date) { Location = new Point(0, 22), Size = new Size(columnWidth, 38) };

        var methodCaption = PayrollUi.Caption("Method");
        var methodTop = useTwoColumns ? 0 : 78;
        var methodX = useTwoColumns ? columnWidth + columnGap : 0;
        methodCaption.Location = new Point(methodX, methodTop);
        methodCaption.Size = new Size(columnWidth, 20);
        var methodField = new CardField(_method)
        {
            Location = new Point(methodX, methodTop + 22),
            Size = new Size(columnWidth, 38)
        };

        var referenceTop = useTwoColumns ? 78 : 156;
        var refCaption = PayrollUi.Caption("Reference (optional)");
        refCaption.Location = new Point(0, referenceTop);
        refCaption.Size = new Size(scrollSafeWidth, 20);
        var refField = new CardField(_reference)
        {
            Location = new Point(0, referenceTop + 22),
            Size = new Size(scrollSafeWidth, 38)
        };
        body.Controls.AddRange([dateCaption, dateField, methodCaption, methodField, refCaption, refField]);

        // Leave a clear gap below the reference field for the validation message and divider.
        var contentHeight = referenceTop + 22 + 38 + 24;

        // The preview sits at the left of the footer, or on its own row when the card is narrow.
        var previewWidth = DialogChrome.MeasureButtonWidth("Preview payslips");
        var previewOnOwnRow = loadRun is not null && innerWidth < 160 + 12 + 110 + 12 + previewWidth;
        var previewRow = previewOnOwnRow ? DialogChrome.ButtonHeight + 12 : 0;

        var desiredHeight = bodyTop + contentHeight + 50 + previewRow + DialogChrome.ButtonHeight + pad;
        var height = Math.Min(desiredHeight, maxHeight);
        ClientSize = new Size(width, height);

        var buttonTop = height - pad - DialogChrome.ButtonHeight;
        var dividerTop = buttonTop - 28 - previewRow;
        body.Size = new Size(bodyWidth, Math.Max(1, dividerTop - 20 - bodyTop));
        body.AutoScrollMinSize = new Size(0, contentHeight);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Location = new Point(pad, dividerTop + 6);
        _error.Size = new Size(innerWidth, 18);

        var record = new DialogButton("Record payment", primary: true)
        {
            Location = new Point(width - pad - 160, buttonTop),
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
                this, "Record payment", "The run becomes Paid; closing it afterwards makes it immutable.", width),
            body,
            _error, record, cancel,
            DialogChrome.CreateDivider(width, dividerTop)
        ]);

        if (loadRun is not null)
        {
            // Opens the payslips of the run's saved results. It has no DialogResult, so coming
            // back leaves this card open with the date, method and reference as entered.
            var preview = new DialogButton("Preview payslips", primary: false)
            {
                Location = new Point(pad, previewOnOwnRow ? buttonTop - previewRow : buttonTop),
                Size = new Size(previewWidth, DialogChrome.ButtonHeight)
            };
            preview.Click += async (_, _) =>
            {
                preview.Enabled = false;
                _error.Text = string.Empty;
                try
                {
                    var detail = await loadRun();
                    if (IsDisposed)
                        return;

                    if (detail.Employees.Count == 0)
                    {
                        _error.Text = "This run has no employees to print payslips for.";
                        return;
                    }

                    using var sheets = new PayslipPreviewDialog(new PayslipSource(
                        detail.Run,
                        detail.Employees,
                        string.IsNullOrWhiteSpace(companyName) ? "ThreadFlow" : companyName));
                    sheets.ShowDialog(this);
                }
                catch (Exception exception)
                {
                    if (!IsDisposed)
                        _error.Text = "The payslips could not be loaded: " + exception.Message;
                }
                finally
                {
                    if (!IsDisposed)
                        preview.Enabled = true;
                }
            };
            Controls.Add(preview);
        }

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
    private const int DialogWidth = 1000;
    private const int PreferredHeight = 900;
    private const int MinimumVisibleEmployeeRows = 6;
    private const int ItemGridHeight = 130;
    private const int IssueBoxHeight = 96;
    private const int TableSectionGap = 28;

    private readonly DataGridView _employees = PayrollUi.Grid();
    private readonly DataGridView _items = PayrollUi.Grid();
    private readonly TextBox _notes = PayrollUi.IssueBox();
    private readonly Label _summary = PayrollUi.Muted(string.Empty);
    private readonly Label _issueLine = new();
    private readonly Label _branchSummary = PayrollUi.Muted(string.Empty);
    private readonly Label _notesCaption = PayrollUi.Caption("ISSUES AND WHERE TO FIX (SELECTED EMPLOYEE)");
    private readonly PayrollRunDetailDto _detail;

    internal PayrollRunDetailsDialog(PayrollRunDetailDto detail)
    {
        _detail = detail;

        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        var owner = Form.ActiveForm;
        var screen = owner is null ? Screen.FromPoint(Cursor.Position) : Screen.FromControl(owner);
        var workingArea = screen.WorkingArea;
        var dpi = owner is not null && owner.DeviceDpi > 0
            ? owner.DeviceDpi
            : (DeviceDpi > 0 ? DeviceDpi : 96);
        var scale = dpi / 96f;
        var availableWidth = (int)Math.Floor((workingArea.Width - 48) / scale);
        var availableHeight = (int)Math.Floor((workingArea.Height - 48) / scale);
        var width = Math.Min(DialogWidth, Math.Max(1, availableWidth));
        var height = Math.Min(PreferredHeight, Math.Max(1, availableHeight));
        var pad = DialogChrome.Pad;
        var innerWidth = width - pad * 2;
        var contentWidth = Math.Max(1, innerWidth - SystemInformation.VerticalScrollBarWidth - 4);
        var bodyTop = DialogChrome.HeaderHeight;

        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.EmployeeNumber), "Employee no.", 90, 80);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.EmployeeName), "Employee", 150, 130);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.BranchName), "Branch", 100, 90);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.PayBasisLabel), "Rate basis", 130, 110);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.DaysWorked), "Days", 65, 55, "N0", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.OvertimeHours), "OT hrs", 75, 65, "N2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.GrossPay), "Gross", 90, 80, "C2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.Deductions), "Deductions", 90, 80, "C2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.NetPay), "Net pay", 90, 80, "C2", alignRight: true);
        PayrollUi.AddColumn(_employees, nameof(PayrollRunEmployeeDto.StatusLabel), "Status", 80, 70);

        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Code), "Code", 60, 55);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Name), "Component", 130, 100);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.KindLabel), "Kind", 80, 70);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RuleLabel), "Rule", 100, 90);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RateText), "Rate", 110, 90, alignRight: true);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Amount), "Amount", 90, 80, "C2", alignRight: true);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RuleVersion), "Rule version", 150, 110, wrap: true);

        _employees.DataSource = detail.Employees;
        _employees.SelectionChanged += (_, _) => ShowItems();
        _employees.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || _employees.Columns[e.ColumnIndex].Name != nameof(PayrollRunEmployeeDto.StatusLabel))
                return;

            if (_employees.Rows[e.RowIndex].DataBoundItem is not PayrollRunEmployeeDto employee)
                return;

            if (employee.IsError)
                e.CellStyle.ForeColor = Color.FromArgb(185, 28, 28);
            else if (employee.IsWarning)
                e.CellStyle.ForeColor = Color.FromArgb(146, 90, 12);

            e.Value = employee.IsError ? "Error" : employee.IsWarning ? "Warning" : "Ready";
            e.FormattingApplied = true;
        };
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
        ClientSize = new Size(width, height);
        WindowState = FormWindowState.Normal;

        var summaryText =
            $"{run.PeriodStart:MMM d} – {run.PeriodEnd:MMM d, yyyy}   ·   Pay date {run.PayDate:MMM d, yyyy}   ·   " +
            $"{run.Status}   ·   {run.EmployeeCount} employee(s)   ·   Gross {PayrollUi.Money(run.GrossTotal)}   ·   " +
            $"Deductions {PayrollUi.Money(run.DeductionTotal)}   ·   Net {PayrollUi.Money(run.NetTotal)}" +
            (run.ExceptionCount > 0 ? $"   ·   {run.ExceptionCount} employee(s) with an issue" : string.Empty) +
            (run.DecisionNote.Length > 0 ? $"   ·   Owner note: {run.DecisionNote}" : string.Empty) +
            (run.AdjustmentNote.Length > 0 ? $"   ·   Adjustment: {run.AdjustmentNote}" : string.Empty);

        _summary.Text = summaryText;
        _summary.Font = new Font("Segoe UI", 9.5F);
        _summary.TextAlign = ContentAlignment.TopLeft;
        _summary.AutoEllipsis = false;
        var y = 12;
        var summaryHeight = DialogChrome.MeasureWrappedHeight(summaryText, _summary.Font, contentWidth);
        _summary.Location = new Point(pad, y);
        _summary.Size = new Size(contentWidth, summaryHeight);
        y += summaryHeight + 8;

        var notes = detail.Employees.Where(employee => employee.IsError || employee.IsWarning).ToList();
        var errorCount = notes.Count(employee => employee.IsError);
        var warningCount = notes.Count(employee => employee.IsWarning);
        _issueLine.AutoSize = false;
        _issueLine.Font = new Font("Segoe UI Semibold", 9.5F);
        _issueLine.BackColor = Color.Transparent;
        _issueLine.TextAlign = ContentAlignment.TopLeft;
        _issueLine.Text = errorCount == 0 && warningCount == 0
            ? "No issues found. Every employee is ready for this run."
            : $"{errorCount} employee(s) have errors that block finalizing" +
              (errorCount > 0 ? " (their pay is not calculated yet)" : string.Empty) +
              $" · {warningCount} employee(s) have warnings to review. Warnings do not block finalizing and do not zero the pay.";
        _issueLine.ForeColor = errorCount > 0
            ? Color.FromArgb(185, 28, 28)
            : warningCount > 0 ? Color.FromArgb(146, 90, 12) : DialogChrome.MutedColor;
        // The issue summary wraps in full rather than ending in an ellipsis.
        var issueHeight = DialogChrome.MeasureWrappedHeight(_issueLine.Text, _issueLine.Font, contentWidth);
        _issueLine.Location = new Point(pad, y);
        _issueLine.Size = new Size(contentWidth, issueHeight);
        y += issueHeight + 12;

        var employeeCaption = PayrollUi.Caption("EMPLOYEES");
        employeeCaption.Location = new Point(pad, y);
        employeeCaption.Size = new Size(contentWidth, 20);
        y += 26;

        var employeesTop = y;
        var visibleEmployeeRows = Math.Min(MinimumVisibleEmployeeRows, Math.Max(1, detail.Employees.Count));
        var visibleEmployeeHeight = 0;
        for (var index = 0; index < Math.Min(visibleEmployeeRows, _employees.Rows.Count); index++)
            visibleEmployeeHeight += Math.Max(_employees.RowTemplate.Height, _employees.Rows[index].Height);
        if (visibleEmployeeHeight == 0)
            visibleEmployeeHeight = visibleEmployeeRows * _employees.RowTemplate.Height;
        var employeeGridHeight = _employees.ColumnHeadersHeight + visibleEmployeeHeight +
            SystemInformation.HorizontalScrollBarHeight + 4;
        _employees.Location = new Point(pad, employeesTop);
        _employees.Size = new Size(contentWidth, employeeGridHeight);
        _employees.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        y += employeeGridHeight + TableSectionGap;

        var branchText = detail.Branches.Count == 0
            ? string.Empty
            : "Branch totals: " + string.Join(
                "   ·   ",
                detail.Branches.Select(branch =>
                    $"{branch.BranchName}: {PayrollUi.Money(branch.Net)} net ({branch.EmployeeCount})"));
        _branchSummary.Text = branchText;
        _branchSummary.Font = new Font("Segoe UI", 9.5F);
        _branchSummary.TextAlign = ContentAlignment.TopLeft;
        _branchSummary.AutoEllipsis = false;
        var branchHeight = string.IsNullOrWhiteSpace(branchText)
            ? 0
            : DialogChrome.MeasureWrappedHeight(branchText, _branchSummary.Font, contentWidth);

        var itemCaption = PayrollUi.Caption("PAY BREAKDOWN FOR THE SELECTED EMPLOYEE");
        itemCaption.Location = new Point(pad, y);
        itemCaption.Size = new Size(contentWidth, 20);
        y += 24;

        _items.Location = new Point(pad, y);
        _items.Size = new Size(contentWidth, ItemGridHeight);
        _items.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        y += ItemGridHeight + TableSectionGap;

        _notesCaption.Location = new Point(pad, y);
        _notesCaption.Size = new Size(contentWidth, 20);
        y += 24;

        _notes.Location = new Point(pad, y);
        _notes.Size = new Size(contentWidth, IssueBoxHeight);
        _notes.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        y += IssueBoxHeight + 14;

        if (branchHeight > 0)
        {
            _branchSummary.Location = new Point(pad, y);
            _branchSummary.Size = new Size(contentWidth, branchHeight);
            _branchSummary.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        }

        var closeTop = height - pad - DialogChrome.ButtonHeight;
        var dividerTop = closeTop - 14;
        var bodyHeight = Math.Max(1, dividerTop - bodyTop);
        var body = new Panel
        {
            Location = new Point(0, bodyTop),
            Size = new Size(width, bodyHeight),
            BackColor = DialogChrome.SurfaceColor,
            AutoScroll = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AutoScrollMinSize = new Size(0, y + branchHeight + pad)
        };
        var bodyControls = new List<Control>
        {
            _summary, _issueLine, employeeCaption, _employees, itemCaption, _items,
            _notesCaption, _notes
        };
        if (branchHeight > 0)
            bodyControls.Add(_branchSummary);
        body.Controls.AddRange(bodyControls.ToArray());

        var close = new DialogButton("Close", primary: true)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(width - pad - 110, closeTop),
            Size = new Size(110, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };

        var divider = DialogChrome.CreateDivider(width, dividerTop);
        divider.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        var header = DialogChrome.CreateHeader(
            this,
            $"Payroll {run.Number}",
            "Totals, branch split and stored inputs. Double-click an employee for their private payslip.",
            width);
        header.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        Controls.AddRange([
            header, body, divider, close
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        CancelButton = close;

        ResumeLayout(false);
        PerformLayout();

        Shown += (_, _) => KeepWithinWorkingArea();
        ShowItems();
    }

    private void KeepWithinWorkingArea()
    {
        var area = Screen.FromControl(this).WorkingArea;
        var maxLeft = Math.Max(area.Left, area.Right - Width);
        var maxTop = Math.Max(area.Top, area.Bottom - Height);
        var left = Math.Clamp(Left, area.Left, maxLeft);
        var top = Math.Clamp(Top, area.Top, maxTop);

        if (left != Left || top != Top)
            Location = new Point(left, top);
    }

    private void ShowItems()
    {
        if (_employees.CurrentRow?.DataBoundItem is not PayrollRunEmployeeDto employee)
        {
            _items.DataSource = null;
            _notes.Text = string.Empty;
            _notesCaption.Text = "ISSUES AND WHERE TO FIX";
            return;
        }

        _items.DataSource = employee.Items;
        _notesCaption.Text =
            $"ISSUES AND WHERE TO FIX · {employee.EmployeeName} ({employee.EmployeeNumber})";

        var lines = new List<string>();
        var issues = PayrollUi.SplitIssues(employee.Notes);
        if (employee.IsError)
        {
            lines.Add("Error: this employee blocks finalizing and their pay is not calculated yet.");
            lines.AddRange(issues.Select(issue => "• " + issue));
        }
        else if (employee.IsWarning)
        {
            lines.Add("Warning: review this. It does not block finalizing and did not zero the pay.");
            lines.AddRange(issues.Select(issue => "• " + issue));
        }
        else
            lines.Add("No issues for this employee.");

        if (issues.Count > 0)
            lines.Add(string.Empty);
        lines.Add(PayrollUi.FixHint(employee.Notes));
        lines.Add(
            $"Trace: {employee.CompensationSource}; {employee.AttendanceRecords} locked attendance " +
            $"entr{(employee.AttendanceRecords == 1 ? "y" : "ies")}.");

        _notes.Text = string.Join(Environment.NewLine, lines);
        _notes.SelectionStart = 0;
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
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RuleLabel), "Rule", 100, 90);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RateText), "Rate", 100, 85, alignRight: true);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.Amount), "Amount", 80, 70, "C2", alignRight: true);
        PayrollUi.AddColumn(_items, nameof(PayrollRunItemDto.RuleVersion), "Rule version", 130, 90, wrap: true);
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
