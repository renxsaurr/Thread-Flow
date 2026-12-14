using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// HR records daily attendance. The Payroll Officer has a separate workspace for pay setup and
/// payroll processing; the Tenant Owner sees read-only reports.
/// </summary>
public sealed partial class HumanResourcesForm
{
    private readonly PayrollApiClient _payrollApi = new();
    private AttendanceRosterView? _attendanceRosterView;

    // Payroll.
    private readonly DataGridView _payrollGrid = new();
    private readonly ComboBox _payrollStatus = new SelectBox();
    private readonly Label _payrollStatusLabel = new();
    private readonly Panel _payrollStatusFrame;
    private readonly Label _payrollHint = new();
    private readonly RoundedButton _newRun = MakePrimaryButton("New run");
    private readonly RoundedButton _openRun = MakeSecondaryButton("Open");
    private readonly RoundedButton _calculateRun = MakeSecondaryButton("Calculate");
    private readonly RoundedButton _submitRun = MakeSecondaryButton("Finalize run");
    private readonly RoundedButton _paymentRun = MakeSecondaryButton("Payment");
    private readonly RoundedButton _closeRun = MakeSecondaryButton("Close");
    private readonly RoundedButton _payrollSetup = MakeSecondaryButton("Setup");
    private readonly RoundedButton _payRules = MakeSecondaryButton("Rules");
    private PayrollContextDto? _payrollContext;

    private void BuildAttendancePage()
    {
        PreparePage(_attendancePage);
        _attendanceRosterView = new AttendanceRosterView(MakeSecondaryButton, MakePrimaryButton)
        {
            Dock = DockStyle.Fill
        };
        _attendancePage.Controls.Add(_attendanceRosterView);
    }

    private async Task RefreshAttendanceAsync()
    {
        if (_attendanceRosterView is not null)
            await _attendanceRosterView.LoadAsync();
    }

    // ---- Payroll ----------------------------------------------------------------------------

    private void BuildPayrollPage()
    {
        PreparePage(_payrollPage);

        _payrollStatus.Items.Add("All statuses");
        _payrollStatus.Items.AddRange(["Draft", "ForApproval", "Returned", "Approved", "Finalized", "Paid", "Closed"]);
        _payrollStatus.SelectedIndex = 0;

        var filters = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = Palette.BackgroundSecondary.Color
        };
        filters.Controls.AddRange(MakeField(
            _payrollStatusLabel, "Status", _payrollStatusFrame, new Point(0, 0), 190));

        _payrollStatus.SelectedIndexChanged += async (_, _) => await RefreshPayrollAsync();

