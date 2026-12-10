using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// The Tenant Owner's company-wide attendance review and payroll approval pages. Attendance is
/// read-only here (HR locks it); payroll totals, branch split and employee lines are visible and
/// the owner approves or returns a run. No payment or rate editing is offered.
/// </summary>
public sealed partial class TenantOwnerManagerForm
{
    private readonly PayrollApiClient _payrollApi = new();

    private readonly Panel _attendanceReviewPage = new();
    private readonly DataGridView _attendanceReviewGrid = PayrollUi.Grid();
    private readonly ThreadFlow.WinForms.Theme.DateField _attendanceReviewFrom = new();
    private readonly ThreadFlow.WinForms.Theme.DateField _attendanceReviewTo = new();
    private readonly ComboBox _attendanceReviewBranch = new SelectBox();
    private readonly ComboBox _attendanceReviewStatus = new SelectBox();
    private readonly Label _attendanceReviewHint = PayrollUi.Muted(string.Empty);
    private readonly RoundedButton _attendanceReviewRefresh = MakeSecondaryButton("Refresh");
    private readonly RoundedButton _attendanceReviewNew = MakePrimaryButton("New entry");
    private readonly RoundedButton _attendanceReviewCorrect = MakeSecondaryButton("Correction");
    private readonly RoundedButton _attendanceReviewSubmit = MakeSecondaryButton("Submit");
    private bool _attendanceReviewReady;
    private AttendanceOptionsDto? _attendanceReviewOptions;
    private Control[] _attendanceBranchFieldControls = [];
    private Control[] _attendanceReviewPageControls = [];

    private readonly Panel _payrollReviewPage = new();
    private readonly DataGridView _payrollReviewGrid = PayrollUi.Grid();
    private readonly ComboBox _payrollReviewStatus = new SelectBox();
    private readonly Label _payrollReviewHint = PayrollUi.Muted(string.Empty);
    private readonly RoundedButton _payrollApprove = MakePrimaryButton("Approve");
    private readonly RoundedButton _payrollReturn = MakeSecondaryButton("Return");
    private readonly RoundedButton _payrollDetails = MakeSecondaryButton("Details");
    private readonly RoundedButton _payrollRefresh = MakeSecondaryButton("Refresh");
    private Control[] _payrollReviewPageControls = [];

    private void BuildAttendanceReviewPage(int contentWidth)
    {
        PrepareOwnerPage(_attendanceReviewPage, contentWidth);

        var filters = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = Palette.BackgroundSecondary.Color
        };
        _attendanceReviewFrom.Value = DateTime.Today.AddDays(-6);
        _attendanceReviewTo.Value = DateTime.Today;
        _attendanceReviewStatus.Items.Add("All statuses");
        _attendanceReviewStatus.Items.AddRange(["Submitted", "Approved", "Locked", "Returned", "Draft"]);
        _attendanceReviewStatus.SelectedIndex = 0;
        _attendanceReviewBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _attendanceReviewBranch.SelectedIndex = 0;

        filters.Controls.AddRange(OwnerField("From", _attendanceReviewFrom, new Point(0, 0), 140));
        filters.Controls.AddRange(OwnerField("To", _attendanceReviewTo, new Point(156, 0), 140));
        _attendanceBranchFieldControls = OwnerField("Branch", _attendanceReviewBranch, new Point(312, 0), 190);
        filters.Controls.AddRange(_attendanceBranchFieldControls);
        filters.Controls.AddRange(OwnerField("Status", _attendanceReviewStatus, new Point(518, 0), 170));

