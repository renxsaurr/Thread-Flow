using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// Attendance review (HR Officer) and payroll preparation (Payroll Officer). The same payroll
/// page is built only when the form runs as the payroll workspace; HR never builds it. Approval
/// belongs to the Tenant Owner, so no approve action appears here.
/// </summary>
public sealed partial class HumanResourcesForm
{
    private readonly PayrollApiClient _payrollApi = new();

    // Attendance & timesheets.
    private readonly DataGridView _attendanceGrid = new();
    private readonly DateField _attendanceFrom = new();
    private readonly DateField _attendanceTo = new();
    private readonly ComboBox _attendanceEmployee = new SelectBox();
    private readonly ComboBox _attendanceBranch = new SelectBox();
    private readonly ComboBox _attendanceStatus = new SelectBox();
    private readonly Label _attendanceFromLabel = new();
    private readonly Label _attendanceToLabel = new();
    private readonly Label _attendanceEmployeeLabel = new();
    private readonly Label _attendanceBranchLabel = new();
    private readonly Label _attendanceStatusLabel = new();
    private readonly Panel _attendanceEmployeeFrame;
    private readonly Panel _attendanceBranchFrame;
    private readonly Panel _attendanceStatusFrame;
    private readonly Label _attendanceHint = new();
    private readonly RoundedButton _attendanceApprove = MakeSecondaryButton("Approve");
    private readonly RoundedButton _attendanceReturn = MakeSecondaryButton("Return");
    private readonly RoundedButton _attendanceLock = MakeSecondaryButton("Lock");
    private readonly RoundedButton _attendanceCorrections = MakeSecondaryButton("Corrections");
    private AttendanceOptionsDto? _attendanceOptions;
    private bool _attendanceReady;

    // Payroll.
    private readonly DataGridView _payrollGrid = new();
    private readonly ComboBox _payrollStatus = new SelectBox();
    private readonly Label _payrollStatusLabel = new();
    private readonly Panel _payrollStatusFrame;
    private readonly Label _payrollHint = new();
    private readonly RoundedButton _newRun = MakePrimaryButton("New run");
    private readonly RoundedButton _openRun = MakeSecondaryButton("Open");
    private readonly RoundedButton _calculateRun = MakeSecondaryButton("Calculate");
    private readonly RoundedButton _submitRun = MakeSecondaryButton("Submit");
    private readonly RoundedButton _paymentRun = MakeSecondaryButton("Payment");
    private readonly RoundedButton _closeRun = MakeSecondaryButton("Close");
    private readonly RoundedButton _payrollSetup = MakeSecondaryButton("Setup");
    private readonly RoundedButton _payRules = MakeSecondaryButton("Rules");
    private PayrollContextDto? _payrollContext;

    private void BuildAttendancePage()
    {
        PreparePage(_attendancePage);

        _attendanceFrom.Value = DateTime.Today.AddDays(-6);
        _attendanceTo.Value = DateTime.Today;
        _attendanceStatus.Items.Add("All statuses");
        _attendanceStatus.Items.AddRange(["Draft", "Submitted", "Returned", "Approved", "Locked"]);
        _attendanceStatus.SelectedIndex = 0;
        _attendanceEmployee.Items.Add(new BranchOption(null, "All employees"));
        _attendanceEmployee.SelectedIndex = 0;
        _attendanceBranch.Items.Add(new BranchOption(null, "All branches"));
        _attendanceBranch.SelectedIndex = 0;

        var filters = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = Palette.BackgroundSecondary.Color
        };

        filters.Controls.AddRange(MakeField(_attendanceFromLabel, "From", new FieldFrame(_attendanceFrom), new Point(0, 0), 122));
        filters.Controls.AddRange(MakeField(_attendanceToLabel, "To", new FieldFrame(_attendanceTo), new Point(138, 0), 122));
        filters.Controls.AddRange(MakeField(
            _attendanceEmployeeLabel, "Employee", _attendanceEmployeeFrame, new Point(276, 0), 196));
        filters.Controls.AddRange(MakeField(
            _attendanceBranchLabel, "Branch", _attendanceBranchFrame, new Point(488, 0), 152));
        filters.Controls.AddRange(MakeField(
            _attendanceStatusLabel, "Status", _attendanceStatusFrame, new Point(656, 0), 138));

        // Tenant B has no branches, so the branch filter is hidden and the row keeps its spacing.
        _attendanceBranchLabel.Visible = false;
        _attendanceBranchFrame.Visible = false;

        _attendanceFrom.ValueChanged += async (_, _) => await RefreshAttendanceAsync();
        _attendanceTo.ValueChanged += async (_, _) => await RefreshAttendanceAsync();
        _attendanceEmployee.SelectedIndexChanged += async (_, _) => await RefreshAttendanceAsync();
        _attendanceBranch.SelectedIndexChanged += async (_, _) => await RefreshAttendanceAsync();
        _attendanceStatus.SelectedIndexChanged += async (_, _) => await RefreshAttendanceAsync();

        _attendanceFromLabel.Text = "From";
        _attendanceToLabel.Text = "To";

