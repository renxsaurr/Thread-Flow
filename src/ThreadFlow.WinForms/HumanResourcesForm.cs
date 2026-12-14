using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

using ConfirmDialog = ThreadFlow.WinForms.Theme.ConfirmDialog;
using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

/// <summary>
/// The HR Officer workspace. It uses the same borderless shell, blue top bar, sidebar and tables
/// as the other role workspaces: a workforce overview, an employee directory and attendance
/// review. With <c>payrollWorkspace</c> the same shell opens as the Payroll Officer workspace,
/// showing only payroll runs and employee pay. Branch controls appear only for Medium-plan
/// tenants. Employee records are kept apart from login accounts; nothing here invites a user.
/// </summary>
public sealed partial class HumanResourcesForm : Form
{
    // All sizes below are written for 96 DPI (100% scaling).
    private const int FormWidth = 1120;
    private const int FormHeight = 680;
    private const int SidebarWidth = 232;
    private const int SideMargin = 32;
    private const int HeaderHeight = 104;
    private const int FooterHeight = 88;
    private const int ButtonHeight = 42;
    private const int ContentLeft = SidebarWidth + 1 + SideMargin;
    private const int TopBarHeight = 56;
    private const int NavItemHeight = 40;
    private const int NavInset = 16;
    private const int AvatarSize = 40;
    private const int AvatarGap = 8;
    private string AccountRoleLabel => _payrollWorkspace ? "PAYROLL OFFICER" : "HR OFFICER";
    private const string StatusColumn = "Status";

    private static readonly Pallets Palette = new();
    private static readonly Shades BrandShades = new();
    private static readonly Tints BrandTints = new();
    private static readonly Color NavIconColor = Color.FromArgb(75, 85, 99);

    // Same Docker Desktop-style sidebar and table colors as the other workspaces.
    private static readonly Color SidebarBackColor = Color.FromArgb(246, 247, 250);
    private static readonly Color SidebarActiveColor = Color.FromArgb(209, 221, 248);
    private static readonly Color SidebarHoverColor = Color.FromArgb(232, 237, 247);
    private static readonly Color SidebarDividerColor = Color.FromArgb(218, 222, 230);
    private static readonly Color SearchFillColor = Lighten(Palette.Primary.Color, 0.16f);
    private static readonly Color AvatarFillColor = Color.FromArgb(30, 64, 175);
    private static readonly Color ProfileRolePillColor = Color.FromArgb(107, 114, 128);
    private static readonly Color TableRowHighlightColor = Color.FromArgb(224, 224, 224);
    private static readonly Color TableLineColor = Color.FromArgb(228, 231, 236);
    private static readonly Color TableHeaderLineColor = Color.FromArgb(208, 213, 221);
    private static readonly Color ErrorTextColor = Color.FromArgb(185, 28, 28);
    private static readonly Color ActivePillBack = Color.FromArgb(220, 244, 230);
    private static readonly Color ActivePillText = Color.FromArgb(22, 101, 52);
    private static readonly Color InactivePillBack = Color.FromArgb(235, 236, 239);
    private static readonly Color InactivePillText = Color.FromArgb(95, 105, 120);

    private static readonly Font TitleFont = new("Segoe UI", 18F, FontStyle.Bold);
    private static readonly Font SubtitleFont = new("Segoe UI", 9.5F);
    private static readonly Font GridFont = new("Segoe UI", 9F);
    private static readonly Font GridHeaderFont = new("Segoe UI Semibold", 9F);
    private static readonly Font PrimaryButtonFont = new("Segoe UI", 10F, FontStyle.Bold);
    private static readonly Font SecondaryButtonFont = new("Segoe UI", 10F);
    private static readonly Font TopBarBrandFont = new("Segoe UI Semibold", 13F);
    private static readonly Font SearchFont = new("Segoe UI", 10F);
    private static readonly Font PillFont = new("Segoe UI Semibold", 7.5F);
    private static readonly Font AvatarFont = new("Segoe UI Semibold", 11F);
    private static readonly Font ProfileInitialFont = new("Segoe UI Semibold", 24F);
    private static readonly Font ProfileRoleFont = new("Segoe UI Semibold", 8F);
    private static readonly Font ProfileEmailFont = new("Segoe UI", 11F);
    private static readonly Font NavFont = new("Segoe UI Semibold", 9.5F);
    private static readonly Font FieldFont = new("Segoe UI", 10F);
    private static readonly Font StatLabelFont = new("Segoe UI Semibold", 8F);
    private static readonly Font StatValueFont = new("Segoe UI Semibold", 22F);

    private enum WorkspacePage
    {
        Overview,
        Employees,
        Schedules,
        Attendance,
        Payroll,
        PayEmployees
    }

    private enum NavIcon
    {
        Overview,
        People,
        Clock,
        Calendar,
        Wallet,
        LogOut
    }

    private readonly HumanResourcesApiClient _api = new();

    private readonly Panel _content = new ResizeEdgePanel();
    private readonly Panel _topBar = new ResizeEdgePanel();
    private readonly Panel _sidebar = new ResizeEdgePanel();
    private readonly Panel _sidebarEdge = new();
    private readonly Panel _pageHost = new();
    private readonly Panel _overviewPage = new();
    private readonly Panel _employeesPage = new();
    private readonly Panel _attendancePage = new();
    private readonly Panel _payrollPage = new();
    private readonly Panel _payEmployeesPage = new();

    private readonly Label _title = new();
    private readonly Label _subtitle = new();
    private readonly Label _overviewHint = new();
    private readonly Label _directoryHint = new();

    private readonly SidebarNavButton _navOverview = new("Overview", NavIcon.Overview);
    private readonly SidebarNavButton _navEmployees = new("Employee directory", NavIcon.People);
    private readonly SidebarNavButton _navAttendance = new("Attendance", NavIcon.Calendar);
    private readonly SidebarNavButton _navPayroll = new("Payroll", NavIcon.Wallet);
    private readonly SidebarNavButton _navPayEmployees = new("Employees & pay", NavIcon.People);
    private readonly SidebarNavButton _navLogout = new("Log out", NavIcon.LogOut);

    private readonly CaptionButton _captionMinimize = new(CaptionGlyph.Minimize);
    private readonly CaptionButton _captionMaximize = new(CaptionGlyph.Maximize);
    private readonly CaptionButton _captionClose = new(CaptionGlyph.Close);
    private readonly AvatarButton _avatar = new();
    private readonly HeaderSearchBox _search = new("Search");
    private readonly RolePill _rolePill;

    private readonly RoundedButton _refresh = MakeSecondaryButton("Refresh");

    // Workforce overview.
    private readonly StatTile _totalTile = new("TOTAL EMPLOYEES", selectable: false);
    private readonly StatTile _activeTile = new("ACTIVE", selectable: false);
    private readonly StatTile _inactiveTile = new("INACTIVE", selectable: false);
    private readonly StatTile _departmentTile = new("DEPARTMENTS", selectable: false);
    private readonly DataGridView _departmentGrid = new();
    private readonly Label _departmentEmpty = new();

    // Employee directory.
    private readonly DataGridView _employeesGrid = new();
    private readonly ComboBox _statusFilter = new SelectBox();
    private readonly ComboBox _departmentFilter = new SelectBox();
    private readonly ComboBox _branchFilter = new SelectBox();
    private readonly Label _statusLabel = new();
    private readonly Label _departmentLabel = new();
    private readonly Label _branchLabel = new();
    private readonly Panel _statusFrame;
    private readonly Panel _departmentFrame;
    private readonly Panel _branchFrame;
    private readonly RoundedButton _addEmployee = MakePrimaryButton("Add employee");
    private readonly RoundedButton _editEmployee = MakeSecondaryButton("Edit");
    private readonly RoundedButton _viewEmployee = MakeSecondaryButton("Details");
    private readonly RoundedButton _toggleEmployee = MakeSecondaryButton("Deactivate");
    private readonly RoundedButton _previousPage = MakeSecondaryButton("Previous");
    private readonly RoundedButton _nextPage = MakeSecondaryButton("Next");

    private const int DirectoryPageSize = 50;
    private const string UnassignedDepartments = "Unassigned";

    private WorkforceOptionsDto? _options;
    private bool _branchEnabled;
    private int _pageNumber = 1;
    private int _pageCount = 1;
    private int _totalEmployees;
    private bool _suppressFilters;

    private readonly string _accountEmail;
    private readonly bool _payrollWorkspace;

    // The account card that drops down from the avatar in the header.
    private ProfilePopup? _profilePopup;
    private long _profileClosedTick;
    private bool _ignoreAvatarClick;

    private WorkspacePage _page = WorkspacePage.Overview;

    private sealed record BranchOption(Guid? Id, string Name)
    {
        public override string ToString() => Name;
    }

    public HumanResourcesForm(bool payrollWorkspace = false)
    {
        var user = ApiSession.Current?.User
            ?? throw new InvalidOperationException("Sign in before opening the workspace.");

        _payrollWorkspace = payrollWorkspace;

        ThreadFlowTheme.Apply(this);
        SuspendLayout();

        _accountEmail = user.Email;
        _rolePill = new RolePill(AccountRoleLabel);
        _statusFrame = new FieldFrame(_statusFilter);
        _departmentFrame = new FieldFrame(_departmentFilter);
        _branchFrame = new FieldFrame(_branchFilter);
        _payrollStatusFrame = new FieldFrame(_payrollStatus);

        BuildForm();

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = _payrollWorkspace
            ? $"ThreadFlow | Payroll | {user.Email}"
            : $"ThreadFlow | Human resources | {user.Email}";
        BackColor = Palette.BackgroundSecondary.Color;
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(FormWidth, FormHeight + TopBarHeight);
        StartPosition = FormStartPosition.CenterScreen;
        UpdateMaximizedBounds(Screen.PrimaryScreen ?? Screen.AllScreens[0]);
        WindowState = FormWindowState.Maximized;
        DoubleBuffered = true;

        ResumeLayout(false);
        PerformLayout();

        Load += async (_, _) =>
        {
            if (_payrollWorkspace)
            {
                ShowPage(WorkspacePage.Payroll);
                await RefreshPayrollAsync();
                return;
            }

            await RefreshAsync(announce: false);
            ShowPage(WorkspacePage.Overview);
        };
    }

