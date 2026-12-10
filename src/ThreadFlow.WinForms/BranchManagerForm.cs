using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

using ConfirmDialog = ThreadFlow.WinForms.Theme.ConfirmDialog;
using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

/// <summary>
/// The Branch Manager workspace. It mirrors the other role workspaces (borderless shell, blue top
/// bar with the centered search field, account card, sidebar and Docker Desktop-style tables) but
/// only offers the manager's own branch: overview, operational requests, sale approvals and branch
/// performance. Every request is scoped by the API from the signed-in manager's assignment.
/// </summary>
public sealed partial class BranchManagerForm : Form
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
    private const string AccountRoleLabel = "BRANCH MANAGER";
    private const string StatusColumn = "Status";

    private static readonly Pallets Palette = new();
    private static readonly Shades BrandShades = new();
    private static readonly Tints BrandTints = new();
    private static readonly Color NavIconColor = Color.FromArgb(75, 85, 99);

    // Docker Desktop-style sidebar: light gray panel, inset pale-blue selection bar.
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
    private static readonly Color PendingPillBack = Color.FromArgb(254, 243, 199);
    private static readonly Color PendingPillText = Color.FromArgb(146, 64, 14);
    private static readonly Color RejectedPillBack = Color.FromArgb(254, 226, 226);
    private static readonly Color RejectedPillText = Color.FromArgb(153, 27, 27);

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
        Attendance,
        Operations,
        SaleApprovals,
        Performance,
        InventoryReports
    }

    private enum NavIcon
    {
        Overview,
        Requests,
        Approvals,
        Performance,
        Inventory,
        Calendar,
        LogOut
    }

    private enum OverviewMetric
    {
        TodaySales,
        TodayReceipts,
        MonthToDate,
        OrderApprovals,
        SaleApprovals,
        LowStock,
        OpenShifts
    }

    private enum PerformanceMetric
    {
        Sales,
        Units,
        NetSales,
        Refunds,
        Voids
    }

    private readonly BranchManagerApiClient _api = new();

    private readonly Panel _content = new ResizeEdgePanel();
    private readonly Panel _topBar = new ResizeEdgePanel();
    private readonly Panel _sidebar = new ResizeEdgePanel();
    private readonly Panel _sidebarEdge = new();
    private readonly Panel _pageHost = new();
    private readonly Panel _overviewPage = new();
    private readonly Panel _operationsPage = new();
    private readonly Panel _approvalsPage = new();
    private readonly Panel _performancePage = new();
    private readonly Panel _inventoryPage = new();

    private readonly Label _title = new();
    private readonly Label _subtitle = new();
    private readonly Label _statusHint = new();

    private readonly SidebarNavButton _navOverview = new("Overview", NavIcon.Overview);
    private readonly SidebarNavButton _navAttendance = new("Attendance", NavIcon.Calendar);
    private readonly SidebarNavButton _navOperations = new("Order approvals", NavIcon.Requests);
    private readonly SidebarNavButton _navApprovals = new("Sale approvals", NavIcon.Approvals);
    private readonly SidebarNavButton _navPerformance = new("Branch performance", NavIcon.Performance);
    private readonly SidebarNavButton _navInventory = new("Inventory reports", NavIcon.Inventory);
    private readonly SidebarNavButton _navLogout = new("Log out", NavIcon.LogOut);

    private readonly CaptionButton _captionMinimize = new(CaptionGlyph.Minimize);
    private readonly CaptionButton _captionMaximize = new(CaptionGlyph.Maximize);
    private readonly CaptionButton _captionClose = new(CaptionGlyph.Close);
    private readonly AvatarButton _avatar = new();
    private readonly HeaderSearchBox _search = new("Search");
    private readonly RolePill _rolePill = new(AccountRoleLabel);
    private readonly BranchBadge _branchBadge = new();

    private readonly RoundedButton _refresh = MakeSecondaryButton("Refresh");

    // Overview tiles. The four primary branch KPIs each drive the detail table below.
    private readonly StatTile _todaySales = new("TODAY'S SALES");
    private readonly StatTile _todayCount = new("TODAY'S RECEIPTS");
    private readonly StatTile _monthSales = new("MONTH TO DATE");
    private readonly StatTile _pendingOps = new("ORDER APPROVALS");
    private readonly StatTile _pendingApprovals = new("SALE APPROVALS");
    private readonly StatTile _lowStock = new("LOW-STOCK PRODUCTS");
    private readonly StatTile _openShifts = new("OPEN SHIFTS");
    private readonly Dictionary<OverviewMetric, StatTile> _overviewTiles = [];
    private readonly DataGridView _overviewDetails = new();
    private readonly Label _overviewEmpty = new();
    private readonly Label _detailHeading = new();
    private readonly List<BranchManagerDetailRowDto> _overviewDetailRows = [];
    private OverviewMetric? _selectedOverviewMetric;

    // Operational requests page.
    private readonly DataGridView _requestsGrid = new();
    private readonly Label _requestsHint = new();
    private readonly RoundedButton _approveRequest = MakePrimaryButton("Approve");
    private readonly RoundedButton _rejectRequest = MakeSecondaryButton("Reject");
    private readonly RoundedButton _viewRequest = MakeSecondaryButton("Details");
    private readonly List<OrderApprovalDto> _requests = [];

    // Sale approvals page.
    private readonly DataGridView _approvalsGrid = new();
    private readonly Label _approvalsHint = new();
    private readonly RoundedButton _approveSale = MakePrimaryButton("Approve");
    private readonly RoundedButton _rejectSale = MakeSecondaryButton("Reject");
    private readonly RoundedButton _viewSale = MakeSecondaryButton("Details");
    private readonly List<SaleApprovalDto> _saleApprovals = [];

    // Performance page.
    private readonly DateField _fromDate = new();
    private readonly DateField _toDate = new();
    private readonly RoundedButton _loadPerformance = MakePrimaryButton("Load report");
    private readonly DataGridView _performanceDetails = new();
    private readonly Label _performanceEmpty = new();
    private readonly Label _performanceHeading = new();
    private readonly Label _performanceHint = new();
    private readonly StatTile _perfSales = new("SALES");
    private readonly StatTile _perfUnits = new("UNITS SOLD");
    private readonly StatTile _perfNet = new("NET SALES");
    private readonly StatTile _perfRefunds = new("REFUNDS");
    private readonly StatTile _perfVoids = new("VOIDS");
    private readonly Dictionary<PerformanceMetric, StatTile> _performanceTiles = [];
    private BranchPerformanceDto? _performance;
    private PerformanceMetric? _selectedPerformanceMetric;

    // Branch-scoped inventory reports page.
    private readonly InventoryReportsApiClient _inventoryReportsApi = new();
    private readonly DateField _inventoryFrom = new();
    private readonly DateField _inventoryTo = new();
    private readonly RoundedButton _loadInventory = MakePrimaryButton("Load report");
    private readonly Panel _inventoryScroll = new();
    private readonly DataGridView _inventoryItems = new();
    private readonly DataGridView _inventoryMovements = new();
    private readonly Label _inventoryItemsHeading = new();
    private readonly Label _inventoryMovementsHeading = new();
    private readonly Label _inventoryHint = new();
    private readonly StatTile _inventoryRecords = new("STOCK RECORDS", selectable: false);
    private readonly StatTile _inventoryLowStock = new("LOW-STOCK ITEMS", selectable: false);
    private readonly StatTile _inventoryOutOfStock = new("OUT OF STOCK", selectable: false);
    private readonly StatTile _inventoryMovementCount = new("MOVEMENTS SHOWN", selectable: false);
    private readonly List<InventoryReportItemRow> _inventoryItemRows = [];
    private readonly List<InventoryReportMovementRow> _inventoryMovementRows = [];
    private InventoryReportDto? _inventoryReport;

    private readonly string _accountEmail;

    // The account card that drops down from the avatar in the header.
    private ProfilePopup? _profilePopup;
    private long _profileClosedTick;
    private bool _ignoreAvatarClick;

    private WorkspacePage _page = WorkspacePage.Overview;
    private string _branchName = "Branch";

    private sealed record InventoryReportItemRow(
        string Type,
        string Sku,
        string Item,
        string Variant,
        decimal OnHand,
        decimal Reserved,
        decimal ReorderLevel,
        string Unit,
        string Status);

    private sealed record InventoryReportMovementRow(
        DateTime Date,
        string Movement,
        string Item,
        decimal Change,
        string Unit,
        string Reference,
        string Notes);

    public BranchManagerForm()
    {
        var user = ApiSession.Current?.User
            ?? throw new InvalidOperationException("Sign in before opening the workspace.");

        ThreadFlowTheme.Apply(this);
        SuspendLayout();

        _accountEmail = user.Email;

        BuildForm();

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = $"ThreadFlow | Branch manager | {user.Email}";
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
            var context = await LoadContextAsync();
            if (context is null) return;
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
        _title.Size = new Size(320, 34);

        _subtitle.Font = SubtitleFont;
        _subtitle.ForeColor = Palette.TextSecondary.Color;
        _subtitle.BackColor = Color.Transparent;
        _subtitle.AutoSize = false;
        _subtitle.TextAlign = ContentAlignment.MiddleLeft;
        _subtitle.Location = new Point(ContentLeft, 60);
        _subtitle.Size = new Size(320, 20);

        _refresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _refresh.Size = new Size(110, 36);
        _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _refresh.Click += async (_, _) => await RefreshAsync(announce: true);

        // Branch badge: the manager always sees which branch they act for. Its right edge stays
        // next to Refresh, so the header has the same shape on every page.
        _branchBadge.SetBounds(FormWidth - SideMargin - 110 - 12 - 200, 40, 200, 36);
        _branchBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _branchBadge.BranchName = null;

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
            _sidebar, _sidebarEdge, _title, _subtitle, _refresh, _branchBadge,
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

        var navItems = new[]
        {
            _navOverview, _navAttendance, _navOperations, _navApprovals, _navPerformance, _navInventory
        };
        for (var i = 0; i < navItems.Length; i++)
        {
            var item = navItems[i];
            item.Location = new Point(0, 16 + i * (NavItemHeight + 4));
            item.Size = new Size(SidebarWidth, NavItemHeight);
            item.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        }

        _navOverview.Click += async (_, _) =>
        {
            ShowPage(WorkspacePage.Overview);
            await LoadOverviewAsync();
        };
        _navAttendance.Click += async (_, _) =>
        {
            ShowPage(WorkspacePage.Attendance);
            await RefreshAttendanceAsync();
        };
        _navOperations.Click += async (_, _) =>
        {
            ShowPage(WorkspacePage.Operations);
            await LoadRequestsAsync();
        };
        _navApprovals.Click += async (_, _) =>
        {
            ShowPage(WorkspacePage.SaleApprovals);
            await LoadSaleApprovalsAsync();
        };
        _navPerformance.Click += async (_, _) =>
        {
            ShowPage(WorkspacePage.Performance);
            await LoadPerformanceAsync();
        };
        _navInventory.Click += async (_, _) =>
        {
            ShowPage(WorkspacePage.InventoryReports);
            await RefreshInventoryReportAsync();
        };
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

        _sidebar.Controls.AddRange([
            _navOverview, _navAttendance, _navOperations, _navApprovals, _navPerformance, _navInventory,
            navDivider, _navLogout
        ]);

        _sidebarEdge.Location = new Point(SidebarWidth, 0);
        _sidebarEdge.Size = new Size(1, FormHeight);
        _sidebarEdge.BackColor = SidebarBackColor; // no visible edge, like Docker Desktop
        _sidebarEdge.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
    }

    private void BuildPages()
    {
        BuildOverviewPage();
        BuildAttendancePage();
        BuildOperationsPage();
        BuildSaleApprovalsPage();
        BuildPerformancePage();
        BuildInventoryReportsPage();
        _pageHost.Controls.AddRange([
            _overviewPage, _attendancePage, _operationsPage, _approvalsPage, _performancePage, _inventoryPage
        ]);
    }

    private void BuildOverviewPage()
    {
        PreparePage(_overviewPage);
        StyleGrid(_overviewDetails);
        StyleEmptyState(_overviewEmpty, "Select a metric to view details.");
        _overviewEmpty.Visible = true;

        _overviewTiles[OverviewMetric.TodaySales] = _todaySales;
        _overviewTiles[OverviewMetric.MonthToDate] = _monthSales;
        _overviewTiles[OverviewMetric.OrderApprovals] = _pendingOps;
        _overviewTiles[OverviewMetric.SaleApprovals] = _pendingApprovals;

        var tiles = _overviewTiles.OrderBy(item => (int)item.Key).Select(item => item.Value).ToArray();
        // Keep all overview KPIs in one horizontal row, matching the performance page.
        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 176,
            ColumnCount = tiles.Length,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = Padding.Empty
        };
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var i = 0; i < tiles.Length; i++)
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / tiles.Length));

        for (var i = 0; i < tiles.Length; i++)
        {
            var tile = tiles[i];
            tile.Dock = DockStyle.Fill;
            tile.Margin = new Padding(i == 0 ? 0 : 8, 0, i == tiles.Length - 1 ? 0 : 8, 0);
            stats.Controls.Add(tile, i, 0);
        }

        foreach (var pair in _overviewTiles)
        {
            var metric = pair.Key;
            var tile = pair.Value;
            tile.SelectedChanged += (_, _) =>
            {
                if (tile.Selected)
                    _ = SelectOverviewMetricAsync(metric);
            };
        }

        _detailHeading.Text = "SELECTED METRIC DETAILS";
        StyleSectionHeading(_detailHeading);

        _statusHint.Text = "Loading branch overview…";

        var card = MakeDetailCard(_overviewDetails, _overviewEmpty);
        AddPage(_overviewPage, card, MakeFooter(_statusHint));
        _overviewPage.Controls.Add(_detailHeading);
        _overviewPage.Controls.Add(stats);
    }

    private void BuildOperationsPage()
    {
        PreparePage(_operationsPage);
        StyleGrid(_requestsGrid);
        ConfigureRequestsGrid();
        _requestsGrid.SelectionChanged += (_, _) => UpdateRequestActions();
        _requestsGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowRequestDetails();
        };

        _requestsHint.Text = "Loading requests…";
        _approveRequest.Size = new Size(110, ButtonHeight);
        _rejectRequest.Size = new Size(110, ButtonHeight);
        _viewRequest.Size = new Size(100, ButtonHeight);
        _approveRequest.Click += async (_, _) => await DecideRequestAsync(approve: true);
        _rejectRequest.Click += async (_, _) => await DecideRequestAsync(approve: false);
        _viewRequest.Click += (_, _) => ShowRequestDetails();

        var card = MakeGridCard(_requestsGrid);
        AddPage(_operationsPage, card, MakeFooter(_requestsHint, _approveRequest, _rejectRequest, _viewRequest));
    }

    private void BuildSaleApprovalsPage()
    {
        PreparePage(_approvalsPage);
        StyleGrid(_approvalsGrid);
        ConfigureApprovalsGrid();
        _approvalsGrid.SelectionChanged += (_, _) => UpdateSaleActions();
        _approvalsGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowSaleDetails();
        };

        _approvalsHint.Text = "Loading sale approvals…";
        _approveSale.Size = new Size(110, ButtonHeight);
        _rejectSale.Size = new Size(110, ButtonHeight);
        _viewSale.Size = new Size(100, ButtonHeight);
        _approveSale.Click += async (_, _) => await DecideSaleAsync(approve: true);
        _rejectSale.Click += async (_, _) => await DecideSaleAsync(approve: false);
        _viewSale.Click += (_, _) => ShowSaleDetails();

        var card = MakeGridCard(_approvalsGrid);
        AddPage(_approvalsPage, card, MakeFooter(_approvalsHint, _approveSale, _rejectSale, _viewSale));
    }

    private void BuildPerformancePage()
    {
        PreparePage(_performancePage);

        _fromDate.Value = DateTime.Today.AddDays(-29);
        _toDate.Value = DateTime.Today;
        _loadPerformance.Size = new Size(160, ButtonHeight);
        _loadPerformance.Click += async (_, _) => await LoadPerformanceAsync();

        var filters = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = Palette.BackgroundSecondary.Color
        };
        filters.Controls.AddRange(MakeField("From", _fromDate, new Point(0, 0), 200));
        filters.Controls.AddRange(MakeField("To", _toDate, new Point(210, 0), 200));
        _loadPerformance.Location = new Point(420, 22);
        filters.Controls.Add(_loadPerformance);

        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 112,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = new Padding(0, 8, 0, 12)
        };
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var i = 0; i < 5; i++)
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));

        var tiles = new[] { _perfSales, _perfUnits, _perfNet, _perfRefunds, _perfVoids };
        for (var i = 0; i < tiles.Length; i++)
        {
            var tile = tiles[i];
            tile.Dock = DockStyle.Fill;
            tile.Margin = new Padding(0, 0, i == tiles.Length - 1 ? 0 : 12, 0);
            stats.Controls.Add(tile, i, 0);
        }

        _performanceTiles[PerformanceMetric.Sales] = _perfSales;
        _performanceTiles[PerformanceMetric.Units] = _perfUnits;
        _performanceTiles[PerformanceMetric.NetSales] = _perfNet;
        _performanceTiles[PerformanceMetric.Refunds] = _perfRefunds;
        _performanceTiles[PerformanceMetric.Voids] = _perfVoids;
        foreach (var pair in _performanceTiles)
        {
            var metric = pair.Key;
            var tile = pair.Value;
            tile.SelectedChanged += (_, _) =>
            {
                if (tile.Selected)
                    SelectPerformanceMetric(metric);
            };
        }

        StyleGrid(_performanceDetails);
        StyleEmptyState(_performanceEmpty, "Select a metric to view details.");
        _performanceEmpty.Visible = true;
        _performanceHeading.Text = "SELECTED METRIC DETAILS";
        StyleSectionHeading(_performanceHeading);

        _performanceHint.Text = "Choose a date range and load the report.";

        var card = MakeDetailCard(_performanceDetails, _performanceEmpty);
        AddPage(_performancePage, card, MakeFooter(_performanceHint));
        _performancePage.Controls.Add(_performanceHeading);
        _performancePage.Controls.Add(stats);
        _performancePage.Controls.Add(filters);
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

    /// <summary>
    /// The same rounded white card used for every table, with a plain message layered over the
    /// grid until a KPI has details to show. No new table visual style is introduced.
    /// </summary>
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

    /// <summary>
    /// A label with a rounded field under it, placed at the given spot (the performance filters).
    /// </summary>
    private static Control[] MakeField(string label, Control input, Point location, int width) =>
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

        // Columns decide for themselves whether to wrap (see AddGridColumn).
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

        // Docker Desktop-style header: a line under the whole header row and a short divider
        // between header cells. The Status cell is drawn as a small rounded pill instead of text.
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

    private void ConfigureRequestsGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.OrderNumber), "Order", fit, 140, 110);
        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.RequestType), "Type", fill, 130, 110);
        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.SupplierName), "Supplier", fill, 150, 120, wrap: true);
        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.Status), "Status", fit, 100, 90);
        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.TotalCost), "Order value", fit, 110, 100, format: "C2", alignRight: true);
        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.RequestedBy), "Requested by", fill, 170, 120, wrap: true);
        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.RequestedAtUtc), "When", fit, 130, 110, format: "g");
        AddGridColumn(_requestsGrid, nameof(OrderApprovalDto.Reason), "Reason", fill, 240, 150, wrap: true);
    }

    private void ConfigureApprovalsGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.Number), "Request", fit, 140, 110);
        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.SaleNumber), "Sale", fit, 150, 120);
        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.RequestType), "Action", fit, 110, 90);
        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.Status), "Status", fit, 100, 90);
        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.SaleTotal), "Sale total", fit, 120, 100, format: "C2", alignRight: true);
        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.RequestedAmount), "Amount", fit, 120, 100, format: "C2", alignRight: true);
        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.RequestedBy), "Requested by", fill, 170, 120, wrap: true);
        AddGridColumn(_approvalsGrid, nameof(SaleApprovalDto.Reason), "Reason", fill, 220, 150, wrap: true);
    }

    /// <summary>
    /// Each KPI keeps the existing grid chrome but changes only its columns, so a daily count,
    /// a refund record and a voided sale all read like the rest of ThreadFlow's tables.
    /// </summary>
    private void ConfigureOverviewColumns(OverviewMetric metric)
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        var grid = _overviewDetails;
        grid.Columns.Clear();

        switch (metric)
        {
            case OverviewMetric.LowStock:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Reference), "SKU", fit, 140, 110);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Label), "Product", fill, 180, 140, wrap: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Quantity), "On hand", fit, 110, 90, format: "N0", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.ReorderLevel), "Reorder level", fit, 130, 110, format: "N0", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Note", fill, 170, 130);
                break;

            case OverviewMetric.OrderApprovals:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Reference), "Request", fit, 140, 110);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Label), "Supplier / order", fill, 200, 150, wrap: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Status), StatusColumn, fit, 100, 90);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Order value", fit, 120, 100, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Requested", fit, 140, 120, format: "g");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Request detail", fill, 240, 170, wrap: true);
                break;

            case OverviewMetric.SaleApprovals:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Reference), "Request", fit, 140, 110);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Label), "Sale", fit, 150, 120);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Status), StatusColumn, fit, 100, 90);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Requested amount", fit, 150, 130, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Requested", fit, 140, 120, format: "g");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Request detail", fill, 240, 170, wrap: true);
                break;

            case OverviewMetric.OpenShifts:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Reference), "Shift", fit, 100, 80);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Label), "Cashier", fill, 200, 150, wrap: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Opened", fit, 140, 120, format: "g");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Opening cash", fit, 130, 110, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Note", fill, 180, 130);
                break;

            default:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Reference), "Sale", fit, 140, 110);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Label), "Cashier", fill, 180, 140, wrap: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "When", fit, 140, 120, format: "g");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Status), StatusColumn, fit, 110, 95);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Total", fit, 130, 110, format: "C2", alignRight: true);
                break;
        }
    }

    private void ConfigurePerformanceColumns(PerformanceMetric metric)
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        var grid = _performanceDetails;
        grid.Columns.Clear();

        switch (metric)
        {
            case PerformanceMetric.Units:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Date", fit, 130, 110, format: "d");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Quantity), "Units sold", fit, 120, 100, format: "N0", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Breakdown", fill, 240, 180, wrap: true);
                break;

            case PerformanceMetric.NetSales:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Date", fit, 130, 110, format: "d");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Net sales", fit, 130, 110, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.SecondaryAmount), "Gross sales", fit, 130, 110, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Note", fill, 220, 160, wrap: true);
                break;

            case PerformanceMetric.Refunds:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Date", fit, 130, 110, format: "g");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Reference), "Return", fit, 140, 110);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Label), "Sale", fit, 140, 110);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Refunded", fit, 130, 110, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Reason", fill, 240, 170, wrap: true);
                break;

            case PerformanceMetric.Voids:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Sale date", fit, 130, 110, format: "g");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Reference), "Sale", fit, 140, 110);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Status), StatusColumn, fit, 100, 90);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Voided value", fit, 130, 110, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Reason", fill, 240, 170, wrap: true);
                break;

            default:
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Date", fit, 130, 110, format: "d");
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Quantity), "Sales", fit, 110, 90, format: "N0", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Amount), "Gross sales", fit, 140, 120, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(BranchManagerDetailRowDto.Detail), "Note", fill, 200, 150);
                break;
        }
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

    // The status cell is drawn as a small rounded pill instead of plain text.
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

    private static (Color Back, Color Text) StatusPillColors(string status) => status switch
    {
        "Approved" or "Active" => (ActivePillBack, ActivePillText),
        "Pending" or "PendingApproval" => (PendingPillBack, PendingPillText),
        "Rejected" or "Cancelled" or "Canceled" => (RejectedPillBack, RejectedPillText),
        _ => (InactivePillBack, InactivePillText)
    };

    // ---- Data ----

    private async Task<BranchManagerContextDto?> LoadContextAsync()
    {
        try
        {
            var context = await _api.GetContextAsync();
            _branchName = context.BranchName;
            _branchBadge.BranchName = context.BranchName;

            await LoadOverviewAsync();
            return context;
        }
        catch (Exception exception)
        {
            _branchName = "Branch";
            _branchBadge.BranchName = null;
            _statusHint.Text =
                exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Conflict }
                    ? "Your account has no branch assignment. Ask the Tenant Admin to assign you to a branch."
                    : $"Could not load your branch: {exception.Message}";
            return null;
        }
    }

    private async Task RefreshAsync(bool announce)
    {
        try
        {
            await _api.GetContextAsync();
            switch (_page)
            {
                case WorkspacePage.Overview:
                    await LoadOverviewAsync();
                    break;
                case WorkspacePage.Operations:
                    await LoadRequestsAsync();
                    break;
                case WorkspacePage.SaleApprovals:
                    await LoadSaleApprovalsAsync();
                    break;
                case WorkspacePage.InventoryReports:
                    await RefreshInventoryReportAsync();
                    break;
                default:
                    await LoadPerformanceAsync();
                    break;
            }

            if (announce && _page == WorkspacePage.Overview)
                _statusHint.Text = $"Updated {DateTime.Now:t}. {_statusHint.Text}";
        }
        catch (Exception exception)
        {
            SetHint(_statusHint, exception.Message, isError: true);
        }
    }

    private async Task LoadOverviewAsync()
    {
        try
        {
            var overview = await _api.GetOverviewAsync();
            _todaySales.Value = TenantCurrencyFormatter.Format(overview.TodaySales);
            _todayCount.Value = overview.TodaySaleCount.ToString("N0");
            _monthSales.Value = TenantCurrencyFormatter.Format(overview.MonthSales);
            _pendingOps.Value = overview.PendingOrderApprovals.ToString("N0");
            _pendingApprovals.Value = overview.PendingSaleApprovals.ToString("N0");
            _lowStock.Value = overview.LowStockProducts.ToString("N0");
            _openShifts.Value = overview.OpenShifts.ToString("N0");
            _branchName = overview.BranchName;
            _branchBadge.BranchName = overview.BranchName;
            if (_page == WorkspacePage.Overview)
                _title.Text = overview.BranchName;

            if (_selectedOverviewMetric is null)
            {
                _overviewEmpty.Text = "Select a metric to view details.";
                _overviewEmpty.Visible = true;
                _statusHint.ForeColor = Palette.TextSecondary.Color;
                _statusHint.Text = "Select a metric to view details.";
            }
            else
            {
                await LoadOverviewDetailsAsync();
            }
        }
        catch (Exception exception)
        {
            SetHint(_statusHint, exception.Message, isError: true);
        }
    }

    private async Task SelectOverviewMetricAsync(OverviewMetric metric)
    {
        foreach (var pair in _overviewTiles)
            pair.Value.Selected = pair.Key == metric;

        _selectedOverviewMetric = metric;
        _detailHeading.Text = $"{OverviewMetricLabel(metric).ToUpperInvariant()} — DETAILS";
        ConfigureOverviewColumns(metric);
        await LoadOverviewDetailsAsync();
    }

    private async Task LoadOverviewDetailsAsync()
    {
        if (_selectedOverviewMetric is not { } metric)
        {
            _overviewDetails.DataSource = null;
            _overviewEmpty.Text = "Select a metric to view details.";
            _overviewEmpty.Visible = true;
            _statusHint.Text = "Select a metric to view details.";
            return;
        }

        try
        {
            _overviewDetailRows.Clear();
            _overviewDetailRows.AddRange(
                await _api.GetOverviewDetailsAsync(OverviewMetricKey(metric)));
            BindOverviewDetails();
        }
        catch (Exception exception)
        {
            SetHint(_statusHint, exception.Message, isError: true);
            _overviewEmpty.Text = "Details could not be loaded.";
            _overviewEmpty.Visible = true;
        }
    }

    private void BindOverviewDetails()
    {
        if (_selectedOverviewMetric is not { } metric)
        {
            _overviewDetails.DataSource = null;
            _overviewEmpty.Text = "Select a metric to view details.";
            _overviewEmpty.Visible = true;
            _statusHint.Text = "Select a metric to view details.";
            return;
        }

        var query = _search.SearchText;
        var rows = _overviewDetailRows.Where(row => MatchesSearch(
            query,
            row.Reference,
            row.Label,
            row.Status,
            row.Detail,
            row.Amount,
            row.Quantity,
            row.ReorderLevel,
            row.OccurredAtUtc)).ToList();

        _overviewDetails.DataSource = new BindingList<BranchManagerDetailRowDto>(rows);
        _overviewEmpty.Visible = rows.Count == 0;
        _overviewEmpty.Text = _overviewDetailRows.Count == 0
            ? $"No {OverviewMetricLabel(metric).ToLowerInvariant()} details at this branch."
            : "No details match your search.";

        _statusHint.ForeColor = Palette.TextSecondary.Color;
        _statusHint.Text = query.Length == 0
            ? $"{OverviewMetricLabel(metric)} · {rows.Count:N0} detail row(s)."
            : $"{OverviewMetricLabel(metric)} · {rows.Count:N0} of {_overviewDetailRows.Count:N0} rows match the search.";
    }

    private async Task LoadRequestsAsync()
    {
        try
        {
            _requests.Clear();
            _requests.AddRange(await _api.GetOrderApprovalsAsync("Pending"));
            BindRequests();
        }
        catch (Exception exception)
        {
            SetHint(_requestsHint, exception.Message, isError: true);
        }
    }

    private void BindRequests()
    {
        var query = _search.SearchText;
        var rows = _requests.Where(request => MatchesSearch(
            query,
            request.OrderNumber,
            OrderApprovalTypeLabel(request.RequestType),
            request.Status,
            request.SupplierName,
            request.RequestedBy,
            request.Reason,
            request.TotalCost)).ToList();

        _requestsGrid.DataSource = new BindingList<OrderApprovalDto>(rows);
        _requestsHint.Text = _requests.Count == 0
            ? "No purchase orders are waiting for approval at this branch."
            : query.Length == 0
                ? $"{_requests.Count} order(s) waiting. Approving unlocks Place order."
                : $"{rows.Count} of {_requests.Count} pending order approval(s) match the search.";
        UpdateRequestActions();
    }

    private static string OrderApprovalTypeLabel(string requestType) => requestType switch
    {
        "PurchaseOrderApproval" => "Product order",
        "MaterialOrderApproval" => "Material order",
        _ => requestType
    };

    private void UpdateRequestActions()
    {
        var selected = _requestsGrid.CurrentRow?.DataBoundItem is OrderApprovalDto;
        _approveRequest.Enabled = selected;
        _rejectRequest.Enabled = selected;
        _viewRequest.Enabled = selected;
    }

    private async Task DecideRequestAsync(bool approve)
    {
        if (_requestsGrid.CurrentRow?.DataBoundItem is not OrderApprovalDto request)
            return;

        var note = PromptDecision(
            approve ? "Approve supplier order" : "Reject supplier order",
            $"{request.OrderNumber} · {OrderApprovalTypeLabel(request.RequestType)}\n" +
            $"Supplier: {request.SupplierName} · {TenantCurrencyFormatter.Format(request.TotalCost)}\n" +
            $"Requested by {request.RequestedBy}: {request.Reason}",
            approve);
        if (note is null) return;

        try
        {
            await _api.DecideRequestAsync(request.Id, approve, note);
            await LoadRequestsAsync();
            await LoadOverviewAsync();
        }
        catch (Exception exception)
        {
            SetHint(_requestsHint, exception.Message, isError: true);
        }
    }

    private void ShowRequestDetails()
    {
        if (_requestsGrid.CurrentRow?.DataBoundItem is not OrderApprovalDto request)
            return;

        var lines = new List<string>
        {
            $"{request.OrderNumber} · {OrderApprovalTypeLabel(request.RequestType)} · {request.Status}",
            $"Branch: {request.BranchName} · supplier: {request.SupplierName}",
            $"Order value: {TenantCurrencyFormatter.Format(request.TotalCost)}",
            $"Requested by {request.RequestedBy} on {request.RequestedAtUtc.ToLocalTime():g}",
            $"Reason: {request.Reason}",
            "",
            "Lines:"
        };
        foreach (var line in request.Lines)
        {
            lines.Add($"  {line.Sku} · {line.ItemName} — {line.Quantity:0.###} {line.UnitOfMeasure} " +
                $"at {TenantCurrencyFormatter.Format(line.UnitCost)} = {TenantCurrencyFormatter.Format(line.LineTotal)}");
        }
        if (request.DecisionNote is not null)
            lines.Add($"Decision: {request.DecidedBy} · {request.DecisionNote}");

        MessageBox.Show(this, string.Join("\n", lines), request.OrderNumber);
    }

    private async Task LoadSaleApprovalsAsync()
    {
        try
        {
            _saleApprovals.Clear();
            _saleApprovals.AddRange(await _api.GetSaleApprovalsAsync("Pending"));
            BindSaleApprovals();
        }
        catch (Exception exception)
        {
            SetHint(_approvalsHint, exception.Message, isError: true);
        }
    }

    private void BindSaleApprovals()
    {
        var query = _search.SearchText;
        var rows = _saleApprovals.Where(request => MatchesSearch(
            query,
            request.Number,
            request.SaleNumber,
            request.RequestType,
            request.Status,
            request.RequestedBy,
            request.Reason)).ToList();

        _approvalsGrid.DataSource = new BindingList<SaleApprovalDto>(rows);
        _approvalsHint.Text = _saleApprovals.Count == 0
            ? "No pending sale approvals for this branch."
            : query.Length == 0
                ? $"{_saleApprovals.Count} pending request(s). Approval applies the change once."
                : $"{rows.Count} of {_saleApprovals.Count} pending request(s) match the search.";
        UpdateSaleActions();
    }

    private void UpdateSaleActions()
    {
        var selected = _approvalsGrid.CurrentRow?.DataBoundItem is SaleApprovalDto;
        _approveSale.Enabled = selected;
        _rejectSale.Enabled = selected;
        _viewSale.Enabled = selected;
    }

    private async Task DecideSaleAsync(bool approve)
    {
        if (_approvalsGrid.CurrentRow?.DataBoundItem is not SaleApprovalDto request)
            return;

        var note = PromptDecision(
            approve ? "Approve sale change" : "Reject sale change",
            $"{request.Number} · {request.RequestType} on {request.SaleNumber}\n{request.Reason}",
            approve);
        if (note is null) return;

        try
        {
            await _api.DecideSaleApprovalAsync(request.Id, approve, note);
            await LoadSaleApprovalsAsync();
            await LoadOverviewAsync();
        }
        catch (Exception exception)
        {
            SetHint(_approvalsHint, exception.Message, isError: true);
        }
    }

    private void ShowSaleDetails()
    {
        if (_approvalsGrid.CurrentRow?.DataBoundItem is not SaleApprovalDto request)
            return;

        var lines = new List<string>
        {
            $"{request.Number} · {request.RequestType} · {request.Status}",
            $"Sale {request.SaleNumber} ({request.SaleStatus}) · total {TenantCurrencyFormatter.Format(request.SaleTotal)}",
            $"Requested by {request.RequestedBy} on {request.RequestedAtUtc.ToLocalTime():g}",
            $"Reason: {request.Reason}"
        };
        if (request.RequestedAmount > 0)
            lines.Add($"Requested amount: {TenantCurrencyFormatter.Format(request.RequestedAmount)}");
        if (request.SaleLineLabel is not null)
            lines.Add($"Line: {request.SaleLineLabel} · {request.Quantity} unit(s)");
        else if (request.Quantity > 0)
            lines.Add($"Units: {request.Quantity}");
        if (request.DecisionNote is not null)
            lines.Add($"Decision: {request.DecidedBy} · {request.DecisionNote}");

        MessageBox.Show(this, string.Join("\n", lines), request.Number);
    }

    private async Task LoadPerformanceAsync()
    {
        if (_fromDate.Value.Date > _toDate.Value.Date)
        {
            SetHint(_performanceHint, "The start date must be on or before the end date.", isError: true);
            return;
        }

        try
        {
            var from = new DateTimeOffset(DateTime.SpecifyKind(_fromDate.Value.Date, DateTimeKind.Local));
            var to = new DateTimeOffset(DateTime.SpecifyKind(_toDate.Value.Date.AddDays(1), DateTimeKind.Local));
            _performance = await _api.GetPerformanceAsync(from, to);
            BindPerformance();
        }
        catch (Exception exception)
        {
            SetHint(_performanceHint, exception.Message, isError: true);
        }
    }

    private void BindPerformance()
    {
        if (_performance is not { } report)
            return;

        _perfSales.Value = report.SaleCount.ToString("N0");
        _perfUnits.Value = report.UnitsSold.ToString("N0");
        _perfNet.Value = TenantCurrencyFormatter.Format(report.NetSales);
        _perfRefunds.Value = TenantCurrencyFormatter.Format(report.RefundAmount);
        _perfVoids.Value = report.VoidCount.ToString("N0");

        var summary =
            $"{report.BranchName} · {report.SaleCount:N0} sale(s), " +
            $"average net sale {TenantCurrencyFormatter.Format(report.AverageSale)} · " +
            $"{report.RefundCount:N0} refund(s), {report.VoidCount:N0} void(s)";
        SetHint(_performanceHint, summary, isError: false);
        BindPerformanceDetails();
    }

    private void SelectPerformanceMetric(PerformanceMetric metric)
    {
        foreach (var pair in _performanceTiles)
            pair.Value.Selected = pair.Key == metric;

        _selectedPerformanceMetric = metric;
        _performanceHeading.Text = $"{PerformanceMetricLabel(metric).ToUpperInvariant()} — DETAILS";
        ConfigurePerformanceColumns(metric);
        BindPerformanceDetails();
    }

    private void BindPerformanceDetails()
    {
        if (_selectedPerformanceMetric is not { } metric)
        {
            _performanceDetails.DataSource = null;
            _performanceEmpty.Text = "Select a metric to view details.";
            _performanceEmpty.Visible = true;
            return;
        }

        var key = PerformanceMetricKey(metric);
        var query = _search.SearchText;
        var rows = (_performance?.Details ?? Array.Empty<BranchManagerDetailRowDto>())
            .Where(row => string.Equals(row.Metric, key, StringComparison.Ordinal))
            .Where(row => MatchesSearch(
                query,
                row.Reference,
                row.Label,
                row.Status,
                row.Detail,
                row.Amount,
                row.Quantity,
                row.ReorderLevel,
                row.OccurredAtUtc))
            .ToList();

        _performanceDetails.DataSource = new BindingList<BranchManagerDetailRowDto>(rows);
        _performanceEmpty.Visible = rows.Count == 0;
        _performanceEmpty.Text = _performance is null
            ? "Load a report to view details for this metric."
            : query.Length > 0
                ? "No details match your search."
                : $"No {PerformanceMetricLabel(metric).ToLowerInvariant()} details for this date range.";
    }

    private void ApplySearch()
    {
        switch (_page)
        {
            case WorkspacePage.Overview:
                BindOverviewDetails();
                break;
            case WorkspacePage.Operations:
                BindRequests();
                break;
            case WorkspacePage.SaleApprovals:
                BindSaleApprovals();
                break;
            case WorkspacePage.Performance:
                BindPerformanceDetails();
                break;
            case WorkspacePage.InventoryReports:
                BindInventoryReportRows();
                break;
        }
    }

    // ---- Navigation ----

    private void ShowPage(WorkspacePage page)
    {
        _page = page;
        _navOverview.Active = page == WorkspacePage.Overview;
        _navAttendance.Active = page == WorkspacePage.Attendance;
        _navOperations.Active = page == WorkspacePage.Operations;
        _navApprovals.Active = page == WorkspacePage.SaleApprovals;
        _navPerformance.Active = page == WorkspacePage.Performance;
        _navInventory.Active = page == WorkspacePage.InventoryReports;
        _overviewPage.Visible = page == WorkspacePage.Overview;
        _attendancePage.Visible = page == WorkspacePage.Attendance;
        _operationsPage.Visible = page == WorkspacePage.Operations;
        _approvalsPage.Visible = page == WorkspacePage.SaleApprovals;
        _performancePage.Visible = page == WorkspacePage.Performance;
        _inventoryPage.Visible = page == WorkspacePage.InventoryReports;

        switch (page)
        {
            case WorkspacePage.Overview:
                _title.Text = _branchName;
                _subtitle.Text = "Today at a glance. Select a metric.";
                _search.PlaceholderText = "Search";
                break;
            case WorkspacePage.Attendance:
                _title.Text = "Attendance";
                _subtitle.Text = $"Daily attendance for {_branchName} only.";
                _search.PlaceholderText = "Search attendance";
                break;
            case WorkspacePage.Operations:
                _title.Text = "Order approvals";
                _subtitle.Text = "Order drafts awaiting your approval.";
                _search.PlaceholderText = "Search order approvals";
                break;
            case WorkspacePage.SaleApprovals:
                _title.Text = "Sale approvals";
                _subtitle.Text = "Void, refund and discount requests.";
                _search.PlaceholderText = "Search sale approvals";
                break;
            case WorkspacePage.InventoryReports:
                _title.Text = "Inventory reports";
                _subtitle.Text = $"Stock levels and movements for {_branchName} only.";
                _search.PlaceholderText = "Search inventory reports";
                break;
            default:
                _title.Text = "Branch performance";
                _subtitle.Text = "Sales metrics for your branch only.";
                _search.PlaceholderText = "Search the report";
                break;
        }

        // Each page starts with an empty search so no filter leaks across pages.
        _search.SetSearchText(string.Empty);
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

    private string? PromptDecision(string title, string message, bool approving)
    {
        using var dialog = new DecisionDialog(title, message, approving);
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.Note : null;
    }

    private static void SetHint(Label label, string text, bool isError)
    {
        label.Text = text;
        label.ForeColor = isError ? ErrorTextColor : Palette.TextSecondary.Color;
    }

    private static string OverviewMetricKey(OverviewMetric metric) => metric switch
    {
        OverviewMetric.TodaySales => "todaySales",
        OverviewMetric.TodayReceipts => "todayReceipts",
        OverviewMetric.MonthToDate => "monthToDate",
        OverviewMetric.OrderApprovals => "orderApprovals",
        OverviewMetric.SaleApprovals => "saleApprovals",
        OverviewMetric.LowStock => "lowStock",
        _ => "openShifts"
    };

    private static string PerformanceMetricKey(PerformanceMetric metric) => metric switch
    {
        PerformanceMetric.Sales => "sales",
        PerformanceMetric.Units => "units",
        PerformanceMetric.NetSales => "netSales",
        PerformanceMetric.Refunds => "refunds",
        _ => "voids"
    };

    private static string OverviewMetricLabel(OverviewMetric metric) => metric switch
    {
        OverviewMetric.TodaySales => "Today's sales",
        OverviewMetric.TodayReceipts => "Today's receipts",
        OverviewMetric.MonthToDate => "Month to date",
        OverviewMetric.OrderApprovals => "Order approvals",
        OverviewMetric.SaleApprovals => "Sale approvals",
        OverviewMetric.LowStock => "Low-stock products",
        _ => "Open cashier shifts"
    };

    private static string PerformanceMetricLabel(PerformanceMetric metric) => metric switch
    {
        PerformanceMetric.Sales => "Sales",
        PerformanceMetric.Units => "Units sold",
        PerformanceMetric.NetSales => "Net sales",
        PerformanceMetric.Refunds => "Refunds",
        _ => "Voids"
    };

    private static string GetInitial(string email)
    {
        var trimmed = email.Trim();
        return trimmed.Length == 0 ? "?" : char.ToUpperInvariant(trimmed[0]).ToString();
    }

    private static Color Lighten(Color color, float amount) => Color.FromArgb(
        color.R + (int)((255 - color.R) * amount),
        color.G + (int)((255 - color.G) * amount),
        color.B + (int)((255 - color.B) * amount));

    private static bool MatchesSearch(string query, params object?[] fields)
    {
        var terms = query.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0)
            return true;

        var haystack = string.Join('\n', fields.Select(field => field?.ToString() ?? string.Empty));
        return terms.All(term => haystack.Contains(term, StringComparison.CurrentCultureIgnoreCase));
    }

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

    /// <summary>The decision prompt: the request summary, a required note and Approve / Reject.</summary>
    private sealed class DecisionDialog : Form
    {
        private const int DialogWidth = 480;

        private readonly TextBox _note = new()
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical
        };

        public DecisionDialog(string title, string message, bool approving)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();

            const int inner = DialogWidth - DialogChrome.Pad * 2;
            // A refund or discount reason can run to several lines. Let the message grow so the
            // manager sees the whole request instead of a clipped paragraph.
            var messageHeight = Math.Min(
                200,
                DialogChrome.MeasureWrappedHeight(message, DialogChrome.SubtitleFont, inner - 8));
            var noteTop = 34 + messageHeight + 22;
            var buttonTop = noteTop + 96 + 24;
            ClientSize = new Size(DialogWidth, buttonTop + DialogChrome.ButtonHeight + DialogChrome.Pad - 4);
            Text = title;

            Controls.Add(DialogChrome.CreateHeader(this, title, approving
                ? "Approving applies the change to the branch records."
                : "Rejecting records the decision and changes nothing else.", DialogWidth));

            var messageLabel = new Label
            {
                Text = message,
                Font = DialogChrome.SubtitleFont,
                ForeColor = DialogChrome.MutedColor,
                BackColor = Color.Transparent,
                AutoSize = false,
                TextAlign = ContentAlignment.TopLeft,
                Location = new Point(DialogChrome.Pad, 34),
                Size = new Size(inner, messageHeight)
            };

            var noteLabel = new Label
            {
                Text = "Decision note (required)",
                Font = new Font("Segoe UI Semibold", 9F),
                ForeColor = DialogChrome.TitleColor,
                BackColor = Color.Transparent,
                Location = new Point(DialogChrome.Pad, noteTop - 22),
                Size = new Size(inner, 18)
            };

            var noteFrame = new Panel
            {
                BackColor = Color.White,
                Location = new Point(DialogChrome.Pad, noteTop),
                Size = new Size(inner, 90)
            };
            noteFrame.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(208, 213, 221));
                e.Graphics.DrawRectangle(pen, 0, 0, noteFrame.Width - 1, noteFrame.Height - 1);
            };
            _note.BorderStyle = BorderStyle.None;
            _note.Font = new Font("Segoe UI", 10F);
            _note.SetBounds(8, 8, inner - 16, 74);
            noteFrame.Controls.Add(_note);

            var primary = new DialogButton(approving ? "Approve" : "Reject", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 110, buttonTop),
                Size = new Size(110, DialogChrome.ButtonHeight)
            };
            primary.Click += (_, _) =>
            {
                if (Note.Length < 3)
                {
                    MessageBox.Show(this, "Enter at least a short decision note.", "Decision note");
                    return;
                }

                DialogResult = DialogResult.OK;
                Close();
            };

            var cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(primary.Left - 12 - 96, buttonTop),
                Size = new Size(96, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange([messageLabel, noteLabel, noteFrame, cancel, primary]);
            AcceptButton = primary;
            CancelButton = cancel;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            _note.Focus();
        }

        public string Note => _note.Text.Trim();
    }
}
