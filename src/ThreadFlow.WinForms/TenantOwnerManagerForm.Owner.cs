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
    private readonly DataGridView _companyBranchGrid = new();
    private readonly Panel _companyBranchGridCard = new();
    private readonly DataGridView _companyDetailGrid = new();
    private readonly Panel _companyDetailGridCard = new();
    private readonly Label _companyPerformanceStatus = new();

    // CRM insights and retention page.
    private readonly Panel _insightsScroll = new();
    private readonly DateField _insightsFrom = new();
    private readonly DateField _insightsTo = new();
    private readonly ComboBox _insightsBranch = new SelectBox();
    private readonly RoundedButton _loadInsights = MakePrimaryButton("Load insights");
    private readonly RoundedButton _retentionRefresh = MakeSecondaryButton("Refresh actions");
    private readonly RoundedButton _newRetentionAction = MakePrimaryButton("New retention action");
    private readonly RoundedButton _editRetentionAction = MakeSecondaryButton("Edit plan");
    private readonly RoundedButton _changeRetentionStatus = MakeSecondaryButton("Change status");
    private readonly DataGridView _insightsDetailGrid = new();
    private readonly DataGridView _retentionGrid = new();
    private readonly Label _insightsStatus = new();
    private readonly Label _retentionStatus = new();
    private CrmInsightsDto? _insights;
    private string _selectedInsightMetric = CrmInsightKeys.NewCustomers;
    private List<RetentionActionDto> _retentionActions = [];
    private List<RetentionCustomerDto> _retentionCustomers = [];
    private readonly Dictionary<string, StatTile> _insightTiles = [];
    private readonly List<InsightChart> _insightCharts = [];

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

    private static class CrmInsightKeys
    {
        public const string NewCustomers = "new-customers";
        public const string FirstTime = "first-time";
        public const string Frequency = "purchase-frequency";
        public const string Groups = "customer-groups";
        public const string Loyalty = "loyalty-points";
        public const string Interactions = "interactions";
        public const string Sales = "sales";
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
            Text = "Company-wide view · every branch, including Main Branch · completed sales only · last 30 days.",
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
            Padding = Padding.Empty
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
        controls.AddRange(MakeField("Request type", _approvalKind, new Point(ContentLeft, top), 210));
        controls.AddRange(MakeField("Branch", _approvalBranch, new Point(ContentLeft + 230, top), 230));
        controls.AddRange(MakeField("Status", _approvalStatus, new Point(ContentLeft + 480, top), 160));

        _approvalsRefresh.Location = new Point(ContentLeft + 660, top + 22);
        _approvalsRefresh.Size = new Size(120, ButtonHeight);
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
        _approvalsGridCard.Size = new Size(contentWidth, FormHeight - (top + rowHeight + 14) - 112);
        _approvalsGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _approvalsGridCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _approvalsGridCard.Controls.Add(_approvalsGrid);
        controls.Add(_approvalsGridCard);

        _reviewApproval.Location = new Point(FormWidth - SideMargin - 170, FormHeight - 72);
        _reviewApproval.Size = new Size(170, ButtonHeight);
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
        const int footerHeight = 136;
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

        _togglePromotion.Location = new Point(toggleLeft, FormHeight - 102);
        _togglePromotion.Size = new Size(120, ButtonHeight);
        _togglePromotion.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _togglePromotion.Enabled = false;
        _togglePromotion.Click += async (_, _) => await TogglePromotionAsync();
        controls.Add(_togglePromotion);

        _editPromotion.Location = new Point(editLeft, FormHeight - 102);
        _editPromotion.Size = new Size(130, ButtonHeight);
        _editPromotion.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _editPromotion.Enabled = false;
        _editPromotion.Click += async (_, _) => await EditSelectedPromotionAsync();
        controls.Add(_editPromotion);

        _newPromotion.Location = new Point(newLeft, FormHeight - 102);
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
        const int rowHeight = 82;
        var top = HeaderHeight;
        var controls = new List<Control>();

        _companyFrom.Value = DateTime.Today.AddDays(-29);
        _companyTo.Value = DateTime.Today;

        _companyBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _companyBranch.SelectedIndex = 0;

        controls.AddRange(MakeField("From date", _companyFrom, new Point(ContentLeft, top), 230));
        controls.AddRange(MakeField("To date", _companyTo, new Point(ContentLeft + 250, top), 230));
        controls.AddRange(MakeField("Branch", _companyBranch, new Point(ContentLeft + 500, top), 180));

        _loadCompanyPerformance.Location = new Point(ContentLeft + 700, top + 22);
        _loadCompanyPerformance.Size = new Size(150, ButtonHeight);
        _loadCompanyPerformance.Click += async (_, _) => await LoadCompanyPerformanceAsync();
        controls.Add(_loadCompanyPerformance);

        var tiles = new[] { _companyGross, _companyNet, _companyRefunds, _companyVoids };
        for (var i = 0; i < tiles.Length; i++)
        {
            tiles[i].Location = new Point(ContentLeft + i * 208, top + rowHeight + 10);
            tiles[i].Size = new Size(188, 88);
            controls.Add(tiles[i]);
        }

        StyleGrid(_companyBranchGrid);
        AddGridColumn(_companyBranchGrid, nameof(CompanyPerformanceBranchDto.BranchName), "Branch", DataGridViewAutoSizeColumnMode.Fill, 160, 120);
        AddGridColumn(_companyBranchGrid, nameof(CompanyPerformanceBranchDto.SaleCount), "Sales", DataGridViewAutoSizeColumnMode.Fill, 60, 60);
        AddGridColumn(_companyBranchGrid, nameof(CompanyPerformanceBranchDto.GrossSales), "Gross", DataGridViewAutoSizeColumnMode.Fill, 100, 90, format: "N2");
        AddGridColumn(_companyBranchGrid, nameof(CompanyPerformanceBranchDto.RefundAmount), "Refunds", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "N2");
        AddGridColumn(_companyBranchGrid, nameof(CompanyPerformanceBranchDto.NetSales), "Net", DataGridViewAutoSizeColumnMode.Fill, 100, 90, format: "N2");
        AddGridColumn(_companyBranchGrid, nameof(CompanyPerformanceBranchDto.VoidCount), "Voids", DataGridViewAutoSizeColumnMode.Fill, 60, 60);
        AddGridColumn(_companyBranchGrid, nameof(CompanyPerformanceBranchDto.UnitsSold), "Units", DataGridViewAutoSizeColumnMode.Fill, 60, 60);
        _companyBranchGrid.Dock = DockStyle.Fill;
        _companyBranchGrid.DataBindingComplete += (_, _) => ClearGridSelection(_companyBranchGrid);

        _companyBranchGridCard.Location = new Point(ContentLeft, top + rowHeight + 112);
        _companyBranchGridCard.Size = new Size(contentWidth, 172);
        _companyBranchGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _companyBranchGridCard.Controls.Add(_companyBranchGrid);
        controls.Add(_companyBranchGridCard);

        var detailTitle = new Label
        {
            Text = "Supporting records · completed sales, refunds and voids",
            Font = SectionFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(ContentLeft, top + rowHeight + 294),
            Size = new Size(contentWidth, 24)
        };
        controls.Add(detailTitle);

        StyleGrid(_companyDetailGrid);
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.Metric), "Metric", DataGridViewAutoSizeColumnMode.Fill, 90, 80);
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.Reference), "Reference", DataGridViewAutoSizeColumnMode.Fill, 110, 90);
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.Label), "Record", DataGridViewAutoSizeColumnMode.Fill, 150, 110, wrap: true);
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 90, 80);
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.OccurredAtUtc), "Date", DataGridViewAutoSizeColumnMode.Fill, 110, 90, format: "d MMM yyyy");
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.Amount), "Amount", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "N2");
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.Quantity), "Qty", DataGridViewAutoSizeColumnMode.Fill, 60, 60);
        AddGridColumn(_companyDetailGrid, nameof(BranchManagerDetailRowDto.Detail), "Detail", DataGridViewAutoSizeColumnMode.Fill, 220, 150, wrap: true);
        _companyDetailGrid.Dock = DockStyle.Fill;
        _companyDetailGrid.DataBindingComplete += (_, _) => ClearGridSelection(_companyDetailGrid);

        _companyDetailGridCard.Location = new Point(ContentLeft, top + rowHeight + 322);
        _companyDetailGridCard.Size = new Size(contentWidth,
            FormHeight - (top + rowHeight + 322) - 58);
        _companyDetailGridCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _companyDetailGridCard.BackColor = Palette.BackgroundSecondary.Color;
        _companyDetailGridCard.Controls.Add(_companyDetailGrid);
        controls.Add(_companyDetailGridCard);

        StyleHint(_companyPerformanceStatus, new Point(ContentLeft + 4, FormHeight - 46),
            new Size(contentWidth - 8, 22));
        controls.Add(_companyPerformanceStatus);

        _performancePageControls = [.. _performancePageControls, .. controls];
    }

    private void BuildInsightsPage(int contentWidth)
    {
        _insightsScroll.Location = new Point(ContentLeft, HeaderHeight);
        _insightsScroll.Size = new Size(contentWidth, FormHeight - HeaderHeight - 12);
        _insightsScroll.BackColor = Palette.BackgroundSecondary.Color;
        _insightsScroll.AutoScroll = true;
        _insightsScroll.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        var top = 0;
        _insightsFrom.Value = DateTime.Today.AddDays(-89);
        _insightsTo.Value = DateTime.Today;
        _insightsBranch.Items.Add(new OwnerBranchOption(null, "All branches"));
        _insightsBranch.SelectedIndex = 0;

        var headerControls = new List<Control>();
        headerControls.AddRange(MakeField("From date", _insightsFrom, new Point(0, top), 220));
        headerControls.AddRange(MakeField("To date", _insightsTo, new Point(240, top), 220));
        headerControls.AddRange(MakeField("Branch", _insightsBranch, new Point(480, top), 190));

        _loadInsights.Location = new Point(690, top + 22);
        _loadInsights.Size = new Size(130, ButtonHeight);
        _loadInsights.Click += async (_, _) => await LoadInsightsAsync();
        headerControls.Add(_loadInsights);
        top += 82;

        var kpiKeys = new[]
        {
            ("new-customers", "New customers"),
            ("active-customers", "Active customers"),
            ("sales", "Net customer sales"),
            ("average-spend", "Average spend"),
            ("repeat-customers", "Repeat customers"),
            ("points-earned", "Points earned"),
            ("points-redeemed", "Points redeemed"),
            ("open-interactions", "Open interactions")
        };
        for (var i = 0; i < kpiKeys.Length; i++)
        {
            var tile = new StatTile(kpiKeys[i].Item2)
            {
                Location = new Point(i % 4 * 208, top + i / 4 * 88),
                Size = new Size(188, 80)
            };
            var key = kpiKeys[i].Item1;
            tile.Cursor = Cursors.Hand;
            tile.Click += (_, _) => SelectInsightMetric(key);
            _insightTiles[key] = tile;
            headerControls.Add(tile);
        }

        top += 190;
        var chartTitle = new Label
        {
            Text = "CRM graphs · select a graph to inspect its records",
            Font = SectionFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(0, top),
            Size = new Size(820, 24)
        };
        headerControls.Add(chartTitle);
        top += 30;

        for (var i = 0; i < 6; i++)
        {
            var chart = new InsightChart
            {
                Location = new Point(i % 3 * 276, top + i / 3 * 190),
                Size = new Size(264, 180)
            };
            chart.ChartSelected += (_, key) => SelectInsightMetric(key);
            _insightCharts.Add(chart);
            headerControls.Add(chart);
        }

        top += 390;
        var detailTitle = new Label
        {
            Text = "Underlying records",
            Font = SectionFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(0, top),
            Size = new Size(500, 24)
        };
        var detailCaption = new Label
        {
            Text = "New customer profiles",
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleRight,
            Location = new Point(500, top),
            Size = new Size(320, 24)
        };
        _insightMetricCaption = detailCaption;
        headerControls.AddRange([detailTitle, detailCaption]);

        StyleGrid(_insightsDetailGrid);
        AddGridColumn(_insightsDetailGrid, nameof(CrmInsightDetailDto.Reference), "Reference", DataGridViewAutoSizeColumnMode.Fill, 90, 80);
        AddGridColumn(_insightsDetailGrid, nameof(CrmInsightDetailDto.Label), "Customer / record", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(_insightsDetailGrid, nameof(CrmInsightDetailDto.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 110, 90);
        AddGridColumn(_insightsDetailGrid, nameof(CrmInsightDetailDto.OccurredAtUtc), "Date", DataGridViewAutoSizeColumnMode.Fill, 100, 90, format: "d MMM yyyy");
        AddGridColumn(_insightsDetailGrid, nameof(CrmInsightDetailDto.Amount), "Amount", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "N2");
        AddGridColumn(_insightsDetailGrid, nameof(CrmInsightDetailDto.Quantity), "Qty / points", DataGridViewAutoSizeColumnMode.Fill, 80, 70);
        AddGridColumn(_insightsDetailGrid, nameof(CrmInsightDetailDto.Detail), "Detail", DataGridViewAutoSizeColumnMode.Fill, 240, 160, wrap: true);
        _insightsDetailGrid.Location = new Point(0, top + 30);
        _insightsDetailGrid.Size = new Size(820, 200);
        _insightsDetailGrid.DataBindingComplete += (_, _) => ClearGridSelection(_insightsDetailGrid);
        headerControls.Add(_insightsDetailGrid);

        top += 248;
        var divider = new Panel
        {
            BackColor = BrandTints.iceBlue.Color,
            Location = new Point(0, top),
            Size = new Size(820, 1)
        };
        headerControls.Add(divider);
        top += 14;

        var retentionTitle = new Label
        {
            Text = "Retention actions · saved plans and their progress",
            Font = SectionFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(0, top),
            Size = new Size(820, 24)
        };
        headerControls.Add(retentionTitle);
        top += 30;

        StyleGrid(_retentionGrid);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.Name), "Action", DataGridViewAutoSizeColumnMode.Fill, 200, 150, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.TargetSegment), "Segment", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.ScopeLabel), "Scope", DataGridViewAutoSizeColumnMode.Fill, 110, 90, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.ResponsibleTeam), "Responsible", DataGridViewAutoSizeColumnMode.Fill, 150, 110, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.DueDateUtc), "Due", DataGridViewAutoSizeColumnMode.Fill, 100, 90, format: "d MMM yyyy");
        AddGridColumn(_retentionGrid, nameof(RetentionGridRow.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 100, 90);
        _retentionGrid.Location = new Point(0, top);
        _retentionGrid.Size = new Size(820, 190);
        _retentionGrid.DataBindingComplete += (_, _) => ClearGridSelection(_retentionGrid);
        _retentionGrid.SelectionChanged += (_, _) => UpdateRetentionButtons();
        _retentionGrid.CellDoubleClick += async (_, _) => await EditSelectedRetentionAsync();
        headerControls.Add(_retentionGrid);

        top += 200;
        _newRetentionAction.Location = new Point(0, top);
        _newRetentionAction.Size = new Size(180, ButtonHeight);
        _newRetentionAction.Click += async (_, _) => await CreateRetentionActionAsync();
        headerControls.Add(_newRetentionAction);

        _editRetentionAction.Location = new Point(192, top);
        _editRetentionAction.Size = new Size(120, ButtonHeight);
        _editRetentionAction.Enabled = false;
        _editRetentionAction.Click += async (_, _) => await EditSelectedRetentionAsync();
        headerControls.Add(_editRetentionAction);

        _changeRetentionStatus.Location = new Point(324, top);
        _changeRetentionStatus.Size = new Size(150, ButtonHeight);
        _changeRetentionStatus.Enabled = false;
        _changeRetentionStatus.Click += async (_, _) => await ChangeSelectedRetentionStatusAsync();
        headerControls.Add(_changeRetentionStatus);

        _retentionRefresh.Location = new Point(486, top);
        _retentionRefresh.Size = new Size(150, ButtonHeight);
        _retentionRefresh.Click += async (_, _) => await RefreshRetentionAsync();
        headerControls.Add(_retentionRefresh);

        top += ButtonHeight + 10;
        StyleHint(_retentionStatus, new Point(0, top), new Size(820, 44));
        headerControls.Add(_retentionStatus);

        top += 52;
        StyleHint(_insightsStatus, new Point(0, top), new Size(820, 22));
        headerControls.Add(_insightsStatus);

        _insightsScroll.AutoScrollMinSize = new Size(820, top + 30);
        _insightsScroll.Controls.AddRange([.. headerControls]);
        _insightsPageControls = [_insightsScroll];
    }

    private Label? _insightMetricCaption;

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
            var rows = overview.Details.ToList();
            _overviewGrid.DataSource = new BindingList<CompanyOverviewRowDto>(rows);
            _overviewGrid.ClearSelection();
            _overviewEmpty.Text = rows.Count == 0
                ? $"No {OverviewMetricLabel(metric).ToLowerInvariant()} records in the last 30 days."
                : string.Empty;
            _overviewEmpty.Visible = rows.Count == 0;
            _overviewStatus.ForeColor = Palette.TextSecondary.Color;
            _overviewStatus.Text =
                $"{OverviewMetricLabel(metric)} · {rows.Count:N0} row(s) · company-wide · last 30 days.";
        }
        catch (HttpRequestException exception)
        {
            if (version != _overviewRequestVersion || _selectedOverviewMetric != metric)
                return;

            _overviewGrid.DataSource = null;
            _overviewEmpty.Text = "Details could not be loaded.";
            _overviewEmpty.Visible = true;
            _overviewStatus.Text = exception.Message;
        }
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
                break;

            case CompanyOverviewMetric.CompletedSales:
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Branch), "Branch", fill, 140, 115, wrap: true);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.SaleNumber), "Sale", fill, 120, 95);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.OccurredAtUtc), "Completed", fill, 115, 100, format: "d MMM yyyy HH:mm");
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Status), "Status", fill, 100, 90);
                AddGridColumn(grid, nameof(CompanyOverviewRowDto.Amount), "Total", fill, 110, 90, format: "N2", alignRight: true);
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

            _approvalsGrid.DataSource = null;
            _approvalsGrid.DataSource = _approvalRows;
            SizeColumnsToContent(_approvalsGrid);
            UpdateApprovalButtons();
            _approvalsStatus.Text = _approvalRows.Count == 0
                ? "No requests match this filter."
                : $"{_approvalRows.Count} request(s) · {(_approvalStatus.SelectedItem ?? "Pending")} · " +
                  "select a row and choose Review & decide.";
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
            _promotionsGrid.DataSource = _promotions
                .Select(promotion => new PromotionGridRow(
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
            SizeColumnsToContent(_promotionsGrid);
            SelectPromotionRow(keepSelection);
            UpdatePromotionButtons();
            _promotionsStatus.Text = _promotions.Count == 0
                ? "No promotions yet. Choose New promotion to create the first one."
                : $"{_promotions.Count} promotion(s). Select a row to edit or deactivate it; " +
                  "double-click a row to edit.";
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
        _companyPerformanceStatus.Text = "Loading company report...";
        try
        {
            var branchId = (_companyBranch.SelectedItem as OwnerBranchOption)?.Id;
            var report = await _ownerApi.GetPerformanceAsync(
                new DateTimeOffset(from), new DateTimeOffset(toExclusive), branchId);
            _companyGross.Value = TenantCurrencyFormatter.Format(report.GrossSales);
            _companyNet.Value = TenantCurrencyFormatter.Format(report.NetSales);
            _companyRefunds.Value = TenantCurrencyFormatter.Format(report.RefundAmount);
            _companyVoids.Value = $"{report.VoidCount} · {TenantCurrencyFormatter.Format(report.VoidValue)}";

            _companyBranchGrid.DataSource = report.Branches.ToList();
            _companyDetailGrid.DataSource = report.Details.ToList();
            SizeColumnsToContent(_companyBranchGrid);
            SizeColumnsToContent(_companyDetailGrid);
            _companyPerformanceStatus.Text =
                $"{report.Branches.Count} branch(es) · {report.SaleCount} completed sale(s) · " +
                $"gross {TenantCurrencyFormatter.Format(report.GrossSales)}, " +
                $"refunds {TenantCurrencyFormatter.Format(report.RefundAmount)}, " +
                $"net {TenantCurrencyFormatter.Format(report.NetSales)}.";
        }
        catch (HttpRequestException exception)
        {
            _companyPerformanceStatus.Text = "Could not load the report.";
            MessageBox.Show(exception.Message, "Performance request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loadCompanyPerformance.Enabled = true;
        }
    }

    // ---- CRM insights and retention ----

    private async Task LoadInsightsAsync()
    {
        if (!_isOwnerManager)
            return;

        var from = DateTime.SpecifyKind(_insightsFrom.Value.Date, DateTimeKind.Local);
        var toExclusive = DateTime.SpecifyKind(_insightsTo.Value.Date.AddDays(1), DateTimeKind.Local);
        if (from >= toExclusive)
        {
            _insightsStatus.Text = "The start date must not be after the end date.";
            return;
        }

        _loadInsights.Enabled = false;
        _insightsStatus.Text = "Loading CRM insights...";
        try
        {
            var branchId = (_insightsBranch.SelectedItem as OwnerBranchOption)?.Id;
            _insights = await _ownerApi.GetCrmInsightsAsync(
                new DateTimeOffset(from), new DateTimeOffset(toExclusive), branchId);

            foreach (var kpi in _insights.Kpis)
            {
                if (_insightTiles.TryGetValue(kpi.Key, out var tile))
                    tile.Value = kpi.Value;
            }

            for (var i = 0; i < _insightCharts.Count; i++)
            {
                _insightCharts[i].Chart = i < _insights.Charts.Count ? _insights.Charts[i] : null;
                _insightCharts[i].Invalidate();
            }

            SelectInsightMetric(_selectedInsightMetric);
            _insightsStatus.Text =
                $"{_insights.Charts.Count} graphs · {_insights.Details.Count} underlying record(s) · " +
                "voided sales are excluded.";
        }
        catch (HttpRequestException exception)
        {
            _insightsStatus.Text = "Could not load CRM insights.";
            MessageBox.Show(exception.Message, "CRM request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loadInsights.Enabled = true;
        }
    }

    private void SelectInsightMetric(string metric)
    {
        _selectedInsightMetric = metric;
        if (_insights is null)
            return;

        var rows = _insights.Details.Where(row => row.Metric == metric).ToList();
        _insightsDetailGrid.DataSource = null;
        _insightsDetailGrid.DataSource = rows;
        SizeColumnsToContent(_insightsDetailGrid);

        var chart = _insights.Charts.FirstOrDefault(item => item.Key == metric);
        if (_insightMetricCaption is not null)
        {
            _insightMetricCaption.Text = chart is null
                ? rows.FirstOrDefault()?.Metric ?? "Selected KPI"
                : chart.Title;
        }

        for (var i = 0; i < _insightCharts.Count; i++)
            _insightCharts[i].Selected = _insightCharts[i].Chart?.Key == metric;
    }

    private async Task RefreshRetentionAsync()
    {
        if (!_isOwnerManager)
            return;

        _retentionRefresh.Enabled = false;
        _retentionStatus.Text = "Loading retention actions...";
        try
        {
            _retentionActions = await _ownerApi.GetRetentionActionsAsync();
            _retentionGrid.DataSource = _retentionActions
                .Select(action => new RetentionGridRow(
                    action.Id,
                    action.Name,
                    action.TargetSegment,
                    action.Scope == "Branch" ? action.BranchName ?? "Branch" : "Company-wide",
                    action.ResponsibleTeam,
                    action.DueDateUtc,
                    action.Status))
                .ToList();
            SizeColumnsToContent(_retentionGrid);
            UpdateRetentionButtons();
            _retentionStatus.Text = _retentionActions.Count == 0
                ? "No retention actions yet. Select a graph and create a plan from its insight."
                : $"{_retentionActions.Count} action(s). Status changes are recorded in the audit history.";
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

    private async Task CreateRetentionActionAsync()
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

        var chart = _insights?.Charts.FirstOrDefault(item => item.Key == _selectedInsightMetric);
        using var dialog = new RetentionActionDialog(
            null,
            chart is null ? "Selected CRM insight" : $"{chart.Title}: {chart.Subtitle}",
            _retentionCustomers,
            _ownerBranches,
            _isOwnerManager);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            await _ownerApi.CreateRetentionActionAsync(dialog.Request);
            await RefreshRetentionAsync();
            _retentionStatus.Text = "Retention action saved as Planned.";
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