    // ---- Shell ----

    private void BuildForm()
    {
        _content.SuspendLayout();
        _content.Size = new Size(FormWidth, FormHeight);
        _content.BackColor = Palette.BackgroundSecondary.Color;

        BuildSidebar();

        _title.Font = TitleFont;
        _title.ForeColor = Palette.TextPrimary.Color;
        _title.BackColor = Color.Transparent;
        _title.AutoSize = false;
        _title.TextAlign = ContentAlignment.MiddleLeft;
        _title.Location = new Point(ContentLeft, 24);
        _title.Size = new Size(480, 34);

        _subtitle.Font = SubtitleFont;
        _subtitle.ForeColor = Palette.TextSecondary.Color;
        _subtitle.BackColor = Color.Transparent;
        _subtitle.AutoSize = false;
        _subtitle.TextAlign = ContentAlignment.MiddleLeft;
        _subtitle.Location = new Point(ContentLeft, 60);
        _subtitle.Size = new Size(480, 20);

        _refresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _refresh.Size = new Size(110, 36);
        _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _refresh.Click += async (_, _) =>
        {
            if (_payrollWorkspace)
                await RefreshPayrollAsync();
            else
                await RefreshAsync(announce: true);
        };

        var contentWidth = FormWidth - ContentLeft - SideMargin;

        var headerDivider = new Panel
        {
            BackColor = BrandTints.iceBlue.Color,
            Location = new Point(ContentLeft, 92),
            Size = new Size(contentWidth, 1),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        BuildPages();

        _pageHost.Location = new Point(ContentLeft, HeaderHeight);
        _pageHost.Size = new Size(contentWidth, FormHeight - HeaderHeight);
        _pageHost.BackColor = Palette.BackgroundSecondary.Color;
        _pageHost.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        _content.Controls.AddRange([
            _sidebar, _sidebarEdge, _title, _subtitle, _refresh,
            headerDivider, _pageHost
        ]);
        _content.Dock = DockStyle.Fill;
        _content.ResumeLayout(false);

        // Order matters for docking: the Fill panel is added first, the top bar after it.
        Controls.Add(_content);
        BuildTopBar();
    }

    private void BuildTopBar()
    {
        _topBar.SuspendLayout();
        _topBar.Size = new Size(FormWidth, TopBarHeight);
        _topBar.BackColor = Palette.Primary.Color;

        var logo = new ThreadFlowLogo(32)
        {
            Location = new Point(16, (TopBarHeight - 32) / 2),
            BackColor = _topBar.BackColor
        };

        var brand = new Label
        {
            Text = "ThreadFlow",
            Font = TopBarBrandFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Location = new Point(56, 0),
            Size = new Size(104, TopBarHeight)
        };

        _rolePill.Location = new Point(164, (TopBarHeight - 22) / 2);
        _rolePill.Size = new Size(160, 22);

        _search.Size = new Size(400, 36);
        _search.SearchChanged += (_, _) => ApplySearch();

        // Keep the search box centred in the bar, clear of the brand, the avatar and the window buttons.
        void CenterSearch()
        {
            var scale = DeviceDpi / 96f;
            var margin = (int)Math.Round(16 * scale);
            var minLeft = _rolePill.Right + margin;
            var maxLeft = _topBar.Width - (int)Math.Round((46 * 3 + AvatarGap + AvatarSize) * scale) - margin - _search.Width;
            var left = Math.Clamp((_topBar.Width - _search.Width) / 2, minLeft, Math.Max(minLeft, maxLeft));
            _search.Location = new Point(left, (_topBar.Height - _search.Height) / 2);
        }

        _topBar.Resize += (_, _) => CenterSearch();
        CenterSearch();

        const int captionWidth = 46;

        // Round avatar with the first letter of the signed-in email, just left of the window buttons.
        _avatar.Text = GetInitial(_accountEmail);
        _avatar.Size = new Size(AvatarSize, AvatarSize);
        _avatar.Location = new Point(
            FormWidth - captionWidth * 3 - AvatarGap - AvatarSize,
            (TopBarHeight - AvatarSize) / 2);
        _avatar.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        // Pressing the avatar while the card is open takes focus away from the card first (which
        // closes it), so remember that here and let the click that follows just close it.
        _avatar.MouseDown += (_, _) =>
            _ignoreAvatarClick = _profilePopup is null && Environment.TickCount64 - _profileClosedTick < 200;
        _avatar.Click += (_, _) =>
        {
            if (_ignoreAvatarClick)
            {
                _ignoreAvatarClick = false;
                return;
            }

            ShowProfileCard();
        };

        var captionButtons = new[] { _captionMinimize, _captionMaximize, _captionClose };
        for (var i = 0; i < captionButtons.Length; i++)
        {
            var button = captionButtons[i];
            button.Size = new Size(captionWidth, TopBarHeight);
            button.Location = new Point(FormWidth - captionWidth * (captionButtons.Length - i), 0);
            button.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        }

        _captionMinimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
        _captionMaximize.Click += (_, _) => ToggleMaximize();
        _captionClose.Click += (_, _) => Close();

        // Dragging the bar moves the window; double-click maximizes / restores.
        foreach (Control draggable in new Control[] { _topBar, logo, brand, _rolePill })
        {
            draggable.MouseDown += TopBarMouseDown;
            draggable.DoubleClick += (_, _) => ToggleMaximize();
        }

        _topBar.Controls.AddRange([logo, brand, _rolePill, _search, _avatar, .. captionButtons]);
        _search.Visible = !_payrollWorkspace;
        _topBar.Dock = DockStyle.Top;
        _topBar.ResumeLayout(false);
        Controls.Add(_topBar);
    }

    private void BuildSidebar()
    {
        _sidebar.Location = Point.Empty;
        _sidebar.Size = new Size(SidebarWidth, FormHeight);
        _sidebar.BackColor = SidebarBackColor;
        _sidebar.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;

        var navItems = _payrollWorkspace
            ? new[] { _navPayroll, _navPayEmployees }
            : new[] { _navOverview, _navEmployees, _navSchedules, _navAttendance };
        for (var i = 0; i < navItems.Length; i++)
        {
            var item = navItems[i];
            item.Location = new Point(0, 16 + i * (NavItemHeight + 4));
            item.Size = new Size(SidebarWidth, NavItemHeight);
            item.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        }

        if (_payrollWorkspace)
        {
            _navPayroll.Click += async (_, _) =>
            {
                ShowPage(WorkspacePage.Payroll);
                await RefreshPayrollAsync();
            };
            _navPayEmployees.Click += async (_, _) =>
            {
                ShowPage(WorkspacePage.PayEmployees);
                await RefreshPayEmployeesAsync();
            };
        }
        else
        {
            _navOverview.Click += async (_, _) =>
            {
                ShowPage(WorkspacePage.Overview);
                await RefreshAsync(announce: false);
            };
            _navEmployees.Click += (_, _) => ShowPage(WorkspacePage.Employees);
            _navSchedules.Click += async (_, _) =>
            {
                ShowPage(WorkspacePage.Schedules);
                await RefreshWorkSchedulesAsync();
            };
            _navAttendance.Click += async (_, _) =>
            {
                ShowPage(WorkspacePage.Attendance);
                await RefreshAttendanceAsync();
            };
        }

        _navLogout.Click += (_, _) => LogOut();

        var navDivider = new Panel
        {
            BackColor = SidebarDividerColor,
            Location = new Point(16, FormHeight - 80),
            Size = new Size(SidebarWidth - 32, 1),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };

        _navLogout.Location = new Point(0, FormHeight - 68);
        _navLogout.Size = new Size(SidebarWidth, NavItemHeight);
        _navLogout.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        _sidebar.Controls.AddRange([.. navItems, navDivider, _navLogout]);

        _sidebarEdge.Location = new Point(SidebarWidth, 0);
        _sidebarEdge.Size = new Size(1, FormHeight);
        _sidebarEdge.BackColor = SidebarBackColor; // no visible edge, like the other workspaces
        _sidebarEdge.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
    }

    private void BuildPages()
    {
        if (_payrollWorkspace)
        {
            BuildPayrollPage();
            BuildPayEmployeesPage();
            _pageHost.Controls.AddRange([_payrollPage, _payEmployeesPage]);
            return;
        }

        BuildOverviewPage();
        BuildEmployeesPage();
        BuildWorkSchedulesPage();
        BuildAttendancePage();
        _pageHost.Controls.AddRange([_overviewPage, _employeesPage, _schedulesPage, _attendancePage]);
    }

    private void BuildOverviewPage()
    {
        PreparePage(_overviewPage);

        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 176,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = Padding.Empty
        };
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var i = 0; i < 4; i++)
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

        var tiles = new[] { _totalTile, _activeTile, _inactiveTile, _departmentTile };
        for (var i = 0; i < tiles.Length; i++)
        {
            var tile = tiles[i];
            tile.Dock = DockStyle.Fill;
            tile.Margin = new Padding(i == 0 ? 0 : 8, 0, i == tiles.Length - 1 ? 0 : 8, 0);
            stats.Controls.Add(tile, i, 0);
        }

        var heading = new Label();
        heading.Text = "HEADCOUNT BY DEPARTMENT";
        StyleSectionHeading(heading);

