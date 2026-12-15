using System.ComponentModel;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>
/// The company-wide Owner/Manager areas. They reuse the workspace's sidebar, header, tables,
/// buttons and field frames, and every page makes its company scope explicit. The server applies
/// the tenant and role rules; these pages only present what it allows.
/// </summary>
public sealed partial class TenantOwnerManagerForm
{
    private readonly OwnerWorkspaceApiClient _ownerApi = new();

    private Control[] _overviewPageControls = [];
    private Control[] _approvalsPageControls = [];
    private Control[] _promotionsPageControls = [];
    private Control[] _insightsPageControls = [];

    // Overview page.
    private readonly Panel _overviewScroll = new();
    private readonly RoundedButton _overviewRefresh = MakeSecondaryButton("Refresh");
    private readonly StatTile _overviewNetSales = new("Net sales (30 days)");
    private readonly StatTile _overviewSales = new("Completed sales");
    private readonly StatTile _overviewOrders = new("Order approvals waiting");
    private readonly StatTile _overviewSaleChanges = new("Sale changes waiting");
    private readonly Dictionary<CompanyOverviewMetric, StatTile> _overviewTiles = [];
    private readonly DataGridView _overviewGrid = new();
    private readonly Panel _overviewGridCard = new();
    private readonly Label _overviewEmpty = new();
    private readonly Label _overviewDetailHeading = new();
    private readonly Label _overviewStatus = new();
    private List<CompanyOverviewRowDto> _overviewDetailRows = [];
    private CompanyOverviewMetric? _selectedOverviewMetric;
    private int _overviewRequestVersion;

    // Approvals page.
    private readonly ComboBox _approvalKind = new SelectBox();
    private readonly ComboBox _approvalBranch = new SelectBox();
    private readonly ComboBox _approvalStatus = new SelectBox();
    private readonly RoundedButton _approvalsRefresh = MakeSecondaryButton("Refresh");
    private readonly RoundedButton _reviewApproval = MakePrimaryButton("Review & decide");
    private readonly DataGridView _approvalsGrid = new();
    private readonly Panel _approvalsGridCard = new();
    private readonly Panel _approvalsFooterDivider = new();
    private readonly Label _approvalsStatus = new();
    private List<ApprovalGridRow> _approvalRows = [];
    private bool _approvalReloading;

    // Prices and promotions page.
    private readonly DataGridView _promotionsGrid = new();
    private readonly Panel _promotionsGridCard = new();
    private readonly Panel _promotionsFooterDivider = new();
    private readonly RoundedButton _promotionsRefresh = MakeSecondaryButton("Refresh");
    private readonly RoundedButton _newPromotion = MakePrimaryButton("New promotion");
    private readonly RoundedButton _editPromotion = MakeSecondaryButton("Edit promotion");
    private readonly RoundedButton _togglePromotion = MakeSecondaryButton("Deactivate");
    private readonly Label _promotionsStatus = new();
    private List<PromotionDto> _promotions = [];
    private List<PromotionProductDto> _promotionProducts = [];
    private Guid? _selectedPromotionId;
    private Guid? _savedPromotionId;

    // Company performance page.
    private readonly DateField _companyFrom = new();
    private readonly DateField _companyTo = new();
    private readonly ComboBox _companyBranch = new SelectBox();
    private readonly RoundedButton _loadCompanyPerformance = MakePrimaryButton("Load report");
    private readonly StatTile _companyGross = new("Gross sales");
    private readonly StatTile _companyNet = new("Net sales");
    private readonly StatTile _companyRefunds = new("Refunds");
    private readonly StatTile _companyVoids = new("Voids");
    private readonly Dictionary<CompanyPerformanceMetric, StatTile> _companyTiles = [];
    private readonly Label _companyComparisonHeading = new();
    private readonly Label _companyComparisonEmpty = new();
    private readonly RoundedButton _companyViewRecords = MakeSecondaryButton("View records");
    private readonly DataGridView _companyBranchGrid = new();
    private readonly Panel _companyBranchGridCard = new();
    private readonly Label _companyPerformanceStatus = new();
    private CompanyPerformanceDto? _companyReport;
    private CompanyPerformanceMetric? _selectedCompanyMetric;
    private bool _companyMetricSyncing;

    // Insights & graphs page. Filters and KPI cards sit directly on the page, like Business
    // Performance. The Charts view alone uses a scrollable canvas.
    private readonly Panel _insightsScroll = new();
    private readonly Panel _chartsCanvas = new();
    private readonly TableLayoutPanel _insightsFilters = new();
    private readonly InsightsViewSwitch _insightsViewSwitch = new();
    private readonly Label _chartsScope = new();
    private readonly Label _chartsStatus = new();
    private readonly DateField _insightsFrom = new();
    private readonly DateField _insightsTo = new();
    private readonly ComboBox _insightsBranch = new SelectBox();
    private readonly RoundedButton _loadInsights = MakePrimaryButton("Load insights");
    private readonly Label _insightsStatus = new();
    private CrmInsightsDto? _insights;
    private InsightsLoadState _insightsLoadState = InsightsLoadState.NotLoaded;
    private InsightsMode _insightsMode = InsightsMode.Insights;
    private string _selectedInsightMetric = CrmInsightKeys.NewCustomers;
    private readonly Dictionary<string, StatTile> _insightTiles = [];
    private readonly List<(string Key, StatTile Tile)> _insightTileOrder = [];
    private Control[] _insightsContentControls = [];
    private readonly List<BiChartControl> _insightCharts = [];
    private bool _insightsArranging;
    private bool? _insightsFiltersNarrow;

    // Retention page: follow-up actions, kept apart from the customer insights.
    private readonly RoundedButton _retentionRefresh = MakeSecondaryButton("Refresh actions");
    private readonly RoundedButton _newRetentionAction = MakePrimaryButton("New retention action");
    private readonly RoundedButton _editRetentionAction = MakeSecondaryButton("Edit plan");
    private readonly RoundedButton _changeRetentionStatus = MakeSecondaryButton("Change status");
    private readonly DataGridView _retentionGrid = new();
    private readonly Panel _retentionGridCard = new();
    private readonly Panel _retentionFooterDivider = new();
    private readonly Label _retentionStatus = new();
    private List<RetentionActionDto> _retentionActions = [];
    private List<RetentionCustomerDto> _retentionCustomers = [];
    private Control[] _retentionPageControls = [];

    // Inventory reports page.
    private readonly InventoryReportsApiClient _inventoryReportsApi = new();
    private readonly DateField _inventoryFrom = new();
    private readonly DateField _inventoryTo = new();
    private readonly ComboBox _inventoryBranch = new SelectBox();
    private readonly RoundedButton _loadInventoryReport = MakePrimaryButton("Load report");
    private readonly StatTile _inventoryStockLines = new("Stock records", selectable: false);
    private readonly StatTile _inventoryLowStock = new("Low-stock items", selectable: false);
    private readonly StatTile _inventoryOutOfStock = new("Out of stock", selectable: false);
    private readonly StatTile _inventoryMovementCount = new("Movements shown", selectable: false);
    private readonly DataGridView _inventoryItemsGrid = new();
    private readonly DataGridView _inventoryMovementsGrid = new();
    private readonly Label _inventoryItemsHeading = new();
    private readonly InsightsViewSwitch _inventoryViewSwitch = new();
    private readonly Label _inventoryReportStatus = new();
    private readonly Panel _inventoryReportsScroll = new();
    private readonly Panel _inventoryReportsFooterDivider = new();
    private InventoryReportDto? _inventoryReport;
    private Control[] _inventoryReportsPageControls = [];

    private sealed record InventoryItemGridRow(
        string Branch,
        string Type,
        string Sku,
        string Item,
        string Variant,
        decimal OnHand,
        decimal Reserved,
        decimal ReorderLevel,
        string Unit,
        string Status);

    private sealed record InventoryMovementGridRow(
        DateTime Date,
        string Type,
        string Branch,
        string Destination,
        string Item,
        decimal Change,
        string Unit,
        string Reference,
        string Notes);