        StyleGrid(_attendanceGrid);
        ConfigureAttendanceGrid();
        _attendanceGrid.SelectionChanged += (_, _) => UpdateAttendanceActions();
        _attendanceGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await ShowAttendanceCorrectionsAsync();
        };

        foreach (var button in new[] { _attendanceApprove, _attendanceReturn, _attendanceLock, _attendanceCorrections })
            button.Size = new Size(button == _attendanceCorrections ? 120 : 100, ButtonHeight);

        _attendanceApprove.Click += async (_, _) => await ReviewAttendanceAsync(approve: true);
        _attendanceReturn.Click += async (_, _) => await ReviewAttendanceAsync(approve: false);
        _attendanceLock.Click += async (_, _) => await LockAttendanceAsync();
        _attendanceCorrections.Click += async (_, _) => await ShowAttendanceCorrectionsAsync();

        _attendanceHint.Text = "Loading attendance…";

        AddPage(
            _attendancePage,
            MakeGridCard(_attendanceGrid),
            MakeFooter(
                _attendanceHint,
                _attendanceApprove,
                _attendanceReturn,
                _attendanceLock,
                _attendanceCorrections));

        _attendancePage.Controls.Add(filters);
    }

    private void ConfigureAttendanceGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.WorkDateText), "Work date", fit, 120, 110);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.EmployeeName), "Employee", fill, 190, 150, wrap: true);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.AttendanceType), "Type", fit, 90, 80);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.TimeInText), "Time in", fit, 80, 70);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.TimeOutText), "Time out", fit, 80, 70);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.WorkedHours), "Hours", fit, 70, 65, "N2", alignRight: true);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.OvertimeHours), "Overtime", fit, 80, 70, "N2", alignRight: true);
        AddGridColumn(_attendanceGrid, nameof(AttendanceRowDto.Status), StatusColumn, fit, 90, 80);
    }

    private async Task RefreshAttendanceAsync()
    {
        if (_attendancePage is null)
            return;

        try
        {
            var context = await _payrollApi.GetAttendanceContextAsync();
            var options = await _payrollApi.GetAttendanceOptionsAsync();
            _attendanceOptions = options;

            if (!_attendanceReady)
            {
                _attendanceReady = true;

                if (options.BranchEnabled)
                {
                    _attendanceBranch.Items.Clear();
                    _attendanceBranch.Items.Add(new BranchOption(null, "All branches"));
                    foreach (var branch in options.Branches)
                        _attendanceBranch.Items.Add(new BranchOption(branch.Id, branch.Name));
                    _attendanceBranch.SelectedIndex = 0;

                    _attendanceBranchLabel.Visible = true;
                    _attendanceBranchFrame.Visible = true;
                }

                _attendanceEmployee.Items.Clear();
                _attendanceEmployee.Items.Add(new BranchOption(null, "All employees"));
                foreach (var employee in options.Employees)
                    _attendanceEmployee.Items.Add(new BranchOption(employee.Id, employee.FullName));
                _attendanceEmployee.SelectedIndex = 0;

                if (_attendanceGrid.Columns[nameof(AttendanceRowDto.BranchName)] is null && options.BranchEnabled)
                {
                    AddGridColumn(
                        _attendanceGrid,
                        nameof(AttendanceRowDto.BranchName),
                        "Branch",
                        DataGridViewAutoSizeColumnMode.Fill,
                        130,
                        100);
                }
            }

            var rows = await _payrollApi.GetAttendanceAsync(
                _attendanceFrom.Value ?? DateTime.Today.AddDays(-6),
                _attendanceTo.Value ?? DateTime.Today,
                SelectedBranchId(_attendanceBranch),
                SelectedBranchId(_attendanceEmployee),
                _attendanceStatus.SelectedItem?.ToString());

            _attendanceGrid.DataSource = null;
            _attendanceGrid.DataSource = rows;

            var submitted = rows.Count(row => row.Status == "Submitted");
            var pendingCorrections = rows.Count(row => row.HasPendingCorrection);
            _attendanceHint.Text =
                $"{rows.Count} entr{(rows.Count == 1 ? "y" : "ies")} · {submitted} waiting for review · " +
                $"{pendingCorrections} correction request(s) · {context.ScopeLabel}";

            if (_attendanceGrid.Columns[nameof(AttendanceRowDto.BranchName)] is { } branchColumn)
                branchColumn.Visible = context.BranchEnabled;
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
            _attendanceGrid.DataSource = null;
        }

        UpdateAttendanceActions();
    }

    private async Task ReviewAttendanceAsync(bool approve)
    {
        if (SelectedAttendanceRow() is not { } row)
            return;

        string? note = null;
        if (!approve)
        {
            using var reason = new ReasonDialog(
                "Return attendance",
                "Tell the branch manager or owner what needs correcting.",
                "Return");
            if (reason.ShowDialog(this) != DialogResult.OK)
                return;
            note = reason.Reason;
        }

        try
        {
            await _payrollApi.ReviewAttendanceAsync(row.Id, approve, note);
            await RefreshAttendanceAsync();
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
        }
    }

    private async Task LockAttendanceAsync()
    {
        if (SelectedAttendanceRow() is not { } row)
            return;

        if (!string.Equals(row.Status, "Approved", StringComparison.Ordinal))
        {
            SetHint(_attendanceHint, "Only approved attendance can be locked.", isError: true);
            return;
        }

        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Lock attendance",
            $"Lock {row.EmployeeName}'s {row.WorkDate:MMM d} entry for payroll? Locked entries only change through the correction flow.",
            "Lock"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        try
        {
            await _payrollApi.LockAttendanceAsync(row.Id);
            await RefreshAttendanceAsync();
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
        }
    }

    private async Task ShowAttendanceCorrectionsAsync()
    {
        if (SelectedAttendanceRow() is not { } row)
            return;

        try
        {
            var detail = await _payrollApi.GetAttendanceDetailAsync(row.Id);
            if (detail.Corrections.Count == 0)
            {
                SetHint(_attendanceHint, "There are no correction requests for this entry.", isError: false);
                return;
            }

            string? failure = null;
            using (var dialog = new AttendanceCorrectionsDialog(
                detail,
                async (correctionId, approve, note) =>
                {
                    try
                    {
                        await _payrollApi.DecideAttendanceCorrectionAsync(correctionId, approve, note);
                        return null;
                    }
                    catch (Exception exception)
                    {
                        failure = exception.Message;
                        return exception.Message;
                    }
                }))
            {
                dialog.ShowDialog(this);
            }

            await RefreshAttendanceAsync();
            if (failure is not null)
                SetHint(_attendanceHint, failure, isError: true);
        }
        catch (Exception exception)
        {
            SetHint(_attendanceHint, exception.Message, isError: true);
        }
    }

    private AttendanceRowDto? SelectedAttendanceRow() =>
        _attendanceGrid.CurrentRow?.DataBoundItem as AttendanceRowDto;

    private void UpdateAttendanceActions()
    {
        var row = SelectedAttendanceRow();
        var submitted = row?.Status == "Submitted";
        var approved = row?.Status == "Approved";

        _attendanceApprove.Enabled = submitted;
        _attendanceReturn.Enabled = submitted;
        _attendanceLock.Enabled = approved;
        _attendanceCorrections.Enabled = row is { HasPendingCorrection: true };
    }

    // ---- Payroll ----------------------------------------------------------------------------

    private void BuildPayrollPage()
    {
        PreparePage(_payrollPage);

        _payrollStatus.Items.Add("All statuses");
        _payrollStatus.Items.AddRange(["Draft", "ForApproval", "Returned", "Approved", "Paid", "Closed"]);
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
        _submitRun.Size = new Size(86, ButtonHeight);
        _paymentRun.Size = new Size(96, ButtonHeight);
        _closeRun.Size = new Size(78, ButtonHeight);
        _payrollSetup.Size = new Size(84, ButtonHeight);
        _payRules.Size = new Size(78, ButtonHeight);

        _newRun.Click += async (_, _) => await CreateRunAsync();
        _openRun.Click += async (_, _) => await OpenSelectedRunAsync();
        _calculateRun.Click += async (_, _) => await CalculateSelectedRunAsync();
        _submitRun.Click += async (_, _) => await SubmitSelectedRunAsync();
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
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.GrossTotal), "Gross", fill, 110, 90, "N2", alignRight: true);
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.DeductionTotal), "Deductions", fill, 105, 90, "N2", alignRight: true);
        AddGridColumn(_payrollGrid, nameof(PayrollRunRowDto.NetTotal), "Net", fill, 110, 90, "N2", alignRight: true);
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

            var awaiting = runs.Count(run => run.Status == "ForApproval");
            _payrollHint.Text = runs.Count == 0
                ? "No payroll runs yet. Create one for a pay period."
                : $"{runs.Count} run(s) · {awaiting} waiting for owner approval · " +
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
            SetHint(_payrollHint, exception.Message, isError: true);
        }
    }

    private async Task OpenSelectedRunAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        try
        {
            var detail = await _payrollApi.GetPayrollRunAsync(run.Id);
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
            SetHint(_payrollHint, exception.Message, isError: true);
        }
    }

    private async Task SubmitSelectedRunAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Submit for approval",
            $"Send {run.Number} to the Tenant Owner for approval? The totals and every employee line become read-only.",
            "Submit"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        try
        {
            await _payrollApi.SubmitPayrollRunAsync(run.Id);
            await RefreshPayrollAsync();
        }
        catch (Exception exception)
        {
            SetHint(_payrollHint, exception.Message, isError: true);
        }
    }

    private async Task RecordPaymentAsync()
    {
        if (SelectedRun() is not { } run)
            return;

        if (run.Status != "Approved")
        {
            SetHint(_payrollHint, "Only an approved run can be marked as paid.", isError: true);
            return;
        }

        using var dialog = new PaymentDialog();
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
        _paymentRun.Enabled = run?.Status == "Approved";
        _closeRun.Enabled = run?.Status == "Paid";
        _openRun.Enabled = run is not null;
    }

    private static Guid? SelectedBranchId(ComboBox box) =>
        (box.SelectedItem as BranchOption)?.Id;
}
