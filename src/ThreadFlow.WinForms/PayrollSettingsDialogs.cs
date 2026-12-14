using System.Globalization;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>
/// Company-level payroll setup: pay frequency, paid-leave treatment, release rule and the note
/// shown on every run. Scheduled workdays come from each employee's assigned work schedule.
/// </summary>
internal sealed class PayrollSettingsDialog : Form
{
    private const int DialogWidth = 600;

    private readonly ComboBox _frequency = new SelectBox();
    private readonly int _legacyWorkingDaysPerMonth;
    private readonly ComboBox _paidLeave = new SelectBox();
    private readonly TextBox _offset = new();
    private readonly TextBox _note = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _error = new();
    private readonly Func<SavePayrollSettingsDto, Task<string?>> _saveAsync;

    internal PayrollSettingsDialog(
        PayrollSettingsDto settings,
        Func<SavePayrollSettingsDto, Task<string?>> saveAsync)
    {
        _saveAsync = saveAsync;

        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        const int columnWidth = (innerWidth - 16) / 2;
        var bodyTop = DialogChrome.HeaderHeight + 16;

        _frequency.Items.AddRange(["Monthly", "Semi-monthly"]);
        _frequency.SelectedItem = settings.PayFrequency;
        _legacyWorkingDaysPerMonth = settings.WorkingDaysPerMonth;
        _paidLeave.Items.AddRange(["Paid", "Unpaid"]);
        _paidLeave.SelectedIndex = settings.PaidLeaveEnabled ? 0 : 1;
        _offset.Text = settings.PayDateOffsetDays.ToString(CultureInfo.InvariantCulture);
        _note.Text = settings.PolicyNote;

        // The content sits in a scrolling body so a small or heavily scaled screen still shows
        // every field, while the action buttons stay fixed at the bottom of the card.
        const int contentHeight = 274;
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var maxHeight = Math.Max(460, (int)((workingArea.Height - 48) / scale));
        var desiredHeight = bodyTop + contentHeight + 20 + 28 + 12 + DialogChrome.ButtonHeight + pad;
        var height = Math.Min(desiredHeight, maxHeight);

        var bodyWidth = innerWidth - 2;
        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(bodyWidth, contentHeight),
            BackColor = DialogChrome.SurfaceColor,
            AutoScroll = true
        };

        AddField(body, "Pay frequency", _frequency, 0, 0, columnWidth);
        var frequencyHint = PayrollUi.Muted(
            "Monthly salary is split by this frequency. Semi-monthly rates are per run; assigned work schedules determine scheduled days.");
        frequencyHint.Location = new Point(columnWidth + 16, 22);
        frequencyHint.Size = new Size(columnWidth, 42);

        AddField(body, "Approved leave", _paidLeave, 0, 78, columnWidth);
        AddField(body, "Pay date offset (days after period end)", _offset, columnWidth + 16, 78, columnWidth);

        var noteCaption = PayrollUi.Caption("Policy note shown on runs");
        noteCaption.Location = new Point(0, 156);
        noteCaption.Size = new Size(bodyWidth, 20);
        var noteField = new CardField(_note, 96)
        {
            Location = new Point(0, 178),
            Size = new Size(bodyWidth, 96)
        };
        body.Controls.AddRange([frequencyHint, noteCaption, noteField]);

        ClientSize = new Size(DialogWidth, height);

        var buttonTop = height - pad - DialogChrome.ButtonHeight;
        var dividerTop = buttonTop - 12;
        var errorTop = dividerTop - 28;

