using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// The Tenant Owner's read-only attendance and payroll reports. Medium tenants can filter both
/// reports by branch; all changes remain with HR and the Payroll Officer.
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
    private bool _attendanceReviewReady;
    private List<AttendanceRowDto> _attendanceReviewRows = [];
    private Control[] _attendanceBranchFieldControls = [];
    private Control[] _attendanceReviewPageControls = [];

    private readonly Panel _payrollReviewPage = new();
    private readonly DataGridView _payrollReviewGrid = PayrollUi.Grid();
    private readonly ComboBox _payrollReviewStatus = new SelectBox();
    private readonly Label _payrollReviewHint = PayrollUi.Muted(string.Empty);
    private readonly RoundedButton _payrollDetails = MakeSecondaryButton("Details");
    private readonly RoundedButton _payrollRefresh = MakeSecondaryButton("Refresh");
    private readonly ComboBox _payrollReviewBranch = new SelectBox();
    private bool _payrollReviewReady;
    private List<PayrollRunRowDto> _payrollReviewRows = [];
    private Control[] _payrollBranchFieldControls = [];
    private Control[] _payrollReviewPageControls = [];

    private void BuildAttendanceReviewPage(int contentWidth)
    {
        PrepareOwnerPage(_attendanceReviewPage, contentWidth);

        var filters = OwnerFilterRow();
        _attendanceReviewFrom.Value = DateTime.Today.AddDays(-6);
        _attendanceReviewTo.Value = DateTime.Today;
        _attendanceReviewStatus.Items.Add("All statuses");
        _attendanceReviewStatus.Items.AddRange(["Submitted", "Approved", "Locked", "Returned", "Draft"]);
        _attendanceReviewStatus.SelectedIndex = 0;
        _attendanceReviewBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _attendanceReviewBranch.SelectedIndex = 0;

        // The date fields take the width the full "Wed, 30 Dec 2026" text needs, so the year is
        // never cut off at larger display scaling. Every later field follows that width.
        var dateWidth = Math.Max(150, _attendanceReviewFrom.PreferredWidth);
        filters.Controls.Add(OwnerFieldGroup("From", _attendanceReviewFrom, dateWidth));
        filters.Controls.Add(OwnerFieldGroup("To", _attendanceReviewTo, dateWidth));
        _attendanceBranchFieldControls = [OwnerFieldGroup("Branch", _attendanceReviewBranch, 190)];
        filters.Controls.AddRange(_attendanceBranchFieldControls);
        filters.Controls.Add(OwnerFieldGroup("Status", _attendanceReviewStatus, 170));

        _attendanceReviewFrom.ValueChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewTo.ValueChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewBranch.SelectedIndexChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewStatus.SelectedIndexChanged += async (_, _) => await RefreshOwnerAttendanceAsync();
        _attendanceReviewRefresh.Size = new Size(100, ButtonHeight);
        _attendanceReviewRefresh.Click += async (_, _) => await RefreshOwnerAttendanceAsync();
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.WorkDateText), "Work date", 100, 100);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.EmployeeName), "Employee", 160, 140);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.BranchName), "Branch", 120, 100);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.AttendanceType), "Type", 80, 70);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.WorkedHours), "Hours", 65, 60, "N2", alignRight: true);
        PayrollUi.AddColumn(_attendanceReviewGrid, nameof(AttendanceRowDto.Status), "Status", 90, 80);

        _attendanceReviewHint.Text = "Loading attendance…";

        AddOwnerPage(
            _attendanceReviewPage,
            _attendanceReviewGrid,
            filters,
            OwnerFooter(_attendanceReviewHint, [_attendanceReviewRefresh]));

        _attendanceReviewPageControls = [_attendanceReviewPage];
    }

    private void BuildPayrollReviewPage(int contentWidth)
    {
        PrepareOwnerPage(_payrollReviewPage, contentWidth);

        var filters = OwnerFilterRow();
        _payrollReviewStatus.Items.Add("All statuses");
        _payrollReviewStatus.Items.AddRange(["ForApproval", "Approved", "Finalized", "Returned", "Paid", "Closed", "Draft"]);
        _payrollReviewStatus.SelectedIndex = 0;
        _payrollReviewBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _payrollReviewBranch.SelectedIndex = 0;
        _payrollBranchFieldControls = [OwnerFieldGroup("Branch", _payrollReviewBranch, 190)];
        filters.Controls.AddRange(_payrollBranchFieldControls);
        filters.Controls.Add(OwnerFieldGroup("Status", _payrollReviewStatus, 200));
        _payrollReviewBranch.SelectedIndexChanged += async (_, _) => await RefreshOwnerPayrollAsync();
        _payrollReviewStatus.SelectedIndexChanged += async (_, _) => await RefreshOwnerPayrollAsync();

        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.Number), "Run", 90, 90);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.PeriodStart), "Period start", 100, 95, "d");
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.PeriodEnd), "Period end", 100, 95, "d");
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.PayDate), "Pay date", 95, 90, "d");
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.BranchName), "Branch", 120, 100);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.EmployeeCount), "Employees", 85, 80, "N0", alignRight: true);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.GrossTotal), "Gross", 110, 90, "C2", alignRight: true);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.NetTotal), "Net", 110, 90, "C2", alignRight: true);
        PayrollUi.AddColumn(_payrollReviewGrid, nameof(PayrollRunRowDto.Status), "Status", 95, 90);
        _payrollReviewGrid.SelectionChanged += (_, _) => UpdatePayrollReviewActions();

        _payrollDetails.Size = new Size(96, ButtonHeight);
        _payrollRefresh.Size = new Size(100, ButtonHeight);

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
            OwnerFooter(_payrollReviewHint, [_payrollDetails, _payrollRefresh]));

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
                _attendanceReviewBranch.Items.Clear();
                _attendanceReviewBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
                foreach (var branch in options.Branches)
                    _attendanceReviewBranch.Items.Add(new OwnerBranchOption(branch.Id, branch.Name));
                _attendanceReviewBranch.SelectedIndex = 0;

                // Tenant B has no branches, so the filter is not shown at all.
                foreach (var control in _attendanceBranchFieldControls)
                    control.Visible = options.Branches.Count > 0;
                _attendanceReviewGrid.Columns[nameof(AttendanceRowDto.BranchName)]!.Visible = options.Branches.Count > 0;
            }

            var rows = await _payrollApi.GetAttendanceAsync(
                _attendanceReviewFrom.Value ?? DateTime.Today.AddDays(-6),
                _attendanceReviewTo.Value ?? DateTime.Today,
                (_attendanceReviewBranch.SelectedItem as OwnerBranchOption)?.Id,
                status: _attendanceReviewStatus.SelectedItem?.ToString());

            _attendanceReviewRows = [.. rows];
            BindAttendanceReviewRows();
        }
        catch (Exception exception)
        {
            _attendanceReviewRows = [];
            _attendanceReviewHint.Text = exception.Message;
            _attendanceReviewGrid.DataSource = null;
        }

    }

    private async Task RefreshOwnerPayrollAsync()
    {
        try
        {
            if (!_payrollReviewReady)
            {
                var context = await _payrollApi.GetPayrollContextAsync();
                _payrollReviewReady = true;
                _payrollReviewBranch.Items.Clear();
                _payrollReviewBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
                foreach (var branch in context.Branches)
                    _payrollReviewBranch.Items.Add(new OwnerBranchOption(branch.Id, branch.Name));
                _payrollReviewBranch.SelectedIndex = 0;
                foreach (var control in _payrollBranchFieldControls)
                    control.Visible = context.BranchEnabled;
                _payrollReviewGrid.Columns[nameof(PayrollRunRowDto.BranchName)]!.Visible = context.BranchEnabled;
            }

            var runs = await _payrollApi.GetPayrollRunsAsync(
                _payrollReviewStatus.SelectedItem?.ToString(),
                branchId: (_payrollReviewBranch.SelectedItem as OwnerBranchOption)?.Id);
            _payrollReviewRows = [.. runs];
            BindPayrollReviewRows();
        }
        catch (Exception exception)
        {
            _payrollReviewRows = [];
            _payrollReviewHint.Text = exception.Message;
            _payrollReviewGrid.DataSource = null;
        }

        UpdatePayrollReviewActions();
    }

    // The header search filters what is already loaded: every word must appear in the row.
    private void BindAttendanceReviewRows()
    {
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Attendance, string.Empty).Trim();
        var rows = _attendanceReviewRows
            .Where(row => MatchesSearch(query, row.WorkDateText, row.EmployeeName, row.EmployeeNumber,
                row.JobTitle, row.BranchName, row.AttendanceType, row.Status, row.Notes))
            .ToList();
        _attendanceReviewGrid.DataSource = null;
        _attendanceReviewGrid.DataSource = rows;
        var shown = rows.Count == _attendanceReviewRows.Count
            ? $"{rows.Count} attendance record(s)"
            : $"{rows.Count} of {_attendanceReviewRows.Count} attendance record(s) match \"{query}\"";
        _attendanceReviewHint.Text =
            $"{shown} · {rows.Count(row => row.Locked)} finalized · " +
            $"{(_attendanceReviewBranch.SelectedItem as OwnerBranchOption)?.Name ?? "All branches"}";
    }

    private void BindPayrollReviewRows()
    {
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Payroll, string.Empty).Trim();
        var runs = _payrollReviewRows
            .Where(run => MatchesSearch(query, run.Number, run.BranchName, run.Status, run.CreatedBy,
                run.PeriodStart.ToString("d"), run.PeriodEnd.ToString("d"), run.PayDate.ToString("d"),
                run.PeriodStart.ToString("MMMM yyyy"), run.PaymentReference))
            .ToList();
        _payrollReviewGrid.DataSource = null;
        _payrollReviewGrid.DataSource = runs;
        _payrollReviewHint.Text = _payrollReviewRows.Count == 0
            ? "No payroll runs for this filter."
            : runs.Count == 0
                ? $"No payroll runs match \"{query}\"."
                : $"{runs.Count} payroll run(s) · net {TenantCurrencyFormatter.Format(runs.Sum(run => run.NetTotal))}";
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

    private PayrollRunRowDto? SelectedOwnerRun() =>
        _payrollReviewGrid.CurrentRow?.DataBoundItem as PayrollRunRowDto;

    private void UpdatePayrollReviewActions()
    {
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

    private static FlowLayoutPanel OwnerFilterRow() => new()
    {
        Dock = DockStyle.Top,
        Height = 78,
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = false,
        BackColor = Palette.BackgroundSecondary.Color,
        Margin = Padding.Empty,
        Padding = Padding.Empty
    };

    /// <summary>Caption above its field, as one block, so a filter row lays fields out from the left.</summary>
    private static Panel OwnerFieldGroup(string label, Control input, int width)
    {
        var group = new Panel
        {
            Size = new Size(width, 22 + ButtonHeight),
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = new Padding(0, 0, 16, 0)
        };
        group.Controls.AddRange(OwnerField(label, input, Point.Empty, width));
        return group;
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