        StyleGrid(_departmentGrid);
        ConfigureDepartmentGrid();
        StyleEmptyState(_departmentEmpty, "No employees yet.");

        var card = MakeDetailCard(_departmentGrid, _departmentEmpty);
        _overviewHint.Text = "Loading the workforce…";

        AddPage(_overviewPage, card, MakeFooter(_overviewHint));
        _overviewPage.Controls.Add(heading);
        _overviewPage.Controls.Add(stats);
    }

    private void BuildEmployeesPage()
    {
        PreparePage(_employeesPage);

        _statusFilter.Items.AddRange(["All statuses", "Active", "Inactive"]);
        _statusFilter.SelectedIndex = 0;
        _departmentFilter.Items.Add("All departments");
        _departmentFilter.SelectedIndex = 0;
        _branchFilter.Items.Add(new BranchOption(null, "All branches"));
        _branchFilter.SelectedIndex = 0;

        var filters = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = Palette.BackgroundSecondary.Color
        };

        var statusWidth = _branchEnabled ? 150 : 190;
        var departmentWidth = _branchEnabled ? 210 : 260;
        filters.Controls.AddRange(MakeField(_statusLabel, "Status", _statusFrame, new Point(0, 0), statusWidth));
        filters.Controls.AddRange(MakeField(
            _departmentLabel, "Department", _departmentFrame, new Point(statusWidth + 16, 0), departmentWidth));

        _branchLabel.Visible = false;
        _branchFrame.Visible = false;
        _branchFrame.Location = new Point(statusWidth + departmentWidth + 32, 22);
        _branchFrame.Size = new Size(200, ButtonHeight);
        _branchLabel.Text = "Branch";
        _branchLabel.Location = new Point(_branchFrame.Left, 0);
        filters.Controls.AddRange([_branchLabel, _branchFrame]);

        _statusFilter.SelectedIndexChanged += async (_, _) => { await ReloadDirectoryAsync(); };
        _departmentFilter.SelectedIndexChanged += async (_, _) => { await ReloadDirectoryAsync(); };
        _branchFilter.SelectedIndexChanged += async (_, _) => { await ReloadDirectoryAsync(); };

        StyleGrid(_employeesGrid);
        ConfigureEmployeesGrid();
        _employeesGrid.SelectionChanged += (_, _) => UpdateEmployeeActions();
        _employeesGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0) await ShowEmployeeDetailsAsync();
        };

        _addEmployee.Size = new Size(150, ButtonHeight);
        _editEmployee.Size = new Size(94, ButtonHeight);
        _viewEmployee.Size = new Size(94, ButtonHeight);
        _toggleEmployee.Size = new Size(112, ButtonHeight);
        _previousPage.Size = new Size(84, ButtonHeight);
        _nextPage.Size = new Size(84, ButtonHeight);

        _addEmployee.Click += async (_, _) => await AddEmployeeAsync();
        _editEmployee.Click += async (_, _) => await EditSelectedEmployeeAsync();
        _viewEmployee.Click += async (_, _) => await ShowEmployeeDetailsAsync();
        _toggleEmployee.Click += async (_, _) => await ToggleSelectedEmployeeAsync();
        _previousPage.Click += async (_, _) =>
        {
            if (_pageNumber <= 1)
                return;
            _pageNumber--;
            await LoadDirectoryAsync();
        };
        _nextPage.Click += async (_, _) =>
        {
            if (_pageNumber >= _pageCount)
                return;
            _pageNumber++;
            await LoadDirectoryAsync();
        };

        _directoryHint.Text = "Loading employees…";

        var card = MakeGridCard(_employeesGrid);
        AddPage(
            _employeesPage,
            card,
            MakeFooter(
                _directoryHint,
                _addEmployee,
                _editEmployee,
                _viewEmployee,
                _toggleEmployee,
                _nextPage,
                _previousPage));

        // The filter strip docks above the table card, so it is added after the page is built.
        _employeesPage.Controls.Add(filters);
    }

    private Control[] MakeField(Label label, string text, Control frame, Point location, int width)
    {
        label.Text = text;
        label.Font = GridHeaderFont;
        label.ForeColor = Palette.TextPrimary.Color;
        label.BackColor = Color.Transparent;
        label.AutoSize = true;
        label.Location = location;
        frame.Location = new Point(location.X, location.Y + 22);
        frame.Size = new Size(width, ButtonHeight);
        return [label, frame];
    }

    private void PreparePage(Panel page)
    {
        page.Dock = DockStyle.Fill;
        page.BackColor = Palette.BackgroundSecondary.Color;
        page.Visible = false;
    }

    private static void AddPage(Panel page, Panel card, Panel footer)
    {
        // The Fill card is added first so the footer docks to the bottom before it fills the rest.
        page.Controls.Add(card);
        page.Controls.Add(footer);
    }

    private static Panel MakeGridCard(DataGridView grid)
    {
        grid.Dock = DockStyle.Fill;
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = Padding.Empty
        };
        card.Controls.Add(grid);
        return card;
    }

    private static Panel MakeDetailCard(DataGridView grid, Label emptyState)
    {
        var card = MakeGridCard(grid);
        emptyState.Dock = DockStyle.Fill;
        card.Controls.Add(emptyState);
        return card;
    }

    private static void StyleEmptyState(Label label, string message)
    {
        label.Text = message;
        label.Font = SubtitleFont;
        label.ForeColor = Palette.TextSecondary.Color;
        label.BackColor = Palette.BackgroundSecondary.Color;
        label.AutoSize = false;
        label.TextAlign = ContentAlignment.MiddleCenter;
        label.Padding = new Padding(16);
        label.Visible = false;
    }

    private static void StyleSectionHeading(Label label)
    {
        label.Dock = DockStyle.Top;
        label.Height = 28;
        label.Font = StatLabelFont;
        label.ForeColor = Palette.TextSecondary.Color;
        label.BackColor = Color.Transparent;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Padding = new Padding(2, 0, 0, 0);
    }

    /// <summary>
    /// The strip under every table: a short message on the left and that page's actions on the
    /// right (the first button passed in ends up right-most).
    /// </summary>
    private static Panel MakeFooter(Label hint, params RoundedButton[] buttons)
    {
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = FooterHeight,
            BackColor = Palette.BackgroundSecondary.Color
        };

        hint.Font = SubtitleFont;
        hint.ForeColor = Palette.TextSecondary.Color;
        hint.BackColor = Palette.BackgroundSecondary.Color;
        hint.AutoSize = false;
        hint.AutoEllipsis = true;
        hint.Dock = DockStyle.Fill;
        hint.TextAlign = ContentAlignment.MiddleLeft;
        hint.Padding = new Padding(4, 0, 12, 0);
        hint.Margin = Padding.Empty;

        var buttonRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Anchor = AnchorStyles.Right
        };
        foreach (var button in buttons)
        {
            button.Margin = new Padding(12, 0, 0, 0);
            buttonRow.Controls.Add(button);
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
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.Controls.Add(hint, 0, 0);
        table.Controls.Add(buttonRow, 1, 0);

        var divider = new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = BrandTints.iceBlue.Color
        };

        footer.Controls.Add(table);
        footer.Controls.Add(divider);
        return footer;
    }

    // ---- Tables ----

    private void StyleGrid(DataGridView grid)
    {
        // No row is highlighted until one is clicked, and clicking away drops it.
        GridSelection.Enable(grid);

        grid.BackgroundColor = Palette.BackgroundSecondary.Color;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.GridColor = TableLineColor;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Palette.BackgroundSecondary.Color;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Palette.BackgroundSecondary.Color;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.Font = GridHeaderFont;
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(12, 0, 12, 0);
        grid.ColumnHeadersHeight = 40;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

        grid.DefaultCellStyle.BackColor = Palette.BackgroundSecondary.Color;
        grid.DefaultCellStyle.ForeColor = Color.Black;
        grid.DefaultCellStyle.SelectionBackColor = TableRowHighlightColor;
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        grid.DefaultCellStyle.Font = GridFont;
        grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.DefaultCellStyle.Padding = new Padding(12, 8, 12, 8);

        grid.RowTemplate.Height = 40;
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.Font = GridFont;
        grid.AutoGenerateColumns = false;
        grid.AllowUserToOrderColumns = true;
        grid.ShowCellToolTips = true;
        grid.ScrollBars = ScrollBars.Both;

        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex].Name == StatusColumn)
            {
                PaintStatusPill(grid, e);
                return;
            }

            if (e.RowIndex != -1 || e.ColumnIndex < 0)
                return;

            e.Paint(e.ClipBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.Border);

            using var linePen = new Pen(TableHeaderLineColor);
            e.Graphics!.DrawLine(
                linePen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);

            if (e.ColumnIndex < grid.Columns.Count - 1)
            {
                var inset = e.CellBounds.Height / 4;
                using var dividerPen = new Pen(TableLineColor);
                e.Graphics.DrawLine(
                    dividerPen, e.CellBounds.Right - 1, e.CellBounds.Top + inset,
                    e.CellBounds.Right - 1, e.CellBounds.Bottom - inset);
            }

            e.Handled = true;
        };
        grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
                e.ToolTipText = Convert.ToString(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
        };
        grid.DataBindingComplete += (_, _) => SizeColumnsToContent(grid);
    }

    private void ConfigureEmployeesGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_employeesGrid, nameof(EmployeeProfileDto.EmployeeNumber), "Employee no.", fit, 130, 110);
        AddGridColumn(_employeesGrid, nameof(EmployeeProfileDto.FullName), "Employee", fill, 220, 160, wrap: true);
        AddGridColumn(_employeesGrid, nameof(EmployeeProfileDto.DepartmentLabel), "Department", fit, 140, 110);
        AddGridColumn(_employeesGrid, nameof(EmployeeProfileDto.JobTitle), "Job title", fill, 180, 130, wrap: true);
        AddGridColumn(_employeesGrid, nameof(EmployeeProfileDto.EmploymentType), "Employment type", fit, 140, 110);
        AddGridColumn(_employeesGrid, nameof(EmployeeProfileDto.HireDate), "Hire date", fit, 120, 100, format: "d");
        AddGridColumn(_employeesGrid, nameof(EmployeeProfileDto.Status), StatusColumn, fit, 100, 90);
    }

    private void ConfigureDepartmentGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_departmentGrid, nameof(DepartmentHeadcountDto.Department), "Department", fill, 280, 180);
        AddGridColumn(_departmentGrid, nameof(DepartmentHeadcountDto.Active), "Active", fit, 110, 100, format: "N0", alignRight: true);
        AddGridColumn(_departmentGrid, nameof(DepartmentHeadcountDto.Inactive), "Inactive", fit, 110, 100, format: "N0", alignRight: true);
        AddGridColumn(_departmentGrid, nameof(DepartmentHeadcountDto.Total), "Total", fit, 110, 100, format: "N0", alignRight: true);
    }

    /// <summary>Adds the branch column only for Medium-plan tenants.</summary>
    private void ApplyBranchColumn()
    {
        if (!_branchEnabled)
            return;
        if (_employeesGrid.Columns[nameof(EmployeeProfileDto.BranchName)] is not null)
            return;

        AddGridColumn(
            _employeesGrid,
            nameof(EmployeeProfileDto.BranchName),
            "Branch",
            DataGridViewAutoSizeColumnMode.Fill,
            140,
            110);
    }

    private void AddGridColumn(
        DataGridView grid,
        string property,
        string title,
        DataGridViewAutoSizeColumnMode sizeMode,
        int fillWeight,
        int minimumWidth,
        string? format = null,
        bool wrap = false,
        bool alignRight = false)
    {
        var alignment = alignRight
            ? DataGridViewContentAlignment.MiddleRight
            : DataGridViewContentAlignment.MiddleLeft;

        var column = new DataGridViewTextBoxColumn
        {
            DataPropertyName = property,
            HeaderText = title,
            Name = property,
            AutoSizeMode = sizeMode,
            FillWeight = fillWeight,
            MinimumWidth = (int)Math.Round(minimumWidth * DeviceDpi / 96f),
            SortMode = DataGridViewColumnSortMode.Automatic,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Format = format ?? string.Empty,
                FormatProvider = format == "C2" ? TenantCurrencyFormatter.Culture : null,
                WrapMode = wrap ? DataGridViewTriState.True : DataGridViewTriState.False,
                Alignment = alignment
            }
        };
        column.HeaderCell.Style.Alignment = alignment;
        grid.Columns.Add(column);
    }

    /// <summary>
    /// Makes sure nothing in the table is ever cut off. Every column fills the available width,
    /// but can never be narrower than its header title and its longest unbreakable piece of
    /// content. If the window is too narrow, the table scrolls sideways instead of truncating.
    /// </summary>
    private void SizeColumnsToContent(DataGridView grid)
    {
        var scale = DeviceDpi / 96f;
        var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
        var cellFont = grid.DefaultCellStyle.Font ?? grid.Font;
        var cellPadding = grid.DefaultCellStyle.Padding.Horizontal;
        var headerPadding = grid.ColumnHeadersDefaultCellStyle.Padding.Horizontal;
        var sortGlyph = (int)Math.Round(14 * scale);

        var slack = (int)Math.Round(16 * scale);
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

            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column.MinimumWidth = Math.Max(headerWidth, contentMinimum);
            column.FillWeight = Math.Max(1, Math.Min(idealWidth, (int)Math.Round(240 * scale)));
        }
    }

    private void PaintStatusPill(DataGridView grid, DataGridViewCellPaintingEventArgs e)
    {
        e.Paint(e.ClipBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
        e.Handled = true;

        var text = Convert.ToString(e.FormattedValue) ?? string.Empty;
        if (text.Length == 0 || e.Graphics is not { } g)
            return;

        var scale = DeviceDpi / 96f;
        var (pillBack, pillText) = StatusPillColors(text);
        var textSize = TextRenderer.MeasureText(
            g, text, GridHeaderFont, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var width = textSize.Width + (int)Math.Round(20 * scale);
        var height = (int)Math.Round(22 * scale);
        var bounds = new Rectangle(
            e.CellBounds.Left + (int)Math.Round(10 * scale),
            e.CellBounds.Top + (e.CellBounds.Height - height) / 2,
            width,
            height);

        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = RoundedRectangle(bounds, bounds.Height / 2))
        using (var fill = new SolidBrush(pillBack))
        {
            g.FillPath(fill, path);
        }

        g.Restore(state);
        TextRenderer.DrawText(
            g,
            text,
            GridHeaderFont,
            bounds,
            pillText,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding);
    }

    private static (Color Back, Color Text) StatusPillColors(string status) =>
        string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase)
            ? (ActivePillBack, ActivePillText)
            : (InactivePillBack, InactivePillText);

    // ---- Data ----

    private async Task RefreshAsync(bool announce)
    {
        try
        {
            var context = await _api.GetContextAsync();
            _options = await _api.GetOptionsAsync();

            if (context.BranchEnabled != _branchEnabled)
            {
                _branchEnabled = context.BranchEnabled;
                ApplyBranchControls(context.BranchEnabled);
            }

            PopulateFilters();
            await LoadDirectoryAsync();
            await LoadSummaryAsync();
            if (announce)
                _overviewHint.Text = $"Updated {DateTime.Now:t}. {_overviewHint.Text}";
        }
        catch (Exception exception)
        {
            SetHint(_overviewHint, exception.Message, isError: true);
            SetHint(_directoryHint, exception.Message, isError: true);
        }
    }

    /// <summary>Branch controls exist only on Medium plans; a Small tenant never sees them.</summary>
    private void ApplyBranchControls(bool branchEnabled)
    {
        _branchLabel.Visible = branchEnabled;
        _branchFrame.Visible = branchEnabled;
        if (branchEnabled)
            ApplyBranchColumn();
    }

    private void PopulateFilters()
    {
        if (_options is null)
            return;

        // Rebuilding the lists fires SelectedIndexChanged; the page is reloaded once afterwards.
        _suppressFilters = true;
        try
        {
            _departmentFilter.Items.Clear();
            _departmentFilter.Items.Add("All departments");
            foreach (var department in _options.Departments)
                _departmentFilter.Items.Add(department);
            // Employees with no department are still listed, under their own filter value.
            _departmentFilter.Items.Add(UnassignedDepartments);
            _departmentFilter.SelectedIndex = 0;

            _branchFilter.Items.Clear();
            _branchFilter.Items.Add(new BranchOption(null, "All branches"));
            foreach (var branch in _options.Branches)
                _branchFilter.Items.Add(new BranchOption(branch.Id, branch.Name));
            _branchFilter.SelectedIndex = 0;
        }
        finally
        {
            _suppressFilters = false;
        }
    }

    /// <summary>
    /// Loads one page of the directory. Search and filters run on the server, so a large
    /// workforce is paged instead of being cut off at a fixed row limit.
    /// </summary>
    private async Task LoadDirectoryAsync()
    {
        try
        {
            var status = _statusFilter.SelectedItem as string;
            var department = _departmentFilter.SelectedItem as string;
            var branchId = (_branchFilter.SelectedItem as BranchOption)?.Id;
            var unassigned = department == UnassignedDepartments;

            var page = await _api.GetEmployeesAsync(
                _search.SearchText,
                status is null or "All statuses" ? null : status,
                branchId,
                department is null or "All departments" || unassigned ? null : department,
                unassigned,
                _pageNumber,
                DirectoryPageSize);

            _pageNumber = page.Page;
            _pageCount = page.TotalPages;
            _totalEmployees = page.TotalCount;
            _employeesGrid.DataSource = new BindingList<EmployeeProfileDto>(page.Items);

            UpdateDirectoryHint();
            UpdateEmployeeActions();
            UpdatePageButtons();
        }
        catch (Exception exception)
        {
            SetHint(_directoryHint, exception.Message, isError: true);
        }
    }

    private async Task ReloadDirectoryAsync()
    {
        if (_suppressFilters)
            return;

        _pageNumber = 1;
        await LoadDirectoryAsync();
    }

    private void UpdateDirectoryHint()
    {
        if (_totalEmployees == 0)
        {
            SetHint(
                _directoryHint,
                _options is null ? "Loading employees…" : "No employee records yet. Add the first one.",
                isError: false);
            return;
        }

        var first = (_pageNumber - 1) * DirectoryPageSize + 1;
        var last = Math.Min(_pageNumber * DirectoryPageSize, _totalEmployees);
        SetHint(
            _directoryHint,
            $"Showing {first:N0}–{last:N0} of {_totalEmployees:N0} employee(s). Double-click for details.",
            isError: false);
    }

    private void UpdatePageButtons()
    {
        _previousPage.Enabled = _pageNumber > 1;
        _nextPage.Enabled = _pageNumber < _pageCount;
    }

    /// <summary>Company-wide headcount for the overview, independent of the directory page.</summary>
    private async Task LoadSummaryAsync()
    {
        try
        {
            var summary = await _api.GetSummaryAsync();

            _totalTile.Value = summary.Total.ToString("N0");
            _activeTile.Value = summary.Active.ToString("N0");
            _inactiveTile.Value = summary.Inactive.ToString("N0");
            _departmentTile.Value = summary.Departments.Count.ToString("N0");

            _departmentGrid.DataSource = new BindingList<DepartmentHeadcountDto>(summary.Departments);
            _departmentEmpty.Visible = summary.Departments.Count == 0;
            SetHint(
                _overviewHint,
                summary.Total == 0
                    ? "No employee records yet. Add the first one from the employee directory."
                    : $"{summary.Total:N0} employee(s) · {summary.Active:N0} active · {summary.Inactive:N0} inactive.",
                isError: false);
        }
        catch (Exception exception)
        {
            SetHint(_overviewHint, exception.Message, isError: true);
        }
    }

    private async void ApplySearch()
    {
        if (_page == WorkspacePage.Employees)
            await ReloadDirectoryAsync();
    }

    private void UpdateEmployeeActions()
    {
        var selected = SelectedEmployee() is not null;
        _editEmployee.Enabled = selected;
        _viewEmployee.Enabled = selected;
        _toggleEmployee.Enabled = selected;
        if (selected)
            _toggleEmployee.Text = string.Equals(
                SelectedEmployee()!.Status, "Active", StringComparison.OrdinalIgnoreCase)
                ? "Deactivate"
                : "Reactivate";
    }

    private EmployeeProfileDto? SelectedEmployee() =>
        _employeesGrid.CurrentRow?.DataBoundItem as EmployeeProfileDto;

    private async Task AddEmployeeAsync()
    {
        if (_options is null)
            return;

        using var dialog = new EmployeeEditorDialog(
            "Add employee",
            "Employee records are separate from login accounts.",
            _options,
            existing: null,
            saveAsync: command => SaveEmployeeAsync(command));
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        await LoadDirectoryAsync();
        await LoadSummaryAsync();
    }

    private async Task EditSelectedEmployeeAsync()
    {
        if (SelectedEmployee() is not { } employee)
            return;

        await EditEmployeeAsync(employee);
    }

    /// <summary>Opens the editor for one known record, then refreshes the directory it came from.</summary>
    private async Task EditEmployeeAsync(EmployeeProfileDto employee)
    {
        if (_options is null)
            return;

        using var dialog = new EmployeeEditorDialog(
            "Edit employee",
            $"{employee.EmployeeNumber} · {employee.FullName}",
            _options,
            employee,
            saveAsync: command => SaveEmployeeAsync(command, employee.Id));
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        await LoadDirectoryAsync();
        await LoadSummaryAsync();
    }

    private async Task<string?> SaveEmployeeAsync(SaveEmployeeDto command, Guid? employeeId = null)
    {
        try
        {
            if (employeeId is Guid id)
                await _api.UpdateEmployeeAsync(id, command);
            else
                await _api.CreateEmployeeAsync(command);
            return null;
        }
        catch (Exception exception)
        {
            return exception.Message;
        }
    }

    /// <summary>
    /// The directory is the only place an employee's status changes. Deactivating asks for the
    /// effective last day first; reactivating clears it again through the same API call.
    /// </summary>
    private async Task ToggleSelectedEmployeeAsync()
    {
        if (SelectedEmployee() is not { } employee)
            return;

        if (string.Equals(employee.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            DateTime endDate;
            using (var dialog = new DeactivateEmployeeDialog(employee))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                endDate = dialog.EffectiveDate;
            }

            await ApplyEmployeeStatusAsync(employee, "Inactive", endDate);
            return;
        }

        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Reactivate employee",
            $"{employee.FullName} will appear as active again and the end date on the record is " +
            "cleared. The change is recorded in the employee history.",
            "Reactivate"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        await ApplyEmployeeStatusAsync(employee, "Active", null);
    }

    private async Task ApplyEmployeeStatusAsync(
        EmployeeProfileDto employee,
        string status,
        DateTime? endDate)
    {
        try
        {
            await _api.SetStatusAsync(employee.Id, status, endDate);
            await LoadDirectoryAsync();
            await LoadSummaryAsync();
        }
        catch (Exception exception)
        {
            SetHint(_directoryHint, exception.Message, isError: true);
        }
    }

    private async Task ShowEmployeeDetailsAsync()
    {
        if (SelectedEmployee() is not { } employee)
            return;

        bool openHistory;
        bool openEditor;
        using (var dialog = new EmployeeDetailsDialog(employee))
        {
            dialog.ShowDialog(this);
            openHistory = dialog.OpenHistory;
            openEditor = dialog.OpenEditor;
        }

        if (openHistory)
        {
            await ShowHistoryAsync(employee);
            return;
        }

        // The record travels with the request. Re-reading the grid selection here would fail:
        // the click-away rule clears it once focus moves to the card.
        if (openEditor)
            await EditEmployeeAsync(employee);
    }

    private async Task ShowHistoryAsync(EmployeeProfileDto employee)
    {
        try
        {
            var history = await _api.GetHistoryAsync(employee.Id);
            using var dialog = new EmployeeHistoryDialog(employee, history);
            dialog.ShowDialog(this);
        }
        catch (Exception exception)
        {
            SetHint(_directoryHint, exception.Message, isError: true);
        }
    }

    // ---- Navigation ----

    private void ShowPage(WorkspacePage page)
    {
        _page = page;
        _navOverview.Active = page == WorkspacePage.Overview;
        _navEmployees.Active = page == WorkspacePage.Employees;
        _navSchedules.Active = page == WorkspacePage.Schedules;
        _navAttendance.Active = page == WorkspacePage.Attendance;
        _navPayroll.Active = page == WorkspacePage.Payroll;
        _navPayEmployees.Active = page == WorkspacePage.PayEmployees;
        _overviewPage.Visible = page == WorkspacePage.Overview;
        _employeesPage.Visible = page == WorkspacePage.Employees;
        _schedulesPage.Visible = page == WorkspacePage.Schedules;
        _attendancePage.Visible = page == WorkspacePage.Attendance;
        _payrollPage.Visible = page == WorkspacePage.Payroll;
        _payEmployeesPage.Visible = page == WorkspacePage.PayEmployees;

        switch (page)
        {
            case WorkspacePage.Overview:
                _title.Text = "Workforce overview";
                _subtitle.Text = _branchEnabled
                    ? "Headcount across every branch."
                    : "Headcount at a glance.";
                _search.PlaceholderText = "Search the workforce";
                break;
            case WorkspacePage.Schedules:
                _title.Text = "Work schedules";
                _subtitle.Text = "Define working hours once and assign them to any number of employees.";
                _search.PlaceholderText = "Search work schedules";
                break;
            case WorkspacePage.Attendance:
                _title.Text = "Attendance";
                _subtitle.Text = _branchEnabled
                    ? "Record daily attendance and actual hours for your assigned branch."
                    : "Record daily attendance and actual hours for the company.";
                _search.PlaceholderText = "Search attendance";
                break;
            case WorkspacePage.Payroll:
                _title.Text = "Payroll";
                _subtitle.Text = "Prepare runs, apply effective-dated rules and record payment.";
                _search.PlaceholderText = "Search payroll runs";
                break;
            case WorkspacePage.PayEmployees:
                _title.Text = "Employees & pay";
                _subtitle.Text = "Set pay basis and maintain effective-dated pay history.";
                _search.PlaceholderText = "Search employees";
                break;
            default:
                _title.Text = "Employee directory";
                _subtitle.Text = "Search, add and update employee records.";
                _search.PlaceholderText = "Search employees";
                break;
        }

        // Each page starts with an empty search so no filter leaks across pages.
        if (!_payrollWorkspace)
        {
            _search.SetSearchText(string.Empty);
            ApplySearch();
        }
    }

    private void ShowProfileCard()
    {
        if (_profilePopup is not null)
            return;

        var scale = DeviceDpi / 96f;
        var popup = new ProfilePopup(GetInitial(_accountEmail), _accountEmail, AccountRoleLabel, scale);

        var anchor = _avatar.RectangleToScreen(_avatar.ClientRectangle);
        var area = Screen.FromControl(_avatar).WorkingArea;
        var left = Math.Clamp(anchor.Right - popup.Width, area.Left, Math.Max(area.Left, area.Right - popup.Width));
        var top = anchor.Bottom + (int)Math.Round(4 * scale);
        popup.Location = new Point(left, top);

        popup.FormClosed += (_, _) =>
        {
            _profilePopup = null;
            _profileClosedTick = Environment.TickCount64;
            _avatar.Open = false;
        };

        _profilePopup = popup;
        _avatar.Open = true;
        popup.Show(this);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Ctrl+K jumps to the search box.
        if (keyData == (Keys.Control | Keys.K))
        {
            _search.FocusInput();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void LogOut()
    {
        using (var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Log out",
            "Are you sure you want to log out?",
            "Log out"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        Hide();

        using var welcome = new WelcomeForm();
        if (welcome.ShowDialog() != DialogResult.OK || ApiSession.Current is null)
        {
            Close();
            return;
        }

        // Open the workspace for the account that just signed in, then close this
        // (hidden) workspace once that one closes so the app still exits normally.
        Form workspace = Program.CreateWorkspaceForCurrentUser();
        workspace.FormClosed += (_, _) => Close();
        workspace.Show();
    }

    private static void SetHint(Label label, string text, bool isError)
    {
        label.Text = text;
        label.ForeColor = isError ? ErrorTextColor : Palette.TextSecondary.Color;
    }

    private static string GetInitial(string email)
    {
        var trimmed = email.Trim();
        return trimmed.Length == 0 ? "?" : char.ToUpperInvariant(trimmed[0]).ToString();
    }

    private static Color Lighten(Color color, float amount) => Color.FromArgb(
        color.R + (int)((255 - color.R) * amount),
        color.G + (int)((255 - color.G) * amount),
        color.B + (int)((255 - color.B) * amount));

    // ---- Borderless window plumbing ----

    private const int WmNcHitTest = 0x84;
    private const int WmNcLButtonDown = 0xA1;
    private const int HtClient = 1;
    private const int HtCaption = 2;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13, HtTopRight = 14;
    private const int HtBottom = 15, HtBottomLeft = 16, HtBottomRight = 17;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    protected override CreateParams CreateParams
    {
        get
        {
            // WS_MINIMIZEBOX lets the taskbar button minimize and restore a borderless window.
            var parameters = base.CreateParams;
            parameters.Style |= 0x00020000;
            return parameters;
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg != WmNcHitTest || (int)m.Result != HtClient || WindowState != FormWindowState.Normal)
            return;

        // Resize from the window edges and corners.
        var screenPoint = new Point(
            (short)(m.LParam.ToInt64() & 0xFFFF),
            (short)((m.LParam.ToInt64() >> 16) & 0xFFFF));
        var point = PointToClient(screenPoint);
        var grip = (int)Math.Round(6 * DeviceDpi / 96f);

        var left = point.X < grip;
        var right = point.X >= ClientSize.Width - grip;
        var top = point.Y < grip;
        var bottom = point.Y >= ClientSize.Height - grip;

        if (top && left) m.Result = HtTopLeft;
        else if (top && right) m.Result = HtTopRight;
        else if (bottom && left) m.Result = HtBottomLeft;
        else if (bottom && right) m.Result = HtBottomRight;
        else if (left) m.Result = HtLeft;
        else if (right) m.Result = HtRight;
        else if (top) m.Result = HtTop;
        else if (bottom) m.Result = HtBottom;
    }

    private void TopBarMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, WmNcLButtonDown, HtCaption, 0);
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized;

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _captionMaximize.Glyph = WindowState == FormWindowState.Maximized
            ? CaptionGlyph.Restore
            : CaptionGlyph.Maximize;
    }

    private void UpdateMaximizedBounds(Screen screen)
    {
        var area = screen.WorkingArea;
        MaximizedBounds = new Rectangle(area.Left, area.Top, area.Width, area.Height);
    }

    // ---- Control factories ----

    // Filled button: the one main action on the screen.
    private static RoundedButton MakePrimaryButton(string text) => new(
        back: Palette.Primary.Color,
        hoverBack: BrandShades.royalBlue.Color,
        pressedBack: BrandShades.deepBlue.Color,
        textColor: Palette.BackgroundSecondary.Color,
        border: null)
    {
        Text = text,
        Font = PrimaryButtonFont
    };

    // Outlined button: a real option, but quieter than the main action.
    private static RoundedButton MakeSecondaryButton(string text) => new(
        back: Palette.BackgroundSecondary.Color,
        hoverBack: Palette.BackgroundPrimary.Color,
        pressedBack: BrandTints.iceBlue.Color,
        textColor: Palette.Primary.Color,
        border: Palette.Primary.Color)
    {
        Text = text,
        Font = SecondaryButtonFont
    };

    // ---- Controls ----

    /// <summary>
    /// A normal Button that paints itself with smooth rounded corners. Works with Click, Enabled
    /// and keyboard focus like any other Button.
    /// </summary>
    private sealed class RoundedButton : Button
    {
        private readonly Color _back;
        private readonly Color _hoverBack;
        private readonly Color _pressedBack;
        private readonly Color _text;
        private readonly Color? _border;
        private bool _hover;
        private bool _pressed;

        public RoundedButton(
            Color back, Color hoverBack, Color pressedBack, Color textColor, Color? border)
        {
            _back = back;
            _hoverBack = hoverBack;
            _pressedBack = pressedBack;
            _text = textColor;
            _border = border;
            BackColor = back;
            ForeColor = textColor;
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }

            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var parentBack = Parent?.BackColor ?? BackColor;
            g.Clear(parentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var radius = (int)Math.Round(8 * DeviceDpi / 96f);
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            var fillColor = !Enabled
                ? Blend(_back, parentBack, 0.5f)
                : _pressed ? _pressedBack : _hover ? _hoverBack : _back;
            var textColor = Enabled ? _text : Blend(_text, parentBack, 0.5f);

            using var path = RoundedRectangle(bounds, radius);
            using (var fill = new SolidBrush(fillColor))
            {
                g.FillPath(fill, path);
                if (_border is { } borderColor)
                {
                    using var pen = new Pen(Enabled ? borderColor : Blend(borderColor, parentBack, 0.5f));
                    g.DrawPath(pen, path);
                }
            }

            // Keyboard focus cue (shown when the user navigates with Tab).
            if (Focused && ShowFocusCues && Enabled)
            {
                var inset = (int)Math.Round(4 * DeviceDpi / 96f);
                var ringBounds = Rectangle.Inflate(bounds, -inset, -inset);
                using var ring = RoundedRectangle(ringBounds, Math.Max(2, radius - inset));
                using var ringPen = new Pen(Color.FromArgb(150, _text), 1f);
                g.DrawPath(ringPen, ring);
            }

            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);
        }

        private static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
            (int)Math.Round(from.R + (to.R - from.R) * amount),
            (int)Math.Round(from.G + (to.G - from.G) * amount),
            (int)Math.Round(from.B + (to.B - from.B) * amount));
    }

    // ---- Dialogs ----

    /// <summary>
    /// Add / edit employee card: the same heading, divider and footer as the other dialogs, with
    /// fields laid out two to a row. A body taller than the screen scrolls instead of pushing the
    /// footer off screen. Save runs the supplied action; an error keeps the card open.
    /// </summary>
    private sealed class EmployeeEditorDialog : Form
    {
        private const int DialogWidth = 720;
        private const int RowHeight = 82;
        private const int ColumnGap = 32;
        private const int ErrorHeight = 44;

        private readonly TextBox _employeeNumber = new();
        private readonly DateField _hireDate = new();
        private readonly TextBox _firstName = new();
        private readonly TextBox _lastName = new();
        private readonly TextBox _email = new();
        private readonly TextBox _phone = new();
        private readonly TextChoiceBox _department = new();
        private readonly TextBox _jobTitle = new();
        private readonly TextChoiceBox _employmentType = new();
        private readonly ComboBox _branch = new SelectBox();
        private readonly TextBox _address = new();
        private readonly TextBox _notes = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };

        private readonly List<BodyRow> _rows = [];

        private readonly Label _error = new();
        private readonly RoundedButton _save;
        private readonly RoundedButton _cancel;
        private readonly Func<SaveEmployeeDto, Task<string?>> _saveAsync;
        private readonly EmployeeProfileDto? _existing;
        private readonly bool _branchEnabled;

        public EmployeeEditorDialog(
            string title,
            string subtitle,
            WorkforceOptionsDto options,
            EmployeeProfileDto? existing,
            Func<SaveEmployeeDto, Task<string?>> saveAsync)
        {
            _saveAsync = saveAsync;
            _existing = existing;
            _branchEnabled = options.BranchEnabled;

            ThreadFlowTheme.Apply(this);
            DoubleBuffered = true;
            DialogChrome.Prepare(this);

            SuspendLayout();

            const int pad = DialogChrome.Pad;
            const int innerWidth = DialogWidth - pad * 2;
            const int bodyTop = DialogChrome.HeaderHeight + 20;

            var branchEnabled = options.BranchEnabled;
            // Leave room for the vertical scrollbar so the right column is never covered.
            var contentWidth = innerWidth - SystemInformation.VerticalScrollBarWidth;
            var contentColumnWidth = (contentWidth - ColumnGap) / 2;
            var bodyContentHeight = BuildBody(contentWidth, contentColumnWidth, branchEnabled, options, existing);

            var available = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.WorkingArea;
            var dpi = DeviceDpi > 0 ? DeviceDpi : 96;
            var availableHeight = Math.Max(320, (int)Math.Round(available.Height * 96f / dpi) - 48);
            var fixedHeight = bodyTop + 8 + 8 + ErrorHeight + 8 + DialogChrome.ButtonHeight + pad;
            var bodyHeight = Math.Min(bodyContentHeight, Math.Max(260, availableHeight - fixedHeight));

            var footerDividerTop = bodyTop + bodyHeight + 8;
            var errorTop = footerDividerTop + 8;
            var buttonTop = errorTop + ErrorHeight + 8;

            Text = title;
            ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

            var header = DialogChrome.CreateHeader(this, title, subtitle, DialogWidth);

            var bodyScroll = new Panel
            {
                BackColor = Palette.BackgroundSecondary.Color,
                Location = new Point(pad, bodyTop),
                Size = new Size(innerWidth, bodyHeight),
                AutoScroll = true
            };
            bodyScroll.Controls.Add(_body);
            _body.Location = Point.Empty;

            _error.Font = SubtitleFont;
            _error.ForeColor = ErrorTextColor;
            _error.BackColor = Color.Transparent;
            _error.AutoSize = false;
            _error.TextAlign = ContentAlignment.TopLeft;
            _error.Location = new Point(pad, errorTop);
            _error.Size = new Size(innerWidth, ErrorHeight);

            _save = MakePrimaryButton(existing is null ? "Add employee" : "Save changes");
            _save.Size = new Size(160, DialogChrome.ButtonHeight);
            _save.Location = new Point(DialogWidth - pad - 160, buttonTop);
            _save.Click += async (_, _) => await SubmitAsync();

            _cancel = MakeSecondaryButton("Cancel");
            _cancel.Size = new Size(110, DialogChrome.ButtonHeight);
            _cancel.Location = new Point(_save.Left - 12 - 110, buttonTop);
            _cancel.DialogResult = DialogResult.Cancel;

            var footerDivider = DialogChrome.CreateDivider(DialogWidth, footerDividerTop);

            Controls.AddRange([header, bodyScroll, footerDivider, _error, _save, _cancel]);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            ResumeLayout(false);
            PerformLayout();

            AcceptButton = _save;
            CancelButton = _cancel;

            Shown += (_, _) =>
            {
                _employeeNumber.Focus();
                _employeeNumber.SelectAll();
            };
        }

        private readonly Panel _body = new();

        private int BuildBody(
            int contentWidth,
            int columnWidth,
            bool branchEnabled,
            WorkforceOptionsDto options,
            EmployeeProfileDto? existing)
        {
            _body.BackColor = Palette.BackgroundSecondary.Color;
            _body.AutoScroll = false;
            _body.Width = contentWidth;

            BodyRow AddRow(int height = RowHeight)
            {
                var row = new BodyRow(height);
                _rows.Add(row);
                return row;
            }

            void Add(BodyRow row, string label, Control input, int width)
            {
                var labelControl = MakeLabel(label, Point.Empty);
                var frame = new FieldFrame(input)
                {
                    Size = new Size(width, DialogChrome.ButtonHeight)
                };
                _body.Controls.Add(labelControl);
                _body.Controls.Add(frame);
                row.Fields.Add((labelControl, frame));
            }

            var row = AddRow();
            Add(row, "Employee number", _employeeNumber, columnWidth);
            Add(row, "Hire date", _hireDate, columnWidth);

            row = AddRow();
            Add(row, "First name", _firstName, columnWidth);
            Add(row, "Last name", _lastName, columnWidth);

            row = AddRow();
            Add(row, "Email (optional)", _email, columnWidth);
            Add(row, "Phone (optional)", _phone, columnWidth);

            // Free text: existing departments are suggestions, and a new one is welcome.
            row = AddRow();
            Add(row, "Department (optional)", _department, columnWidth);
            Add(row, "Job title", _jobTitle, columnWidth);

            // The company's own wording is kept; the standard types are only suggestions.
            row = AddRow();
            Add(row, "Employment type", _employmentType, columnWidth);

            if (branchEnabled)
                _branch.Items.AddRange(options.Branches.Cast<object>().ToArray());

            // Status and its end date are owned by the directory's Deactivate / Reactivate
            // action, so this card never offers them.
            if (branchEnabled)
            {
                row = AddRow();
                Add(row, "Branch", _branch, columnWidth);
            }

            row = AddRow();
            Add(row, "Address (optional)", _address, contentWidth);

            // Notes get a taller box so a short paragraph fits without a scrollbar.
            row = AddRow(22 + 80);
            var notesLabel = MakeLabel("Notes", Point.Empty);
            var notesFrame = new FieldFrame(_notes)
            {
                Size = new Size(contentWidth, 80)
            };
            _body.Controls.Add(notesLabel);
            _body.Controls.Add(notesFrame);
            row.Fields.Add((notesLabel, notesFrame));

            // Defaults and the existing record.
            _department.SetItems(options.Departments);
            _employmentType.SetItems(options.EmploymentTypes);
            _employmentType.Text = existing?.EmploymentType ?? options.EmploymentTypes[0];

            if (branchEnabled)
            {
                var assigned = options.Branches.FirstOrDefault(branch => branch.Id == existing?.BranchId);
                if (assigned is not null)
                    _branch.SelectedItem = assigned;
                else if (_branch.Items.Count > 0)
                    _branch.SelectedIndex = 0;
            }

            if (existing is not null)
            {
                _employeeNumber.Text = existing.EmployeeNumber;
                _firstName.Text = existing.FirstName;
                _lastName.Text = existing.LastName;
                _email.Text = existing.Email;
                _phone.Text = existing.Phone;
                _department.Text = existing.Department;
                _jobTitle.Text = existing.JobTitle;
                _address.Text = existing.Address;
                _notes.Text = existing.Notes;
                _hireDate.Value = existing.HireDate.Date;
            }
            else
            {
                // A starting point HR can overwrite with the company's own number.
                _employeeNumber.Text = options.SuggestedEmployeeNumber;
                _hireDate.Value = DateTime.Today;
            }

            ArrangeBody();

            return _body.Height;
        }

        private sealed class BodyRow(int height)
        {
            public List<(Label Label, Control Field)> Fields { get; } = [];
            public int Height { get; } = height;
        }

        /// <summary>Places every row, one under the other, at the card's column rhythm.</summary>
        private void ArrangeBody()
        {
            var top = 0;
            foreach (var row in _rows)
            {
                var left = 0;
                foreach (var (label, field) in row.Fields)
                {
                    label.Location = new Point(left, top);
                    field.Location = new Point(left, top + 22);
                    left += field.Width + ColumnGap;
                }

                top += row.Height;
            }

            _body.Size = new Size(_body.Width, Math.Max(1, top));
        }

        private static Label MakeLabel(string text, Point location) => new()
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
            if (!TryBuild(out var command, out var error))
            {
                _error.Text = error;
                return;
            }

            _save.Enabled = false;
            _cancel.Enabled = false;
            try
            {
                var message = await _saveAsync(command!);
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
                {
                    _save.Enabled = true;
                    _cancel.Enabled = true;
                }
            }
        }

        private bool TryBuild(out SaveEmployeeDto? command, out string? error)
        {
            command = null;
            error = null;

            if (_hireDate.Value is not DateTime hireDate)
            {
                error = "Choose the hire date.";
                return false;
            }

            // Status and its end date are changed only through the directory action, so an edit
            // keeps whatever lifecycle state the record already has. A new record starts Active.
            var status = _existing?.Status ?? "Active";
            var endDate = _existing?.EndDate;

            command = new SaveEmployeeDto(
                _employeeNumber.Text.Trim(),
                _firstName.Text.Trim(),
                _lastName.Text.Trim(),
                _email.Text.Trim(),
                _phone.Text.Trim(),
                _address.Text.Trim(),
                _department.Text.Trim(),
                _jobTitle.Text.Trim(),
                _employmentType.Text.Trim(),
                hireDate,
                status,
                endDate,
                _branchEnabled ? (_branch.SelectedItem as WorkforceBranchDto)?.Id : null,
                _notes.Text.Trim());

            if (_employeeNumber.Text.Trim().Length == 0)
            {
                error = "Enter the employee number.";
                return false;
            }

            if (_firstName.Text.Trim().Length == 0 || _lastName.Text.Trim().Length == 0)
            {
                error = "Enter the employee's first and last name.";
                return false;
            }

            if (_jobTitle.Text.Trim().Length == 0)
            {
                error = "Enter the employee's job title.";
                return false;
            }

            if (_employmentType.Text.Trim().Length == 0)
            {
                error = "Enter the employment type, for example Regular.";
                return false;
            }

            if (_branchEnabled && _branch.SelectedItem is not WorkforceBranchDto)
            {
                error = "Choose the employee's branch.";
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// The directory's Deactivate step: the employee, the effective inactive date and the usual
    /// card footer. The date starts at today, can be moved to the real last working day and can
    /// never go before the hire date. Cancelling leaves the record untouched.
    /// </summary>
    private sealed class DeactivateEmployeeDialog : Form
    {
        private const int DialogWidth = 480;

        private readonly DateField _date = new();
        private readonly Label _error = new();

        public DeactivateEmployeeDialog(EmployeeProfileDto employee)
        {
            ThreadFlowTheme.Apply(this);
            DoubleBuffered = true;
            DialogChrome.Prepare(this);

            SuspendLayout();

            const int pad = DialogChrome.Pad;
            var innerWidth = DialogWidth - pad * 2;
            var bodyTop = DialogChrome.HeaderHeight + 20;

            const string note = "The record stays in the directory and its history. " +
                "The last working day cannot be before the hire date.";

            var noteTop = bodyTop + 22 + DialogChrome.ButtonHeight + 16;
            var noteHeight = DialogChrome.MeasureWrappedHeight(note, DialogChrome.SubtitleFont, innerWidth);
            var errorTop = noteTop + noteHeight + 4;
            var dividerTop = errorTop + 24;
            var buttonTop = dividerTop + 16;

            Text = "Deactivate employee";
            ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

            var header = DialogChrome.CreateHeader(
                this,
                "Deactivate employee",
                $"{employee.EmployeeNumber} · {employee.FullName}",
                DialogWidth);

            var label = new Label
            {
                Text = "Effective inactive date",
                Font = new Font("Segoe UI Semibold", 9F),
                ForeColor = DialogChrome.TitleColor,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(pad, bodyTop)
            };

            var dateFrame = new FieldFrame(_date)
            {
                Location = new Point(pad, bodyTop + 22),
                Size = new Size(220, DialogChrome.ButtonHeight)
            };

            // Today by default; a future hire date moves that floor to the hire date itself.
            _date.MinDate = employee.HireDate.Date;
            _date.Value = employee.HireDate.Date > DateTime.Today
                ? employee.HireDate.Date
                : DateTime.Today;

            var noteLabel = new Label
            {
                Text = note,
                Font = DialogChrome.SubtitleFont,
                ForeColor = DialogChrome.MutedColor,
                BackColor = Color.Transparent,
                AutoSize = false,
                TextAlign = ContentAlignment.TopLeft,
                Location = new Point(pad, noteTop),
                Size = new Size(innerWidth, noteHeight)
            };

            _error.Font = DialogChrome.SubtitleFont;
            _error.ForeColor = ErrorTextColor;
            _error.BackColor = Color.Transparent;
            _error.AutoSize = false;
            _error.TextAlign = ContentAlignment.TopLeft;
            _error.Location = new Point(pad, errorTop);
            _error.Size = new Size(innerWidth, 22);

            var confirm = new DialogButton("Deactivate", primary: true)
            {
                Location = new Point(DialogWidth - pad - 120, buttonTop),
                Size = new Size(120, DialogChrome.ButtonHeight)
            };
            confirm.Click += (_, _) => Submit();

            var cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(confirm.Left - 12 - 96, buttonTop),
                Size = new Size(96, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange([
                header,
                label,
                dateFrame,
                noteLabel,
                _error,
                DialogChrome.CreateDivider(DialogWidth, dividerTop),
                cancel,
                confirm
            ]);

            AcceptButton = confirm;
            CancelButton = cancel;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            ResumeLayout(false);
            PerformLayout();

            Shown += (_, _) => _date.Focus();
        }

        /// <summary>The last working day the employee was deactivated on.</summary>
        public DateTime EffectiveDate { get; private set; }

        private void Submit()
        {
            _error.Text = string.Empty;
            if (_date.Value is not DateTime date)
            {
                _error.Text = "Choose the effective inactive date.";
                return;
            }

            EffectiveDate = date.Date;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>
    /// The read-only employee card: key facts in two columns, with the notes wrapped underneath.
    /// Edit returns OK so the caller can open the editor for the same record.
    /// </summary>
    private sealed class EmployeeDetailsDialog : Form
    {
        private const int DialogWidth = 620;

        public EmployeeDetailsDialog(EmployeeProfileDto employee)
        {
            ThreadFlowTheme.Apply(this);
            DoubleBuffered = true;
            DialogChrome.Prepare(this);

            SuspendLayout();

            const int pad = DialogChrome.Pad;
            const int innerWidth = DialogWidth - pad * 2;
            var bodyTop = DialogChrome.HeaderHeight + 20;

            var rows = BuildRows(employee);
            // Leave room for the vertical scrollbar so wrapped values are never covered.
            var contentWidth = innerWidth - SystemInformation.VerticalScrollBarWidth;
            var bodyContentHeight = LayoutRows(rows, contentWidth);

            var available = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.WorkingArea;
            var dpi = DeviceDpi > 0 ? DeviceDpi : 96;
            var availableHeight = Math.Max(320, (int)Math.Round(available.Height * 96f / dpi) - 48);
            var fixedHeight = bodyTop + 8 + 8 + DialogChrome.ButtonHeight + pad + 8;
            var bodyHeight = Math.Min(bodyContentHeight, Math.Max(240, availableHeight - fixedHeight));

            var footerDividerTop = bodyTop + bodyHeight + 8;
            var buttonTop = footerDividerTop + 16;

            Text = employee.FullName;
            ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

            var header = DialogChrome.CreateHeader(
                this,
                employee.FullName,
                $"{employee.EmployeeNumber} · {employee.Department} · {employee.Status}",
                DialogWidth);

            var bodyScroll = new Panel
            {
                BackColor = Palette.BackgroundSecondary.Color,
                Location = new Point(pad, bodyTop),
                Size = new Size(innerWidth, bodyHeight),
                AutoScroll = true
            };
            bodyScroll.Controls.Add(_body);
            _body.Location = Point.Empty;

            var close = MakeSecondaryButton("Close");
            close.Size = new Size(100, DialogChrome.ButtonHeight);
            close.Location = new Point(DialogWidth - pad - 100, buttonTop);
            close.DialogResult = DialogResult.Cancel;

            var edit = MakePrimaryButton("Edit employee");
            edit.Size = new Size(150, DialogChrome.ButtonHeight);
            edit.Location = new Point(close.Left - 12 - 150, buttonTop);
            // Setting the card's DialogResult closes it and hands back the request to edit.
            edit.Click += (_, _) =>
            {
                OpenEditor = true;
                DialogResult = DialogResult.OK;
            };

            var history = MakeSecondaryButton("History");
            history.Size = new Size(96, DialogChrome.ButtonHeight);
            history.Location = new Point(pad, buttonTop);
            history.Click += (_, _) =>
            {
                OpenHistory = true;
                Close();
            };

            var footerDivider = DialogChrome.CreateDivider(DialogWidth, footerDividerTop);

            Controls.AddRange([header, bodyScroll, footerDivider, history, edit, close]);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            ResumeLayout(false);
            PerformLayout();

            AcceptButton = edit;
            CancelButton = close;
        }

        private readonly Panel _body = new();

        /// <summary>Set when the card was closed to open the audit history.</summary>
        public bool OpenHistory { get; private set; }

        /// <summary>Set when the card was closed to edit the same employee.</summary>
        public bool OpenEditor { get; private set; }

        private static List<(string Label, string Value)> BuildRows(EmployeeProfileDto employee) =>
        [
            ("Employee number", employee.EmployeeNumber),
            ("Status", employee.Status),
            ("Department", employee.DepartmentLabel),
            ("Job title", employee.JobTitle),
            ("Employment type", employee.EmploymentType),
            ("Hire date", employee.HireDate.ToString("d")),
            ("End date", employee.EndDate is DateTime end ? end.ToString("d") : "Not set"),
            ("Branch", employee.BranchName ?? "Not assigned"),
            ("Email", employee.Email.Length == 0 ? "—" : employee.Email),
            ("Phone", employee.Phone.Length == 0 ? "—" : employee.Phone),
            ("Address", employee.Address.Length == 0 ? "—" : employee.Address),
            ("Notes", employee.Notes.Length == 0 ? "—" : employee.Notes)
        ];

        private int LayoutRows(List<(string Label, string Value)> rows, int innerWidth)
        {
            _body.BackColor = Palette.BackgroundSecondary.Color;

            const int labelWidth = 150;
            const int rowGap = 14;
            var valueWidth = innerWidth - labelWidth - 16;
            var top = 0;

            foreach (var (label, value) in rows)
            {
                var valueHeight = Math.Max(
                    22,
                    DialogChrome.MeasureWrappedHeight(value, SubtitleFont, valueWidth));

                _body.Controls.Add(new Label
                {
                    Text = label,
                    Font = new Font("Segoe UI Semibold", 9F),
                    ForeColor = Palette.TextSecondary.Color,
                    BackColor = Color.Transparent,
                    AutoSize = false,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(0, top),
                    Size = new Size(labelWidth, 22)
                });

                _body.Controls.Add(new Label
                {
                    Text = value,
                    Font = new Font("Segoe UI", 9.5F),
                    ForeColor = Palette.TextPrimary.Color,
                    BackColor = Color.Transparent,
                    AutoSize = false,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(labelWidth + 16, top),
                    Size = new Size(valueWidth, valueHeight)
                });

                top += Math.Max(22, valueHeight) + rowGap;
            }

            _body.Size = new Size(innerWidth, top);
            return top;
        }
    }

    /// <summary>
    /// <summary>The audit trail for one employee: what changed, by whom and when.</summary>
    private sealed class EmployeeHistoryDialog : Form
    {
        private const int DialogWidth = 620;

        public EmployeeHistoryDialog(
            EmployeeProfileDto employee,
            IReadOnlyList<EmployeeHistoryDto> entries)
        {
            ThreadFlowTheme.Apply(this);
            DoubleBuffered = true;
            DialogChrome.Prepare(this);
            SuspendLayout();

            const int pad = DialogChrome.Pad;
            var innerWidth = DialogWidth - pad * 2;
            var bodyTop = DialogChrome.HeaderHeight + 20;
            var contentWidth = innerWidth - SystemInformation.VerticalScrollBarWidth;

            var body = new Panel
            {
                BackColor = Palette.BackgroundSecondary.Color,
                Location = Point.Empty,
                AutoScroll = false
            };

            var top = 0;
            if (entries.Count == 0)
            {
                var empty = new Label
                {
                    Text = "No changes have been recorded for this employee yet.",
                    Font = SubtitleFont,
                    ForeColor = Palette.TextSecondary.Color,
                    BackColor = Color.Transparent,
                    AutoSize = false,
                    Location = new Point(0, 0),
                    Size = new Size(contentWidth, 44)
                };
                body.Controls.Add(empty);
                top = 44;
            }
            else
            {
                foreach (var entry in entries)
                {
                    var text = $"{entry.OccurredAtUtc.ToLocalTime():dd MMM yyyy, HH:mm} · {entry.Actor}\r\n{entry.Summary}";
                    var height = DialogChrome.MeasureWrappedHeight(text, SubtitleFont, contentWidth);
                    body.Controls.Add(new Label
                    {
                        Text = text,
                        Font = SubtitleFont,
                        ForeColor = Palette.TextPrimary.Color,
                        BackColor = Color.Transparent,
                        AutoSize = false,
                        Location = new Point(0, top),
                        Size = new Size(contentWidth, height)
                    });
                    top += height + 12;
                }
            }

            body.Size = new Size(contentWidth, Math.Max(44, top));

            var bodyHeight = Math.Min(Math.Max(120, top + 4), 420);
            var bodyScroll = new Panel
            {
                BackColor = Palette.BackgroundSecondary.Color,
                Location = new Point(pad, bodyTop),
                Size = new Size(innerWidth, bodyHeight),
                AutoScroll = true
            };
            bodyScroll.Controls.Add(body);

            var footerDividerTop = bodyTop + bodyHeight + 8;
            var buttonTop = footerDividerTop + 16;

            Text = $"History · {employee.FullName}";
            ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + pad);

            var header = DialogChrome.CreateHeader(
                this,
                "Employee history",
                $"{employee.EmployeeNumber} · {employee.FullName}",
                DialogWidth);

            var close = MakeSecondaryButton("Close");
            close.Size = new Size(100, DialogChrome.ButtonHeight);
            close.Location = new Point(DialogWidth - pad - 100, buttonTop);
            close.DialogResult = DialogResult.Cancel;

            var footerDivider = DialogChrome.CreateDivider(DialogWidth, footerDividerTop);

            Controls.AddRange([header, bodyScroll, footerDivider, close]);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            ResumeLayout(false);
            PerformLayout();

            CancelButton = close;
        }
    }
}
