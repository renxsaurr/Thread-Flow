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
/// The Finance workspace: overview, accounting entries, monthly budgets, and taxes &amp;
/// statements. It uses the same borderless shell, sidebar and tables as the other role
/// workspaces. A Finance Officer brings in completed transactions, posts and corrects them; on a
/// branch tenant the officer sees only the assigned branch. Opened by the Tenant Admin, the same
/// screens are read-only and can show every branch or the consolidated company. Branch controls
/// appear only when the tenant has branches; the API enforces the same scope on every call.
/// </summary>
public sealed partial class FinanceForm : Form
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
    private const int FilterBarHeight = 78;

    private static readonly HashSet<string> PillColumns = ["StatusLabel", "Status", "Severity"];

    private static readonly Pallets Palette = new();
    private static readonly Shades BrandShades = new();
    private static readonly Tints BrandTints = new();
    private static readonly Color NavIconColor = Color.FromArgb(75, 85, 99);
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
    private static readonly Color WarningPillBack = Color.FromArgb(254, 243, 199);
    private static readonly Color WarningPillText = Color.FromArgb(146, 64, 14);
    private static readonly Color ErrorPillBack = Color.FromArgb(254, 226, 226);
    private static readonly Color ErrorPillText = Color.FromArgb(153, 27, 27);

    private static readonly Font TitleFont = new("Segoe UI", 18F, FontStyle.Bold);
    private static readonly Font SubtitleFont = new("Segoe UI", 9.5F);
    private static readonly Font GridFont = new("Segoe UI", 9F);
    private static readonly Font GridHeaderFont = new("Segoe UI Semibold", 9F);
    private static readonly Font GridBoldFont = new("Segoe UI Semibold", 9F);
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
        Accounting,
        Budgets,
        Reports
    }

    private enum NavIcon
    {
        Overview,
        People,
        Clock,
        Calendar,
        Wallet,
        Ledger,
        Chart,
        Document,
        LogOut
    }

    private enum ReportKind
    {
        TaxSummary,
        TaxTransactions,
        IncomeStatement,
        BalanceSheet,
        CashFlow,
        TrialBalance
    }

    private sealed record BranchOption(Guid? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed record MonthOption(int Year, int Month)
    {
        public override string ToString() => new DateTime(Year, Month, 1).ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    }

    private sealed record ReportOption(ReportKind Kind, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed record TextOption(string Value, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>A display row for the tax summary and the trial balance, with total rows in bold.</summary>
    private sealed record TotalsRow(string Label, string Detail, string Detail2, decimal? First, decimal? Second, string Note, bool IsTotal);

    private readonly FinanceApiClient _api = new();
    private readonly bool _adminView;

    private readonly Panel _content = new ResizeEdgePanel();
    private readonly Panel _topBar = new ResizeEdgePanel();
    private readonly Panel _sidebar = new ResizeEdgePanel();
    private readonly Panel _sidebarEdge = new();
    private readonly Panel _pageHost = new();
    private readonly Panel _filterBar = new();
    private readonly Panel _overviewPage = new();
    private readonly Panel _accountingPage = new();
    private readonly Panel _budgetsPage = new();
    private readonly Panel _reportsPage = new();

    // UseMnemonic off: "Taxes & statements" must show the ampersand, not underline the next letter.
    private readonly Label _title = new() { UseMnemonic = false };
    private readonly Label _subtitle = new() { UseMnemonic = false };

    private readonly SidebarNavButton _navOverview = new("Overview", NavIcon.Overview);
    private readonly SidebarNavButton _navAccounting = new("Accounting", NavIcon.Ledger);
    private readonly SidebarNavButton _navBudgets = new("Budgets", NavIcon.Chart);
    private readonly SidebarNavButton _navReports = new("Taxes & statements", NavIcon.Document);
    private readonly SidebarNavButton _navLogout;

    private readonly CaptionButton _captionMinimize = new(CaptionGlyph.Minimize);
    private readonly CaptionButton _captionMaximize = new(CaptionGlyph.Maximize);
    private readonly CaptionButton _captionClose = new(CaptionGlyph.Close);
    private readonly AvatarButton _avatar = new();
    private readonly HeaderSearchBox _search = new("Search");
    private readonly RolePill _rolePill;
    private readonly RoundedButton _refresh = MakeSecondaryButton("Refresh");

    // Filter bar, shared by every page.
    private readonly ComboBox _period = new SelectBox();
    private readonly DateField _from = new();
    private readonly DateField _to = new();
    private readonly ComboBox _month = new SelectBox();
    private readonly ComboBox _branch = new SelectBox();
    private readonly ComboBox _entryStatus = new SelectBox();
    private readonly ComboBox _entrySource = new SelectBox();
    private readonly ComboBox _report = new SelectBox();
    private readonly Panel _periodGroup = new();
    private readonly Panel _fromGroup = new();
    private readonly Panel _toGroup = new();
    private readonly Panel _monthGroup = new();
    private readonly Panel _branchGroup = new();
    private readonly Panel _statusGroup = new();
    private readonly Panel _sourceGroup = new();
    private readonly Panel _reportGroup = new();

    // Overview.
    private readonly StatTile _revenueTile = new("REVENUE", selectable: false);
    private readonly StatTile _expenseTile = new("EXPENSES", selectable: false);
    private readonly StatTile _netTile = new("NET INCOME", selectable: false);
    private readonly StatTile _cashTile = new("CASH ON HAND", selectable: false);
    private readonly Label _overviewSummary = new();
    private readonly DataGridView _issuesGrid = new();
    private readonly Label _issuesEmpty = new();
    private readonly Label _overviewHint = new();
    private readonly RoundedButton _notConnected = MakeSecondaryButton("Not connected to Finance");

    // Accounting.
    private readonly DataGridView _entriesGrid = new();
    private readonly Label _entriesEmpty = new();
    private readonly Label _accountingHint = new();
    private readonly RoundedButton _bringIn = MakePrimaryButton("Bring in transactions");
    private readonly RoundedButton _postSelected = MakeSecondaryButton("Post selected");
    private readonly RoundedButton _postAll = MakeSecondaryButton("Post all pending");
    private readonly RoundedButton _recordExpense = MakeSecondaryButton("Record expense");
    private readonly RoundedButton _entryDetails = MakeSecondaryButton("Details");

    // Budgets.
    private readonly DataGridView _budgetGrid = new();
    private readonly Label _budgetEmpty = new();
    private readonly Label _budgetHint = new();
    private readonly RoundedButton _setBudget = MakePrimaryButton("Set budget");
    private readonly RoundedButton _budgetHistory = MakeSecondaryButton("History");

    // Taxes & statements.
    private readonly DataGridView _reportGrid = new();
    private readonly Label _reportEmpty = new();
    private readonly Label _reportHint = new();
    private readonly RoundedButton _printReport = MakePrimaryButton("Preview & print");
    private readonly RoundedButton _exportReport = MakeSecondaryButton("Export CSV");
    private readonly RoundedButton _reportIssues = MakeSecondaryButton("Checks");

    private readonly ToolTip _tooltip = new();
    private readonly string _accountEmail;
    private FinanceContextDto? _context;
    private WorkspacePage _page = WorkspacePage.Overview;
    private bool _suppressFilterEvents;
    private int _loadVersion;

    private List<FinanceIssueDto> _overviewIssues = [];
    private IReadOnlyList<string> _notConnectedItems = [];
    private List<JournalEntryRowDto> _entries = [];
    private List<BudgetRowDto> _budgets = [];
    private TaxSummaryDto? _tax;
    private FinancialStatementsDto? _statements;
    private List<FinanceIssueDto> _reportChecks = [];

    private ProfilePopup? _profilePopup;
    private long _profileClosedTick;
    private bool _ignoreAvatarClick;

    private string AccountRoleLabel => _adminView ? "TENANT ADMIN · FINANCE" : "FINANCE OFFICER";
    private bool BranchEnabled => _context?.BranchEnabled == true;
    private bool CanPost => !_adminView && _context?.CanPost == true && _context.IsConfigured;
    private Guid? SelectedBranchId => (_branch.SelectedItem as BranchOption)?.Id;
    private string ScopeName => BranchEnabled ? (_branch.SelectedItem as BranchOption)?.Name ?? "Branch" : "Company";

    /// <param name="adminView">
    /// Opens the workspace for the Tenant Admin: read-only, with every branch and the
    /// consolidated company available, and a way back to administration instead of logging out.
    /// </param>
    public FinanceForm(bool adminView = false)
    {
        var user = ApiSession.Current?.User
            ?? throw new InvalidOperationException("Sign in before opening the workspace.");

        _adminView = adminView;
        ThreadFlowTheme.Apply(this);
        SuspendLayout();

        _accountEmail = user.Email;
        _rolePill = new RolePill(AccountRoleLabel);
        _navLogout = new SidebarNavButton(adminView ? "Back to administration" : "Log out", NavIcon.LogOut);

        BuildForm();

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = $"ThreadFlow | Finance | {user.Email}";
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
            ShowPage(WorkspacePage.Overview);
            await LoadContextAsync();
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
        _title.AutoEllipsis = true;
        _title.TextAlign = ContentAlignment.MiddleLeft;
        _title.Location = new Point(ContentLeft, 24);
        _title.Size = new Size(640, 34);
        _title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _subtitle.Font = SubtitleFont;
        _subtitle.ForeColor = Palette.TextSecondary.Color;
        _subtitle.BackColor = Color.Transparent;
        _subtitle.AutoSize = false;
        _subtitle.AutoEllipsis = true;
        _subtitle.TextAlign = ContentAlignment.MiddleLeft;
        _subtitle.Location = new Point(ContentLeft, 60);
        _subtitle.Size = new Size(FormWidth - ContentLeft - SideMargin - 130, 20);
        _subtitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _refresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _refresh.Size = new Size(110, 36);
        _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _refresh.Click += async (_, _) => await LoadContextAsync();

        var contentWidth = FormWidth - ContentLeft - SideMargin;
        var headerDivider = new Panel
        {
            BackColor = BrandTints.iceBlue.Color,
            Location = new Point(ContentLeft, 92),
            Size = new Size(contentWidth, 1),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        BuildPages();
        BuildFilterBar();

        _pageHost.Location = new Point(ContentLeft, HeaderHeight);
        _pageHost.Size = new Size(contentWidth, FormHeight - HeaderHeight);
        _pageHost.BackColor = Palette.BackgroundSecondary.Color;
        _pageHost.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        _content.Controls.AddRange([_sidebar, _sidebarEdge, _title, _subtitle, _refresh, headerDivider, _pageHost]);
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
        _rolePill.Size = new Size(_adminView ? 190 : 160, 22);

        _search.Size = new Size(400, 36);
        _search.SearchChanged += (_, _) => ApplySearch();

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
        _avatar.Text = GetInitial(_accountEmail);
        _avatar.Size = new Size(AvatarSize, AvatarSize);
        _avatar.Location = new Point(FormWidth - captionWidth * 3 - AvatarGap - AvatarSize, (TopBarHeight - AvatarSize) / 2);
        _avatar.Anchor = AnchorStyles.Top | AnchorStyles.Right;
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

        var navItems = new[] { _navOverview, _navAccounting, _navBudgets, _navReports };
        for (var i = 0; i < navItems.Length; i++)
        {
            var item = navItems[i];
            item.Location = new Point(0, 16 + i * (NavItemHeight + 4));
            item.Size = new Size(SidebarWidth, NavItemHeight);
            item.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        }

        _navOverview.Click += async (_, _) => await GoToAsync(WorkspacePage.Overview);
        _navAccounting.Click += async (_, _) => await GoToAsync(WorkspacePage.Accounting);
        _navBudgets.Click += async (_, _) => await GoToAsync(WorkspacePage.Budgets);
        _navReports.Click += async (_, _) => await GoToAsync(WorkspacePage.Reports);
        _navLogout.Click += (_, _) =>
        {
            if (_adminView)
                Close();
            else
                LogOut();
        };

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
        _sidebarEdge.BackColor = SidebarBackColor;
        _sidebarEdge.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
    }

    /// <summary>
    /// Period, branch and page-specific filters in one strip above every page. It wraps onto a
    /// second row on a narrow window instead of hiding a filter.
    /// </summary>
    private void BuildFilterBar()
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = true,
            AutoScroll = false,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = new Padding(0, 8, 0, 0),
            Margin = Padding.Empty
        };

        _period.Items.AddRange([
            new TextOption("month", "This month"),
            new TextOption("lastMonth", "Last month"),
            new TextOption("quarter", "This quarter"),
            new TextOption("fiscalYtd", "Fiscal year to date"),
            new TextOption("lastFiscal", "Last fiscal year"),
            new TextOption("custom", "Custom dates")
        ]);
        _entryStatus.Items.AddRange([
            new TextOption(string.Empty, "All statuses"),
            new TextOption("PendingReview", "Pending review"),
            new TextOption("Posted", "Posted"),
            new TextOption("Discarded", "Discarded")
        ]);
        _entrySource.Items.AddRange([
            new TextOption(string.Empty, "All sources"),
            new TextOption("Sales", "Sales"),
            new TextOption("Refunds", "Refunds"),
            new TextOption("Purchasing", "Purchase orders"),
            new TextOption("Materials", "Material orders"),
            new TextOption("Payroll", "Payroll"),
            new TextOption("Manual", "Expenses & adjustments"),
            new TextOption("Reversal", "Reversals")
        ]);
        _report.Items.AddRange([
            new ReportOption(ReportKind.TaxSummary, "Tax summary"),
            new ReportOption(ReportKind.TaxTransactions, "Tax: transactions used"),
            new ReportOption(ReportKind.IncomeStatement, "Income statement"),
            new ReportOption(ReportKind.BalanceSheet, "Balance sheet"),
            new ReportOption(ReportKind.CashFlow, "Cash flow statement"),
            new ReportOption(ReportKind.TrialBalance, "Trial balance")
        ]);

        var month = DateTime.Today;
        _from.Value = new DateTime(month.Year, month.Month, 1);
        _to.Value = new DateTime(month.Year, month.Month, 1).AddMonths(1).AddDays(-1);

        // Widths fit the longest value at 96 DPI ("Wed, 30 Sep 2026", "Expenses & adjustments")
        // plus the field padding and icon, so nothing is cut off with an ellipsis.
        MakeFilterGroup(_periodGroup, "Period", _period, 180);
        MakeFilterGroup(_fromGroup, "From", _from, 186);
        MakeFilterGroup(_toGroup, "To", _to, 186);
        MakeFilterGroup(_monthGroup, "Budget month", _month, 190);
        MakeFilterGroup(_branchGroup, "Branch", _branch, 230);
        MakeFilterGroup(_statusGroup, "Status", _entryStatus, 160);
        MakeFilterGroup(_sourceGroup, "Source", _entrySource, 210);
        MakeFilterGroup(_reportGroup, "Report", _report, 220);

        flow.Controls.AddRange([_reportGroup, _periodGroup, _fromGroup, _toGroup, _monthGroup, _branchGroup, _statusGroup, _sourceGroup]);
        _branchGroup.Visible = false;

        _suppressFilterEvents = true;
        _period.SelectedIndex = 0;
        _entryStatus.SelectedIndex = 0;
        _entrySource.SelectedIndex = 0;
        _report.SelectedIndex = 0;
        _suppressFilterEvents = false;

        _period.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressFilterEvents)
                return;
            ApplyPeriodPreset();
            await ReloadPageAsync();
        };
        _from.ValueChanged += async (_, _) => await DatesChangedAsync();
        _to.ValueChanged += async (_, _) => await DatesChangedAsync();
        foreach (var box in new[] { _month, _branch, _entryStatus, _entrySource, _report })
        {
            box.SelectedIndexChanged += async (_, _) =>
            {
                if (!_suppressFilterEvents)
                    await ReloadPageAsync();
            };
        }

        _filterBar.Dock = DockStyle.Top;
        _filterBar.Height = FilterBarHeight;
        _filterBar.BackColor = Palette.BackgroundSecondary.Color;
        _filterBar.Controls.Add(flow);

        // Grow to a second row when the filters wrap.
        flow.Layout += (_, _) =>
        {
            var bottom = flow.Controls.Cast<Control>().Where(control => control.Visible)
                .Select(control => control.Bottom + control.Margin.Bottom).DefaultIfEmpty(0).Max();
            var wanted = Math.Max((int)Math.Round(FilterBarHeight * DeviceDpi / 96f), bottom + flow.Padding.Bottom + 4);
            if (_filterBar.Height != wanted)
                _filterBar.Height = wanted;
        };

        // Added after the pages so it docks to the top before the pages fill the rest.
        _pageHost.Controls.Add(_filterBar);
    }

    private static void MakeFilterGroup(Panel group, string caption, Control input, int width)
    {
        var label = new Label
        {
            Text = caption,
            Font = GridHeaderFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(0, 0),
            Size = new Size(width, 20)
        };
        var frame = new FieldFrame(input)
        {
            Location = new Point(0, 22),
            Size = new Size(width, 38)
        };
        group.Size = new Size(width, 62);
        group.Margin = new Padding(0, 0, 12, 6);
        group.BackColor = Color.Transparent;
        group.Controls.AddRange([label, frame]);
    }

    private void BuildPages()
    {
        BuildOverviewPage();
        BuildAccountingPage();
        BuildBudgetsPage();
        BuildReportsPage();
        _pageHost.Controls.AddRange([_overviewPage, _accountingPage, _budgetsPage, _reportsPage]);
    }

    private void BuildOverviewPage()
    {
        PreparePage(_overviewPage);

        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 132,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = new Padding(0, 8, 0, 0)
        };
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var i = 0; i < 4; i++)
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        var tiles = new[] { _revenueTile, _expenseTile, _netTile, _cashTile };
        for (var i = 0; i < tiles.Length; i++)
        {
            tiles[i].Dock = DockStyle.Fill;
            tiles[i].Margin = new Padding(i == 0 ? 0 : 8, 0, i == tiles.Length - 1 ? 0 : 8, 0);
            stats.Controls.Add(tiles[i], i, 0);
        }

        _overviewSummary.Dock = DockStyle.Top;
        _overviewSummary.Height = 48;
        _overviewSummary.Font = SubtitleFont;
        _overviewSummary.ForeColor = Palette.TextPrimary.Color;
        _overviewSummary.BackColor = Color.Transparent;
        _overviewSummary.TextAlign = ContentAlignment.MiddleLeft;
        _overviewSummary.AutoEllipsis = true;
        _overviewSummary.Padding = new Padding(2, 4, 0, 0);

        var heading = new Label { Text = "ITEMS NEEDING REVIEW" };
        StyleSectionHeading(heading);

        StyleGrid(_issuesGrid);
        AddGridColumn(_issuesGrid, nameof(FinanceIssueDto.Severity), "Level", DataGridViewAutoSizeColumnMode.Fill, 70, 90);
        AddGridColumn(_issuesGrid, nameof(FinanceIssueDto.Source), "Area", DataGridViewAutoSizeColumnMode.Fill, 80, 90);
        AddGridColumn(_issuesGrid, nameof(FinanceIssueDto.Reference), "Item", DataGridViewAutoSizeColumnMode.Fill, 140, 120, wrap: true);
        AddGridColumn(_issuesGrid, nameof(FinanceIssueDto.BranchName), "Branch", DataGridViewAutoSizeColumnMode.Fill, 100, 90, wrap: true);
        AddGridColumn(_issuesGrid, nameof(FinanceIssueDto.Message), "What needs attention", DataGridViewAutoSizeColumnMode.Fill, 240, 200, wrap: true);
        AddGridColumn(_issuesGrid, nameof(FinanceIssueDto.WhereToFix), "Where to fix it", DataGridViewAutoSizeColumnMode.Fill, 180, 160, wrap: true);
        StyleEmptyState(_issuesEmpty, "Nothing needs review for this period.");

        _notConnected.Click += (_, _) => ShowNotConnected();
        var card = MakeDetailCard(_issuesGrid, _issuesEmpty);
        _overviewHint.Text = "Loading finance…";
        // Footer buttons get explicit sizes, as in the Inventory workspace, so labels never clip.
        _notConnected.Size = new Size(200, ButtonHeight);
        AddPage(_overviewPage, card, MakeFooter(_overviewHint, _notConnected));
        _overviewPage.Controls.Add(heading);
        _overviewPage.Controls.Add(_overviewSummary);
        _overviewPage.Controls.Add(stats);
    }

    private void BuildAccountingPage()
    {
        PreparePage(_accountingPage);
        StyleGrid(_entriesGrid);
        _entriesGrid.MultiSelect = true;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.EntryDate), "Date", fill, 90, 90, format: "d");
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.Number), "Entry no.", fill, 110, 110);
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.SourceModule), "Source", fill, 90, 80);
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.SourceReference), "Source transaction", fill, 140, 120, wrap: true);
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.Accounts), "Accounts", fill, 220, 160, wrap: true);
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.Amount), "Amount", fill, 110, 100, format: "C2", alignRight: true);
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.BranchName), "Branch", fill, 110, 90, wrap: true);
        AddGridColumn(_entriesGrid, nameof(JournalEntryRowDto.StatusLabel), "Status", fill, 130, 120);
        _entriesGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await ShowEntryAsync();
        };
        _entriesGrid.SelectionChanged += (_, _) => UpdateAccountingActions();
        StyleEmptyState(_entriesEmpty, "No entries for this period. Bring in transactions to record completed sales, refunds, received orders and payroll.");

        _bringIn.Click += async (_, _) => await BringInAsync();
        _postSelected.Click += async (_, _) => await PostAsync(all: false);
        _postAll.Click += async (_, _) => await PostAsync(all: true);
        _recordExpense.Click += async (_, _) => await RecordExpenseAsync();
        _entryDetails.Click += async (_, _) => await ShowEntryAsync();

        var card = MakeDetailCard(_entriesGrid, _entriesEmpty);
        _bringIn.Size = new Size(190, ButtonHeight);
        _postAll.Size = new Size(140, ButtonHeight);
        _postSelected.Size = new Size(124, ButtonHeight);
        _recordExpense.Size = new Size(134, ButtonHeight);
        _entryDetails.Size = new Size(90, ButtonHeight);
        AddPage(_accountingPage, card, MakeFooter(_accountingHint, _bringIn, _postAll, _postSelected, _recordExpense, _entryDetails));
    }

    private void BuildBudgetsPage()
    {
        PreparePage(_budgetsPage);
        StyleGrid(_budgetGrid);
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.AccountCode), "Code", fill, 60, 60);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.AccountName), "Account", fill, 200, 150, wrap: true);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.AccountType), "Type", fill, 80, 80);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.BranchName), "Branch", fill, 110, 90, wrap: true);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.Budget), "Budget", fill, 110, 100, format: "C2", alignRight: true);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.Actual), "Posted actual", fill, 110, 110, format: "C2", alignRight: true);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.Remaining), "Remaining", fill, 110, 100, format: "C2", alignRight: true);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.Status), "Status", fill, 120, 120);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.Revision), "Revision", fill, 70, 80, format: "N0", alignRight: true);
        AddGridColumn(_budgetGrid, nameof(BudgetRowDto.LastChangedBy), "Set by", fill, 140, 110, wrap: true);
        _budgetGrid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && _budgetGrid.Columns[e.ColumnIndex].Name == nameof(BudgetRowDto.Revision) && e.Value is 0)
            {
                e.Value = string.Empty;
                e.FormattingApplied = true;
            }
        };
        _budgetGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0 && CanPost)
                await SetBudgetAsync();
        };
        _budgetGrid.SelectionChanged += (_, _) => UpdateBudgetActions();
        StyleEmptyState(_budgetEmpty, "No revenue or expense accounts yet. The Tenant Admin adds them in Company Settings > Finance setup.");

        _setBudget.Click += async (_, _) => await SetBudgetAsync();
        _budgetHistory.Click += async (_, _) => await ShowBudgetHistoryAsync();

        var card = MakeDetailCard(_budgetGrid, _budgetEmpty);
        _setBudget.Size = new Size(120, ButtonHeight);
        _budgetHistory.Size = new Size(96, ButtonHeight);
        AddPage(_budgetsPage, card, MakeFooter(_budgetHint, _setBudget, _budgetHistory));
    }

    private void BuildReportsPage()
    {
        PreparePage(_reportsPage);
        StyleGrid(_reportGrid);
        _reportGrid.AllowUserToOrderColumns = false;
        _reportGrid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0)
                return;
            var item = _reportGrid.Rows[e.RowIndex].DataBoundItem;
            if (IsTotalRow(item))
                e.CellStyle!.Font = GridBoldFont;
            if (e.Value is null && _reportGrid.Columns[e.ColumnIndex].DefaultCellStyle.Format == "C2")
            {
                e.Value = string.Empty;
                e.FormattingApplied = true;
            }
        };
        StyleEmptyState(_reportEmpty, "Nothing has been posted for this period yet.");

        _printReport.Click += (_, _) => PrintReport();
        _exportReport.Click += (_, _) =>
        {
            if (BuildReport() is { } report)
                report.ExportCsv(this, $"{report.Title} {_from.Value:yyyy-MM-dd} to {_to.Value:yyyy-MM-dd}");
        };
        _reportIssues.Click += (_, _) => FinanceIssuesDialog.Show(this, "Checks and missing data",
            "Problems found while preparing this report. Nothing is filed; fix the items, then refresh.", _reportChecks, BranchEnabled);

        var card = MakeDetailCard(_reportGrid, _reportEmpty);
        _printReport.Size = new Size(150, ButtonHeight);
        _exportReport.Size = new Size(112, ButtonHeight);
        _reportIssues.Size = new Size(96, ButtonHeight);
        AddPage(_reportsPage, card, MakeFooter(_reportHint, _printReport, _exportReport, _reportIssues));
    }

    private static bool IsTotalRow(object? item) => item switch
    {
        StatementLineDto line => line.IsTotal,
        TotalsRow row => row.IsTotal,
        _ => false
    };

    // ---- Navigation and filters ----

    private async Task GoToAsync(WorkspacePage page)
    {
        ShowPage(page);
        await ReloadPageAsync();
    }

    private void ShowPage(WorkspacePage page)
    {
        _page = page;
        _navOverview.Active = page == WorkspacePage.Overview;
        _navAccounting.Active = page == WorkspacePage.Accounting;
        _navBudgets.Active = page == WorkspacePage.Budgets;
        _navReports.Active = page == WorkspacePage.Reports;
        _overviewPage.Visible = page == WorkspacePage.Overview;
        _accountingPage.Visible = page == WorkspacePage.Accounting;
        _budgetsPage.Visible = page == WorkspacePage.Budgets;
        _reportsPage.Visible = page == WorkspacePage.Reports;

        var budgets = page == WorkspacePage.Budgets;
        _periodGroup.Visible = !budgets;
        _fromGroup.Visible = !budgets;
        _toGroup.Visible = !budgets;
        _monthGroup.Visible = budgets;
        _statusGroup.Visible = page == WorkspacePage.Accounting;
        _sourceGroup.Visible = page == WorkspacePage.Accounting;
        _reportGroup.Visible = page == WorkspacePage.Reports;
        _branchGroup.Visible = BranchEnabled;

        var scope = BranchEnabled ? $" for {ScopeName}" : " for the company";
        switch (page)
        {
            case WorkspacePage.Accounting:
                _title.Text = "Accounting";
                _subtitle.Text = $"Entries from completed transactions and recorded expenses{scope}. Corrections are reversals, never edits.";
                _search.PlaceholderText = "Search entries";
                break;
            case WorkspacePage.Budgets:
                _title.Text = "Budgets";
                _subtitle.Text = $"Monthly budgets by account{scope}, against posted actuals. Every revision is kept.";
                _search.PlaceholderText = "Search accounts";
                break;
            case WorkspacePage.Reports:
                _title.Text = "Taxes & statements";
                _subtitle.Text = $"Tax summary, statements and trial balance from posted entries{scope}. Prepared for review; nothing is filed.";
                _search.PlaceholderText = "Search this report";
                break;
            default:
                _title.Text = "Finance overview";
                _subtitle.Text = $"Totals, budget status and items needing review{scope}.";
                _search.PlaceholderText = "Search items";
                break;
        }

        _search.SetSearchText(string.Empty);
    }

    private void ApplyPeriodPreset()
    {
        if (_period.SelectedItem is not TextOption option || option.Value == "custom")
            return;

        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var fiscalStartMonth = Math.Clamp(_context?.FiscalYearStartMonth ?? 1, 1, 12);
        var fiscalStart = new DateTime(today.Month >= fiscalStartMonth ? today.Year : today.Year - 1, fiscalStartMonth, 1);
        var (from, to) = option.Value switch
        {
            "lastMonth" => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            "quarter" => (new DateTime(today.Year, (today.Month - 1) / 3 * 3 + 1, 1),
                new DateTime(today.Year, (today.Month - 1) / 3 * 3 + 1, 1).AddMonths(3).AddDays(-1)),
            "fiscalYtd" => (fiscalStart, today),
            "lastFiscal" => (fiscalStart.AddYears(-1), fiscalStart.AddDays(-1)),
            _ => (monthStart, monthStart.AddMonths(1).AddDays(-1))
        };

        _suppressFilterEvents = true;
        _from.Value = from;
        _to.Value = to;
        _suppressFilterEvents = false;
    }

    private async Task DatesChangedAsync()
    {
        if (_suppressFilterEvents)
            return;
        _suppressFilterEvents = true;
        _period.SelectedIndex = _period.Items.Count - 1; // Custom dates
        _suppressFilterEvents = false;
        await ReloadPageAsync();
    }

    private (DateTime From, DateTime To)? Period(Label hint)
    {
        if (_from.Value is not DateTime from || _to.Value is not DateTime to)
        {
            SetHint(hint, "Choose both the From and To dates.", isError: true);
            return null;
        }

        if (to < from)
        {
            SetHint(hint, "The To date is before the From date. Choose a later To date.", isError: true);
            return null;
        }

        if ((to - from).TotalDays > 400)
        {
            SetHint(hint, "Choose a period of at most about a year.", isError: true);
            return null;
        }

        return (from.Date, to.Date);
    }

    private void PopulateScope()
    {
        _suppressFilterEvents = true;
        var previous = SelectedBranchId;
        _branch.Items.Clear();
        if (_context is { BranchEnabled: true } context)
        {
            if (context.CanChooseConsolidated)
                _branch.Items.Add(new BranchOption(null, "All branches (consolidated)"));
            foreach (var branch in context.Branches)
                _branch.Items.Add(new BranchOption(branch.Id, branch.Name));
            if (_branch.Items.Count > 0)
            {
                var index = _branch.Items.Cast<BranchOption>().ToList().FindIndex(item => item.Id == previous);
                _branch.SelectedIndex = index >= 0 ? index : 0;
            }

            // A Finance Officer has one assigned branch; the box shows it but cannot change it.
            _branch.Enabled = _branch.Items.Count > 1;
        }

        _month.Items.Clear();
        var fiscalStartMonth = Math.Clamp(_context?.FiscalYearStartMonth ?? 1, 1, 12);
        var today = DateTime.Today;
        var fiscalStart = new DateTime(today.Month >= fiscalStartMonth ? today.Year : today.Year - 1, fiscalStartMonth, 1);
        for (var month = fiscalStart.AddYears(-1); month < fiscalStart.AddYears(2); month = month.AddMonths(1))
            _month.Items.Add(new MonthOption(month.Year, month.Month));
        var current = _month.Items.Cast<MonthOption>().ToList().FindIndex(item => item.Year == today.Year && item.Month == today.Month);
        _month.SelectedIndex = Math.Max(0, current);
        _suppressFilterEvents = false;

        ApplyPeriodPreset();
    }

    // ---- Data ----

    private async Task LoadContextAsync()
    {
        try
        {
            // Every amount on these pages is shown in the tenant's own currency.
            TenantCurrencyFormatter.SetCurrencyCode(await new TenantCurrencyApiClient().GetCurrencyCodeAsync());
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException)
        {
            SetHint(_overviewHint, "The company currency could not be loaded: " + exception.Message, isError: true);
            return;
        }

        try
        {
            _context = await _api.GetContextAsync();
        }
        catch (Exception exception)
        {
            SetHint(_overviewHint, "Finance could not be loaded: " + exception.Message, isError: true);
            return;
        }

        PopulateScope();
        ApplyColumnsForScope();
        ShowPage(_page);
        UpdateAccountingActions();
        UpdateBudgetActions();
        await ReloadPageAsync();
    }

    /// <summary>The branch column only appears when the tenant has branches.</summary>
    private void ApplyColumnsForScope()
    {
        foreach (var grid in new[] { _issuesGrid, _entriesGrid, _budgetGrid })
            if (grid.Columns["BranchName"] is { } column)
                column.Visible = BranchEnabled;

        _bringIn.Visible = !_adminView;
        _postAll.Visible = !_adminView;
        _postSelected.Visible = !_adminView;
        _recordExpense.Visible = !_adminView;
        _setBudget.Visible = !_adminView;
    }

    private async Task ReloadPageAsync()
    {
        if (_context is null)
            return;

        if (!_context.IsConfigured)
        {
            var message = _context.SetupMessage.Length > 0 ? _context.SetupMessage : "Finance has not been set up yet.";
            foreach (var hint in new[] { _overviewHint, _accountingHint, _budgetHint, _reportHint })
                SetHint(hint, message, isError: true);
            return;
        }

        if (_context.SetupMessage.Length > 0)
        {
            foreach (var hint in new[] { _overviewHint, _accountingHint, _budgetHint, _reportHint })
                SetHint(hint, _context.SetupMessage, isError: true);
            return;
        }

        var version = ++_loadVersion;
        _refresh.Enabled = false;
        try
        {
            switch (_page)
            {
                case WorkspacePage.Accounting:
                    await LoadEntriesAsync(version);
                    break;
                case WorkspacePage.Budgets:
                    await LoadBudgetsAsync(version);
                    break;
                case WorkspacePage.Reports:
                    await LoadReportAsync(version);
                    break;
                default:
                    await LoadOverviewAsync(version);
                    break;
            }
        }
        finally
        {
            if (version == _loadVersion)
                _refresh.Enabled = true;
        }
    }

    private async Task LoadOverviewAsync(int version)
    {
        if (Period(_overviewHint) is not { } period)
            return;
        var (from, to) = period;
        SetHint(_overviewHint, "Loading…", isError: false);
        try
        {
            var overview = await _api.GetOverviewAsync(SelectedBranchId, from, to);
            if (version != _loadVersion)
                return;

            _revenueTile.Value = TenantCurrencyFormatter.Format(overview.Revenue);
            _expenseTile.Value = TenantCurrencyFormatter.Format(overview.Expenses);
            _netTile.Value = TenantCurrencyFormatter.Format(overview.NetIncome);
            _cashTile.Value = TenantCurrencyFormatter.Format(overview.CashBalance);
            var budget = overview.BudgetTotal > 0
                ? $"Budgeted spending {TenantCurrencyFormatter.Format(overview.BudgetTotal)}, actual {TenantCurrencyFormatter.Format(overview.BudgetActual)}" +
                  (overview.OverBudgetLines > 0 ? $" · {overview.OverBudgetLines} account(s) over budget" : " · within budget")
                : "No spending budgets set for this period";
            _overviewSummary.Text =
                $"{overview.ScopeLabel} · {overview.PeriodStart:MMM d, yyyy} – {overview.PeriodEnd:MMM d, yyyy}" + Environment.NewLine +
                $"{overview.PostedEntries:N0} posted entr{(overview.PostedEntries == 1 ? "y" : "ies")} · " +
                $"{overview.PendingEntries:N0} waiting for review · {budget}";
            _tooltip.SetToolTip(_overviewSummary, _overviewSummary.Text);

            _overviewIssues = overview.Issues;
            _notConnectedItems = overview.NotConnected;
            BindFiltered(_issuesGrid, _issuesEmpty, _overviewIssues);
            SetHint(_overviewHint, overview.Issues.Count == 0
                ? "Totals are from posted entries only. Pending entries are not counted until posted."
                : $"{overview.Issues.Count} item(s) need review. Totals are from posted entries only.", isError: false);
        }
        catch (Exception exception)
        {
            if (version == _loadVersion)
                SetHint(_overviewHint, exception.Message, isError: true);
        }
    }

    private async Task LoadEntriesAsync(int version)
    {
        if (Period(_accountingHint) is not { } period)
            return;
        var (from, to) = period;
        SetHint(_accountingHint, "Loading…", isError: false);
        try
        {
            var entries = await _api.GetEntriesAsync(SelectedBranchId, from, to,
                (_entryStatus.SelectedItem as TextOption)?.Value, (_entrySource.SelectedItem as TextOption)?.Value);
            if (version != _loadVersion)
                return;

            _entries = entries;
            BindFiltered(_entriesGrid, _entriesEmpty, _entries);
            var pending = entries.Count(entry => entry.Status == "PendingReview");
            var unbalanced = entries.Count(entry => !entry.IsBalanced && entry.Status != "Discarded");
            var text = $"{entries.Count:N0} entr{(entries.Count == 1 ? "y" : "ies")} · {pending:N0} pending review";
            if (unbalanced > 0)
                text += $" · {unbalanced} do not balance";
            if (entries.Count >= 2000)
                text += " · showing the latest 2,000; narrow the period to see the rest";
            SetHint(_accountingHint, text + ".", isError: unbalanced > 0);
            UpdateAccountingActions();
        }
        catch (Exception exception)
        {
            if (version == _loadVersion)
                SetHint(_accountingHint, exception.Message, isError: true);
        }
    }

    private async Task LoadBudgetsAsync(int version)
    {
        if (_month.SelectedItem is not MonthOption month)
            return;
        SetHint(_budgetHint, "Loading…", isError: false);
        try
        {
            var rows = await _api.GetBudgetsAsync(SelectedBranchId, month.Year, month.Month);
            if (version != _loadVersion)
                return;

            _budgets = rows;
            BindFiltered(_budgetGrid, _budgetEmpty, _budgets);
            var over = rows.Count(row => row.Status == "Over budget");
            var withBudget = rows.Count(row => row.Budget is not null);
            SetHint(_budgetHint,
                $"{month} · {withBudget} account(s) budgeted" + (over > 0 ? $" · {over} over budget" : string.Empty) +
                ". Actuals are posted entries only." +
                (BranchEnabled && SelectedBranchId is null ? " Choose a branch to set its budget." : string.Empty),
                isError: false);
            UpdateBudgetActions();
        }
        catch (Exception exception)
        {
            if (version == _loadVersion)
                SetHint(_budgetHint, exception.Message, isError: true);
        }
    }

    private async Task LoadReportAsync(int version)
    {
        if (Period(_reportHint) is not { } period || _report.SelectedItem is not ReportOption report)
            return;
        var (from, to) = period;
        SetHint(_reportHint, "Preparing…", isError: false);
        try
        {
            var isTax = report.Kind is ReportKind.TaxSummary or ReportKind.TaxTransactions;
            if (isTax)
            {
                var tax = await _api.GetTaxSummaryAsync(SelectedBranchId, from, to);
                if (version != _loadVersion)
                    return;
                _tax = tax;
                _reportChecks = tax.Issues;
            }
            else
            {
                var statements = await _api.GetStatementsAsync(SelectedBranchId, from, to);
                if (version != _loadVersion)
                    return;
                _statements = statements;
                _reportChecks = statements.Checks;
            }

            ShowReport(report.Kind);
        }
        catch (Exception exception)
        {
            if (version == _loadVersion)
                SetHint(_reportHint, exception.Message, isError: true);
        }
    }

    private void ShowReport(ReportKind kind)
    {
        _reportGrid.DataSource = null;
        _reportGrid.Columns.Clear();
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        string summary;

        switch (kind)
        {
            case ReportKind.TaxSummary when _tax is not null:
                {
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Label), "Tax category", fill, 180, 140, wrap: true);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Detail), "Applies to", fill, 110, 100);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Detail2), "Amounts are", fill, 120, 110);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.First), "Taxable base", fill, 120, 110, format: "C2", alignRight: true);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Second), "Tax", fill, 110, 100, format: "C2", alignRight: true);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Note), "Rates used", fill, 120, 100, wrap: true);
                    var rows = _tax.Categories.Select(line => new TotalsRow(line.CategoryName,
                        line.Direction == "Output" ? "Sales (output)" : "Purchases (input)",
                        line.PriceBasis == "Included" ? "Tax included" : "Tax added",
                        line.TaxBase, line.Tax, line.RatesUsed, false)).ToList();
                    rows.Add(new TotalsRow("Output tax", string.Empty, string.Empty, null, _tax.OutputTax, string.Empty, true));
                    rows.Add(new TotalsRow("Input tax (credit)", string.Empty, string.Empty, null, _tax.InputTax, string.Empty, true));
                    rows.Add(new TotalsRow("Net tax payable", string.Empty, string.Empty, null, _tax.NetTaxPayable, string.Empty, true));
                    BindFiltered(_reportGrid, _reportEmpty, rows);
                    summary = $"{_tax.Details.Count:N0} posted line(s) used";
                    break;
                }

            case ReportKind.TaxTransactions when _tax is not null:
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.EntryDate), "Date", fill, 90, 90, format: "d");
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.EntryNumber), "Entry no.", fill, 110, 110);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.SourceModule), "Source", fill, 80, 80);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.SourceReference), "Source transaction", fill, 140, 120, wrap: true);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.BranchName), "Branch", fill, 100, 90, wrap: true);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.AccountName), "Account", fill, 150, 120, wrap: true);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.CategoryName), "Tax category", fill, 120, 110, wrap: true);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.TaxBase), "Taxable base", fill, 110, 110, format: "C2", alignRight: true);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.RatePercent), "Rate (%)", fill, 70, 80, format: "0.####", alignRight: true);
                AddGridColumn(_reportGrid, nameof(TaxDetailDto.Tax), "Tax", fill, 100, 100, format: "C2", alignRight: true);
                _reportGrid.Columns[nameof(TaxDetailDto.BranchName)]!.Visible = BranchEnabled;
                BindFiltered(_reportGrid, _reportEmpty, _tax.Details);
                summary = $"{_tax.Details.Count:N0} posted line(s)";
                break;

            case ReportKind.IncomeStatement when _statements is not null:
                AddStatementColumns("Line");
                BindFiltered(_reportGrid, _reportEmpty, _statements.IncomeStatement);
                summary = $"{(_statements.NetIncome >= 0 ? "Net income" : "Net loss")} {TenantCurrencyFormatter.Format(_statements.NetIncome)}";
                break;

            case ReportKind.BalanceSheet when _statements is not null:
                AddStatementColumns("Account");
                BindFiltered(_reportGrid, _reportEmpty, _statements.BalanceSheet);
                summary = $"As of {_statements.PeriodEnd:MMM d, yyyy} · assets {TenantCurrencyFormatter.Format(_statements.TotalAssets)}, " +
                          $"liabilities and equity {TenantCurrencyFormatter.Format(_statements.TotalLiabilitiesAndEquity)}";
                break;

            case ReportKind.CashFlow when _statements is not null:
                AddStatementColumns("Line");
                BindFiltered(_reportGrid, _reportEmpty, _statements.CashFlow);
                summary = $"Cash {TenantCurrencyFormatter.Format(_statements.OpeningCash)} → {TenantCurrencyFormatter.Format(_statements.ClosingCash)}";
                break;

            case ReportKind.TrialBalance when _statements is not null:
                {
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Label), "Code", fill, 60, 60);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Detail), "Account", fill, 220, 160, wrap: true);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Detail2), "Type", fill, 90, 80);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.First), "Debit", fill, 120, 110, format: "C2", alignRight: true);
                    AddGridColumn(_reportGrid, nameof(TotalsRow.Second), "Credit", fill, 120, 110, format: "C2", alignRight: true);
                    var rows = _statements.TrialBalance.Select(line => new TotalsRow(line.Code, line.Name, line.Type,
                        line.Debit == 0 ? null : line.Debit, line.Credit == 0 ? null : line.Credit, string.Empty, false)).ToList();
                    rows.Add(new TotalsRow(string.Empty, "Totals", string.Empty, _statements.TrialDebits, _statements.TrialCredits, string.Empty, true));
                    BindFiltered(_reportGrid, _reportEmpty, rows);
                    var difference = _statements.TrialDebits - _statements.TrialCredits;
                    summary = difference == 0
                        ? $"Balanced as of {_statements.PeriodEnd:MMM d, yyyy}"
                        : $"Out of balance by {TenantCurrencyFormatter.Format(Math.Abs(difference))}. See Checks for the entries involved";
                    break;
                }

            default:
                return;
        }

        var errors = _reportChecks.Count(check => check.Severity == "Error");
        _reportIssues.Text = _reportChecks.Count == 0 ? "Checks" : $"Checks ({_reportChecks.Count})";
        SetHint(_reportHint,
            summary + (_reportChecks.Count == 0
                ? " · no problems found."
                : $" · {_reportChecks.Count} check(s) need attention{(errors > 0 ? $", {errors} error(s)" : string.Empty)}. Open Checks."),
            isError: errors > 0);
    }

    private void AddStatementColumns(string nameTitle)
    {
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        AddGridColumn(_reportGrid, nameof(StatementLineDto.Section), "Section", fill, 110, 100);
        AddGridColumn(_reportGrid, nameof(StatementLineDto.Code), "Code", fill, 60, 60);
        AddGridColumn(_reportGrid, nameof(StatementLineDto.Name), nameTitle, fill, 260, 180, wrap: true);
        AddGridColumn(_reportGrid, nameof(StatementLineDto.Amount), "Amount", fill, 130, 120, format: "C2", alignRight: true);
    }

    /// <summary>Binds rows that match the search text; the full list is kept for the next search.</summary>
    private void BindFiltered<T>(DataGridView grid, Label empty, IReadOnlyList<T> rows)
    {
        var term = _search.SearchText.Trim();
        var shown = term.Length == 0
            ? rows.ToList()
            : rows.Where(row => row is not null && typeof(T).GetProperties()
                    .Select(property => Convert.ToString(property.GetValue(row), CultureInfo.CurrentCulture))
                    .Any(value => value?.Contains(term, StringComparison.CurrentCultureIgnoreCase) == true))
                .ToList();
        grid.DataSource = new BindingList<T>(shown);
        empty.Visible = shown.Count == 0;
        grid.Visible = shown.Count > 0;
        if (shown.Count == 0 && term.Length > 0)
            empty.Text = $"Nothing matches \"{term}\".";
    }

    private void ApplySearch()
    {
        switch (_page)
        {
            case WorkspacePage.Accounting:
                BindFiltered(_entriesGrid, _entriesEmpty, _entries);
                break;
            case WorkspacePage.Budgets:
                BindFiltered(_budgetGrid, _budgetEmpty, _budgets);
                break;
            case WorkspacePage.Reports:
                if (_report.SelectedItem is ReportOption report && (_tax is not null || _statements is not null))
                    ShowReport(report.Kind);
                break;
            default:
                BindFiltered(_issuesGrid, _issuesEmpty, _overviewIssues);
                break;
        }
    }

    // ---- Accounting actions ----

    private List<JournalEntryRowDto> SelectedEntries() =>
        _entriesGrid.SelectedRows.Cast<DataGridViewRow>()
            .Select(row => row.DataBoundItem as JournalEntryRowDto)
            .OfType<JournalEntryRowDto>()
            .ToList();

    private void UpdateAccountingActions()
    {
        var selected = SelectedEntries();
        _entryDetails.Enabled = selected.Count == 1;
        _postSelected.Enabled = CanPost && selected.Any(entry => entry.Status == "PendingReview");
        _postAll.Enabled = CanPost && _entries.Any(entry => entry.Status == "PendingReview");
        _bringIn.Enabled = CanPost;
        _recordExpense.Enabled = CanPost && (!BranchEnabled || SelectedBranchId is not null);
    }

    private async Task BringInAsync()
    {
        _bringIn.Enabled = false;
        SetHint(_accountingHint, "Bringing in completed transactions…", isError: false);
        try
        {
            var result = await _api.SyncAsync(SelectedBranchId);
            var message = result.Created == 0
                ? "No new completed transactions to bring in."
                : $"{result.Created:N0} new entr{(result.Created == 1 ? "y" : "ies")} waiting for review.";
            if (result.AlreadyRecorded > 0)
                message += $" {result.AlreadyRecorded:N0} already recorded and skipped.";
            await ReloadPageAsync();
            SetHint(_accountingHint, message + (result.Issues.Count > 0 ? $" {result.Issues.Count} item(s) could not be brought in." : string.Empty),
                isError: false);
            if (result.Issues.Count > 0)
                FinanceIssuesDialog.Show(this, "Some transactions were not brought in",
                    message + " The items below need data fixed at their source; Finance does not guess amounts.", result.Issues, BranchEnabled);
        }
        catch (Exception exception)
        {
            SetHint(_accountingHint, exception.Message, isError: true);
        }
        finally
        {
            UpdateAccountingActions();
        }
    }

    private async Task PostAsync(bool all)
    {
        var ids = all ? null : SelectedEntries().Where(entry => entry.Status == "PendingReview").Select(entry => entry.Id).ToList();
        var count = all ? _entries.Count(entry => entry.Status == "PendingReview") : ids!.Count;
        using (var confirm = new ConfirmDialog("ThreadFlow", "Post entries",
                   all
                       ? $"Post every pending entry{(BranchEnabled ? $" for {ScopeName}" : string.Empty)}, including any outside this period? Posted entries can only be corrected by reversal."
                       : $"Post {count} selected entr{(count == 1 ? "y" : "ies")}? Posted entries can only be corrected by reversal.",
                   "Post"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK)
                return;
        }

        try
        {
            var result = await _api.PostEntriesAsync(SelectedBranchId, new PostEntriesCommandDto(ids, all));
            await ReloadPageAsync();
            SetHint(_accountingHint, $"{result.Posted:N0} entr{(result.Posted == 1 ? "y" : "ies")} posted." +
                (result.Issues.Count > 0 ? $" {result.Issues.Count} could not be posted." : string.Empty), isError: false);
            if (result.Issues.Count > 0)
                FinanceIssuesDialog.Show(this, "Some entries were not posted", "Fix the items below, then post again.", result.Issues, BranchEnabled);
        }
        catch (Exception exception)
        {
            SetHint(_accountingHint, exception.Message, isError: true);
        }
    }

    private async Task RecordExpenseAsync()
    {
        if (_context is null)
            return;
        using var dialog = new FinanceManualEntryDialog(_api, _context.Accounts, SelectedBranchId, BranchEnabled ? ScopeName : string.Empty);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await ReloadPageAsync();
            SetHint(_accountingHint, "Entry recorded.", isError: false);
        }
    }

    private async Task ShowEntryAsync()
    {
        if (SelectedEntries() is not [var entry])
            return;
        try
        {
            var detail = await _api.GetEntryAsync(entry.Id);
            using var dialog = new FinanceEntryDialog(_api, detail, CanPost, BranchEnabled);
            dialog.ShowDialog(this);
            if (dialog.Changed)
                await ReloadPageAsync();
        }
        catch (Exception exception)
        {
            SetHint(_accountingHint, exception.Message, isError: true);
        }
    }

    // ---- Budget actions ----

    private BudgetRowDto? SelectedBudget() =>
        _budgetGrid.SelectedRows.Count == 1 ? _budgetGrid.SelectedRows[0].DataBoundItem as BudgetRowDto : null;

    private void UpdateBudgetActions()
    {
        var row = SelectedBudget();
        _setBudget.Enabled = CanPost && row is not null && (!BranchEnabled || SelectedBranchId is not null);
        _budgetHistory.Enabled = row is not null;
    }

    private async Task SetBudgetAsync()
    {
        if (SelectedBudget() is not { } row || _month.SelectedItem is not MonthOption month || !CanPost)
            return;
        if (BranchEnabled && SelectedBranchId is null)
        {
            SetHint(_budgetHint, "Choose a branch first; budgets are set per branch.", isError: true);
            return;
        }

        using var dialog = new FinanceBudgetDialog(_api, row, month.Year, month.Month, SelectedBranchId, BranchEnabled);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await ReloadPageAsync();
    }

    private async Task ShowBudgetHistoryAsync()
    {
        if (SelectedBudget() is not { } row || _month.SelectedItem is not MonthOption month)
            return;
        try
        {
            var history = await _api.GetBudgetHistoryAsync(row.BranchId ?? SelectedBranchId, month.Year, month.Month, row.AccountId);
            using var dialog = new FinanceBudgetHistoryDialog(row, month.Year, month.Month, history);
            dialog.ShowDialog(this);
        }
        catch (Exception exception)
        {
            SetHint(_budgetHint, exception.Message, isError: true);
        }
    }

    // ---- Reports ----

    private FinanceReport? BuildReport()
    {
        if (_report.SelectedItem is not ReportOption report || _reportGrid.Rows.Count == 0)
        {
            SetHint(_reportHint, "There is nothing to print or export for this period yet.", isError: true);
            return null;
        }

        var company = ApiSession.Current?.User.TenantCode ?? "Company";
        var from = _from.Value ?? DateTime.Today;
        var to = _to.Value ?? DateTime.Today;
        var period = report.Kind == ReportKind.BalanceSheet || report.Kind == ReportKind.TrialBalance
            ? $"As of {to:MMMM d, yyyy}"
            : $"{from:MMMM d, yyyy} to {to:MMMM d, yyyy}";
        var lines = new List<string>
        {
            company,
            $"{(BranchEnabled ? ScopeName : "Company")} · {period}",
            $"Amounts in {TenantCurrencyFormatter.CurrencyCode} · from posted entries" +
                (report.Kind is ReportKind.TaxSummary or ReportKind.TaxTransactions ? " · prepared for review, not filed" : string.Empty)
        };
        if (_search.SearchText.Trim().Length > 0)
            lines.Add($"Filtered by \"{_search.SearchText.Trim()}\"");
        var notes = _reportChecks.Select(check => $"{check.Severity}: {check.Message} {check.WhereToFix}").ToList();
        return FinanceReport.FromGrid(_reportGrid, report.Name, lines, IsTotalRow, notes);
    }

    private void PrintReport()
    {
        if (BuildReport() is not { } report)
            return;
        using var preview = new FinanceReportPreviewDialog(report);
        preview.ShowDialog(this);
    }

    private void ShowNotConnected()
    {
        var text = _notConnectedItems.Count == 0
            ? "Open the overview once to load this list."
            : "Finance posts only completed transactions with reliable amounts. These are not connected:" +
              Environment.NewLine + Environment.NewLine +
              string.Join(Environment.NewLine + Environment.NewLine, _notConnectedItems.Select(item => "• " + item));
        PayrollUi.ShowIssues(this, "Not connected to Finance", text);
    }

    // ---- Shared ----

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
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && PillColumns.Contains(grid.Columns[e.ColumnIndex].Name))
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

    private static (Color Back, Color Text) StatusPillColors(string status) => status switch
    {
        "Posted" or "Posted · reversal" or "Within budget" or "Target met" or "Info" => (ActivePillBack, ActivePillText),
        "Pending review" or "Below target" or "Warning" => (WarningPillBack, WarningPillText),
        "Over budget" or "Error" => (ErrorPillBack, ErrorPillText),
        _ => (InactivePillBack, InactivePillText)
    };
}