        StyleGrid(_payrollGrid);
        ConfigurePayrollGrid();
        _payrollGrid.SelectionChanged += (_, _) => UpdatePayrollActions();
        _payrollGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await OpenSelectedRunAsync();
        };

        _newRun.Size = new Size(104, ButtonHeight);
        _openRun.Size = new Size(78, ButtonHeight);
        _calculateRun.Size = new Size(96, ButtonHeight);
        _submitRun.Size = new Size(108, ButtonHeight);
        _paymentRun.Size = new Size(96, ButtonHeight);
        _closeRun.Size = new Size(78, ButtonHeight);
        _payrollSetup.Size = new Size(84, ButtonHeight);
        _payRules.Size = new Size(78, ButtonHeight);

        _newRun.Click += async (_, _) => await CreateRunAsync();
        _openRun.Click += async (_, _) => await OpenSelectedRunAsync();
        _calculateRun.Click += async (_, _) => await CalculateSelectedRunAsync();
        _submitRun.Click += async (_, _) => await FinalizeSelectedRunAsync();
        _paymentRun.Click += async (_, _) => await RecordPaymentAsync();
        _closeRun.Click += async (_, _) => await CloseSelectedRunAsync();
        _payrollSetup.Click += async (_, _) => await ShowPayrollSettingsAsync();
        _payRules.Click += (_, _) =>
        {
            using var dialog = new PayRulesDialog(_payrollApi);
            dialog.ShowDialog(this);
        };

        _payrollHint.Text = "Loading payroll runs…";

        AddPage(
            _payrollPage,
            MakeGridCard(_payrollGrid),
            MakeFooter(
                _payrollHint,
                _newRun,
                _openRun,
                _calculateRun,
                _submitRun,
                _paymentRun,
                _closeRun,
                _payrollSetup,
                _payRules));

        _payrollPage.Controls.Add(filters);
    }

    private void ConfigurePayrollGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.Number), "Run", fit, 110, 100);
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.PeriodStart), "Period start", fit, 100, 90, "d");
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.PeriodEnd), "Period end", fit, 100, 90, "d");
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.PayDate), "Pay date", fit, 95, 85, "d");
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.EmployeeCount), "Employees", fit, 90, 80, "N0", alignRight: true);
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.GrossTotal), "Gross", fill, 110, 90, "C2", alignRight: true);
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.DeductionTotal), "Deductions", fill, 105, 90, "C2", alignRight: true);
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.NetTotal), "Net", fill, 110, 90, "C2", alignRight: true);
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.Status), StatusColumn, fit, 100, 90);
    }

    private async Task RefreshPayrollAsync()
    {
        try
        {
            _payrollContext ??= await _payrollApi.GetPayrollContextAsync();

            var runs = await _payrollApi.GetPayrollRunsAsync(_payrollStatus.SelectedItem?.ToString());
            _payrollGrid.DataSource = null;
            _payrollGrid.DataSource = runs;

            var finalized = runs.Count(run => run.Status is "Finalized" or "Approved");
            _payrollHint.Text = runs.Count == 0
                ? "No payroll runs yet. Create one for a pay period."
                : $"{runs.Count} run(s) · {finalized} finalized · " +
                  $"gross {TenantCurrencyFormatter.Format(runs.Sum(run => run.GrossTotal))}";

            if (_payrollGrid.Columns[nameof(PayrollRunRowDto.BranchName)] is null && _payrollContext.BranchEnabled)
            {
                AddGridColumn(
                    _payrollGrid,
                    nameof(PayrollRunRowDto.BranchName),
                    "Scope",
                    DataGridViewAutoSizeColumnMode.Fill,
                    110,
                    90);
            }
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, exception.Message, isError: true);
            _payrollGrid.DataSource = null;
        }

        UpdatePayrollActions();
    }

    private async Task CreateRunAsync()
    {
        try
        {
            _payrollContext ??= await _payrollApi.GetPayrollContextAsync();
            var closedRuns = (await _payrollApi.GetPayrollRunsAsync("Closed"))
                .Where(run => run.Status == "Closed")
                .ToList();

            using var dialog = new PayrollRunDialog(
                _payrollContext.BranchEnabled, _payrollContext.Branches, closedRuns);
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is not { } request)
                return;

            var detail = await _payrollApi.CreatePayrollRunAsync(request);
            await RefreshPayrollAsync();
            using var details = new PayrollRunDetailsDialog(detail);
            details.ShowDialog(this);
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, "The payroll run was not created. See the message.", isError: true);
            PayrollUi.ShowIssues(this, "The payroll run was not created", exception.Message);
        }
    }

    private async Task OpenSelectedRunAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        try
        {
            // Draft runs store a calculation snapshot. Refresh that snapshot before showing it so
            // attendance or pay changes made since the last calculation are reflected here.
            var detail = run.Status is "Draft" or "Returned"
                ? await _payrollApi.CalculatePayrollRunAsync(run.Id)
                : await _payrollApi.GetPayrollRunAsync(run.Id);
            if (run.Status is "Draft" or "Returned")
                await RefreshPayrollAsync();

            using var dialog = new PayrollRunDetailsDialog(detail);
            dialog.ShowDialog(this);
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, exception.Message, isError: true);
        }
    }

    private async Task CalculateSelectedRunAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        try
        {
            await _payrollApi.CalculatePayrollRunAsync(run.Id);
            await RefreshPayrollAsync();
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, $"Run {run.Number} was not calculated. See the message.", isError: true);
            PayrollUi.ShowIssues(this, $"Run {run.Number} was not calculated", exception.Message);
        }
    }

    private async Task FinalizeSelectedRunAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        // Recalculate editable runs so attendance and pay changes since the last snapshot are
        // included before validating the finalization request.
        try
        {
            var detail = await _payrollApi.CalculatePayrollRunAsync(run.Id);
            await RefreshPayrollAsync();
            var blocking = detail.Employees.Where(employee => employee.IsError).ToList();
            if (blocking.Count > 0)
            {
                SetHint(
                    _payrollHint,
                    $"Run {run.Number} has {blocking.Count} employee(s) with errors. Fix the items shown, then try finalizing again.",
                    isError: true);
                PayrollUi.ShowIssues(
                    this,
                    $"Run {run.Number} cannot be finalized yet",
                    PayrollUi.BlockingIssuesMessage(run, blocking));
                return;
            }
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, exception.Message, isError: true);
            return;
        }

        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Finalize payroll run",
            $"Finalize {run.Number}? This locks the calculated totals and allows payment to be recorded.",
            "Finalize"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        try
        {
            await _payrollApi.FinalizePayrollRunAsync(run.Id);
            await RefreshPayrollAsync();
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, $"Run {run.Number} was not finalized. See the message.", isError: true);
            PayrollUi.ShowIssues(this, $"Run {run.Number} cannot be finalized yet", exception.Message);
        }
    }

    private async Task RecordPaymentAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        if (run.Status is not ("Finalized" or "Approved"))
        {
            SetHint(_payrollHint, "Finalize the run before recording payment.", isError: true);
            return;
        }

        // The payslip preview reads the run as saved; it does not recalculate or record anything.
        using var dialog = new PaymentDialog(
            () => _payrollApi.GetPayrollRunAsync(run.Id),
            ApiSession.Current?.User.TenantCode);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is not { } payment)
            return;

        try
        {
            await _payrollApi.RecordPayrollPaymentAsync(run.Id, payment);
            await RefreshPayrollAsync();
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, exception.Message, isError: true);
        }
    }

    private async Task CloseSelectedRunAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        if (run.Status != "Paid")
        {
            SetHint(_payrollHint, "Record the payment before closing the run.", isError: true);
            return;
        }

        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Close payroll run",
            $"Close {run.Number}? A closed run is immutable; later corrections become a new adjustment run.",
            "Close run"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        try
        {
            await _payrollApi.ClosePayrollRunAsync(run.Id);
            await RefreshPayrollAsync();
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, exception.Message, isError: true);
        }
    }

    private async Task ShowPayrollSettingsAsync()
    {
        try
        {
            var settings = await _payrollApi.GetPayrollSettingsAsync();
            using var dialog = new PayrollSettingsDialog(settings, async command =>
            {
                try
                {
                    await _payrollApi.SavePayrollSettingsAsync(command);
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            });
            dialog.ShowDialog(this);
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, exception.Message, isError: true);
        }
    }

    private PayrollRunRowDto? SelectedRun() =>
        _payrollGrid.CurrentRow?.DataBoundItem as PayrollRunRowDto;

    private void UpdatePayrollActions()
    {
        var run = SelectedRun();
        var editable = run?.Status is "Draft" or "Returned";
        _calculateRun.Enabled = editable;
        _submitRun.Enabled = editable;
        _paymentRun.Enabled = run?.Status is "Finalized" or "Approved";
        _closeRun.Enabled = run?.Status == "Paid";
        _openRun.Enabled = run is not null;
    }

    private static Guid? SelectedBranchId(ComboBox box) =>
        (box.SelectedItem as BranchOption)?.Id;
}