        _attendanceReviewFrom.ValueChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewTo.ValueChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewBranch.SelectedIndexChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewStatus.SelectedIndexChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewRefresh.Size = new Size(100, ButtonHeight);
        _attendanceReviewRefresh.Click += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewNew.Size = new Size(110, ButtonHeight);
        _attendanceReviewNew.Click += async (_, _) => await EditOwnerAttendanceAsync(null, correction: false);
        _attendanceReviewCorrect.Size = new Size(110, ButtonHeight);
        _attendanceReviewCorrect.Click += async (_, _) =>
            await EditOwnerAttendanceAsync(SelectedOwnerAttendance(), correction: true);
        _attendanceReviewSubmit.Size = new Size(96, ButtonHeight);
        _attendanceReviewSubmit.Click += async (_, _) => await SubmitOwnerAttendanceAsync();
        _attendanceReviewGrid.SelectionChanged += (_, _) => UpdateOwnerAttendanceActions();

        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.WorkDateText), "Work date", 100, 100);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.EmployeeName), "Employee", 160, 140);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.BranchName), "Branch", 120, 100);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.AttendanceType), "Type", 80, 70);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.WorkedHours), "Hours", 65, 60, "N2", alignRight: true);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.OvertimeHours), "Overtime", 75, 65, "N2", alignRight: true);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.Status), "Status", 90, 80);

        _attendanceReviewHint.Text = "Loading attendance…";

        AddOwnerPage(
            _attendanceReviewPage,
            _attendanceReviewGrid,
            filters,
            OwnerFooter(
                _attendanceReviewHint,
                [
                    _attendanceReviewRefresh,
                    _attendanceReviewNew,
                    _attendanceReviewSubmit,
                    _attendanceReviewCorrect
                ]));

        _attendanceReviewPageControls = [_attendanceReviewPage];
    }

    private void BuildPayrollReviewPage(int contentWidth)
    {
        PrepareOwnerPage(_payrollReviewPage, contentWidth);

        var filters = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = Palette.BackgroundSecondary.Color
        };
        _payrollReviewStatus.Items.Add("All statuses");
        _payrollReviewStatus.Items.AddRange(["ForApproval", "Approved", "Returned", "Paid", "Closed", "Draft"]);
        _payrollReviewStatus.SelectedIndex = 0;
        filters.Controls.AddRange(OwnerField("Status", _payrollReviewStatus, new Point(0, 0), 200));
        _payrollReviewStatus.SelectedIndexChanged += async (_, _) => await RefreshOwnerPayrollAsync();

        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.Number), "Run", 90, 90);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.PeriodStart), "Period start", 100, 95, "d");
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.PeriodEnd), "Period end", 100, 95, "d");
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.PayDate), "Pay date", 95, 90, "d");
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.EmployeeCount), "Employees", 85, 80, "N0", alignRight: true);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.GrossTotal), "Gross", 110, 90, "C2", alignRight: true);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.NetTotal), "Net", 110, 90, "C2", alignRight: true);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.Status), "Status", 95, 90);
        _payrollReviewGrid.SelectionChanged += (_, _) => UpdatePayrollReviewActions();

        _payrollApprove.Size = new Size(100, ButtonHeight);
        _payrollReturn.Size = new Size(90, ButtonHeight);
        _payrollDetails.Size = new Size(96, ButtonHeight);
        _payrollRefresh.Size = new Size(100, ButtonHeight);

        _payrollApprove.Click += async (_, _) => await ApproveSelectedRunAsync();
        _payrollReturn.Click += async (_, _) => await ReturnSelectedRunAsync();
        _payrollDetails.Click += async (_, _) => await ShowSelectedRunAsync();
        _payrollRefresh.Click += async (_, _) => await RefreshOwnerPayrollAsync();
        _payrollReviewGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await ShowSelectedRunAsync();
        };

        _payrollReviewHint.Text = "Loading payroll runs…";

        AddOwnerPage(
            _payrollReviewPage,
            _payrollReviewGrid,
            filters,
            OwnerFooter(_payrollReviewHint, [_payrollApprove, _payrollReturn, _payrollDetails, _payrollRefresh]));

        _payrollReviewPageControls = [_payrollReviewPage];
    }

    private async Task RefreshOwnerAttendanceAsync()
    {
        try
        {
            if (!_attendanceReviewReady)
            {
                _attendanceReviewReady = true;
                var options = await _payrollApi.GetAttendanceOptionsAsync();
                _attendanceReviewOptions = options;
                _attendanceReviewBranch.Items.Clear();
                _attendanceReviewBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
                foreach (var branch in options.Branches)
                    _attendanceReviewBranch.Items.Add(new OwnerBranchOption(branch.Id, branch.Name));
                _attendanceReviewBranch.SelectedIndex = 0;

                // Tenant B has no branches, so the filter is not shown at all.
                foreach (var control in _attendanceBranchFieldControls)
                    control.Visible = options.Branches.Count > 0;
            }

            var rows = await _payrollApi.GetAttendanceAsync(
                _attendanceReviewFrom.Value ?? DateTime.Today.AddDays(-6),
                _attendanceReviewTo.Value ?? DateTime.Today,
                (_attendanceReviewBranch.SelectedItem as OwnerBranchOption)?.Id,
                status: _attendanceReviewStatus.SelectedItem?.ToString());

            _attendanceReviewGrid.DataSource = null;
            _attendanceReviewGrid.DataSource = rows;
            _attendanceReviewHint.Text =
                $"{rows.Count} entr{(rows.Count == 1 ? "y" : "ies")} company-wide · " +
                $"{rows.Count(row => row.Status == "Submitted")} waiting for HR review";
        }
        catch (Exception exception)
        {
            _attendanceReviewHint.Text = exception.Message;
            _attendanceReviewGrid.DataSource = null;
        }

        UpdateOwnerAttendanceActions();
    }

    private AttendanceRowDto? SelectedOwnerAttendance() =>
        _attendanceReviewGrid.CurrentRow?.DataBoundItem as AttendanceRowDto;

    private void UpdateOwnerAttendanceActions()
    {
        var row = SelectedOwnerAttendance();
        _attendanceReviewCorrect.Enabled =
            row?.Status is "Approved" or "Locked" && row is { HasPendingCorrection: false };
        _attendanceReviewNew.Enabled = _attendanceReviewOptions?.Employees.Count > 0;
        _attendanceReviewSubmit.Enabled = row?.Status is "Draft" or "Returned";
    }

    private async Task SubmitOwnerAttendanceAsync()
    {
        if (SelectedOwnerAttendance() is not { } row)
            return;

        try
        {
            await _payrollApi.SubmitAttendanceAsync(row.Id);
            await RefreshOwnerAttendanceAsync();
        }
        catch (Exception exception)
        {
            _attendanceReviewHint.Text = exception.Message;
        }
    }

    private async Task EditOwnerAttendanceAsync(AttendanceRowDto? existing, bool correction)
    {
        try
        {
            _attendanceReviewOptions ??= await _payrollApi.GetAttendanceOptionsAsync();
            if (_attendanceReviewOptions.Employees.Count == 0)
            {
                _attendanceReviewHint.Text = "There are no active employees to record attendance for.";
                return;
            }

            using var dialog = new AttendanceEditorDialog(
                correction
                    ? "Request attendance correction"
                    : existing is null ? "Record attendance" : "Edit attendance",
                correction
                    ? "Reviewed entries are never edited directly. HR applies or rejects the change."
                    : "Company-wide entry. Submit it for HR review once the times are final.",
                _attendanceReviewOptions.Employees,
                existing,
                correction,
                async (entry, reason) =>
                {
                    try
                    {
                        if (correction && existing is not null)
                            await _payrollApi.RequestAttendanceCorrectionAsync(
                                existing.Id, reason ?? string.Empty, entry);
                        else if (existing is null)
                            await _payrollApi.CreateAttendanceAsync(entry);
                        else
                            await _payrollApi.UpdateAttendanceAsync(existing.Id, entry);
                        return null;
                    }
                    catch (Exception exception)
                    {
                        return exception.Message;
                    }
                });

            if (dialog.ShowDialog(this) == DialogResult.OK)
                await RefreshOwnerAttendanceAsync();
        }
        catch (Exception exception)
        {
            _attendanceReviewHint.Text = exception.Message;
        }
    }

    private async Task RefreshOwnerPayrollAsync()
    {
        try
        {
            var runs = await _payrollApi.GetPayrollRunsAsync(_payrollReviewStatus.SelectedItem?.ToString());
            _payrollReviewGrid.DataSource = null;
            _payrollReviewGrid.DataSource = runs;

            _payrollReviewHint.Text = runs.Count == 0
                ? "No payroll runs for this filter."
                : $"{runs.Count} run(s) · {runs.Count(run => run.Status == "ForApproval")} waiting for your decision · " +
                  $"net {TenantCurrencyFormatter.Format(runs.Sum(run => run.NetTotal))}";
        }
        catch (Exception exception)
        {
            _payrollReviewHint.Text = exception.Message;
            _payrollReviewGrid.DataSource = null;
        }

        UpdatePayrollReviewActions();
    }

    private async Task ShowSelectedRunAsync()
    {
        if (SelectedOwnerRun() is not { } run)
            return;

        try
        {
            var detail = await _payrollApi.GetPayrollRunAsync(run.Id);
            using var dialog = new PayrollRunDetailsDialog(detail);
            dialog.ShowDialog(this);
        }
        catch (Exception exception)
        {
            _payrollReviewHint.Text = exception.Message;
        }
    }

    private async Task ApproveSelectedRunAsync()
    {
        if (SelectedOwnerRun() is not { } run)
            return;

        if (run.Status != "ForApproval")
        {
            _payrollReviewHint.Text = "Only a run waiting for approval can be approved.";
            return;
        }

        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Approve payroll",
            $"Approve {run.Number} with net pay {TenantCurrencyFormatter.Format(run.NetTotal)}? " +
            "HR can then record the payment.",
            "Approve"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        try
        {
            await _payrollApi.DecidePayrollRunAsync(run.Id, approve: true, note: null);
            await RefreshOwnerPayrollAsync();
        }
        catch (Exception exception)
        {
            _payrollReviewHint.Text = exception.Message;
        }
    }

    private async Task ReturnSelectedRunAsync()
    {
        if (SelectedOwnerRun() is not { } run)
            return;

        if (run.Status != "ForApproval")
        {
            _payrollReviewHint.Text = "Only a run waiting for approval can be returned.";
            return;
        }

        using var reason = new ReasonDialog(
            "Return payroll run",
            "Tell HR what to correct. The run goes back for recalculation.",
            "Return run");
        if (reason.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            await _payrollApi.DecidePayrollRunAsync(run.Id, approve: false, reason.Reason);
            await RefreshOwnerPayrollAsync();
        }
        catch (Exception exception)
        {
            _payrollReviewHint.Text = exception.Message;
        }
    }

    private PayrollRunRowDto? SelectedOwnerRun() =>
        _payrollReviewGrid.CurrentRow?.DataBoundItem as PayrollRunRowDto;

    private void UpdatePayrollReviewActions()
    {
        var pending = SelectedOwnerRun()?.Status == "ForApproval";
        _payrollApprove.Enabled = pending;
        _payrollReturn.Enabled = pending;
        _payrollDetails.Enabled = SelectedOwnerRun() is not null;
    }

    private void PrepareOwnerPage(Panel page, int contentWidth)
    {
        page.Location = new Point(ContentLeft, HeaderHeight);
        page.Size = new Size(contentWidth, FormHeight - HeaderHeight);
        page.BackColor = Palette.BackgroundSecondary.Color;
        page.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        page.Visible = false;
    }

    private static void AddOwnerPage(Panel page, DataGridView grid, Panel filters, Panel footer)
    {
        grid.Dock = DockStyle.Fill;
        page.Controls.Add(grid);
        page.Controls.Add(footer);
        page.Controls.Add(filters);
    }

    private static Panel OwnerFooter(Label hint, RoundedButton[] buttons)
    {
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 88,
            BackColor = Palette.BackgroundSecondary.Color
        };

        hint.Dock = DockStyle.Fill;
        hint.AutoEllipsis = true;
        hint.TextAlign = ContentAlignment.MiddleLeft;
        hint.Padding = new Padding(4, 0, 12, 0);

        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = Palette.BackgroundSecondary.Color,
            Anchor = AnchorStyles.Right
        };
        foreach (var button in buttons)
        {
            button.Margin = new Padding(10, 0, 0, 0);
            row.Controls.Add(button);
        }

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = new Padding(0, 12, 0, 12)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.Controls.Add(hint, 0, 0);
        table.Controls.Add(row, 1, 0);

        footer.Controls.Add(table);
        footer.Controls.Add(new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = BrandTints.iceBlue.Color
        });
        return footer;
    }

    private static Control[] OwnerField(string label, Control input, Point location, int width) =>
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

}