    private void BuildInventoryReportsPage(int contentWidth)
    {
        const int filterHeight = 68;
        const int kpiHeight = 96;
        const int columnGap = 12;
        var hasBranchFilter = _canManageBranches;
        var controls = new List<Control> { _inventoryReportsScroll };
        // One table lays the page out top to bottom: filters, totals, then the chosen list,
        // which takes all the room that is left. Nothing overlaps and the page never scrolls.
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, filterHeight));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 14));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, kpiHeight));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _inventoryFrom.Value = DateTime.Today.AddDays(-29);
        _inventoryTo.Value = DateTime.Today;
        _inventoryBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _inventoryBranch.SelectedIndex = 0;

        var filters = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        ConfigureEqualColumnsWithGaps(filters, hasBranchFilter ? 4 : 3, columnGap);
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, ButtonHeight + 2));
        AddFilterCell(filters, 0, "From date", _inventoryFrom, 0);
        AddFilterCell(filters, 2, "To date", _inventoryTo, 0);
        if (hasBranchFilter)
            AddFilterCell(filters, 4, "Branch", _inventoryBranch, 0);

        _inventoryBranch.SelectedIndexChanged += (_, _) =>
        {
            _inventoryReport = null;
            BindInventoryReportRows();
            _inventoryReportStatus.Text = "Branch changed · load the report to apply it.";
        };

        _loadInventoryReport.Dock = DockStyle.Fill;
        _loadInventoryReport.Margin = Padding.Empty;
        _loadInventoryReport.Click += async (_, _) => await RefreshInventoryReportAsync();
        filters.Controls.Add(_loadInventoryReport, hasBranchFilter ? 6 : 4, 1);
        layout.Controls.Add(filters, 0, 0);

        var kpis = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        kpis.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var tiles = new[]
        {
            _inventoryStockLines, _inventoryLowStock,
            _inventoryOutOfStock, _inventoryMovementCount
        };
        for (var index = 0; index < tiles.Length; index++)
        {
            kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            tiles[index].Dock = DockStyle.Fill;
            tiles[index].Margin = new Padding(index == 0 ? 0 : 6, 0, index == tiles.Length - 1 ? 0 : 6, 0);
            kpis.Controls.Add(tiles[index], index, 0);
        }
        layout.Controls.Add(kpis, 0, 2);

        StyleGrid(_inventoryItemsGrid);
        if (hasBranchFilter)
            AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Branch), "Branch", DataGridViewAutoSizeColumnMode.Fill, 130, 105, wrap: true);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Type), "Type", DataGridViewAutoSizeColumnMode.Fill, 80, 70);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Sku), "SKU", DataGridViewAutoSizeColumnMode.Fill, 100, 85);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Item), "Item", DataGridViewAutoSizeColumnMode.Fill, 180, 130, wrap: true);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Variant), "Variant", DataGridViewAutoSizeColumnMode.Fill, 120, 90, wrap: true);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.OnHand), "On hand", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "0.##", alignRight: true);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Reserved), "Reserved", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "0.##", alignRight: true);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.ReorderLevel), "Reorder level", DataGridViewAutoSizeColumnMode.Fill, 105, 90, format: "0.##", alignRight: true);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Unit), "Unit", DataGridViewAutoSizeColumnMode.Fill, 90, 75);
        AddGridColumn(_inventoryItemsGrid, nameof(InventoryItemGridRow.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 105, 95);
        _inventoryItemsGrid.Dock = DockStyle.Fill;
        _inventoryItemsGrid.DataBindingComplete += (_, _) => ClearGridSelection(_inventoryItemsGrid);

        StyleGrid(_inventoryMovementsGrid);
        AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Date), "Date", DataGridViewAutoSizeColumnMode.Fill, 125, 105, format: "d MMM yyyy HH:mm");
        AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Type), "Movement", DataGridViewAutoSizeColumnMode.Fill, 130, 110, wrap: true);
        if (hasBranchFilter)
        {
            AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Branch), "Branch", DataGridViewAutoSizeColumnMode.Fill, 120, 100, wrap: true);
            AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Destination), "Destination", DataGridViewAutoSizeColumnMode.Fill, 120, 100, wrap: true);
        }
        AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Item), "Item", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Change), "Change", DataGridViewAutoSizeColumnMode.Fill, 85, 75, format: "+0.##;-0.##;0", alignRight: true);
        AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Unit), "Unit", DataGridViewAutoSizeColumnMode.Fill, 80, 70);
        AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Reference), "Reference", DataGridViewAutoSizeColumnMode.Fill, 120, 100, wrap: true);
        AddGridColumn(_inventoryMovementsGrid, nameof(InventoryMovementGridRow.Notes), "Notes", DataGridViewAutoSizeColumnMode.Fill, 200, 150, wrap: true);
        _inventoryMovementsGrid.Dock = DockStyle.Fill;
        _inventoryMovementsGrid.DataBindingComplete += (_, _) => ClearGridSelection(_inventoryMovementsGrid);

        // Section row: the list's name on the left, a switch between the two lists on the right.
        _inventoryItemsHeading.Text = "INVENTORY LEVELS";
        _inventoryItemsHeading.Font = SectionFont;
        _inventoryItemsHeading.ForeColor = Palette.TextPrimary.Color;
        _inventoryItemsHeading.BackColor = Palette.BackgroundSecondary.Color;
        _inventoryItemsHeading.AutoSize = false;
        _inventoryItemsHeading.Dock = DockStyle.Fill;
        _inventoryItemsHeading.TextAlign = ContentAlignment.MiddleLeft;
        _inventoryItemsHeading.Margin = new Padding(2, 0, 0, 0);

        _inventoryViewSwitch.SetItems("Inventory levels", "Stock movements");
        _inventoryViewSwitch.SelectedIndex = 0;
        _inventoryViewSwitch.AccessibleName = "Choose inventory levels or stock movements";
        _inventoryViewSwitch.Size = new Size(320, 38);
        _inventoryViewSwitch.Anchor = AnchorStyles.Right;
        _inventoryViewSwitch.Margin = Padding.Empty;
        _inventoryViewSwitch.SelectedIndexChanged += (_, _) =>
        {
            var showItems = _inventoryViewSwitch.SelectedIndex == 0;
            _inventoryItemsGrid.Visible = showItems;
            _inventoryMovementsGrid.Visible = !showItems;
            _inventoryItemsHeading.Text = showItems ? "INVENTORY LEVELS" : "STOCK MOVEMENTS";
        };

        var section = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = new Padding(0, 10, 0, 8)
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        section.Controls.Add(_inventoryItemsHeading, 0, 0);
        section.Controls.Add(_inventoryViewSwitch, 1, 0);
        layout.Controls.Add(section, 0, 3);

        var listHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty
        };
        _inventoryMovementsGrid.Visible = false;
        listHost.Controls.Add(_inventoryItemsGrid);
        listHost.Controls.Add(_inventoryMovementsGrid);
        layout.Controls.Add(listHost, 0, 4);

        _inventoryReportsScroll.Location = new Point(ContentLeft, HeaderHeight);
        _inventoryReportsScroll.Size = new Size(contentWidth, FormHeight - HeaderHeight - FooterHeight);
        _inventoryReportsScroll.BackColor = Palette.BackgroundSecondary.Color;
        _inventoryReportsScroll.AutoScroll = false;
        _inventoryReportsScroll.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _inventoryReportsScroll.Controls.Add(layout);
        _inventoryReportsFooterDivider.BackColor = BrandTints.iceBlue.Color;
        _inventoryReportsFooterDivider.Location = new Point(ContentLeft, FormHeight - FooterHeight);
        _inventoryReportsFooterDivider.Size = new Size(contentWidth, 1);
        _inventoryReportsFooterDivider.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        controls.Add(_inventoryReportsFooterDivider);

        StyleHint(_inventoryReportStatus, new Point(ContentLeft + 4, FormHeight - 68), new Size(contentWidth - 8, 28));
        _inventoryReportStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        controls.Add(_inventoryReportStatus);
        _inventoryReportsPageControls = [.. controls];
    }

    private readonly List<OwnerBranchOption> _ownerBranches = [];

    private sealed record OwnerBranchOption(Guid? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed record PromotionGridRow(
        Guid Id,
        string Name,
        string ScopeLabel,
        string BranchLabel,
        string ProductLabel,
        string DiscountLabel,
        string EligibilityLabel,
        string Period,
        string Status);

    private sealed record RetentionGridRow(
        Guid Id,
        string Name,
        string TargetSegment,
        string ScopeLabel,
        string ResponsibleTeam,
        DateTime DueDateUtc,
        string Status);

    private sealed record InsightRecordRow(
        string Reference,
        string Customer,
        string Status,
        DateTime? Date,
        string Amount,
        int? Quantity,
        string Detail);

    private sealed record ApprovalGridRow(
        Guid Id,
        bool IsSaleChange,
        string Reference,
        string Branch,
        string Type,
        string Detail,
        string RequestedBy,
        DateTime SubmittedAtUtc,
        string Amount,
        string Status);

    private enum InsightsMode
    {
        Insights,
        Charts
    }

    private enum InsightsLoadState
    {
        NotLoaded,
        Loading,
        Loaded,
        Failed
    }

    private static class CrmInsightKeys
    {
        public const string NewCustomers = "new-customers";
        public const string ActiveCustomers = "active-customers";
        public const string FirstTime = "first-time";
        public const string Frequency = "purchase-frequency";
        public const string Recency = "purchase-recency";
        public const string Groups = "customer-groups";
        public const string Loyalty = "loyalty-points";
        public const string Interactions = "interactions";
        public const string Sales = "sales";
        public const string AverageSpend = "average-spend";
        public const string RepeatCustomers = "repeat-customers";
        public const string PointsEarned = "points-earned";
        public const string PointsRedeemed = "points-redeemed";
        public const string OpenInteractions = "open-interactions";
    }

    // ---- Page construction ----

    private enum CompanyOverviewMetric
    {
        NetSales,
        CompletedSales,
        OrderApprovals,
        SaleChanges
    }

    private void BuildOverviewPage(int contentWidth)
    {
        const int tileGap = 8;
        var innerWidth = contentWidth - 18; // room for the page's vertical scroll bar

        _overviewScroll.Location = new Point(ContentLeft, HeaderHeight);
        _overviewScroll.Size = new Size(contentWidth, FormHeight - HeaderHeight - 44);
        _overviewScroll.BackColor = Palette.BackgroundSecondary.Color;
        _overviewScroll.AutoScroll = true;
        _overviewScroll.AutoScrollMinSize = new Size(innerWidth, 620);
        _overviewScroll.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        _overviewRefresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _overviewRefresh.Size = new Size(110, 36);
        _overviewRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _overviewRefresh.Click += async (_, _) => await RefreshOverviewAsync();

        var scope = new Label
        {
            Text = _canManageBranches
                ? "All branches · completed sales only · last 30 days."
                : "Completed sales only · last 30 days.",
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(0, 0),
            Size = new Size(innerWidth, 22)
        };

        _overviewTiles[CompanyOverviewMetric.NetSales] = _overviewNetSales;
        _overviewTiles[CompanyOverviewMetric.CompletedSales] = _overviewSales;
        _overviewTiles[CompanyOverviewMetric.OrderApprovals] = _overviewOrders;
        _overviewTiles[CompanyOverviewMetric.SaleChanges] = _overviewSaleChanges;

        // One row of four equal cards across the whole content width, the same KPI strip the
        // Branch Manager overview uses.
        var stats = new TableLayoutPanel
        {
            Location = new Point(0, 32),
            Size = new Size(innerWidth, 92),
            ColumnCount = _overviewTiles.Count,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = Padding.Empty,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var tiles = _overviewTiles.OrderBy(pair => (int)pair.Key).Select(pair => pair.Value).ToArray();
        for (var i = 0; i < tiles.Length; i++)
        {
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / tiles.Length));
            var tile = tiles[i];
            tile.Dock = DockStyle.Fill;
            tile.Margin = new Padding(
                i == 0 ? 0 : tileGap, 0, i == tiles.Length - 1 ? 0 : tileGap, 0);
            stats.Controls.Add(tile, i, 0);
        }

        foreach (var pair in _overviewTiles)
        {
            var metric = pair.Key;
            pair.Value.SelectedChanged += (_, _) =>
            {
                if (pair.Value.Selected)
                    _ = SelectOverviewMetricAsync(metric);
            };
        }

        _overviewDetailHeading.Text = "DETAILS";
        _overviewDetailHeading.Font = SectionFont;
        _overviewDetailHeading.ForeColor = Palette.TextPrimary.Color;
        _overviewDetailHeading.BackColor = Color.Transparent;
        _overviewDetailHeading.AutoSize = false;
        _overviewDetailHeading.Location = new Point(0, 146);
        _overviewDetailHeading.Size = new Size(innerWidth, 24);

        StyleGrid(_overviewGrid);
        _overviewGrid.Dock = DockStyle.Fill;
        _overviewGrid.DataBindingComplete += (_, _) => ClearGridSelection(_overviewGrid);

        _overviewEmpty.Text = "Select a metric to view details.";
        _overviewEmpty.Font = SubtitleFont;
        _overviewEmpty.ForeColor = Palette.TextSecondary.Color;
        _overviewEmpty.BackColor = Palette.BackgroundSecondary.Color;
        _overviewEmpty.AutoSize = false;
        _overviewEmpty.TextAlign = ContentAlignment.MiddleCenter;
        _overviewEmpty.Padding = new Padding(16);
        _overviewEmpty.Dock = DockStyle.Fill;
        _overviewEmpty.Visible = true;

        _overviewGridCard.Location = new Point(0, 176);
        _overviewGridCard.Size = new Size(innerWidth, 310);
        _overviewGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _overviewGridCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _overviewGridCard.Controls.Add(_overviewGrid);
        _overviewGridCard.Controls.Add(_overviewEmpty);

        StyleHint(_overviewStatus, new Point(0, 500), new Size(innerWidth, 44));

        _overviewScroll.Controls.AddRange(
            [scope, stats, _overviewDetailHeading, _overviewGridCard, _overviewStatus]);
        _overviewPageControls = [_overviewScroll, _overviewRefresh];
    }

    private void BuildApprovalsPage(int contentWidth)
    {
        const int rowHeight = 82;
        const int footerHeight = 112;
        const int filterGap = 24;
        const int actionButtonWidth = 170;
        var top = HeaderHeight;

        _approvalKind.Items.AddRange(["Order approvals", "Sale changes"]);
        _approvalKind.SelectedIndex = 0;
        _approvalKind.SelectedIndexChanged += async (_, _) => await LoadApprovalsAsync();

        _approvalStatus.Items.AddRange(["Pending", "All", "Approved", "Rejected"]);
        _approvalStatus.SelectedIndex = 0;
        _approvalStatus.SelectedIndexChanged += async (_, _) =>
        {
            if (!_approvalReloading)
                await LoadApprovalsAsync();
        };

        _approvalBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _approvalBranch.SelectedIndex = 0;
        _approvalBranch.SelectedIndexChanged += async (_, _) =>
        {
            if (!_approvalReloading)
                await LoadApprovalsAsync();
        };

        var controls = new List<Control>();
        var filterCount = _canManageBranches ? 3 : 2;
        var filterWidth = (contentWidth - filterGap * (filterCount - 1)) / filterCount;
        var filterX = ContentLeft;
        controls.AddRange(MakeField("Request type", _approvalKind, new Point(filterX, top), filterWidth));
        filterX += filterWidth + filterGap;
        if (_canManageBranches)
        {
            controls.AddRange(MakeField("Branch", _approvalBranch, new Point(filterX, top), filterWidth));
            filterX += filterWidth + filterGap;
        }
        controls.AddRange(MakeField("Status", _approvalStatus, new Point(filterX, top), filterWidth));

        // Keep the Refresh control consistent with the Overview page.
        _approvalsRefresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _approvalsRefresh.Size = new Size(110, 36);
        _approvalsRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _approvalsRefresh.Click += async (_, _) => await LoadApprovalsAsync();
        controls.Add(_approvalsRefresh);

        StyleGrid(_approvalsGrid);
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.Reference), "Reference", DataGridViewAutoSizeColumnMode.Fill, 120, 100);
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.Branch), "Branch", DataGridViewAutoSizeColumnMode.Fill, 130, 100);
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.Type), "Type", DataGridViewAutoSizeColumnMode.Fill, 160, 120);
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.Detail), "Related record", DataGridViewAutoSizeColumnMode.Fill, 200, 140, wrap: true);
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.RequestedBy), "Requested by", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.SubmittedAtUtc), "Submitted", DataGridViewAutoSizeColumnMode.Fill, 130, 110, format: "d MMM yyyy HH:mm");
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.Amount), "Amount", DataGridViewAutoSizeColumnMode.Fill, 100, 90);
        AddGridColumn(_approvalsGrid, nameof(ApprovalGridRow.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 100, 90);
        _approvalsGrid.Dock = DockStyle.Fill;
        _approvalsGrid.SelectionChanged += (_, _) => UpdateApprovalButtons();

        _approvalsGridCard.Location = new Point(ContentLeft, top + rowHeight + 14);
        _approvalsGridCard.Size = new Size(contentWidth, FormHeight - (top + rowHeight + 14) - footerHeight);
        _approvalsGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _approvalsGridCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _approvalsGridCard.Controls.Add(_approvalsGrid);
        controls.Add(_approvalsGridCard);

        _approvalsFooterDivider.BackColor = BrandTints.iceBlue.Color;
        _approvalsFooterDivider.Location = new Point(ContentLeft, FormHeight - footerHeight + 16);
        _approvalsFooterDivider.Size = new Size(contentWidth, 1);
        _approvalsFooterDivider.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        controls.Add(_approvalsFooterDivider);

        _reviewApproval.Location = new Point(FormWidth - SideMargin - actionButtonWidth, FormHeight - 72);
        _reviewApproval.Size = new Size(actionButtonWidth, ButtonHeight);
        _reviewApproval.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _reviewApproval.Enabled = false;
        _reviewApproval.Click += async (_, _) => await ReviewSelectedApprovalAsync();
        controls.Add(_reviewApproval);

        StyleHint(_approvalsStatus, new Point(ContentLeft + 4, FormHeight - 72),
            new Size(FormWidth - SideMargin - 190 - (ContentLeft + 4), ButtonHeight));
        controls.Add(_approvalsStatus);

        _approvalsPageControls = [.. controls];
    }

    private void BuildPromotionsPage(int contentWidth)
    {
        const int footerHeight = 112;
        var controls = new List<Control>();

        _promotionsRefresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _promotionsRefresh.Size = new Size(110, 36);
        _promotionsRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _promotionsRefresh.Click += async (_, _) => await RefreshPromotionsAsync();
        controls.Add(_promotionsRefresh);

        StyleGrid(_promotionsGrid);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.Name), "Promotion", DataGridViewAutoSizeColumnMode.Fill, 200, 150, wrap: true);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.ScopeLabel), "Scope", DataGridViewAutoSizeColumnMode.Fill, 90, 80);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.BranchLabel), "Branch", DataGridViewAutoSizeColumnMode.Fill, 130, 100, wrap: true);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.ProductLabel), "Applies to", DataGridViewAutoSizeColumnMode.Fill, 180, 130, wrap: true);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.DiscountLabel), "Discount", DataGridViewAutoSizeColumnMode.Fill, 110, 90);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.EligibilityLabel), "Eligibility", DataGridViewAutoSizeColumnMode.Fill, 130, 100);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.Period), "Effective", DataGridViewAutoSizeColumnMode.Fill, 180, 140, wrap: true);
        AddGridColumn(_promotionsGrid, nameof(PromotionGridRow.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 100, 90);
        _promotionsGrid.Dock = DockStyle.Fill;
        _promotionsGrid.SelectionChanged += (_, _) => UpdatePromotionButtons();
        _promotionsGrid.DataBindingComplete += (_, _) => UpdatePromotionButtons();
        _promotionsGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await EditSelectedPromotionAsync();
        };

        _promotionsGridCard.Location = new Point(ContentLeft, HeaderHeight);
        _promotionsGridCard.Size = new Size(contentWidth, FormHeight - HeaderHeight - footerHeight);
        _promotionsGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _promotionsGridCard.Anchor =
            AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _promotionsGridCard.Controls.Add(_promotionsGrid);
        controls.Add(_promotionsGridCard);

        _promotionsFooterDivider.BackColor = BrandTints.iceBlue.Color;
        _promotionsFooterDivider.Location = new Point(ContentLeft, FormHeight - footerHeight + 16);
        _promotionsFooterDivider.Size = new Size(contentWidth, 1);
        _promotionsFooterDivider.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        controls.Add(_promotionsFooterDivider);

        // The footer actions sit on the right edge, the same place the Manage branches screen
        // keeps its buttons, so the page reads as one list with one action bar.
        const int buttonGap = 10;
        var newLeft = FormWidth - SideMargin - 140;
        var editLeft = newLeft - buttonGap - 130;
        var toggleLeft = editLeft - buttonGap - 120;

        _togglePromotion.Location = new Point(toggleLeft, FormHeight - 72);
        _togglePromotion.Size = new Size(120, ButtonHeight);
        _togglePromotion.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _togglePromotion.Enabled = false;
        _togglePromotion.Click += async (_, _) => await TogglePromotionAsync();
        controls.Add(_togglePromotion);

        _editPromotion.Location = new Point(editLeft, FormHeight - 72);
        _editPromotion.Size = new Size(130, ButtonHeight);
        _editPromotion.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _editPromotion.Enabled = false;
        _editPromotion.Click += async (_, _) => await EditSelectedPromotionAsync();
        controls.Add(_editPromotion);

        _newPromotion.Location = new Point(newLeft, FormHeight - 72);
        _newPromotion.Size = new Size(140, ButtonHeight);
        _newPromotion.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _newPromotion.Click += async (_, _) => await OpenNewPromotionAsync();
        controls.Add(_newPromotion);

        StyleHint(_promotionsStatus, new Point(ContentLeft + 4, FormHeight - 52),
            new Size(contentWidth - 8, 24));
        controls.Add(_promotionsStatus);

        _promotionsPageControls = [.. controls];
    }

    private void BuildCompanyPerformancePage(int contentWidth)
    {
        const int filterHeight = 68;
        const int kpiHeight = 104;
        var top = HeaderHeight;
        var controls = new List<Control>();

        _companyFrom.Value = DateTime.Today.AddDays(-29);
        _companyTo.Value = DateTime.Today;

        _companyBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _companyBranch.SelectedIndex = 0;

        // Tenant C has branch reporting, so it keeps the branch selector. Lay out its four
        // filters on the same equal-width columns and gutters as its four KPI cards. Tenant B
        // uses three evenly spaced company-wide filters without a branch selector.
        var hasBranchFilter = _canManageBranches;
        const int performanceColumnGap = 12;
        var filters = new TableLayoutPanel
        {
            Location = new Point(ContentLeft, top),
            Size = new Size(contentWidth, filterHeight),
            RowCount = 2,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = Padding.Empty,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        ConfigureEqualColumnsWithGaps(filters, hasBranchFilter ? 4 : 3, performanceColumnGap);
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, ButtonHeight + 2));

        AddFilterCell(filters, 0, "From date", _companyFrom, 0);
        AddFilterCell(filters, 2, "To date", _companyTo, 0);
        if (hasBranchFilter)
            AddFilterCell(filters, 4, "Branch", _companyBranch, 0);

        // A report belongs to the filters it was loaded with, so changing the branch clears it
        // instead of leaving figures on screen that no longer match the selector.
        _companyBranch.SelectedIndexChanged += (_, _) =>
            ClearCompanyReport("Branch changed · load the report to apply it.");

        _loadCompanyPerformance.Dock = DockStyle.Fill;
        _loadCompanyPerformance.Margin = Padding.Empty;
        _loadCompanyPerformance.Click += async (_, _) => await LoadCompanyPerformanceAsync();
        filters.Controls.Add(_loadCompanyPerformance, hasBranchFilter ? 6 : 4, 1);
        controls.Add(filters);

        // Four equal KPI cards across the whole content width. Each card selects the metric shown
        // in the table below (branch comparison for Tenant C, metric details for Tenant B).
        _companyTiles[CompanyPerformanceMetric.GrossSales] = _companyGross;
        _companyTiles[CompanyPerformanceMetric.NetSales] = _companyNet;
        _companyTiles[CompanyPerformanceMetric.Refunds] = _companyRefunds;
        _companyTiles[CompanyPerformanceMetric.Voids] = _companyVoids;

        var kpis = new TableLayoutPanel
        {
            Location = new Point(ContentLeft, top + filterHeight + 14),
            Size = new Size(contentWidth, kpiHeight),
            ColumnCount = hasBranchFilter ? 0 : _companyTiles.Count,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = Padding.Empty,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        if (hasBranchFilter)
            ConfigureEqualColumnsWithGaps(kpis, _companyTiles.Count, performanceColumnGap);
        kpis.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var cards = _companyTiles.OrderBy(pair => (int)pair.Key).ToArray();
        for (var i = 0; i < cards.Length; i++)
        {
            if (!hasBranchFilter)
                kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cards.Length));
            var card = cards[i].Value;
            card.Dock = DockStyle.Fill;
            card.Margin = hasBranchFilter
                ? Padding.Empty
                : new Padding(i == 0 ? 0 : 6, 0, i == cards.Length - 1 ? 0 : 6, 0);
            kpis.Controls.Add(card, hasBranchFilter ? i * 2 : i, 0);
        }

        _companyGross.Detail = "before discounts";
        _companyNet.Detail = "after discounts and refunds";

        foreach (var pair in _companyTiles)
        {
            var metric = pair.Key;
            pair.Value.SelectedChanged += (_, _) =>
            {
                if (pair.Value.Selected && !_companyMetricSyncing)
                    SelectCompanyMetric(metric);
            };
        }

        controls.Add(kpis);

        var headingTop = top + filterHeight + 14 + kpiHeight + 18;
        _companyComparisonHeading.Text = hasBranchFilter ? "BRANCH COMPARISON" : "METRIC DETAILS";
        _companyComparisonHeading.Font = SectionFont;
        _companyComparisonHeading.ForeColor = Palette.TextPrimary.Color;
        _companyComparisonHeading.BackColor = Color.Transparent;
        _companyComparisonHeading.AutoSize = false;
        _companyComparisonHeading.TextAlign = ContentAlignment.MiddleLeft;
        _companyComparisonHeading.Location = new Point(ContentLeft, headingTop);
        _companyComparisonHeading.Size = new Size(
            contentWidth - (hasBranchFilter ? 160 : 8), 26);
        _companyComparisonHeading.Anchor =
            AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        controls.Add(_companyComparisonHeading);

        _companyViewRecords.Location = new Point(FormWidth - SideMargin - 140, headingTop - 4);
        _companyViewRecords.Size = new Size(140, 34);
        _companyViewRecords.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _companyViewRecords.Enabled = false;
        _companyViewRecords.Visible = hasBranchFilter;
        _companyViewRecords.Click += (_, _) => OpenCompanyRecords();
        if (hasBranchFilter)
            controls.Add(_companyViewRecords);

        StyleGrid(_companyBranchGrid);
        _companyBranchGrid.Dock = DockStyle.Fill;
        _companyBranchGrid.DataBindingComplete += (_, _) => ClearGridSelection(_companyBranchGrid);
        _companyBranchGrid.SelectionChanged += (_, _) => UpdateCompanyRecordAction();
        _companyBranchGrid.CellDoubleClick += (_, e) =>
        {
            if (hasBranchFilter && e.RowIndex >= 0)
                OpenCompanyRecords();
        };

        _companyComparisonEmpty.Text = hasBranchFilter
            ? "Load a report, then choose a KPI card to compare branches. " +
              "Select a branch row to view its source records."
            : "Load a report, then choose a KPI card to view its details.";
        _companyComparisonEmpty.Font = SubtitleFont;
        _companyComparisonEmpty.ForeColor = Palette.TextSecondary.Color;
        _companyComparisonEmpty.BackColor = Palette.BackgroundSecondary.Color;
        _companyComparisonEmpty.AutoSize = false;
        _companyComparisonEmpty.TextAlign = ContentAlignment.MiddleCenter;
        _companyComparisonEmpty.Padding = new Padding(16);
        _companyComparisonEmpty.Dock = DockStyle.Fill;

        var gridTop = headingTop + 32;
        _companyBranchGridCard.Location = new Point(ContentLeft, gridTop);
        _companyBranchGridCard.Size = new Size(contentWidth, FormHeight - gridTop - 54);
        _companyBranchGridCard.Anchor =
            AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _companyBranchGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _companyBranchGridCard.Controls.Add(_companyBranchGrid);
        _companyBranchGridCard.Controls.Add(_companyComparisonEmpty);
        controls.Add(_companyBranchGridCard);

        StyleHint(_companyPerformanceStatus, new Point(ContentLeft + 4, FormHeight - 46),
            new Size(contentWidth - 8, 22));
        controls.Add(_companyPerformanceStatus);

        _performancePageControls = [.. _performancePageControls, .. controls];
    }

    /// <summary>One label above its rounded field, both filling their column of the filter row.</summary>
    private static void AddFilterCell(
        TableLayoutPanel table,
        int column,
        string label,
        Control input,
        int rightGap,
        int labelRow = 0,
        int inputRow = 1)
    {
        var caption = MakeFieldLabel(label, Point.Empty);
        caption.AutoSize = false;
        caption.Dock = DockStyle.Fill;
        caption.TextAlign = ContentAlignment.MiddleLeft;
        caption.Margin = new Padding(0, 0, rightGap, 0);
        table.Controls.Add(caption, column, labelRow);

        table.Controls.Add(new FieldFrame(input)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, rightGap, 0)
        }, column, inputRow);
    }

    /// <summary>Creates equal control columns separated by fixed gutters in a table layout.</summary>
    private static void ConfigureEqualColumnsWithGaps(
        TableLayoutPanel table,
        int controlColumnCount,
        int gapWidth)
    {
        table.ColumnCount = controlColumnCount * 2 - 1;
        for (var column = 0; column < table.ColumnCount; column++)
        {
            table.ColumnStyles.Add(column % 2 == 0
                ? new ColumnStyle(SizeType.Percent, 100f / controlColumnCount)
                : new ColumnStyle(SizeType.Absolute, gapWidth));
        }
    }

    private void BuildInsightsPage(int contentWidth)
    {
        var insightControls = new List<Control>();

        _insightsScroll.Location = new Point(ContentLeft, HeaderHeight);
        _insightsScroll.Size = new Size(contentWidth, FormHeight - HeaderHeight - 12);
        _insightsScroll.BackColor = Color.White;
        _insightsScroll.AutoScroll = false;
        _insightsScroll.AutoScrollMargin = Size.Empty;
        _insightsScroll.HorizontalScroll.Enabled = false;
        _insightsScroll.HorizontalScroll.Visible = false;
        _insightsScroll.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _insightsScroll.Resize += (_, _) => ArrangeInsightsPage();

        _chartsCanvas.BackColor = Color.White;
        _chartsCanvas.Location = Point.Empty;
        _chartsCanvas.Visible = false;

        // The switch sits in the page header, top right, and never scrolls away with the report.
        _insightsViewSwitch.SetItems("Insights", "Charts");
        _insightsViewSwitch.SelectedIndex = 0;
        _insightsViewSwitch.AccessibleName = "Choose Insights or Charts";
        _insightsViewSwitch.Location = new Point(FormWidth - SideMargin - 220, 24);
        _insightsViewSwitch.Size = new Size(220, 36);
        _insightsViewSwitch.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _insightsViewSwitch.SelectedIndexChanged += (_, _) =>
            SetInsightsMode(_insightsViewSwitch.SelectedIndex == 0
                ? InsightsMode.Insights
                : InsightsMode.Charts);

        _insightsFrom.Value = DateTime.Today.AddDays(-89);
        _insightsTo.Value = DateTime.Today;
        _insightsBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _insightsBranch.SelectedIndex = 0;
        _insightsBranch.SelectedIndexChanged += (_, _) =>
        {
            if (_insights is not null)
                RefreshInsightsStatus();
        };
        _loadInsights.Click += async (_, _) => await LoadInsightsAsync();

        _insightsFilters.BackColor = Color.White;
        _insightsFilters.Padding = Padding.Empty;
        _insightsFilters.Location = new Point(ContentLeft, HeaderHeight);
        _insightsFilters.Size = new Size(contentWidth, InsightsFiltersHeight);
        _insightsFilters.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        insightControls.Add(_insightsFilters);

        // Eight KPI cards; each one opens the records behind its own number. The business rules
        // behind each figure live in the report description shown in that modal, so the cards
        // themselves stay clean: one clear label and one prominent value.
        var kpiKeys = new (string Key, string Label)[]
        {
            (CrmInsightKeys.NewCustomers, "New customers"),
            (CrmInsightKeys.ActiveCustomers, "Active customers"),
            (CrmInsightKeys.Sales, "Net customer sales"),
            (CrmInsightKeys.AverageSpend, "Average spend"),
            (CrmInsightKeys.RepeatCustomers, "Repeat customers"),
            (CrmInsightKeys.PointsEarned, "Points earned"),
            (CrmInsightKeys.PointsRedeemed, "Points redeemed"),
            (CrmInsightKeys.OpenInteractions, "Open interactions")
        };
        foreach (var kpi in kpiKeys)
        {
            var tile = new StatTile(kpi.Label);
            tile.Click += (_, _) =>
            {
                SelectInsightCard(kpi.Key);
                ShowInsightRecords(kpi.Key);
            };
            _insightTiles[kpi.Key] = tile;
            _insightTileOrder.Add((kpi.Key, tile));
            insightControls.Add(tile);
        }

        StyleHint(_insightsStatus,
            new Point(ContentLeft, HeaderHeight + InsightsFiltersHeight + 14),
            new Size(contentWidth, 30));
        _insightsStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        insightControls.Add(_insightsStatus);
        _insightsContentControls = [.. insightControls];

        // Charts get their own roomy canvas. A long, vertically scrolling view keeps every label,
        // legend and value readable instead of squeezing six charts into the KPI page.
        _chartsScope.Font = SubtitleFont;
        _chartsScope.ForeColor = Palette.TextSecondary.Color;
        _chartsScope.BackColor = Color.Transparent;
        _chartsScope.AutoSize = false;
        _chartsScope.TextAlign = ContentAlignment.MiddleLeft;
        _chartsCanvas.Controls.Add(_chartsScope);

        for (var i = 0; i < InsightChartOrder.Length; i++)
        {
            var chart = new BiChartControl();
            chart.ChartSelected += (_, key) =>
            {
                SelectInsightCard(key);
                ShowInsightRecords(key);
            };
            _insightCharts.Add(chart);
            _chartsCanvas.Controls.Add(chart);
        }

        StyleHint(_chartsStatus, Point.Empty, new Size(400, 30));
        _chartsStatus.Anchor = AnchorStyles.None;
        _chartsCanvas.Controls.Add(_chartsStatus);

        _insightsScroll.Controls.Add(_chartsCanvas);
        _insightsPageControls = [
            .. _insightsContentControls, _insightsScroll, _insightsViewSwitch
        ];
        SetInsightsMode(InsightsMode.Insights);
    }

    /// <summary>
    /// The retention page: saved follow-up plans only. It shares the retention table and dialogs
    /// with the CRM page, but has no charts, so plans are managed in one clear place.
    /// </summary>
    private void BuildRetentionPage(int contentWidth)
    {
        var controls = new List<Control>();

        StyleGrid(_retentionGrid);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.Name), "Action", DataGridViewAutoSizeColumnMode.Fill, 190, 140, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.TargetSegment), "Segment", DataGridViewAutoSizeColumnMode.Fill, 150, 110, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.ScopeLabel), "Scope", DataGridViewAutoSizeColumnMode.Fill, 100, 90, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.ResponsibleTeam), "Responsible", DataGridViewAutoSizeColumnMode.Fill, 130, 100, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.DueDateUtc), "Due", DataGridViewAutoSizeColumnMode.Fill, 110, 100, format: "d MMM yyyy");
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 100, 90);
        _retentionGrid.Dock = DockStyle.Fill;
        _retentionGrid.DataBindingComplete += (_, _) => ClearGridSelection(_retentionGrid);
        _retentionGrid.SelectionChanged += (_, _) => UpdateRetentionButtons();
        _retentionGrid.CellDoubleClick += async (_, _) => await EditSelectedRetentionAsync();

        _retentionGridCard.Location = new Point(ContentLeft, HeaderHeight + 8);
        _retentionGridCard.Size = new Size(contentWidth, FormHeight - HeaderHeight - 8 - 128);
        _retentionGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _retentionGridCard.Anchor =
            AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _retentionGridCard.Controls.Add(_retentionGrid);
        controls.Add(_retentionGridCard);

        _retentionFooterDivider.BackColor = BrandTints.iceBlue.Color;
        _retentionFooterDivider.Location = new Point(ContentLeft, FormHeight - 120);
        _retentionFooterDivider.Size = new Size(contentWidth, 1);
        _retentionFooterDivider.Anchor =
            AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        controls.Add(_retentionFooterDivider);

        // The plans and their actions read as one list: the buttons sit on the right edge of the
        // footer, in workflow order, with the same spacing as the other owner pages.
        const int gap = 8;
        var newLeft = FormWidth - SideMargin - 180;
        var statusLeft = newLeft - gap - 150;
        var editLeft = statusLeft - gap - 110;
        var refreshLeft = editLeft - gap - 150;

        _retentionRefresh.Size = new Size(150, ButtonHeight);
        _retentionRefresh.Location = new Point(refreshLeft, FormHeight - 102);
        _retentionRefresh.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _retentionRefresh.Click += async (_, _) => await RefreshRetentionAsync();
        controls.Add(_retentionRefresh);

        _editRetentionAction.Size = new Size(110, ButtonHeight);
        _editRetentionAction.Location = new Point(editLeft, FormHeight - 102);
        _editRetentionAction.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _editRetentionAction.Enabled = false;
        _editRetentionAction.Click += async (_, _) => await EditSelectedRetentionAsync();
        controls.Add(_editRetentionAction);

        _changeRetentionStatus.Size = new Size(150, ButtonHeight);
        _changeRetentionStatus.Location = new Point(statusLeft, FormHeight - 102);
        _changeRetentionStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _changeRetentionStatus.Enabled = false;
        _changeRetentionStatus.Click += async (_, _) => await ChangeSelectedRetentionStatusAsync();
        controls.Add(_changeRetentionStatus);

        _newRetentionAction.Size = new Size(180, ButtonHeight);
        _newRetentionAction.Location = new Point(newLeft, FormHeight - 102);
        _newRetentionAction.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _newRetentionAction.Click += async (_, _) => await CreateRetentionActionAsync();
        controls.Add(_newRetentionAction);

        StyleHint(_retentionStatus, new Point(ContentLeft + 4, FormHeight - 52),
            new Size(contentWidth - 8, 24));
        _retentionStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        controls.Add(_retentionStatus);

        _retentionPageControls = [.. controls];
    }

    /// <summary>The six CRM graphs, arranged in acquisition, buying behaviour, and service order.</summary>
    private static readonly string[] InsightChartOrder =
    [
        CrmInsightKeys.NewCustomers,
        CrmInsightKeys.FirstTime,
        CrmInsightKeys.Frequency,
        CrmInsightKeys.Recency,
        CrmInsightKeys.Loyalty,
        CrmInsightKeys.Interactions
    ];

    // Filter row metrics at 96 DPI: a caption line, then a field line tall enough for the rounded
    // frame and its 10pt text at any scaling, which is why it is roomier than ButtonHeight.
    // Match the Business Performance filter row exactly: a 22px label row and a 44px
    // field/button row inside a 68px container.
    private const int InsightsLabelRowHeight = 22;
    private const int InsightsFieldRowHeight = ButtonHeight + 2;
    private const int InsightsFiltersHeight = 68;
    private const int InsightsFiltersNarrowHeight =
        InsightsLabelRowHeight * 2 + InsightsFieldRowHeight * 2 + 12;
    private const int InsightsFiltersNarrowNoBranchHeight =
        InsightsLabelRowHeight + InsightsFieldRowHeight * 2 + 12;

    /// <summary>
    /// Lays out the reporting controls and a responsive 2-by-3 desktop chart grid, collapsing to
    /// two or one columns as the page narrows.
    /// </summary>
    private void ArrangeInsightsPage()
    {
        if (_insightsArranging || _insightTileOrder.Count == 0)
            return;

        // ClientSize already reflects any visible native scrollbars. Subtracting the vertical
        // scrollbar here a second time leaves an unused strip on the right of both views.
        // Horizontal scrolling is disabled, so always size the canvas to the real viewport.
        // These numbers are written at 96 DPI, like every other size in this form. The fonts,
        // the filter fields and the card painting all scale with DeviceDpi, so the spacing must
        // scale with them too; otherwise a higher-DPI screen draws taller controls into gaps
        // measured for 100% and the cards sit on top of the filter row.
        var scale = DeviceDpi / 96f;
        int S(int value) => (int)Math.Round(value * scale);

        var width = Math.Max(1, _insightsScroll.ClientSize.Width);
        var gap = S(10);

        _insightsArranging = true;
        _chartsCanvas.SuspendLayout();
        try
        {
            // Like Overview, reserve room for the native vertical scrollbar before laying out
            // chart cards. Keep an additional right inset so the last chart does not sit against
            // the scroll track, while the native scrollbar stays at the far edge of the page.
            var scrollBarWidth = Math.Max(SystemInformation.VerticalScrollBarWidth, S(18));
            var chartWidth = Math.Max(1, _insightsScroll.Width - scrollBarWidth - S(12));
            _chartsCanvas.Width = chartWidth;
            var viewportHeight = Math.Max(S(120), _insightsScroll.ClientSize.Height - S(2));

            // ---- Insights view ----
            var y = S(HeaderHeight);
            var narrowFilters = width < S(780);
            LayoutInsightsFilters(narrowFilters);
            _insightsFilters.SetBounds(
                S(ContentLeft), y, width,
                S(narrowFilters
                    ? _canManageBranches
                        ? InsightsFiltersNarrowHeight
                        : InsightsFiltersNarrowNoBranchHeight
                    : InsightsFiltersHeight));

            // Match the Business Performance page's 14px gap below its reporting controls.
            y += _insightsFilters.Height + S(14);

            var visibleTiles = _insightTileOrder.Where(entry => entry.Tile.Visible).ToList();
            var columns = width >= S(760) ? 4 : width >= S(420) ? 2 : 1;
            var tileWidth = (width - gap * (columns - 1)) / columns;
            var tileHeight = S(124);
            for (var i = 0; i < visibleTiles.Count; i++)
            {
                visibleTiles[i].Tile.SetBounds(
                    S(ContentLeft) + i % columns * (tileWidth + gap),
                    y + i / columns * (tileHeight + gap),
                    tileWidth,
                    tileHeight);
            }

            var tileRows = (visibleTiles.Count + columns - 1) / columns;
            y += tileRows * tileHeight + (tileRows - 1) * gap + S(18);
            _insightsStatus.SetBounds(S(ContentLeft), y, width, S(30));
            y += S(44);

            // ---- Charts view ----
            y = 0;
            _chartsScope.SetBounds(0, y, chartWidth, S(36));
            y += S(48);
            y = ArrangeChartGrid(y, chartWidth);

            _chartsStatus.SetBounds(0, y, chartWidth, S(30));
            y += S(44);
            _chartsCanvas.Height = Math.Max(y, viewportHeight);
            if (_insightsScroll.AutoScroll)
            {
                _insightsScroll.AutoScrollMinSize = new Size(chartWidth, _chartsCanvas.Height);
                _insightsScroll.HorizontalScroll.Enabled = false;
                _insightsScroll.HorizontalScroll.Visible = false;
            }
        }
        finally
        {
            _chartsCanvas.ResumeLayout();
            _insightsArranging = false;
        }
    }

    /// <summary>Six balanced cards: three columns by two rows on a desktop-sized page.</summary>
    private int ArrangeChartGrid(int top, int width)
    {
        var scale = DeviceDpi / 96f;
        int S(int value) => (int)Math.Round(value * scale);

        var columns = width >= S(1100) ? 3 : width >= S(700) ? 2 : 1;
        var gap = S(14);
        var cardHeight = S(330);
        var cardWidth = Math.Max(1, (width - gap * (columns - 1)) / columns);
        var visibleCharts = _insightCharts.Where(chart => chart.Visible).ToList();
        for (var index = 0; index < visibleCharts.Count; index++)
        {
            var row = index / columns;
            var column = index % columns;
            visibleCharts[index].SetBounds(
                column * (cardWidth + gap),
                top + row * (cardHeight + gap),
                column == columns - 1 ? width - column * (cardWidth + gap) : cardWidth,
                cardHeight);
        }

        var rows = (visibleCharts.Count + columns - 1) / columns;
        return top + rows * cardHeight + Math.Max(0, rows - 1) * gap;
    }

    private void ApplyInsightsSearch()
    {
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Insights, string.Empty).Trim();
        for (var index = 0; index < _insightTileOrder.Count; index++)
        {
            var entry = _insightTileOrder[index];
            entry.Tile.Visible = _currentView == WorkspaceView.Insights &&
                _insightsMode == InsightsMode.Insights &&
                MatchesInsightKpi(query, entry.Key, entry.Tile);
        }

        for (var index = 0; index < _insightCharts.Count; index++)
            _insightCharts[index].Visible = MatchesInsightChart(query, _insightCharts[index], index);

        ArrangeInsightsPage();
        RefreshInsightsStatus();
    }

    private static string InsightKpiLabel(string key) => key switch
    {
        CrmInsightKeys.NewCustomers => "New customers",
        CrmInsightKeys.ActiveCustomers => "Active customers",
        CrmInsightKeys.Sales => "Net customer sales",
        CrmInsightKeys.AverageSpend => "Average spend",
        CrmInsightKeys.RepeatCustomers => "Repeat customers",
        CrmInsightKeys.PointsEarned => "Points earned",
        CrmInsightKeys.PointsRedeemed => "Points redeemed",
        CrmInsightKeys.OpenInteractions => "Open interactions",
        _ => key
    };

    private static bool MatchesInsightKpi(string query, string key, StatTile tile) =>
        string.IsNullOrEmpty(query) || MatchesSearch(
            query, key, InsightKpiLabel(key), tile.AccessibleDescription);

    private static bool MatchesInsightChart(string query, BiChartControl chart, int index)
    {
        if (string.IsNullOrEmpty(query))
            return true;

        var value = chart.Chart;
        var key = value?.Key ?? (index < InsightChartOrder.Length ? InsightChartOrder[index] : string.Empty);
        return MatchesSearch(query,
            key,
            value?.Title ?? InsightMetricTitle(key),
            value?.Subtitle,
            value?.PrimaryLabel,
            value?.SecondaryLabel);
    }

    /// <summary>
    /// The filter row uses the same equal-width columns and gutters as the KPI cards on desktop.
    /// Narrow layouts keep fields balanced and let Tenant B's action span the available row.
    /// </summary>
    private void LayoutInsightsFilters(bool narrow)
    {
        if (_insightsFiltersNarrow == narrow)
            return;

        _insightsFiltersNarrow = narrow;
        _insightsFilters.SuspendLayout();
        try
        {
            _insightsFilters.Controls.Clear();
            _insightsFilters.ColumnStyles.Clear();
            _insightsFilters.RowStyles.Clear();

            var scale = DeviceDpi / 96f;
            int S(int value) => (int)Math.Round(value * scale);

            const int desktopGap = 10;
            const int narrowGap = 8;

            if (narrow)
            {
                ConfigureEqualColumnsWithGaps(_insightsFilters, 2, S(narrowGap));
                _insightsFilters.RowCount = _canManageBranches ? 5 : 4;
            }
            else
            {
                ConfigureEqualColumnsWithGaps(
                    _insightsFilters,
                    _canManageBranches ? 4 : 3,
                    S(desktopGap));
                _insightsFilters.RowCount = 2;
            }

            _insightsFilters.RowStyles.Add(new RowStyle(SizeType.Absolute, S(InsightsLabelRowHeight)));
            _insightsFilters.RowStyles.Add(new RowStyle(SizeType.Absolute, S(InsightsFieldRowHeight)));
            if (narrow)
            {
                _insightsFilters.RowStyles.Add(new RowStyle(SizeType.Absolute, S(12)));
                if (_canManageBranches)
                    _insightsFilters.RowStyles.Add(new RowStyle(SizeType.Absolute, S(InsightsLabelRowHeight)));
                _insightsFilters.RowStyles.Add(new RowStyle(SizeType.Absolute, S(InsightsFieldRowHeight)));
            }

            if (narrow)
            {
                AddFilterCell(_insightsFilters, 0, "From date", _insightsFrom, 0, 0, 1);
                AddFilterCell(_insightsFilters, 2, "To date", _insightsTo, 0, 0, 1);
                _loadInsights.Dock = DockStyle.Fill;
                _loadInsights.Margin = Padding.Empty;
                if (_canManageBranches)
                {
                    AddFilterCell(_insightsFilters, 0, "Branch", _insightsBranch, 0, 3, 4);
                    _insightsFilters.Controls.Add(_loadInsights, 2, 4);
                    _insightsFilters.SetColumnSpan(_loadInsights, 1);
                }
                else
                {
                    _insightsFilters.Controls.Add(_loadInsights, 0, 3);
                    _insightsFilters.SetColumnSpan(_loadInsights, 3);
                }
            }
            else
            {
                AddFilterCell(_insightsFilters, 0, "From date", _insightsFrom, 0, 0, 1);
                AddFilterCell(_insightsFilters, 2, "To date", _insightsTo, 0, 0, 1);
                _loadInsights.Dock = DockStyle.Fill;
                _loadInsights.Margin = Padding.Empty;
                if (_canManageBranches)
                {
                    AddFilterCell(_insightsFilters, 4, "Branch", _insightsBranch, 0, 0, 1);
                    _insightsFilters.Controls.Add(_loadInsights, 6, 1);
                    _insightsFilters.SetColumnSpan(_loadInsights, 1);
                }
                else
                {
                    _insightsFilters.Controls.Add(_loadInsights, 4, 1);
                    _insightsFilters.SetColumnSpan(_loadInsights, 1);
                }
            }
        }
        finally
        {
            _insightsFilters.ResumeLayout();
        }
    }

    // ---- Overview ----

    private async Task RefreshOverviewAsync()
    {
        _overviewRefresh.Enabled = false;
        _overviewStatus.ForeColor = Palette.TextSecondary.Color;
        _overviewStatus.Text = "Loading company overview...";
        try
        {
            var (from, to) = OverviewRange();
            var overview = await _ownerApi.GetOverviewAsync(from, to, metric: null);
            ApplyOverviewKpis(overview);

            if (_selectedOverviewMetric is { } metric)
            {
                await LoadOverviewDetailsAsync(metric);
            }
            else
            {
                ClearOverviewDetails();
                _overviewStatus.Text = "Company-wide · all branches · last 30 days. " +
                    "Select a metric to view details.";
            }
        }
        catch (HttpRequestException exception)
        {
            _overviewStatus.Text = "Could not load the company overview.";
            MessageBox.Show(exception.Message, "Overview request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _overviewRefresh.Enabled = true;
        }
    }

    private static (DateTimeOffset From, DateTimeOffset ToExclusive) OverviewRange() =>
        (new DateTimeOffset(DateTime.Today.AddDays(-29)),
         new DateTimeOffset(DateTime.Today.AddDays(1)));

    private void ApplyOverviewKpis(CompanyOverviewDto overview)
    {
        _overviewNetSales.Value = TenantCurrencyFormatter.Format(overview.NetSales);
        _overviewSales.Value = overview.CompletedSales.ToString();
        _overviewOrders.Value = overview.PendingOrderApprovals.ToString();
        _overviewSaleChanges.Value = overview.PendingSaleChanges.ToString();
    }

    /// <summary>Puts the page back to its no-selection state: no columns, no rows, no heading.</summary>
    private void ClearOverviewDetails()
    {
        _overviewRequestVersion++;
        _selectedOverviewMetric = null;
        foreach (var tile in _overviewTiles.Values)
            tile.Selected = false;

        _overviewDetailHeading.Text = "DETAILS";
        _overviewDetailRows = [];
        _overviewGrid.DataSource = null;
        _overviewGrid.Columns.Clear();
        _overviewEmpty.Text = "Select a metric to view details.";
        _overviewEmpty.Visible = true;
    }

    private async Task SelectOverviewMetricAsync(CompanyOverviewMetric metric)
    {
        foreach (var pair in _overviewTiles)
            pair.Value.Selected = pair.Key == metric;

        _selectedOverviewMetric = metric;
        _overviewDetailHeading.Text = $"{OverviewMetricLabel(metric).ToUpperInvariant()} — DETAILS";
        ConfigureOverviewColumns(metric);
        _overviewEmpty.Text = "Loading details…";
        _overviewEmpty.Visible = true;
        _overviewStatus.Text = $"{OverviewMetricLabel(metric)} · loading company-wide details…";
        await LoadOverviewDetailsAsync(metric);
    }

    private async Task LoadOverviewDetailsAsync(CompanyOverviewMetric metric)
    {
        // A slow response for an earlier card must never land on the card selected now.
        var version = ++_overviewRequestVersion;
        try
        {
            var (from, to) = OverviewRange();
            var overview = await _ownerApi.GetOverviewAsync(from, to, OverviewMetricKey(metric));
            if (version != _overviewRequestVersion || _selectedOverviewMetric != metric)
                return;

            ApplyOverviewKpis(overview);
            _overviewDetailRows = overview.Details.ToList();
            BindOverviewDetails();
        }
        catch (HttpRequestException exception)
        {
            if (version != _overviewRequestVersion || _selectedOverviewMetric != metric)
                return;

            _overviewDetailRows = [];
            _overviewGrid.DataSource = null;
            _overviewEmpty.Text = "Details could not be loaded.";
            _overviewEmpty.Visible = true;
            _overviewStatus.Text = exception.Message;
        }
    }

    private void BindOverviewDetails()
    {
        if (_selectedOverviewMetric is not { } metric)
            return;

        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Overview, string.Empty).Trim();
        var rows = string.IsNullOrEmpty(query)
            ? _overviewDetailRows
            : _overviewDetailRows.Where(row => MatchesSearch(query,
                row.Branch, row.Reference, row.SaleNumber, row.OrderNumber, row.Supplier,
                row.Action, row.Requester, row.Reason, row.Status, row.OccurredAtUtc,
                row.Gross, row.Discount, row.Refund, row.Net, row.Amount, row.Quantity)).ToList();

        _overviewGrid.DataSource = null;
        _overviewGrid.DataSource = new BindingList<CompanyOverviewRowDto>(rows);
        SizeColumnsToContent(_overviewGrid);
        _overviewGrid.ClearSelection();
        _overviewEmpty.Text = rows.Count == 0
            ? _overviewDetailRows.Count == 0
                ? $"No {OverviewMetricLabel(metric).ToLowerInvariant()} records in the last 30 days."
                : $"No {OverviewMetricLabel(metric).ToLowerInvariant()} records match your search."
            : string.Empty;
        _overviewEmpty.Visible = rows.Count == 0;
        _overviewStatus.ForeColor = Palette.TextSecondary.Color;
        _overviewStatus.Text = string.IsNullOrEmpty(query)
            ? $"{OverviewMetricLabel(metric)} · {rows.Count:N0} row(s) · company-wide · last 30 days."
            : $"Showing {rows.Count:N0} of {_overviewDetailRows.Count:N0} row(s) matching \"{query}\".";
    }

    private static string OverviewMetricLabel(CompanyOverviewMetric metric) => metric switch
    {
        CompanyOverviewMetric.NetSales => "Net sales (30 days)",
        CompanyOverviewMetric.CompletedSales => "Completed sales",
        CompanyOverviewMetric.OrderApprovals => "Order approvals waiting",
        _ => "Sale changes waiting"
    };

    private static string OverviewMetricKey(CompanyOverviewMetric metric) => metric switch
    {
        CompanyOverviewMetric.NetSales => "netSales",
        CompanyOverviewMetric.CompletedSales => "completedSales",
        CompanyOverviewMetric.OrderApprovals => "orderApprovals",
        _ => "saleChanges"
    };

    /// <summary>
    /// Each card owns its detail columns, exactly like the Branch Manager KPI tables. The grid is
    /// emptied before the columns change so a previous card's rows can never show underneath.
    /// </summary>
    private void ConfigureOverviewColumns(CompanyOverviewMetric metric)
    {
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        var grid = _overviewGrid;
        grid.DataSource = null;
        grid.Columns.Clear();

        switch (metric)
        {
            case CompanyOverviewMetric.NetSales:
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Branch), "Branch", fill, 120, 110, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.SaleNumber), "Sale", fill, 100, 90);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.OccurredAtUtc), "Date", fill, 105, 95, format: "d MMM yyyy");
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Gross), "Gross", fill, 90, 80, format: "N2", alignRight: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Discount), "Discount", fill, 90, 80, format: "N2", alignRight: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Refund), "Refund", fill, 90, 80, format: "N2", alignRight: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Net), "Net", fill, 90, 80, format: "N2", alignRight: true);
                TenantCurrencyFormatter.ConfigureCurrencyColumn(grid, nameof(CompanyOverviewRowDto.Gross));
                TenantCurrencyFormatter.ConfigureCurrencyColumn(grid, nameof(CompanyOverviewRowDto.Discount));
                TenantCurrencyFormatter.ConfigureCurrencyColumn(grid, nameof(CompanyOverviewRowDto.Refund));
                TenantCurrencyFormatter.ConfigureCurrencyColumn(grid, nameof(CompanyOverviewRowDto.Net));
                break;

            case CompanyOverviewMetric.CompletedSales:
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Branch), "Branch", fill, 140, 115, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.SaleNumber), "Sale", fill, 120, 95);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.OccurredAtUtc), "Completed", fill, 115, 100, format: "d MMM yyyy HH:mm");
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Status), "Status", fill, 100, 90);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Amount), "Total", fill, 110, 90, format: "N2", alignRight: true);
                TenantCurrencyFormatter.ConfigureCurrencyColumn(grid, nameof(CompanyOverviewRowDto.Amount));
                break;

            case CompanyOverviewMetric.OrderApprovals:
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Branch), "Branch", fill, 120, 105, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Reference), "Request", fill, 110, 95);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.OrderNumber), "Order", fill, 110, 95);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Supplier), "Supplier", fill, 150, 115, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Requester), "Requested by", fill, 140, 110, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.OccurredAtUtc), "Requested", fill, 115, 100, format: "d MMM yyyy HH:mm");
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Status), "Status", fill, 100, 90);
                break;

            default:
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Branch), "Branch", fill, 110, 100, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Reference), "Request", fill, 100, 90);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.SaleNumber), "Sale", fill, 100, 90);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Action), "Action", fill, 85, 80);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Requester), "Requested by", fill, 130, 105, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Amount), "Requested amount", fill, 115, 105, format: "N2", alignRight: true);
                TenantCurrencyFormatter.ConfigureCurrencyColumn(grid, nameof(CompanyOverviewRowDto.Amount));
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Quantity), "Qty", fill, 65, 60, format: "N0", alignRight: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Reason), "Reason", fill, 190, 140, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.OccurredAtUtc), "Requested", fill, 115, 100, format: "d MMM yyyy HH:mm");
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Status), "Status", fill, 100, 90);
                break;
        }

        // Columns are added after the form's first layout pass, so scale their minimum widths and
        // header height here; without this, high-DPI headers can be cut off.
        ApplyGridMetrics(grid);
    }

    // ---- Approvals ----

    private async Task LoadApprovalsAsync()
    {
        if (!_isOwnerManager)
            return;

        _approvalsRefresh.Enabled = false;
        _approvalsStatus.Text = "Loading approvals...";
        var branchId = (_approvalBranch.SelectedItem as OwnerBranchOption)?.Id;
        var isSaleChange = _approvalKind.SelectedIndex == 1;
        var status = _approvalStatus.SelectedIndex switch
        {
            1 => null,
            2 => "Approved",
            3 => "Rejected",
            _ => "Pending"
        };

        try
        {
            _approvalRows = [];
            if (isSaleChange)
            {
                foreach (var request in await _ownerApi.GetSaleChangesAsync(branchId, status))
                {
                    _approvalRows.Add(new ApprovalGridRow(
                        request.Id,
                        true,
                        request.Number,
                        _ownerBranches.FirstOrDefault(option => option.Id == request.BranchId)?.Name
                            ?? "Branch",
                        request.SaleNumber,
                        $"{request.RequestType} · {request.Reason}",
                        request.RequestedBy,
                        request.RequestedAtUtc,
                        TenantCurrencyFormatter.Format(request.RequestedAmount),
                        request.Status));
                }
            }
            else
            {
                foreach (var request in await _ownerApi.GetOperationalApprovalsAsync(branchId, status))
                {
                    _approvalRows.Add(new ApprovalGridRow(
                        request.Id,
                        false,
                        request.Number,
                        request.BranchName,
                        request.RequestType == "PurchaseOrderApproval"
                            ? "Product order approval"
                            : "Material order approval",
                        $"{request.OrderNumber} · {request.SupplierName}",
                        request.RequestedBy,
                        request.RequestedAtUtc,
                        TenantCurrencyFormatter.Format(request.TotalCost),
                        request.Status));
                }
            }

            BindApprovalRows();
        }
        catch (HttpRequestException exception)
        {
            _approvalsStatus.Text = "Could not load approvals.";
            MessageBox.Show(exception.Message, "Approvals request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _approvalsRefresh.Enabled = true;
        }
    }

    private void BindApprovalRows()
    {
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Approvals, string.Empty).Trim();
        var rows = string.IsNullOrEmpty(query)
            ? _approvalRows
            : _approvalRows.Where(row => MatchesSearch(query,
                row.Reference, row.Branch, row.Type, row.Detail, row.RequestedBy,
                row.SubmittedAtUtc, row.Amount, row.Status)).ToList();
        _approvalsGrid.DataSource = null;
        _approvalsGrid.DataSource = rows;
        SizeColumnsToContent(_approvalsGrid);
        UpdateApprovalButtons();
        _approvalsStatus.Text = _approvalRows.Count == 0
            ? "No requests match this filter."
            : string.IsNullOrEmpty(query)
                ? $"{_approvalRows.Count} request(s) · {(_approvalStatus.SelectedItem ?? "Pending")} · " +
                  "select a row and choose Review & decide."
                : $"Showing {rows.Count:N0} of {_approvalRows.Count:N0} request(s) matching \"{query}\".";
    }

    private void UpdateApprovalButtons()
    {
        var selected = _approvalsGrid.CurrentRow?.DataBoundItem as ApprovalGridRow;
        _reviewApproval.Enabled = selected is { Status: "Pending" };
    }

    private async Task ReviewSelectedApprovalAsync()
    {
        if (_approvalsGrid.CurrentRow?.DataBoundItem is not ApprovalGridRow row)
            return;

        try
        {
            string message;
            if (row.IsSaleChange)
            {
                var detail = await _ownerApi.GetSaleChangeAsync(row.Id);
                var request = detail.Request;
                message =
                    $"Request {request.Number} · {request.RequestType}\n" +
                    $"Sale {request.SaleNumber} · {request.Status}\n" +
                    $"Branch: {row.Branch}\n" +
                    $"Amount: {TenantCurrencyFormatter.Format(request.RequestedAmount)}\n" +
                    $"Requested by {request.RequestedBy} on {request.RequestedAtUtc.ToLocalTime():g}\n\n" +
                    $"Reason: {request.Reason}";
                if (request.SaleLineLabel is { Length: > 0 } line)
                    message += $"\nLine: {line} × {request.Quantity}";
            }
            else
            {
                var detail = await _ownerApi.GetOperationalApprovalAsync(row.Id);
                var request = detail.Request;
                message =
                    $"Request {request.Number} · {row.Type}\n" +
                    $"Branch: {request.BranchName}\n" +
                    $"Order: {request.OrderNumber} · {request.SupplierName}\n" +
                    $"Amount: {TenantCurrencyFormatter.Format(request.TotalCost)}\n" +
                    $"Requested by {request.RequestedBy} on {request.RequestedAtUtc.ToLocalTime():g}\n\n" +
                    $"Reason: {request.Reason}\n" +
                    $"Lines: {request.Lines.Count}";
            }

            using var dialog = new ApprovalDecisionDialog(row.Reference, message);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            _reviewApproval.Enabled = false;
            if (row.IsSaleChange)
                await _ownerApi.DecideSaleChangeAsync(row.Id, dialog.Approved, dialog.Note);
            else
                await _ownerApi.DecideOperationalAsync(row.Id, dialog.Approved, dialog.Note);

            await LoadApprovalsAsync();
            await RefreshOverviewAsync();
            _approvalsStatus.Text = $"{(dialog.Approved ? "Approved" : "Rejected")} {row.Reference}.";
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(exception.Message, "Could not record the decision",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _reviewApproval.Enabled = true;
        }
    }

    // ---- Promotions ----

    private async Task LoadPromotionCatalogAsync()
    {
        try
        {
            _promotionProducts = await _ownerApi.GetPromotionCatalogAsync();
        }
        catch (HttpRequestException)
        {
            // The dialog still works for whole-catalog promotions.
        }
    }

    private async Task RefreshPromotionsAsync(Guid? selectId = null)
    {
        if (!_isOwnerManager)
            return;

        _promotionsRefresh.Enabled = false;
        _promotionsStatus.Text = "Loading promotions...";
        try
        {
            _promotions = await _ownerApi.GetPromotionsAsync(includeInactive: true);
            // The rebind auto-selects the first row; keep the person's actual place instead.
            var keepSelection = selectId ?? _selectedPromotionId;
            BindPromotionRows();
            SelectPromotionRow(keepSelection);
            UpdatePromotionButtons();
        }
        catch (HttpRequestException exception)
        {
            _promotionsStatus.Text = "Could not load promotions.";
            MessageBox.Show(exception.Message, "Promotions request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _promotionsRefresh.Enabled = true;
        }
    }

    private void BindPromotionRows()
    {
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Promotions, string.Empty).Trim();
        var rows = _promotions.Select(promotion => new PromotionGridRow(
                promotion.Id,
                promotion.Name,
                promotion.Scope == "Branch" ? "Branch" : "Company",
                promotion.BranchName ?? "—",
                promotion.ProductLabel ?? "Whole catalog",
                promotion.DiscountType == "Percent"
                    ? $"{promotion.DiscountValue:0.##}%"
                    : TenantCurrencyFormatter.Format(promotion.DiscountValue),
                promotion.Eligibility == "LoyaltyMembers" ? "Loyalty members" : "All customers",
                $"{promotion.EffectiveFromUtc:dd MMM yyyy} – {promotion.EffectiveToUtc:dd MMM yyyy}",
                promotion.Status))
            .ToList();
        var visibleRows = string.IsNullOrEmpty(query)
            ? rows
            : rows.Where(row => MatchesSearch(query,
                row.Name, row.ScopeLabel, row.BranchLabel, row.ProductLabel,
                row.DiscountLabel, row.EligibilityLabel, row.Period, row.Status)).ToList();

        _promotionsGrid.DataSource = null;
        _promotionsGrid.DataSource = visibleRows;
        SizeColumnsToContent(_promotionsGrid);
        UpdatePromotionButtons();
        _promotionsStatus.Text = _promotions.Count == 0
            ? "No promotions yet. Choose New promotion to create the first one."
            : string.IsNullOrEmpty(query)
                ? $"{_promotions.Count} promotion(s). Double-click a row to edit it."
                : $"Showing {visibleRows.Count:N0} of {_promotions.Count:N0} promotion(s) matching \"{query}\".";
    }

    /// <summary>Puts the selection back on the same promotion after the list reloads.</summary>
    private void SelectPromotionRow(Guid? promotionId)
    {
        _promotionsGrid.ClearSelection();
        _promotionsGrid.CurrentCell = null;
        if (promotionId is not Guid target)
            return;

        foreach (DataGridViewRow row in _promotionsGrid.Rows)
        {
            if (row.DataBoundItem is PromotionGridRow item && item.Id == target)
            {
                row.Selected = true;
                _promotionsGrid.CurrentCell = row.Cells[0];
                return;
            }
        }
    }

    private PromotionDto? SelectedPromotion()
    {
        if (_promotionsGrid.CurrentRow?.DataBoundItem is not PromotionGridRow item)
            return null;

        return _promotions.FirstOrDefault(promotion => promotion.Id == item.Id);
    }

    private void UpdatePromotionButtons()
    {
        var selected = SelectedPromotion();
        _selectedPromotionId = selected?.Id;
        _editPromotion.Enabled = selected is not null;
        _togglePromotion.Enabled = selected is not null;
        _togglePromotion.Text = selected is { IsActive: false } ? "Activate" : "Deactivate";
    }

    private async Task OpenNewPromotionAsync()
    {
        _selectedPromotionId = null;
        SelectPromotionRow(null);
        UpdatePromotionButtons();
        await ShowPromotionDialogAsync(null);
    }

    private async Task EditSelectedPromotionAsync()
    {
        if (SelectedPromotion() is not { } selected)
            return;

        await ShowPromotionDialogAsync(selected);
    }

    /// <summary>
    /// Create and edit share one card: the page only lists promotions, and every field lives in
    /// the dialog, so nothing is left scattered under the table.
    /// </summary>
    private async Task ShowPromotionDialogAsync(PromotionDto? existing)
    {
        if (_promotionProducts.Count == 0)
            await LoadPromotionCatalogAsync();

        using var dialog = new PromotionDialog(
            existing,
            _canManageBranches,
            _ownerBranches,
            _promotionProducts,
            request => SavePromotionAsync(existing?.Id, request));
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var savedId = _savedPromotionId ?? existing?.Id;
        _savedPromotionId = null;
        _promotionsStatus.Text = existing is null ? "Promotion created." : "Promotion updated.";
        await RefreshPromotionsAsync(savedId);
    }

    /// <summary>Returns the API's message so the dialog can show it without losing the input.</summary>
    private async Task<string?> SavePromotionAsync(Guid? existingId, SavePromotionDto request)
    {
        try
        {
            var saved = existingId is Guid id
                ? await _ownerApi.UpdatePromotionAsync(id, request)
                : await _ownerApi.CreatePromotionAsync(request);
            _savedPromotionId = saved.Id;
            return null;
        }
        catch (HttpRequestException exception)
        {
            return exception.Message;
        }
    }

    private async Task TogglePromotionAsync()
    {
        if (SelectedPromotion() is not { } current)
            return;

        _togglePromotion.Enabled = false;
        try
        {
            await _ownerApi.SetPromotionStatusAsync(current.Id, !current.IsActive);
            await RefreshPromotionsAsync(current.Id);
            _promotionsStatus.Text = current.IsActive ? "Promotion deactivated." : "Promotion activated.";
        }
        catch (HttpRequestException exception)
        {
            _promotionsStatus.Text = exception.Message;
        }
        finally
        {
            _togglePromotion.Enabled = true;
        }
    }

    // ---- Company performance ----

    private async Task LoadCompanyPerformanceAsync()
    {
        if (!_isOwnerManager)
            return;

        var from = DateTime.SpecifyKind(_companyFrom.Value.Date, DateTimeKind.Local);
        var toExclusive = DateTime.SpecifyKind(_companyTo.Value.Date.AddDays(1), DateTimeKind.Local);
        if (from >= toExclusive)
        {
            _companyPerformanceStatus.Text = "The start date must not be after the end date.";
            return;
        }

        _loadCompanyPerformance.Enabled = false;
        _companyPerformanceStatus.ForeColor = Palette.TextSecondary.Color;
        _companyPerformanceStatus.Text = "Loading company report...";
        try
        {
            var branchId = _canManageBranches
                ? (_companyBranch.SelectedItem as OwnerBranchOption)?.Id
                : null;
            var report = await _ownerApi.GetPerformanceAsync(
                new DateTimeOffset(from), new DateTimeOffset(toExclusive), branchId);
            _companyReport = report;

            _companyGross.Value = TenantCurrencyFormatter.Format(report.GrossSales);
            _companyNet.Value = TenantCurrencyFormatter.Format(report.NetSales);
            _companyRefunds.Value = TenantCurrencyFormatter.Format(report.RefundAmount);
            _companyVoids.Value = report.VoidCount.ToString();
            _companyVoids.Detail = report.VoidCount == 0
                ? "no voided sales"
                : $"{TenantCurrencyFormatter.Format(report.VoidValue)} voided";

            // The first report opens on gross sales; a metric already chosen stays chosen so the
            // table never jumps to a different definition after a reload.
            SelectCompanyMetric(_selectedCompanyMetric ?? CompanyPerformanceMetric.GrossSales);

            _companyPerformanceStatus.Text = _canManageBranches
                ? $"{report.Branches.Count} branch(es) · {report.SaleCount} valid sale(s) · " +
                  $"net {TenantCurrencyFormatter.Format(report.NetSales)} · voided sales excluded."
                : $"{report.SaleCount} valid sale(s) · " +
                  $"net {TenantCurrencyFormatter.Format(report.NetSales)} · voided sales excluded.";
        }
        catch (HttpRequestException exception)
        {
            _companyReport = null;
            _selectedCompanyMetric = null;
            _companyMetricSyncing = true;
            try
            {
                foreach (var tile in _companyTiles.Values)
                    tile.Selected = false;
            }
            finally
            {
                _companyMetricSyncing = false;
            }

            _companyPerformanceStatus.Text = "Could not load the report.";
            BindCompanyBranches();
            MessageBox.Show(exception.Message, "Performance request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loadCompanyPerformance.Enabled = true;
        }
    }

    private enum CompanyPerformanceMetric
    {
        GrossSales,
        NetSales,
        Refunds,
        Voids
    }

    private sealed record CompanyBranchMetricRow(
        Guid BranchId,
        string Branch,
        string BranchCode,
        int SaleCount,
        decimal GrossSales,
        decimal Discounts,
        int RefundCount,
        decimal RefundAmount,
        decimal NetSales,
        int VoidCount,
        decimal VoidValue,
        int UnitsSold);

    private sealed record CompanyRecordRow(
        string Record,
        string Reference,
        string Status,
        DateTime? Date,
        string Amount,
        int? Quantity,
        string Detail);

    private sealed record CompanyMetricDetailRow(
        DateTime? Date,
        string Reference,
        string Label,
        string Status,
        string Amount,
        string SecondaryAmount,
        string Quantity,
        string Detail);

    /// <summary>Drops a loaded report (and its selection) so nothing stale stays on screen.</summary>
    private void ClearCompanyReport(string message)
    {
        if (_companyReport is null)
            return;

        _companyReport = null;
        _selectedCompanyMetric = null;
        _companyMetricSyncing = true;
        try
        {
            foreach (var tile in _companyTiles.Values)
                tile.Selected = false;
        }
        finally
        {
            _companyMetricSyncing = false;
        }

        _companyGross.Value = "-";
        _companyNet.Value = "-";
        _companyRefunds.Value = "-";
        _companyVoids.Value = "-";
        _companyVoids.Detail = null;
        _companyPerformanceStatus.Text = message;
        BindCompanyBranches();
    }

    /// <summary>Highlights one KPI card and rebinds the metric table.</summary>
    private void SelectCompanyMetric(CompanyPerformanceMetric metric)
    {
        _companyMetricSyncing = true;
        try
        {
            foreach (var pair in _companyTiles)
                pair.Value.Selected = pair.Key == metric;
        }
        finally
        {
            _companyMetricSyncing = false;
        }

        _selectedCompanyMetric = metric;
        BindCompanyBranches();
    }

    /// <summary>
    /// Tenant C gets a branch comparison; Tenant B gets the detail rows behind the selected KPI.
    /// Before a report is loaded, or without a KPI, the table is emptied to avoid stale rows.
    /// </summary>
    private void BindCompanyBranches()
    {
        _companyBranchGrid.DataSource = null;
        _companyBranchGrid.Columns.Clear();

        if (_companyReport is not { } report)
        {
            _companyComparisonHeading.Text = _canManageBranches ? "BRANCH COMPARISON" : "METRIC DETAILS";
            _companyComparisonEmpty.Text = _canManageBranches
                ? "Load a report, then choose a KPI card to compare branches. " +
                  "Select a branch row to view its source records."
                : "Load a report, then choose a KPI card to view its details.";
            _companyComparisonEmpty.Visible = true;
            _companyBranchGrid.Visible = false;
            UpdateCompanyRecordAction();
            return;
        }

        if (_selectedCompanyMetric is not { } metric)
        {
            _companyComparisonHeading.Text = _canManageBranches ? "BRANCH COMPARISON" : "METRIC DETAILS";
            _companyComparisonEmpty.Text = _canManageBranches
                ? "Select a KPI card above to compare branches on that metric."
                : "Select a KPI card above to view its details.";
            _companyComparisonEmpty.Visible = true;
            _companyBranchGrid.Visible = false;
            UpdateCompanyRecordAction();
            return;
        }

        if (!_canManageBranches)
        {
            BindCompanyMetricDetails(report, metric);
            return;
        }

        ConfigureCompanyColumns(metric);
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Performance, string.Empty).Trim();
        var rows = report.Branches.Select(ToCompanyBranchRow).ToList();
        var visibleRows = string.IsNullOrEmpty(query)
            ? rows
            : rows.Where(row => MatchesSearch(query,
                row.Branch, row.BranchCode, row.SaleCount, row.GrossSales, row.Discounts,
                row.RefundCount, row.RefundAmount, row.NetSales, row.VoidCount,
                row.VoidValue, row.UnitsSold)).ToList();

        _companyComparisonHeading.Text =
            $"BRANCH COMPARISON · {CompanyMetricLabel(metric).ToUpperInvariant()}";
        _companyBranchGrid.DataSource = new BindingList<CompanyBranchMetricRow>(visibleRows);
        SizeColumnsToContent(_companyBranchGrid);
        _companyComparisonEmpty.Text = visibleRows.Count == 0
            ? rows.Count == 0
                ? "No branches match this report."
                : $"No branches match \"{query}\"."
            : string.Empty;
        _companyComparisonEmpty.Visible = visibleRows.Count == 0;
        _companyBranchGrid.Visible = visibleRows.Count > 0;
        UpdateCompanyRecordAction();
    }

    private void BindCompanyMetricDetails(
        CompanyPerformanceDto report,
        CompanyPerformanceMetric metric)
    {
        ConfigureCompanyMetricDetailColumns(metric);
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Performance, string.Empty).Trim();
        var metricKey = CompanyMetricKey(metric);
        var rows = report.Details
            .Where(row => string.Equals(row.Metric, metricKey, StringComparison.Ordinal))
            .Select(row =>
            {
                var detail = row.Detail;
                if (report.Branches.Count == 1)
                {
                    var branchPrefix = $"{report.Branches[0].BranchName} · ";
                    if (detail.StartsWith(branchPrefix, StringComparison.OrdinalIgnoreCase))
                        detail = detail[branchPrefix.Length..];
                }

                return new CompanyMetricDetailRow(
                    row.OccurredAtUtc,
                    row.Reference,
                    row.Label,
                    row.Status,
                    row.Amount is decimal amount ? TenantCurrencyFormatter.Format(amount) : string.Empty,
                    row.SecondaryAmount is decimal secondaryAmount
                        ? TenantCurrencyFormatter.Format(secondaryAmount)
                        : string.Empty,
                    row.Quantity is decimal quantity ? quantity.ToString("N0") : string.Empty,
                    detail);
            })
            .ToList();
        var visibleRows = string.IsNullOrEmpty(query)
            ? rows
            : rows.Where(row => MatchesSearch(query,
                row.Date, row.Reference, row.Label, row.Status, row.Amount,
                row.SecondaryAmount, row.Quantity, row.Detail)).ToList();

        _companyComparisonHeading.Text = $"{CompanyMetricLabel(metric).ToUpperInvariant()} · DETAILS";
        _companyBranchGrid.DataSource = new BindingList<CompanyMetricDetailRow>(visibleRows);
        SizeColumnsToContent(_companyBranchGrid);
        _companyComparisonEmpty.Text = visibleRows.Count == 0
            ? rows.Count == 0
                ? $"No {CompanyMetricLabel(metric).ToLowerInvariant()} records for this date range."
                : $"No {CompanyMetricLabel(metric).ToLowerInvariant()} records match \"{query}\"."
            : string.Empty;
        _companyComparisonEmpty.Visible = visibleRows.Count == 0;
        _companyBranchGrid.Visible = visibleRows.Count > 0;
        UpdateCompanyRecordAction();
    }

    private void ConfigureCompanyMetricDetailColumns(CompanyPerformanceMetric metric)
    {
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        var grid = _companyBranchGrid;
        grid.DataSource = null;
        grid.Columns.Clear();

        AddGridColumn(grid, nameof(CompanyMetricDetailRow.Date), "Date", fill, 120, 100, format: "d MMM yyyy");
        switch (metric)
        {
            case CompanyPerformanceMetric.GrossSales:
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Quantity), "Valid sales", fill, 110, 90);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Amount), "Gross sales", fill, 150, 120);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Detail), "Details", fill, 300, 180, wrap: true);
                break;

            case CompanyPerformanceMetric.NetSales:
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Amount), "Net sales", fill, 150, 120);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.SecondaryAmount), "Gross sales", fill, 150, 120);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Detail), "Details", fill, 300, 180, wrap: true);
                break;

            case CompanyPerformanceMetric.Refunds:
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Reference), "Return", fill, 150, 120);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Status), "Status", fill, 100, 80);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Amount), "Refund", fill, 140, 110);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Quantity), "Units", fill, 80, 60);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Detail), "Reason", fill, 260, 160, wrap: true);
                break;

            default:
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Reference), "Sale", fill, 150, 120);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Status), "Status", fill, 100, 80);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Amount), "Voided value", fill, 150, 120);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.SecondaryAmount), "Original value", fill, 150, 120);
                AddGridColumn(grid, nameof(CompanyMetricDetailRow.Detail), "Reason", fill, 260, 160, wrap: true);
                break;
        }
    }

    /// <summary>The one table that changes with the selected card, so each KPI owns its columns.</summary>
    private void ConfigureCompanyColumns(CompanyPerformanceMetric metric)
    {
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        var grid = _companyBranchGrid;
        grid.DataSource = null;
        grid.Columns.Clear();

        AddGridColumn(grid, nameof(CompanyBranchMetricRow.Branch), "Branch", fill, 200, 140, wrap: true);
        switch (metric)
        {
            case CompanyPerformanceMetric.GrossSales:
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.SaleCount), "Sales", fill, 70, 60);
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.GrossSales), "Gross sales", fill, 120, 100, format: "N2");
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.Discounts), "Discounts", fill, 110, 90, format: "N2");
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.UnitsSold), "Units sold", fill, 90, 80);
                break;

            case CompanyPerformanceMetric.NetSales:
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.SaleCount), "Sales", fill, 70, 60);
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.NetSales), "Net sales", fill, 120, 100, format: "N2");
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.GrossSales), "Gross sales", fill, 110, 90, format: "N2");
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.Discounts), "Discounts", fill, 100, 90, format: "N2");
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.RefundAmount), "Refunds", fill, 100, 90, format: "N2");
                break;

            case CompanyPerformanceMetric.Refunds:
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.RefundCount), "Refund count", fill, 100, 90);
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.RefundAmount), "Refunds", fill, 120, 100, format: "N2");
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.SaleCount), "Sales", fill, 70, 60);
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.NetSales), "Net sales", fill, 120, 100, format: "N2");
                break;

            default:
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.VoidCount), "Void count", fill, 100, 90);
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.VoidValue), "Voided value", fill, 120, 100, format: "N2");
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.SaleCount), "Sales", fill, 70, 60);
                AddGridColumn(grid, nameof(CompanyBranchMetricRow.UnitsSold), "Units sold", fill, 90, 80);
                break;
        }
    }

    private static string CompanyMetricLabel(CompanyPerformanceMetric metric) => metric switch
    {
        CompanyPerformanceMetric.GrossSales => "Gross sales",
        CompanyPerformanceMetric.NetSales => "Net sales",
        CompanyPerformanceMetric.Refunds => "Refunds",
        _ => "Voids"
    };

    /// <summary>
    /// The metric keys the branch-performance endpoint tags its detail rows with. They are part of
    /// that endpoint's contract, so the owner page filters on the same values.
    /// </summary>
    private static string CompanyMetricKey(CompanyPerformanceMetric metric) => metric switch
    {
        CompanyPerformanceMetric.GrossSales => "sales",
        CompanyPerformanceMetric.NetSales => "netSales",
        CompanyPerformanceMetric.Refunds => "refunds",
        _ => "voids"
    };

    private static CompanyBranchMetricRow ToCompanyBranchRow(CompanyPerformanceBranchDto branch) =>
        new(
            branch.BranchId,
            branch.BranchName,
            branch.BranchCode,
            branch.SaleCount,
            branch.GrossSales,
            branch.Discounts,
            branch.RefundCount,
            branch.RefundAmount,
            branch.NetSales,
            branch.VoidCount,
            branch.VoidValue,
            branch.UnitsSold);

    private CompanyBranchMetricRow? SelectedCompanyBranch() =>
        _companyBranchGrid.CurrentRow?.DataBoundItem as CompanyBranchMetricRow;

    /// <summary>The records action stays available when the report is down to a single branch.</summary>
    private void UpdateCompanyRecordAction()
    {
        var available = _canManageBranches && _companyReport is { } report &&
            (SelectedCompanyBranch() is not null || report.Branches.Count == 1);
        _companyViewRecords.Enabled = available;
    }

    /// <summary>
    /// Drill-down for the branch comparison: the same records that back the KPIs, narrowed to the
    /// selected branch (and the selected metric). It replaces the old always-visible table.
    /// </summary>
    private void OpenCompanyRecords()
    {
        if (!_canManageBranches || _companyReport is not { } report)
            return;

        var branch = SelectedCompanyBranch() ??
            (report.Branches.Count == 1 ? ToCompanyBranchRow(report.Branches[0]) : null);
        if (branch is null)
        {
            MessageBox.Show(this, "Select a branch row first to view its records.",
                "Branch records");
            return;
        }

        var metric = _selectedCompanyMetric;
        var metricKey = metric is { } selected ? CompanyMetricKey(selected) : null;
        var rows = report.Details
            .Where(row => row.BranchId == branch.BranchId)
            .Where(row => metricKey is null || string.Equals(row.Metric, metricKey, StringComparison.Ordinal))
            .Select(row => new CompanyRecordRow(
                CompanyRecordLabel(row.Metric),
                row.Reference,
                row.Status,
                row.OccurredAtUtc,
                row.Amount is decimal amount ? TenantCurrencyFormatter.Format(amount) : string.Empty,
                row.Quantity is decimal quantity ? (int?)quantity : null,
                row.Detail))
            .ToList();

        var grid = new DataGridView();
        StyleGrid(grid);
        AddGridColumn(grid, nameof(CompanyRecordRow.Record), "Record", DataGridViewAutoSizeColumnMode.Fill, 110, 90);
        AddGridColumn(grid, nameof(CompanyRecordRow.Reference), "Reference", DataGridViewAutoSizeColumnMode.Fill, 120, 90);
        AddGridColumn(grid, nameof(CompanyRecordRow.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 90, 80);
        AddGridColumn(grid, nameof(CompanyRecordRow.Date), "Date", DataGridViewAutoSizeColumnMode.Fill, 110, 90, format: "d MMM yyyy");
        AddGridColumn(grid, nameof(CompanyRecordRow.Amount), "Amount", DataGridViewAutoSizeColumnMode.Fill, 110, 100);
        AddGridColumn(grid, nameof(CompanyRecordRow.Quantity), "Qty", DataGridViewAutoSizeColumnMode.Fill, 60, 60);
        AddGridColumn(grid, nameof(CompanyRecordRow.Detail), "Detail", DataGridViewAutoSizeColumnMode.Fill, 240, 150, wrap: true);
        grid.DataSource = new BindingList<CompanyRecordRow>(rows);
        SizeColumnsToContent(grid);
        grid.DataBindingComplete += (_, _) => ClearGridSelection(grid);

        var metricLabel = metric is { } value ? CompanyMetricLabel(value) : "All metrics";
        var subtitle =
            $"{branch.Branch} · {metricLabel} · " +
            $"{report.FromUtc:d MMM yyyy} to {report.ToUtcExclusive.AddDays(-1):d MMM yyyy} · " +
            $"{rows.Count:N0} record(s)";

        using var dialog = new CompanyRecordsDialog(subtitle, grid);
        dialog.ShowDialog(this);
    }

    private static string CompanyRecordLabel(string metric) => metric switch
    {
        "sales" => "Sales",
        "netSales" => "Net sales",
        "refunds" => "Refunds",
        "voids" => "Voids",
        "units" => "Units",
        _ => metric
    };

    // ---- CRM insights and retention ----

    private void SetInsightsMode(InsightsMode mode)
    {
        _insightsMode = mode;
        var showInsights = mode == InsightsMode.Insights;
        foreach (var control in _insightsContentControls)
            control.Visible = showInsights;

        // Keep the reporting controls outside of the scroll host. Charts have their own long
        // scrolling canvas; the Insights controls stay in the page's normal layout flow.
        _insightsScroll.Visible = !showInsights;
        _chartsCanvas.Visible = !showInsights;
        _insightsScroll.AutoScroll = !showInsights;
        if (!showInsights)
        {
            _insightsScroll.AutoScrollPosition = Point.Empty;
            _insightsScroll.AutoScrollMinSize = new Size(_chartsCanvas.Width, _chartsCanvas.Height);
            _insightsScroll.HorizontalScroll.Enabled = false;
            _insightsScroll.HorizontalScroll.Visible = false;
        }
        else
        {
            _insightsScroll.AutoScrollPosition = Point.Empty;
            _insightsScroll.AutoScrollMinSize = Size.Empty;
        }

        ApplyInsightsSearch();
    }

    private async Task LoadInsightsAsync()
    {
        if (!_isOwnerManager)
            return;

        var from = DateTime.SpecifyKind(_insightsFrom.Value.Date, DateTimeKind.Local);
        var toExclusive = DateTime.SpecifyKind(_insightsTo.Value.Date.AddDays(1), DateTimeKind.Local);
        if (from >= toExclusive)
        {
            _insightsLoadState = InsightsLoadState.NotLoaded;
            SetInsightsStatus("The start date must not be after the end date.");
            return;
        }

        _insightsLoadState = InsightsLoadState.Loading;
        RefreshInsightsStatus();
        _loadInsights.Enabled = false;
        try
        {
            var branchId = SelectedInsightsBranchId();
            _insights = await _ownerApi.GetCrmInsightsAsync(
                new DateTimeOffset(from), new DateTimeOffset(toExclusive), branchId);
            _insightsLoadState = InsightsLoadState.Loaded;

            foreach (var kpi in _insights.Kpis)
            {
                if (_insightTiles.TryGetValue(kpi.Key, out var tile))
                {
                    tile.Value = FormatInsightKpi(kpi);
                    tile.AccessibleDescription = kpi.Description;
                }
            }

            for (var i = 0; i < _insightCharts.Count; i++)
            {
                var key = i < InsightChartOrder.Length ? InsightChartOrder[i] : string.Empty;
                _insightCharts[i].Chart = _insights.Charts.FirstOrDefault(chart => chart.Key == key);
            }

            ApplyInsightsSearch();
        }
        catch (HttpRequestException exception)
        {
            _insightsLoadState = InsightsLoadState.Failed;
            RefreshInsightsStatus();
            MessageBox.Show(exception.Message, "Insights request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loadInsights.Enabled = true;
        }
    }

    private void SetInsightsStatus(string message)
    {
        _insightsStatus.Text = message;
        _chartsStatus.Text = message;
        _chartsScope.Text = _insights is null
            ? "Load insights, then click any chart to see its records."
            : $"{InsightFiltersSummary()} · click a chart to see its records.";
    }

    private static string FormatInsightKpi(CrmKpiDto kpi)
    {
        if (kpi.Key is CrmInsightKeys.Sales or CrmInsightKeys.AverageSpend)
        {
            if (decimal.TryParse(kpi.Value, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var amount) ||
                decimal.TryParse(kpi.Value, System.Globalization.NumberStyles.Number,
                    TenantCurrencyFormatter.Culture, out amount))
                return TenantCurrencyFormatter.Format(amount);
        }

        return kpi.Value;
    }

    private void RefreshInsightsStatus()
    {
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Insights, string.Empty).Trim();
        var message = _insightsLoadState switch
        {
            InsightsLoadState.Loading => "Loading insights...",
            InsightsLoadState.Failed =>
                "Insights could not be loaded. Check the connection and load again.",
            InsightsLoadState.Loaded when _insights is not null =>
                $"8 KPI cards · 6 chart topics · {InsightFiltersSummary()} · " +
                "select a card or chart to inspect its records.",
            _ => "Load insights to see eight KPI cards and six chart topics."
        };

        if (_insightsLoadState == InsightsLoadState.Loaded && InsightsFiltersChanged())
            message += " Filters changed · load insights to apply them.";

        if (!string.IsNullOrEmpty(query) && _insightsLoadState != InsightsLoadState.Loading)
        {
            var visibleKpis = _insightTileOrder.Count(entry => MatchesInsightKpi(query, entry.Key, entry.Tile));
            var visibleCharts = Enumerable.Range(0, _insightCharts.Count)
                .Count(index => MatchesInsightChart(query, _insightCharts[index], index));
            message = visibleKpis + visibleCharts == 0 && _insightsLoadState == InsightsLoadState.Loaded
                ? $"No insights or charts match \"{query}\"."
                : visibleKpis + visibleCharts == 0
                    ? $"Search \"{query}\" will filter insights after they load. " + message
                    : $"Search: {visibleKpis} KPI card(s) and {visibleCharts} chart(s) match \"{query}\". " + message;
        }

        SetInsightsStatus(message);
    }

    private bool InsightsFiltersChanged()
    {
        if (_insights is null)
            return false;

        var from = DateTime.SpecifyKind(_insightsFrom.Value.Date, DateTimeKind.Local)
            .ToUniversalTime();
        var to = DateTime.SpecifyKind(_insightsTo.Value.Date.AddDays(1), DateTimeKind.Local)
            .ToUniversalTime();
        var branchId = SelectedInsightsBranchId();
        return ToUtc(_insights.FromUtc) != from ||
            ToUtc(_insights.ToUtcExclusive) != to ||
            _insights.BranchId != branchId;
    }

    private Guid? SelectedInsightsBranchId() => _canManageBranches
        ? (_insightsBranch.SelectedItem as OwnerBranchOption)?.Id
        : null;

    private static DateTime ToUtc(DateTime value) => value.Kind == DateTimeKind.Local
        ? value.ToUniversalTime()
        : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>
    /// Highlights the card or graph the user picked, the same way the Business Performance cards
    /// show their selected KPI.
    /// </summary>
    private void SelectInsightCard(string metric)
    {
        _selectedInsightMetric = metric;
        foreach (var entry in _insightTileOrder)
            entry.Tile.Selected = entry.Key == metric;
        foreach (var chart in _insightCharts)
            chart.Selected = chart.Chart?.Key == metric;
    }

    private string InsightFiltersSummary()
    {
        if (_insights is null)
        {
            var dateRange =
                $"selected {_insightsFrom.Value:d MMM yyyy} to {_insightsTo.Value:d MMM yyyy}";
            if (!_canManageBranches)
                return dateRange;

            var selectedBranch = (_insightsBranch.SelectedItem as OwnerBranchOption)?.Name
                ?? "All branches";
            return $"{dateRange} · {selectedBranch}";
        }

        // A modal always describes the report that is actually loaded, even if the user has
        // since changed the selector on the page.
        var loadedDateRange = $"{_insights.FromUtc:d MMM yyyy} to " +
            $"{_insights.ToUtcExclusive.AddDays(-1):d MMM yyyy}";
        return _canManageBranches
            ? $"{loadedDateRange} · {LoadedBranchName(_insights.BranchId)}"
            : loadedDateRange;
    }

    private string LoadedBranchName(Guid? branchId) => branchId is null
        ? "All branches"
        : _ownerBranches.FirstOrDefault(branch => branch.Id == branchId)?.Name
            ?? branchId.Value.ToString("N")[..8].ToUpperInvariant();

    private static string InsightMetricTitle(string metric) => metric switch
    {
        "new-customers" => "New customers",
        "active-customers" => "Active customers",
        "sales" => "Net customer sales",
        "average-spend" => "Average spend",
        "repeat-customers" => "Repeat customers",
        "points-earned" => "Points earned",
        "points-redeemed" => "Points redeemed",
        "open-interactions" => "Open interactions",
        "first-time" => "First-time versus repeat customers",
        "purchase-frequency" => "Purchase frequency",
        "purchase-recency" => "Days since last purchase",
        "customer-groups" => "Sales by customer group",
        "loyalty-points" => "Loyalty points earned and redeemed",
        "interactions" => "Customer inquiries, complaints and feedback",
        _ => metric
    };

    /// <summary>
    /// The records behind one KPI card or graph. They come from the report that is loaded on the
    /// page, so the modal can never show a different period or branch than the figure it explains.
    /// </summary>
    private void ShowInsightRecords(string metric)
    {
        var chart = _insights?.Charts.FirstOrDefault(item => item.Key == metric);
        var title = chart?.Title ?? InsightMetricTitle(metric);
        var subtitle = $"{InsightFiltersSummary()} · source records";
        var grid = new DataGridView();
        List<CrmInsightDetailDto>? sourceRows = null;
        string? retentionReason = null;
        StyleGrid(grid);

        string? notice = _insightsLoadState switch
        {
            InsightsLoadState.Loading => "Records are loading for the selected dates and branch...",
            InsightsLoadState.Failed => "Could not load insights. Check the connection and try again.",
            InsightsLoadState.NotLoaded => "Load insights to see the records behind this figure.",
            _ => null
        };

        if (notice is null && _insights is null)
            notice = "Load insights to see the records behind this figure.";

        if (notice is null && _insights is not null)
        {
            sourceRows = _insights.Details
                .Where(row => string.Equals(row.Metric, metric, StringComparison.Ordinal))
                .ToList();
            var rows = sourceRows
                .Select(row => new InsightRecordRow(
                    row.Reference,
                    row.Label,
                    row.Status,
                    ToLocalDisplay(row.OccurredAtUtc),
                    row.Amount is decimal amount ? TenantCurrencyFormatter.Format(amount) : string.Empty,
                    row.Quantity,
                    row.Detail))
                .ToList();
            retentionReason = BuildRetentionInsightReason(metric, title, sourceRows);

            AddGridColumn(grid, nameof(InsightRecordRow.Reference), "Reference", DataGridViewAutoSizeColumnMode.Fill, 100, 80);
            AddGridColumn(grid, nameof(InsightRecordRow.Customer), "Customer / record", DataGridViewAutoSizeColumnMode.Fill, 170, 120, wrap: true);
            AddGridColumn(grid, nameof(InsightRecordRow.Status), "Status / group", DataGridViewAutoSizeColumnMode.Fill, 110, 90);
            AddGridColumn(grid, nameof(InsightRecordRow.Date), "Date", DataGridViewAutoSizeColumnMode.Fill, 100, 90, format: "d MMM yyyy");
            AddGridColumn(grid, nameof(InsightRecordRow.Amount), "Amount", DataGridViewAutoSizeColumnMode.Fill, 100, 90);
            AddGridColumn(grid, nameof(InsightRecordRow.Quantity), "Qty / points", DataGridViewAutoSizeColumnMode.Fill, 80, 70);
            AddGridColumn(grid, nameof(InsightRecordRow.Detail), "Detail", DataGridViewAutoSizeColumnMode.Fill, 260, 160, wrap: true);
            grid.DataSource = new BindingList<InsightRecordRow>(rows);
            SizeColumnsToContent(grid);
            grid.DataBindingComplete += (_, _) => ClearGridSelection(grid);

            subtitle = $"{InsightFiltersSummary()} · {rows.Count:N0} record(s)";
            if (rows.Count == 0)
            {
                notice = "No records match these filters. Widen the dates or clear the branch filter, " +
                    "then reload insights.";
            }
        }

        var insightBranchId = _insights?.BranchId;
        Func<IWin32Window, Task>? createRetentionAction = _isOwnerManager
            ? owner => CreateRetentionActionAsync(
                owner,
                retentionReason ?? $"CRM insight: {title} · {InsightFiltersSummary()}.",
                insightBranchId)
            : null;
        using var dialog = new InsightRecordsDialog(
            title,
            subtitle,
            grid,
            notice,
            createRetentionAction,
            sourceRows is { Count: > 0 });
        dialog.ShowDialog(this);
    }

    private string BuildRetentionInsightReason(
        string metric,
        string title,
        IReadOnlyList<CrmInsightDetailDto> rows)
    {
        var parts = new List<string> { $"CRM insight: {title}." };
        var description = _insights?.Charts
            .FirstOrDefault(chart => string.Equals(chart.Key, metric, StringComparison.Ordinal))
            ?.Subtitle
            ?? _insights?.Kpis
                .FirstOrDefault(kpi => string.Equals(kpi.Key, metric, StringComparison.Ordinal))
                ?.Description;
        if (!string.IsNullOrWhiteSpace(description))
            parts.Add(description.Trim().TrimEnd('.') + ".");

        parts.Add($"{rows.Count:N0} source record(s) for {InsightFiltersSummary()}.");

        var amountRows = rows.Where(row => row.Amount.HasValue).ToList();
        if (amountRows.Count > 0)
        {
            var amountTotal = amountRows.Sum(row => row.Amount ?? 0m);
            parts.Add($"Recorded amounts total {TenantCurrencyFormatter.Format(amountTotal)}.");
        }

        var quantityRows = rows.Where(row => row.Quantity.HasValue).ToList();
        if (quantityRows.Count > 0)
        {
            var quantityTotal = quantityRows.Sum(row => row.Quantity ?? 0);
            parts.Add($"Recorded quantity/points total {quantityTotal:N0}.");
        }

        parts.Add("Review the source records and choose the follow-up strategy.");
        return string.Join(" ", parts);
    }

    private static DateTime? ToLocalDisplay(DateTime? value) => value is { } utc
        ? (utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToLocalTime()
        : null;

    private async Task RefreshRetentionAsync()
    {
        if (!_isOwnerManager)
            return;

        _retentionRefresh.Enabled = false;
        _retentionStatus.Text = "Loading retention actions...";
        try
        {
            _retentionActions = await _ownerApi.GetRetentionActionsAsync();
            BindRetentionRows();
        }
        catch (HttpRequestException exception)
        {
            _retentionStatus.Text = "Could not load retention actions.";
            MessageBox.Show(exception.Message, "Retention request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _retentionRefresh.Enabled = true;
        }
    }

    private async Task LoadInventoryReportBranchesAsync()
    {
        if (!_isOwnerManager)
            return;

        try
        {
            var selectedId = (_inventoryBranch.SelectedItem as OwnerBranchOption)?.Id;
            var branches = await _inventoryReportsApi.GetBranchesAsync();
            _inventoryBranch.BeginUpdate();
            try
            {
                _inventoryBranch.Items.Clear();
                _inventoryBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
                foreach (var branch in branches.OrderBy(item => item.Name))
                    _inventoryBranch.Items.Add(new OwnerBranchOption(branch.Id, branch.Name));
                SelectOwnerBranch(_inventoryBranch, selectedId);
            }
            finally
            {
                _inventoryBranch.EndUpdate();
            }
        }
        catch (HttpRequestException exception)
        {
            _inventoryReportStatus.Text = "Could not load inventory report branches.";
            MessageBox.Show(exception.Message, "Inventory report request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RefreshInventoryReportAsync()
    {
        if (!_isOwnerManager)
            return;

        _loadInventoryReport.Enabled = false;
        _inventoryReportStatus.Text = "Loading inventory report...";
        try
        {
            var from = new DateTimeOffset(_inventoryFrom.Value.Date);
            var to = new DateTimeOffset(_inventoryTo.Value.Date.AddDays(1));
            var branchId = _canManageBranches
                ? (_inventoryBranch.SelectedItem as OwnerBranchOption)?.Id
                : null;
            _inventoryReport = await _inventoryReportsApi.GetReportAsync(from, to, branchId);
            BindInventoryReportRows();

            var scope = _inventoryReport.Branches.Count == 1
                ? _inventoryReport.Branches[0].Name
                : $"{_inventoryReport.Branches.Count:N0} branches";
            _inventoryReportStatus.Text =
                $"{_inventoryReport.Items.Count:N0} stock record(s) · {scope} · " +
                $"{_inventoryReport.Movements.Count:N0} movement(s) from {_inventoryFrom.Value:d MMM yyyy} " +
                $"to {_inventoryTo.Value:d MMM yyyy}.";
        }
        catch (HttpRequestException exception)
        {
            _inventoryReport = null;
            BindInventoryReportRows();
            _inventoryReportStatus.Text = "Could not load inventory report.";
            MessageBox.Show(exception.Message, "Inventory report request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (ArgumentException)
        {
            _inventoryReport = null;
            BindInventoryReportRows();
            _inventoryReportStatus.Text = "Choose a valid date range and load the report.";
        }
        finally
        {
            _loadInventoryReport.Enabled = true;
        }
    }

    private void BindInventoryReportRows()
    {
        var report = _inventoryReport;
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.InventoryReports, string.Empty).Trim();
        var itemRows = report?.Items.Select(item => new InventoryItemGridRow(
                item.BranchName,
                item.ItemType,
                item.Sku,
                item.ItemName,
                item.Variant,
                item.QuantityOnHand,
                item.QuantityReserved,
                item.ReorderLevel,
                item.UnitOfMeasure,
                InventoryReportStatus(item.QuantityOnHand, item.ReorderLevel)))
            .Where(row => string.IsNullOrEmpty(query) || MatchesSearch(query,
                row.Branch, row.Type, row.Sku, row.Item, row.Variant, row.OnHand,
                row.Reserved, row.ReorderLevel, row.Unit, row.Status))
            .ToList() ?? [];

        var movementRows = report?.Movements.Select(movement => new InventoryMovementGridRow(
                movement.OccurredAtUtc.ToLocalTime(),
                $"{movement.ItemType} · {movement.Type}",
                movement.BranchName,
                movement.DestinationBranchName ?? string.Empty,
                movement.ItemName,
                movement.QuantityChange,
                movement.UnitOfMeasure,
                movement.Reference,
                movement.Notes))
            .Where(row => string.IsNullOrEmpty(query) || MatchesSearch(query,
                row.Date, row.Type, row.Branch, row.Destination, row.Item, row.Change,
                row.Unit, row.Reference, row.Notes))
            .ToList() ?? [];

        _inventoryItemsGrid.DataSource = itemRows;
        _inventoryMovementsGrid.DataSource = movementRows;
        SizeColumnsToContent(_inventoryItemsGrid);
        SizeColumnsToContent(_inventoryMovementsGrid);

        _inventoryStockLines.Value = (report?.Items.Count ?? 0).ToString("N0");
        _inventoryLowStock.Value = (report?.Items.Count(item =>
            item.QuantityOnHand > 0 && item.ReorderLevel > 0 &&
            item.QuantityOnHand <= item.ReorderLevel) ?? 0).ToString("N0");
        _inventoryOutOfStock.Value = (report?.Items.Count(item => item.QuantityOnHand <= 0) ?? 0).ToString("N0");
        _inventoryMovementCount.Value = (report?.Movements.Count ?? 0).ToString("N0");
    }

    private static string InventoryReportStatus(decimal onHand, decimal reorderLevel) =>
        onHand <= 0 ? "Out of stock"
        : reorderLevel > 0 && onHand <= reorderLevel ? "Low stock"
        : "In stock";

    private void BindRetentionRows()
    {
        var query = _workspaceSearches.GetValueOrDefault(WorkspaceView.Retention, string.Empty).Trim();
        var rows = _retentionActions.Select(action => new RetentionGridRow(
                action.Id,
                action.Name,
                action.TargetSegment,
                action.Scope == "Branch" ? action.BranchName ?? "Branch" : "Company",
                action.ResponsibleTeam,
                action.DueDateUtc,
                action.Status))
            .ToList();
        var visibleRows = string.IsNullOrEmpty(query)
            ? rows
            : rows.Where(row => MatchesSearch(query,
                row.Name, row.TargetSegment, row.ScopeLabel, row.ResponsibleTeam,
                row.DueDateUtc, row.Status)).ToList();

        _retentionGrid.DataSource = null;
        _retentionGrid.DataSource = visibleRows;
        SizeColumnsToContent(_retentionGrid);
        UpdateRetentionButtons();
        _retentionStatus.Text = _retentionActions.Count == 0
            ? "No retention actions yet. Use New retention action to record a follow-up plan."
            : string.IsNullOrEmpty(query)
                ? $"{_retentionActions.Count} action(s). Status changes are recorded in the audit history."
                : $"Showing {visibleRows.Count:N0} of {_retentionActions.Count:N0} action(s) matching \"{query}\".";
    }

    private RetentionActionDto? SelectedRetention()
    {
        if (_retentionGrid.CurrentRow?.DataBoundItem is not RetentionGridRow item)
            return null;
        return _retentionActions.FirstOrDefault(action => action.Id == item.Id);
    }

    private void UpdateRetentionButtons()
    {
        var selected = SelectedRetention();
        var open = selected is not null &&
            selected.Status is "Planned" or "InProgress";
        _editRetentionAction.Enabled = open;
        _changeRetentionStatus.Enabled = open;
    }

    private Task CreateRetentionActionAsync()
    {
        var chart = _insights?.Charts.FirstOrDefault(item => item.Key == _selectedInsightMetric);
        var suggestedInsight = chart is null
            ? "Manual follow-up recorded by the retention team"
            : $"{chart.Title}: {chart.Subtitle}";
        return CreateRetentionActionAsync(this, suggestedInsight, null);
    }

    private async Task CreateRetentionActionAsync(
        IWin32Window dialogOwner,
        string suggestedInsight,
        Guid? defaultBranchId)
    {
        if (_retentionCustomers.Count == 0)
        {
            try
            {
                _retentionCustomers = await _ownerApi.GetRetentionCustomersAsync();
            }
            catch (HttpRequestException exception)
            {
                MessageBox.Show(exception.Message, "Customer request failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }

        using var dialog = new RetentionActionDialog(
            null,
            suggestedInsight,
            _retentionCustomers,
            _ownerBranches,
            _canManageBranches,
            _isOwnerManager,
            defaultBranchId);
        if (dialog.ShowDialog(dialogOwner) != DialogResult.OK)
            return;

        try
        {
            await _ownerApi.CreateRetentionActionAsync(dialog.Request);
            await RefreshRetentionAsync();
            _retentionStatus.Text = "Retention action saved as Planned.";
            if (dialogOwner is InsightRecordsDialog insightRecordsDialog)
                insightRecordsDialog.RetentionActionSaved();
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(exception.Message, "Could not save the retention action",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task EditSelectedRetentionAsync()
    {
        var selected = SelectedRetention();
        if (selected is null)
            return;

        if (_retentionCustomers.Count == 0)
        {
            try
            {
                _retentionCustomers = await _ownerApi.GetRetentionCustomersAsync();
            }
            catch (HttpRequestException exception)
            {
                MessageBox.Show(exception.Message, "Customer request failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }

        RetentionActionDetailDto detail;
        try
        {
            detail = await _ownerApi.GetRetentionActionAsync(selected.Id);
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(exception.Message, "Retention request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using var dialog = new RetentionActionDialog(
            detail.Action,
            detail.Action.SourceInsight,
            _retentionCustomers,
            _ownerBranches,
            _canManageBranches,
            _isOwnerManager);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            await _ownerApi.UpdateRetentionActionAsync(selected.Id, dialog.Request);
            await RefreshRetentionAsync();
            _retentionStatus.Text = "Retention plan updated.";
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(exception.Message, "Could not update the retention plan",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ChangeSelectedRetentionStatusAsync()
    {
        var selected = SelectedRetention();
        if (selected is null)
            return;

        using var dialog = new RetentionStatusDialog(selected.Status, _isOwnerManager);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            await _ownerApi.ChangeRetentionStatusAsync(
                selected.Id, dialog.Status, dialog.Note);
            await RefreshRetentionAsync();
            _retentionStatus.Text = $"{selected.Name} is now {dialog.Status}.";
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(exception.Message, "Could not change the status",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ---- Shared owner filter helpers ----

    private async Task LoadOwnerFiltersAsync()
    {
        try
        {
            var branches = await _branchesApi.GetAllAsync();
            _ownerBranches.Clear();
            foreach (var branch in branches.OrderBy(item => item.Name))
            {
                _ownerBranches.Add(new OwnerBranchOption(
                    branch.Id,
                    branch.IsActive ? branch.Name : $"{branch.Name} (inactive)"));
            }

            _approvalReloading = true;
            try
            {
                FillBranchFilter(_approvalBranch, includeAll: true);
                FillBranchFilter(_companyBranch, includeAll: true);
                FillBranchFilter(_insightsBranch, includeAll: true);
            }
            finally
            {
                _approvalReloading = false;
            }
        }
        catch (HttpRequestException)
        {
            // The pages stay usable; branch filters simply offer "All branches".
        }
    }

    private void FillBranchFilter(ComboBox box, bool includeAll)
    {
        var previous = (box.SelectedItem as OwnerBranchOption)?.Id;
        box.Items.Clear();
        if (includeAll)
            box.Items.Add(new OwnerBranchOption(null, "All branches"));
        foreach (var branch in _ownerBranches)
            box.Items.Add(branch);

        var index = 0;
        if (previous is Guid previousId)
        {
            for (var i = 0; i < box.Items.Count; i++)
            {
                if (box.Items[i] is OwnerBranchOption option && option.Id == previousId)
                {
                    index = i;
                    break;
                }
            }
        }

        if (box.Items.Count > 0)
            box.SelectedIndex = index;
    }

    private static void SelectOwnerBranch(ComboBox box, Guid? branchId)
    {
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is OwnerBranchOption option && option.Id == branchId)
            {
                box.SelectedIndex = i;
                return;
            }
        }
    }

    private sealed record PromotionProductOption(Guid? Id, string Label)
    {
        public override string ToString() => Label;
    }
}
