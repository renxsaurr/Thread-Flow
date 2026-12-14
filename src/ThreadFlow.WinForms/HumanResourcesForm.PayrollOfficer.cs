using System.Globalization;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>
/// The Payroll Officer workspace pages. The Payroll Officer works company-wide across branches
/// and owns pay setup and effective-dated pay history. HR has no access to this area.
/// </summary>
public sealed partial class HumanResourcesForm
{
    private readonly DataGridView _payEmployeesGrid = new();
    private readonly Label _payEmployeesHint = new();
    private readonly RoundedButton _payEmployeesRefresh = MakeSecondaryButton("Refresh");
    private readonly RoundedButton _payDetails = MakePrimaryButton("Pay details");

    private void BuildPayEmployeesPage()
    {
        PreparePage(_payEmployeesPage);

        StyleGrid(_payEmployeesGrid);
        var fit = DataGridViewAutoSizeColumnMode.AllCells;
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.EmployeeNumber), "Employee no.", fit, 110, 90);
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.EmployeeName), "Employee", DataGridViewAutoSizeColumnMode.Fill, 190, 150);
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.JobTitle), "Job title", DataGridViewAutoSizeColumnMode.Fill, 160, 120);
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.Department), "Department", fit, 130, 100);
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.BranchName), "Branch", fit, 120, 90);
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.Status), "Status", fit, 90, 80);
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.PayBasisLabel), "Rate basis", fit, 150, 120);
        AddGridColumn(_payEmployeesGrid, nameof(PayrollEmployeeDto.PayRate), "Rate amount", fit, 120, 100, "C2", alignRight: true);

        _payEmployeesGrid.SelectionChanged += (_, _) => UpdatePayEmployeeActions();
        _payEmployeesGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await ShowPayEmployeeAsync();
        };

        _payEmployeesRefresh.Size = new Size(100, ButtonHeight);
        _payDetails.Size = new Size(120, ButtonHeight);

        _payEmployeesRefresh.Click += async (_, _) => await RefreshPayEmployeesAsync();
        _payDetails.Click += async (_, _) => await ShowPayEmployeeAsync();

        _payEmployeesHint.Text = "Loading employees…";

        AddPage(
            _payEmployeesPage,
            MakeGridCard(_payEmployeesGrid),
            MakeFooter(_payEmployeesHint, _payEmployeesRefresh, _payDetails));
    }

    private async Task RefreshPayEmployeesAsync()
    {
        try
        {
            var employees = await _payrollApi.GetPayEmployeesAsync();
            _payEmployeesGrid.DataSource = null;
            _payEmployeesGrid.DataSource = employees;

            var withoutRate = employees.Count(employee => employee.PayRate is null);
            _payEmployeesHint.Text = employees.Count == 0
                ? "No employee records yet. HR adds employees in its own workspace."
                : $"{employees.Count} employee(s) · {withoutRate} without a rate · Monthly is per month; semi-monthly is per run";
        }
        catch (Exception exception)
        {
            SetHint(_payEmployeesHint, exception.Message, isError: true);
            _payEmployeesGrid.DataSource = null;
        }

        UpdatePayEmployeeActions();
    }

    private async Task ShowPayEmployeeAsync()
    {
        if (SelectedPayEmployee() is not { } employee)
            return;

        try
        {
            var history = await _payrollApi.GetCompensationHistoryAsync(employee.Id);
            using var dialog = new PayCompensationDialog(
                employee,
                history,
                async command =>
                {
                    try
                    {
                        await _payrollApi.AddCompensationHistoryAsync(employee.Id, command);
                        return null;
                    }
                    catch (Exception exception)
                    {
                        return exception.Message;
                    }
                });

            if (dialog.ShowDialog(this) == DialogResult.OK)
                await RefreshPayEmployeesAsync();
        }
        catch (Exception exception)
        {
            SetHint(_payEmployeesHint, exception.Message, isError: true);
        }
    }

    private PayrollEmployeeDto? SelectedPayEmployee() =>
        _payEmployeesGrid.CurrentRow?.DataBoundItem as PayrollEmployeeDto;

    private void UpdatePayEmployeeActions() => _payDetails.Enabled = SelectedPayEmployee() is not null;