        // Leave a clear gap under the policy note box so it never touches the divider.
        body.Size = new Size(bodyWidth, Math.Max(150, errorTop - 20 - bodyTop));

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, errorTop);
        _error.Size = new Size(innerWidth, 22);

        var save = new DialogButton("Save settings", primary: true)
        {
            Location = new Point(DialogWidth - pad - 150, buttonTop),
            Size = new Size(150, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        save.Click += async (_, _) => await SaveAsync();

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(save.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };

        var divider = DialogChrome.CreateDivider(DialogWidth, dividerTop);
        divider.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        Controls.AddRange([
            DialogChrome.CreateHeader(
                this,
                "Payroll settings",
                "Company policy, effective-dated rules and pay dates. No legal rates are stored here.",
                DialogWidth),
            body, _error, divider, save, cancel
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AcceptButton = save;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }

    private static void AddField(
        Panel body, string label, Control input, int x, int y, int width)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);
        var field = new CardField(input) { Location = new Point(x, y + 22), Size = new Size(width, 38) };
        body.Controls.AddRange([caption, field]);
    }

    private async Task SaveAsync()
    {
        _error.Text = string.Empty;

        if (!int.TryParse(_offset.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var offset))
        {
            _error.Text = "Enter the pay date offset in whole days.";
            return;
        }

        var failure = await _saveAsync(new SavePayrollSettingsDto(
            _frequency.SelectedItem?.ToString() ?? "Monthly",
            _legacyWorkingDaysPerMonth,
            _paidLeave.SelectedIndex == 0,
            offset,
            _note.Text.Trim()));

        if (failure is null)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        _error.Text = failure;
    }

    private static readonly Pallets Palette = new();
}

/// <summary>
/// The effective-dated rule book: earning, deduction, employer-contribution and non-cash
/// components, each with its versioned rate. New versions never rewrite an approved run.
/// </summary>
internal sealed class PayRulesDialog : Form
{
    private readonly PayrollApiClient _api;
    private readonly DataGridView _grid = PayrollUi.Grid();
    private readonly Label _hint = PayrollUi.Muted(string.Empty);
    private List<PayComponentDto> _components = [];