/// <summary>
/// One employee's pay basis, current rate and effective-dated versions. A new version is added
/// instead of overwriting history, so past payroll periods keep the rate they were paid at.
/// </summary>
private sealed class PayCompensationDialog : Form
{
    private const int DialogWidth = 760;
    private const int DialogHeight = 640;

    private static readonly Pallets Palette = new();
    private static readonly PayBasisChoice[] BasisOptions =
    [
        new("Monthly", "Monthly salary"),
        new("Semi-monthly", "Semi-monthly per run"),
        new("Daily", "Daily rate"),
        new("Hourly", "Hourly rate")
    ];

    private sealed record PayBasisChoice(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly DateField _effectiveFrom = new();
    private readonly ComboBox _payBasis = new SelectBox();
    private readonly TextBox _payRate = new();
    private readonly TextBox _note = new();
    private readonly Label _error = new();
    private readonly DataGridView _history = PayrollUi.Grid();
    private readonly DialogButton _save;
    private readonly Func<AddCompensationHistoryDto, Task<string?>> _addAsync;

    public PayCompensationDialog(
        PayrollEmployeeDto employee,
        IReadOnlyList<CompensationHistoryDto> history,
        Func<AddCompensationHistoryDto, Task<string?>> addAsync)
    {
        _addAsync = addAsync;

        ThreadFlowTheme.Apply(this);
        DoubleBuffered = true;
        DialogChrome.Prepare(this);
        SuspendLayout();

        const int pad = DialogChrome.Pad;
        var innerWidth = DialogWidth - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 16;

        var summary = new Label
        {
            Text = $"Current: {PayrollLabels.PayBasis(employee.PayBasis)} · " +
                (employee.PayRate is decimal rate
                    ? TenantCurrencyFormatter.Format(rate)
                    : "no pay rate on record"),
            Font = DialogChrome.SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(pad, bodyTop),
            Size = new Size(innerWidth, 20)
        };

        const int columnGap = 16;
        var columnWidth = (innerWidth - columnGap * 2) / 3;
        var fieldsTop = bodyTop + 32;

        _payBasis.Items.AddRange(BasisOptions.Cast<object>().ToArray());
        _payBasis.SelectedItem = BasisOptions.FirstOrDefault(option =>
            string.Equals(option.Value, employee.PayBasis, StringComparison.OrdinalIgnoreCase)) ?? BasisOptions[0];
        _payRate.Text = employee.PayRate?.ToString("0.00", CultureInfo.CurrentCulture) ?? string.Empty;
        _effectiveFrom.Value = DateTime.Today;

        var dateLabel = FieldLabel("Effective from", new Point(pad, fieldsTop));
        var dateFrame = new FieldFrame(_effectiveFrom)
        {
            Location = new Point(pad, fieldsTop + 22),
            Size = new Size(columnWidth, DialogChrome.ButtonHeight)
        };
        var basisLabel = FieldLabel("Rate basis", new Point(pad + columnWidth + columnGap, fieldsTop));
        var basisFrame = new FieldFrame(_payBasis)
        {
            Location = new Point(pad + columnWidth + columnGap, fieldsTop + 22),
            Size = new Size(columnWidth, DialogChrome.ButtonHeight)
        };
        var rateLabel = FieldLabel(
            $"Rate amount ({TenantCurrencyFormatter.Symbol})",
            new Point(pad + (columnWidth + columnGap) * 2, fieldsTop));
        var rateFrame = new FieldFrame(_payRate)
        {
            Location = new Point(pad + (columnWidth + columnGap) * 2, fieldsTop + 22),
            Size = new Size(columnWidth, DialogChrome.ButtonHeight)
        };

        var noteLabel = FieldLabel("Note (optional)", new Point(pad, fieldsTop + 76));
        var noteFrame = new FieldFrame(_note)
        {
            Location = new Point(pad, fieldsTop + 98),
            Size = new Size(innerWidth, DialogChrome.ButtonHeight)
        };

        var effectiveHint = PayrollUi.Muted(
            "Pay runs use the version effective on each work date; past periods need an earlier effective date.");
        effectiveHint.Location = new Point(pad, fieldsTop + 138);
        effectiveHint.Size = new Size(innerWidth, 18);

        var historyCaption = PayrollUi.Caption("EFFECTIVE-DATED PAY HISTORY");
        historyCaption.Location = new Point(pad, fieldsTop + 156);

        PayrollUi.AddColumn(_history, nameof(CompensationHistoryDto.EffectiveFrom), "From", 95, 80, "d");
        PayrollUi.AddColumn(_history, nameof(CompensationHistoryDto.EffectiveTo), "To", 95, 80, "d");
        PayrollUi.AddColumn(_history, nameof(CompensationHistoryDto.PayBasisLabel), "Rate basis", 140, 110);
        PayrollUi.AddColumn(_history, nameof(CompensationHistoryDto.PayRate), "Rate amount", 110, 90, "C2", alignRight: true);
        PayrollUi.AddColumn(_history, nameof(CompensationHistoryDto.Note), "Note", 220, 150, wrap: true);
        PayrollUi.AddColumn(_history, nameof(CompensationHistoryDto.CreatedBy), "Recorded by", 130, 100);

        _history.DataSource = history;
        _history.Location = new Point(pad, fieldsTop + 180);
        _history.Size = new Size(innerWidth, 210);
        _history.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.BackColor = Color.Transparent;
        _error.AutoSize = false;
        _error.TextAlign = ContentAlignment.TopLeft;
        _error.Location = new Point(pad, fieldsTop + 400);
        _error.Size = new Size(innerWidth, 22);

        var dividerTop = fieldsTop + 426;
        var buttonTop = dividerTop + 16;

        Text = "Pay details";
        ClientSize = new Size(DialogWidth, DialogHeight);

        var header = DialogChrome.CreateHeader(
            this,
            "Pay details",
            $"{employee.EmployeeNumber} · {employee.EmployeeName} · {employee.JobTitle}",
            DialogWidth);

        _save = new DialogButton("Record pay version", primary: true)
        {
            Size = new Size(170, DialogChrome.ButtonHeight),
            Location = new Point(DialogWidth - pad - 170, buttonTop)
        };
        _save.Click += async (_, _) => await SubmitAsync();

        var cancel = new DialogButton("Close", primary: false)
        {
            Size = new Size(96, DialogChrome.ButtonHeight),
            Location = new Point(_save.Left - 12 - 96, buttonTop),
            DialogResult = DialogResult.Cancel
        };

        var divider = DialogChrome.CreateDivider(DialogWidth, dividerTop);

        Controls.AddRange(
        [
            header, summary, dateLabel, dateFrame, basisLabel, basisFrame, rateLabel, rateFrame,
            noteLabel, noteFrame, effectiveHint, historyCaption, _history, _error, divider, _save, cancel
        ]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        ResumeLayout(false);
        PerformLayout();

        AcceptButton = _save;
        CancelButton = cancel;
    }

    private static Label FieldLabel(string text, Point location) => new()
    {
        Text = text,
        Font = new Font("Segoe UI Semibold", 9F),
        ForeColor = DialogChrome.TitleColor,
        BackColor = Color.Transparent,
        AutoSize = true,
        Location = location
    };

    private async Task SubmitAsync()
    {
        _error.Text = string.Empty;

        var text = _payRate.Text.Trim();
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var payRate) || payRate <= 0m)
        {
            _error.Text = "Enter a positive pay rate before recording this version.";
            return;
        }

        _save.Enabled = false;
        try
        {
            var message = await _addAsync(new AddCompensationHistoryDto(
                _effectiveFrom.Value,
                (_payBasis.SelectedItem as PayBasisChoice)?.Value ?? "Monthly",
                payRate,
                _note.Text.Trim()));

            if (message is null)
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            _error.Text = message;
        }
        finally
        {
            if (!IsDisposed)
                _save.Enabled = true;
        }
    }

}
}