    internal PayRulesDialog(PayrollApiClient api)
    {
        _api = api;

        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var width = Math.Min(900, Math.Max(1, (int)((workingArea.Width - 48) / scale)));
        var height = Math.Min(780, Math.Max(1, (int)((workingArea.Height - 48) / scale)));

        var pad = DialogChrome.Pad;
        var innerWidth = width - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 14;

        PayrollUi.AddColumn(_grid, nameof(PayComponentDto.Code), "Code", 60, 55);
        PayrollUi.AddColumn(_grid, nameof(PayComponentDto.Name), "Component", 140, 110);
        PayrollUi.AddColumn(_grid, nameof(PayComponentDto.KindLabel), "Kind", 110, 90);
        PayrollUi.AddColumn(_grid, nameof(PayComponentDto.IsStatutory), "Statutory", 70, 65);
        PayrollUi.AddColumn(_grid, nameof(PayComponentDto.CurrentRateText), "Current rule", 140, 110);
        PayrollUi.AddColumn(_grid, nameof(PayComponentDto.LegalReference), "Legal reference", 160, 120, wrap: true);

        Text = "Pay rules";
        ClientSize = new Size(width, height);

        var buttonTop = height - pad - DialogChrome.ButtonHeight;
        var dividerTop = buttonTop - 12;
        var errorTop = dividerTop - 28;
        var hintTop = errorTop - 50;

        _grid.Location = new Point(pad, bodyTop);
        _grid.Size = new Size(innerWidth, Math.Max(160, hintTop - 10 - bodyTop));
        _grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        _hint.Location = new Point(pad, hintTop);
        _hint.Size = new Size(innerWidth, 44);
        _hint.Text =
            "Statutory values are entered from current official guidance (BIR, SSS, PhilHealth, " +
            "Pag-IBIG, DOLE). Each version is effective-dated, and a payroll run keeps the version it used.";

        var error = PayrollUi.Muted(string.Empty);
        error.ForeColor = Color.FromArgb(185, 28, 28);
        error.Location = new Point(pad, errorTop);
        error.Size = new Size(innerWidth, 22);
        error.Name = "ErrorLabel";

        var addComponent = new DialogButton("New component", primary: true)
        {
            Location = new Point(width - pad - 300, buttonTop),
            Size = new Size(140, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        addComponent.Click += async (_, _) => await EditComponentAsync(null);

        var addRate = new DialogButton("New rule version", primary: false)
        {
            Location = new Point(width - pad - 152, buttonTop),
            Size = new Size(152, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        addRate.Click += async (_, _) => await AddRateAsync();

        var close = new DialogButton("Close", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(pad, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left
        };

        var divider = DialogChrome.CreateDivider(width, dividerTop);
        divider.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        Controls.AddRange([
            DialogChrome.CreateHeader(
                this,
                "Pay rules and effective dates",
                "Earnings, deductions, employer contributions and non-cash benefits.",
                width),
            _grid, _hint, error, divider, addComponent, addRate, close
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        CancelButton = close;

        ResumeLayout(false);
        PerformLayout();

        Shown += async (_, _) => await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        try
        {
            _components = await _api.GetPayComponentsAsync();
            _grid.DataSource = null;
            _grid.DataSource = _components;
            SetError(null);
        }
        catch (Exception exception)
        {
            SetError("Pay rules could not be loaded. Check the connection, then retry.");
            PayrollUi.ShowIssues(this, "Pay rules could not be loaded", exception.Message);
        }
    }

    private void SetError(string? text)
    {
        if (Controls.Find("ErrorLabel", searchAllChildren: true).FirstOrDefault() is Label label)
            label.Text = text ?? string.Empty;
    }

    private async Task EditComponentAsync(PayComponentDto? existing)
    {
        using var dialog = new PayComponentEditorDialog(existing);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is not { } result)
            return;

        try
        {
            await _api.AddPayComponentAsync(result.Component, result.Rate);
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            SetError("The new component was not saved.");
            PayrollUi.ShowIssues(this, "The new component was not saved", exception.Message);
        }
    }

    private async Task AddRateAsync()
    {
        if (_grid.CurrentRow?.DataBoundItem is not PayComponentDto component)
        {
            SetError("Select a component first.");
            return;
        }

        using var dialog = new PayRateDialog(component);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is not { } rate)
            return;

        try
        {
            await _api.AddPayComponentRateAsync(component.Id, rate);
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            SetError($"The new rule version for {component.Name} was not saved.");
            PayrollUi.ShowIssues(
                this, $"The new rule version for {component.Name} was not saved", exception.Message);
        }
    }
}

/// <summary>Adds a component and its first rule version.</summary>
internal sealed class PayComponentEditorDialog : Form
{
    private const int PreferredDialogWidth = 620;

    private readonly TextBox _code = new();
    private readonly TextBox _name = new();
    private readonly ComboBox _kind = new SelectBox();
    private readonly ComboBox _statutory = new SelectBox();
    private readonly TextBox _legal = new();
    private readonly ComboBox _calculation = new SelectBox();
    private readonly TextBox _rate = new();
    private readonly DateField _effective = new();
    private readonly TextBox _ruleVersion = new();
    private readonly TextBox _basis = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _error = new();
    private Label? _rateCaption;

    internal CreatePayComponentDto? Result { get; private set; }

    internal PayComponentEditorDialog(PayComponentDto? existing)
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int columnGap = 16;
        const int scrollBarAllowance = 24;
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var maxWidth = Math.Max(360, (int)((workingArea.Width - 48) / scale));
        var dialogWidth = Math.Min(PreferredDialogWidth, maxWidth);
        var innerWidth = dialogWidth - pad * 2;
        var contentWidth = Math.Max(1, innerWidth - scrollBarAllowance);
        var useTwoColumns = contentWidth >= 520;
        var columnWidth = useTwoColumns ? (contentWidth - columnGap) / 2 : contentWidth;
        var bodyTop = DialogChrome.HeaderHeight + 14;

        _kind.Items.AddRange(["Earning", "Deduction", "EmployerContribution", "NonCash"]);
        _kind.SelectedItem = "Deduction";
        _statutory.Items.AddRange(["No", "Yes"]);
        _statutory.SelectedIndex = 0;
        _calculation.Items.AddRange(
            ["PercentOfGross", "PercentOfBasic", "FixedAmount", "PerOvertimeHour"]);
        _calculation.SelectedItem = "PercentOfGross";
        _effective.Value = DateTime.Today;
        _rate.Text = "0";
        _ruleVersion.Text = $"v {DateTime.Today:yyyy-MM-dd}";

        if (existing is not null)
        {
            _code.Text = existing.Code;
            _name.Text = existing.Name;
            _kind.SelectedItem = existing.Kind;
            _statutory.SelectedIndex = existing.IsStatutory ? 1 : 0;
            _legal.Text = existing.LegalReference;
            _code.ReadOnly = true;
            _name.ReadOnly = true;
        }

        // The fields live in a vertical scrolling body, so the card fits the screen and every
        // field remains reachable while its action buttons stay fixed at the bottom.
        var legalTop = useTwoColumns ? 156 : 312;
        var calculationTop = useTwoColumns ? 234 : 390;
        var effectiveTop = useTwoColumns ? 312 : 546;
        var basisTop = useTwoColumns ? 390 : 702;
        var contentHeight = basisTop + 112;
        var maxHeight = Math.Max(1, (int)((workingArea.Height - 48) / scale));
        var desiredHeight = bodyTop + contentHeight + 20 + 28 + 12 + DialogChrome.ButtonHeight + pad;
        var height = Math.Min(desiredHeight, maxHeight);

        var bodyWidth = innerWidth;
        var body = new Panel
        {
            Location = new Point(pad, bodyTop),
            Size = new Size(bodyWidth, contentHeight),
            BackColor = DialogChrome.SurfaceColor,
            AutoScroll = true
        };

        var nameX = useTwoColumns ? columnWidth + columnGap : 0;
        AddField(body, "Code", _code, 0, 0, columnWidth);
        AddField(body, "Name", _name, nameX, useTwoColumns ? 0 : 78, columnWidth);
        AddField(body, "Kind", _kind, 0, useTwoColumns ? 78 : 156, columnWidth);
        AddField(body, "Statutory", _statutory, nameX, useTwoColumns ? 78 : 234, columnWidth);
        AddField(body, "Legal / policy reference", _legal, 0, legalTop, contentWidth);
        AddField(body, "Calculation", _calculation, 0, calculationTop, columnWidth);
        _rateCaption = AddField(
            body,
            "Rate (percent or amount)",
            _rate,
            nameX,
            calculationTop,
            columnWidth);
        AddField(body, "Effective from", _effective, 0, effectiveTop, columnWidth);
        AddField(body, "Rule version", _ruleVersion, nameX, effectiveTop, columnWidth);

        var basisCaption = PayrollUi.Caption("Basis note (brackets, scope, source)");
        basisCaption.Location = new Point(0, basisTop);
        basisCaption.Size = new Size(contentWidth, 20);
        var basisField = new CardField(_basis, 90)
        {
            Location = new Point(0, basisTop + 22),
            Size = new Size(contentWidth, 90)
        };
        body.Controls.AddRange([basisCaption, basisField]);

        _calculation.SelectedIndexChanged += (_, _) => UpdateRateCaption();
        UpdateRateCaption();

        ClientSize = new Size(dialogWidth, height);

        var buttonTop = height - pad - DialogChrome.ButtonHeight;
        var dividerTop = buttonTop - 12;
        var errorTop = dividerTop - 28;

        body.Size = new Size(bodyWidth, Math.Max(1, errorTop - 20 - bodyTop));
        body.AutoScrollMinSize = new Size(0, contentHeight);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, errorTop);
        _error.Size = new Size(innerWidth, 22);

        var save = new DialogButton("Save rule", primary: true)
        {
            Location = new Point(dialogWidth - pad - 140, buttonTop),
            Size = new Size(140, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        save.Click += (_, _) => Save();

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(save.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };

        var divider = DialogChrome.CreateDivider(dialogWidth, dividerTop);
        divider.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        Text = existing is null ? "New pay component" : $"New rule for {existing.Name}";
        Controls.AddRange([
            DialogChrome.CreateHeader(
                this,
                existing is null ? "New pay component" : "New rule version",
                "The version applies from its effective date; earlier runs keep the version they used.",
                dialogWidth),
            body, _error, divider, save, cancel
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AcceptButton = save;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }

    private static Label AddField(
        Panel body, string label, Control input, int x, int y, int width)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);
        var field = new CardField(input) { Location = new Point(x, y + 22), Size = new Size(width, 38) };
        body.Controls.AddRange([caption, field]);
        return caption;
    }

    private void UpdateRateCaption()
    {
        if (_rateCaption is null)
            return;

        var type = _calculation.SelectedItem?.ToString();
        _rateCaption.Text = type is "FixedAmount" or "PerOvertimeHour"
            ? $"Rate (amount in {TenantCurrencyFormatter.CurrencyCode})"
            : "Rate (percent)";
    }

    private void Save()
    {
        _error.Text = string.Empty;

        if (!decimal.TryParse(_rate.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate))
        {
            _error.Text = "Enter the rate as a number.";
            return;
        }

        if (_effective.Value is not DateTime effective)
        {
            _error.Text = "Choose the effective date.";
            return;
        }

        Result = new CreatePayComponentDto(
            new SavePayComponentDto(
                _code.Text.Trim(),
                _name.Text.Trim(),
                _kind.SelectedItem?.ToString(),
                _statutory.SelectedIndex == 1,
                _legal.Text.Trim(),
                string.Empty),
            new AddPayComponentRateDto(
                effective,
                _calculation.SelectedItem?.ToString(),
                rate,
                _basis.Text.Trim(),
                _ruleVersion.Text.Trim()));

        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>Adds a new effective-dated version to an existing component.</summary>
internal sealed class PayRateDialog : Form
{
    private const int DialogWidth = 560;

    private readonly ComboBox _calculation = new SelectBox();
    private readonly TextBox _rate = new();
    private readonly DateField _effective = new();
    private readonly TextBox _version = new();
    private readonly TextBox _basis = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _error = new();
    private Label? _rateCaption;

    internal AddPayComponentRateDto? Result { get; private set; }

    internal PayRateDialog(PayComponentDto component)
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        const int innerWidth = DialogWidth - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 14;

        _calculation.Items.AddRange(
            ["PercentOfGross", "PercentOfBasic", "FixedAmount", "PerOvertimeHour"]);
        _calculation.SelectedItem = component.CurrentRate?.CalculationType ?? "PercentOfGross";
        _rate.Text = (component.CurrentRate?.Rate ?? 0).ToString("0.####", CultureInfo.InvariantCulture);
        _effective.Value = DateTime.Today;
        _version.Text = $"v {DateTime.Today:yyyy-MM-dd}";

        AddField("Calculation", _calculation, pad, bodyTop, 240);
        _rateCaption = AddField("Rate (percent or amount)", _rate, pad + 256, bodyTop, 240);
        AddField("Effective from", _effective, pad, bodyTop + 78, 240);
        AddField("Rule version", _version, pad + 256, bodyTop + 78, 240);

        _calculation.SelectedIndexChanged += (_, _) => UpdateRateCaption();
        UpdateRateCaption();

        var basisCaption = PayrollUi.Caption("Basis note (brackets, scope, source)");
        basisCaption.Location = new Point(pad, bodyTop + 156);
        basisCaption.Size = new Size(innerWidth, 20);
        var basisField = new CardField(_basis, 88)
        {
            Location = new Point(pad, bodyTop + 178),
            Size = new Size(innerWidth, 88)
        };

        var buttonTop = bodyTop + 178 + 88 + 26;
        ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Location = new Point(pad, buttonTop - 22);
        _error.Size = new Size(innerWidth, 18);

        var save = new DialogButton("Save version", primary: true)
        {
            Location = new Point(DialogWidth - pad - 150, buttonTop),
            Size = new Size(150, DialogChrome.ButtonHeight)
        };
        save.Click += (_, _) => Save();

        var cancel = new DialogButton("Cancel", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(save.Left - 12 - 110, buttonTop),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Text = $"New rule version · {component.Name}";
        Controls.AddRange([
            DialogChrome.CreateHeader(
                this,
                $"New rule version · {component.Name}",
                "This closes the previous version the day before the new effective date.",
                DialogWidth),
            basisCaption, basisField, _error, save, cancel,
            DialogChrome.CreateDivider(DialogWidth, buttonTop - 28)
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AcceptButton = save;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();
    }

    private Label AddField(string label, Control input, int x, int y, int width)
    {
        var caption = PayrollUi.Caption(label);
        caption.Location = new Point(x, y);
        caption.Size = new Size(width, 20);
        var field = new CardField(input) { Location = new Point(x, y + 22), Size = new Size(width, 38) };
        Controls.AddRange([caption, field]);
        return caption;
    }

    private void UpdateRateCaption()
    {
        if (_rateCaption is null)
            return;

        var type = _calculation.SelectedItem?.ToString();
        _rateCaption.Text = type is "FixedAmount" or "PerOvertimeHour"
            ? $"Rate (amount in {TenantCurrencyFormatter.CurrencyCode})"
            : "Rate (percent)";
    }

    private void Save()
    {
        _error.Text = string.Empty;

        if (!decimal.TryParse(_rate.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate))
        {
            _error.Text = "Enter the rate as a number.";
            return;
        }

        if (_effective.Value is not DateTime effective)
        {
            _error.Text = "Choose the effective date.";
            return;
        }

        Result = new AddPayComponentRateDto(
            effective,
            _calculation.SelectedItem?.ToString(),
            rate,
            _basis.Text.Trim(),
            _version.Text.Trim());

        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>HR decides pending corrections for one attendance entry.</summary>
internal sealed class AttendanceCorrectionsDialog : Form
{
    private readonly DataGridView _grid = PayrollUi.Grid();
    private readonly AttendanceDetailDto _detail;
    private readonly Func<Guid, bool, string?, Task<string?>> _decideAsync;
    private readonly Label _error = new();

    internal AttendanceCorrectionsDialog(
        AttendanceDetailDto detail,
        Func<Guid, bool, string?, Task<string?>> decideAsync)
    {
        _detail = detail;
        _decideAsync = decideAsync;

        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int width = 720;
        const int pad = DialogChrome.Pad;
        var innerWidth = width - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 14;

        PayrollUi.AddColumn(_grid, nameof(AttendanceCorrectionDto.WorkDate), "Work date", 80, 75, "d");
        PayrollUi.AddColumn(_grid, nameof(AttendanceCorrectionDto.AttendanceType), "Type", 70, 60);
        PayrollUi.AddColumn(_grid, nameof(AttendanceCorrectionDto.AboutText), "Replacement values", 160, 120, wrap: true);
        PayrollUi.AddColumn(_grid, nameof(AttendanceCorrectionDto.Reason), "Reason", 160, 120, wrap: true);
        PayrollUi.AddColumn(_grid, nameof(AttendanceCorrectionDto.Status), "Status", 80, 70);
        PayrollUi.AddColumn(_grid, nameof(AttendanceCorrectionDto.RequestedBy), "Requested by", 100, 80);

        _grid.DataSource = detail.Corrections;
        _grid.Location = new Point(pad, bodyTop);
        _grid.Size = new Size(innerWidth, 280);

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.Location = new Point(pad, bodyTop + 290);
        _error.Size = new Size(innerWidth, 34);

        var apply = new DialogButton("Apply correction", primary: true)
        {
            Location = new Point(width - pad - 310, bodyTop + 332),
            Size = new Size(150, DialogChrome.ButtonHeight)
        };
        apply.Click += async (_, _) => await DecideAsync(true);

        var reject = new DialogButton("Reject", primary: false)
        {
            Location = new Point(width - pad - 152, bodyTop + 332),
            Size = new Size(152, DialogChrome.ButtonHeight)
        };
        reject.Click += async (_, _) => await DecideAsync(false);

        var close = new DialogButton("Close", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Location = new Point(pad, bodyTop + 332),
            Size = new Size(110, DialogChrome.ButtonHeight)
        };

        Text = "Attendance corrections";
        ClientSize = new Size(width, bodyTop + 332 + DialogChrome.ButtonHeight + pad);

        Controls.AddRange([
            DialogChrome.CreateHeader(
                this,
                "Attendance corrections",
                "Locked attendance is never edited directly; an applied correction is what payroll reads.",
                width),
            _grid, _error, apply, reject, close,
            DialogChrome.CreateDivider(width, bodyTop + 326)
        ]);

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        CancelButton = close;

        ResumeLayout(false);
        PerformLayout();
    }

    private async Task DecideAsync(bool approve)
    {
        if (_grid.CurrentRow?.DataBoundItem is not AttendanceCorrectionDto correction)
        {
            _error.Text = "Choose a correction request first.";
            return;
        }

        if (correction.Status != "Pending")
        {
            _error.Text = "That correction has already been decided.";
            return;
        }

        string? note = null;
        if (!approve)
        {
            using var reason = new ReasonDialog(
                "Reject correction",
                "Tell the recorder why the proposed values were not applied.",
                "Reject");
            if (reason.ShowDialog(this) != DialogResult.OK)
                return;
            note = reason.Reason;
        }

        var failure = await _decideAsync(correction.Id, approve, note);
        if (failure is not null)
        {
            _error.Text = failure;
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private static readonly Pallets Palette = new();
}
