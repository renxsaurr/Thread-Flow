using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme.Colors;

using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

/// <summary>
/// Customer service workspace: the tenant's customer profiles, the interactions recorded against
/// them and their loyalty balance. Customers are the same records Sales selects, and interactions
/// are scoped to the representative's branch on branch-enabled plans.
/// </summary>
public sealed partial class CustomerServiceForm : Form
{
    // All sizes below are written for 96 DPI (100% scaling); AutoScaleMode.Dpi scales them up.
    private const int FormWidth = 1120;
    private const int FormHeight = 680;
    private const int SidebarWidth = 232;
    private const int TopBarHeight = 56;
    private const int NavItemHeight = 40;
    private const int FooterHeight = 88;
    private const int ButtonHeight = 42;
    private const int FieldRowHeight = 70;
    private const int SideMargin = 32;
    private const int ContentLeft = SidebarWidth + 1 + SideMargin;
    private const int HeaderHeight = 104;
    private const int NavInset = 16;
    private const int AvatarSize = 40;
    private const int AvatarGap = 8;

    private const string AccountRoleLabel = "CUSTOMER SERVICE";

    private static readonly Pallets Palette = new();
    private static readonly Shades BrandShades = new();
    private static readonly Tints BrandTints = new();
    private static readonly Color SearchFillColor = Lighten(Palette.Primary.Color, 0.16f);

    private static readonly Color NavIconColor = Color.FromArgb(75, 85, 99);
    private static readonly Color SidebarBackColor = Color.FromArgb(246, 247, 250);
    private static readonly Color SidebarActiveColor = Color.FromArgb(209, 221, 248);
    private static readonly Color SidebarHoverColor = Color.FromArgb(232, 237, 247);
    private static readonly Color SidebarDividerColor = Color.FromArgb(218, 222, 230);
    private static readonly Color TableRowHighlightColor = Color.FromArgb(224, 224, 224);
    private static readonly Color TableLineColor = Color.FromArgb(228, 231, 236);
    private static readonly Color ErrorTextColor = Color.FromArgb(185, 28, 28);
    private static readonly Color MutedFillColor = Color.FromArgb(243, 246, 252);

    private static readonly Font TitleFont = new("Segoe UI", 18F, FontStyle.Bold);
    private static readonly Font SubtitleFont = new("Segoe UI", 9.5F);
    private static readonly Font GridFont = new("Segoe UI", 9F);
    private static readonly Font GridHeaderFont = new("Segoe UI Semibold", 9F);
    private static readonly Font PrimaryButtonFont = new("Segoe UI", 10F, FontStyle.Bold);
    private static readonly Font SecondaryButtonFont = new("Segoe UI", 10F);
    private static readonly Font BrandFont = new("Segoe UI Semibold", 13F);
    private static readonly Font PillFont = new("Segoe UI Semibold", 7.5F);
    private static readonly Font NavFont = new("Segoe UI Semibold", 9.5F);
    private static readonly Font FieldLabelFont = new("Segoe UI Semibold", 9F);
    private static readonly Font FieldFont = new("Segoe UI", 10F);
    private static readonly Font DetailCaptionFont = new("Segoe UI", 9F);
    private static readonly Font DetailSectionFont = new("Segoe UI Semibold", 8F);
    private static readonly Font DetailTitleFont = new("Segoe UI Semibold", 12.5F);
    private static readonly Font DetailValueFont = new("Segoe UI Semibold", 9.5F);
    private static readonly Font DetailStatFont = new("Segoe UI Semibold", 15F);
    private static readonly Font DetailStatCaptionFont = new("Segoe UI Semibold", 8F);

    private enum ServicePage
    {
        Customers,
        Interactions,
        Loyalty,
        Retention
    }

    private readonly CustomerServiceApiClient _api = new();
    private readonly CustomerInteractionsApiClient _interactionsApi = new();

    private readonly Panel _topBar = new ResizeEdgePanel();
    private readonly Panel _content = new ResizeEdgePanel();
    private readonly Panel _sidebar = new ResizeEdgePanel();
    private readonly Panel _sidebarEdge = new();
    private readonly Panel _pageHost = new();
    private readonly Panel _customersPage = new();
    private readonly Panel _interactionsPage = new();
    private readonly Panel _loyaltyPage = new();

    private readonly DataGridView _customersGrid = new();
    private readonly DataGridView _interactionsGrid = new();
    private readonly DataGridView _loyaltyGrid = new();
    private readonly DataGridView _ledgerGrid = new();

    private readonly Label _title = new() { UseMnemonic = false };
    private readonly Label _subtitle = new() { UseMnemonic = false };
    private readonly Label _customersHint = new();
    private readonly Label _interactionsHint = new();
    private readonly Label _loyaltyHint = new();
    private readonly Label _ledgerHeading = new();
    private readonly Label _loyaltyHeading = new();
    private readonly Label _loyaltyName = new() { UseMnemonic = false };
    private readonly Label _loyaltyContact = new() { UseMnemonic = false };
    private readonly Label _statBalance = new();
    private readonly Label _statEarned = new();
    private readonly Label _statRedeemed = new();
    private readonly Label _statLastActivity = new();

    private readonly BranchBadge _branchBadge = new();
    private readonly HeaderSearchBox _search = new("Search customers");
    private readonly CaptionButton _captionMinimize = new(CaptionGlyph.Minimize);
    private readonly CaptionButton _captionMaximize = new(CaptionGlyph.Maximize);
    private readonly CaptionButton _captionClose = new(CaptionGlyph.Close);
    private readonly AvatarButton _avatar = new();
    private readonly SidebarNavButton _navCustomers = new("Customers", NavIcon.Customers);
    private readonly SidebarNavButton _navInteractions = new("Interactions", NavIcon.Interactions);
    private readonly SidebarNavButton _navLoyalty = new("Loyalty & rewards", NavIcon.Loyalty);
    private readonly SidebarNavButton _navRetention = new("Retention follow-ups", NavIcon.Retention);
    private readonly SidebarNavButton _navLogout = new("Log out", NavIcon.LogOut);

    private readonly RoundedButton _refresh = MakeSecondaryButton("Refresh");
    private readonly RoundedButton _newCustomer = MakePrimaryButton("New customer");
    private readonly RoundedButton _editCustomer = MakeSecondaryButton("Edit profile");
    private readonly RoundedButton _viewProfile = MakeSecondaryButton("Full profile");
    private readonly RoundedButton _newInteraction = MakePrimaryButton("New interaction");
    private readonly RoundedButton _updateInteraction = MakeSecondaryButton("Update status");
    private readonly RoundedButton _adjustPoints = MakeSecondaryButton("Adjust points");
    private readonly RoundedButton _redeemReward = MakeSecondaryButton("Redeem reward");
    private readonly RoundedButton _manageRewards = MakeSecondaryButton("Rewards");
    private readonly RoundedButton _awardFromSales = MakeSecondaryButton("Award from sales");
    private readonly RoundedButton _policy = MakeSecondaryButton("Settings");

    private string _accountEmail = string.Empty;
    private ProfilePopup? _profilePopup;
    private long _profileClosedTick;
    private bool _ignoreAvatarClick;

    private List<CustomerProfileSummaryDto> _customers = [];
    private List<CustomerInteractionDto> _interactions = [];
    private LoyaltySummaryDto? _loyalty;
    private string _customerSearchText = string.Empty;
    private string _interactionSearchText = string.Empty;
    private string _loyaltySearchText = string.Empty;
    private bool _bindingLoyalty;
    private ServicePage _activePage = ServicePage.Customers;

    private sealed record CustomerRow(
        string Name,
        string Email,
        string Phone,
        string Points,
        string Interactions,
        DateTime? LastContact,
        DateTime Created,
        CustomerProfileSummaryDto Source);

    private sealed record InteractionRow(
        DateTime Submitted,
        string Customer,
        string Type,
        string Subject,
        string Status,
        string RecordedBy,
        string Resolution,
        CustomerInteractionDto Source);

    private sealed record LedgerRow(
        DateTime When,
        string Type,
        string Points,
        int Balance,
        string Source,
        string Reference,
        string Reason,
        string PerformedBy);

    public CustomerServiceForm()
    {
        var user = ApiSession.Current?.User
            ?? throw new InvalidOperationException("Sign in before opening the workspace.");

        Theme.ThreadFlowTheme.Apply(this);

        SuspendLayout();

        _accountEmail = user.Email;
        BuildForm();

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = $"ThreadFlow | Customer service | {user.Email}";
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
            try
            {
                _branchBadge.BranchName = await _api.GetBranchNameAsync();
            }
            catch
            {
                _branchBadge.BranchName = "Assigned branch";
            }

            await RefreshAllAsync();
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
        _title.Size = new Size(420, 34);

        _subtitle.Font = SubtitleFont;
        _subtitle.ForeColor = Palette.TextSecondary.Color;
        _subtitle.BackColor = Color.Transparent;
        _subtitle.AutoSize = false;
        _subtitle.TextAlign = ContentAlignment.MiddleLeft;
        _subtitle.Location = new Point(ContentLeft, 60);
        _subtitle.Size = new Size(560, 20);

        _refresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _refresh.Size = new Size(110, 36);
        _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _refresh.Click += async (_, _) => await RefreshAllAsync(announce: true);

        // The shared branch badge shows the representative's own branch, read-only.
        _branchBadge.SetBounds(FormWidth - SideMargin - 110 - 12 - 200, 40, 200, 36);
        _branchBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _branchBadge.BranchName = "Assigned branch";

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
            _sidebar, _sidebarEdge, _title, _subtitle, _refresh, _branchBadge, headerDivider, _pageHost
        ]);
        _content.Dock = DockStyle.Fill;
        _content.ResumeLayout(false);

        Controls.Add(_content);
        BuildTopBar();

        ShowPage(ServicePage.Customers);
        UpdateCustomerActions();
        UpdateInteractionActions();
        UpdateLoyaltyActions();
    }

    private void BuildTopBar()
    {
        _topBar.SuspendLayout();
        _topBar.Size = new Size(FormWidth, TopBarHeight);
        _topBar.BackColor = Palette.Primary.Color;

        var logo = new Theme.ThreadFlowLogo(32)
        {
            Location = new Point(16, (TopBarHeight - 32) / 2),
            BackColor = _topBar.BackColor
        };

        var brand = new Label
        {
            Text = "ThreadFlow",
            Font = BrandFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Location = new Point(56, 0),
            Size = new Size(104, TopBarHeight)
        };

        var pill = new RolePill(AccountRoleLabel)
        {
            Location = new Point(164, (TopBarHeight - 22) / 2),
            Size = new Size(160, 22)
        };

        _search.Size = new Size(400, 36);
        _search.SearchChanged += (_, _) =>
        {
            if (_activePage == ServicePage.Customers)
            {
                _customerSearchText = _search.SearchText;
                BindCustomers();
            }
            else if (_activePage == ServicePage.Interactions)
            {
                _interactionSearchText = _search.SearchText;
                BindInteractions();
            }
            else if (_activePage == ServicePage.Loyalty)
            {
                _loyaltySearchText = _search.SearchText;
                BindLoyaltyCustomers();
            }
        };

        void CenterSearch()
        {
            var scale = DeviceDpi / 96f;
            var margin = (int)Math.Round(16 * scale);
            var minLeft = pill.Right + margin;
            var maxLeft = _topBar.Width - (int)Math.Round((46 * 3 + AvatarGap + AvatarSize) * scale) - margin - _search.Width;
            var left = Math.Clamp((_topBar.Width - _search.Width) / 2, minLeft, Math.Max(minLeft, maxLeft));
            _search.Location = new Point(left, (_topBar.Height - _search.Height) / 2);
        }

        _topBar.Resize += (_, _) => CenterSearch();
        CenterSearch();

        const int captionWidth = 46;

        _avatar.Text = GetInitial(_accountEmail);
        _avatar.Size = new Size(AvatarSize, AvatarSize);
        _avatar.Location = new Point(
            FormWidth - captionWidth * 3 - AvatarGap - AvatarSize,
            (TopBarHeight - AvatarSize) / 2);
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

        foreach (Control draggable in new Control[] { _topBar, logo, brand, pill })
        {
            draggable.MouseDown += TopBarMouseDown;
            draggable.DoubleClick += (_, _) => ToggleMaximize();
        }

        _topBar.Controls.AddRange([logo, brand, pill, _search, _avatar, .. captionButtons]);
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

        var navItems = new[] { _navCustomers, _navInteractions, _navLoyalty, _navRetention };
        for (var i = 0; i < navItems.Length; i++)
        {
            var item = navItems[i];
            item.Location = new Point(0, 16 + i * (NavItemHeight + 4));
            item.Size = new Size(SidebarWidth, NavItemHeight);
            item.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        }

        _navCustomers.Click += async (_, _) =>
        {
            ShowPage(ServicePage.Customers);
            await RefreshCustomersAsync();
        };
        _navInteractions.Click += async (_, _) =>
        {
            ShowPage(ServicePage.Interactions);
            await RefreshInteractionsAsync();
        };
        _navLoyalty.Click += async (_, _) =>
        {
            ShowPage(ServicePage.Loyalty);
            await RefreshCustomersAsync();
            await LoadSelectedLoyaltyAsync();
        };
        _navRetention.Click += async (_, _) =>
        {
            ShowPage(ServicePage.Retention);
            await RefreshRetentionAsync();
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
            _navCustomers, _navInteractions, _navLoyalty, _navRetention, navDivider, _navLogout
        ]);

        _sidebarEdge.Location = new Point(SidebarWidth, 0);
        _sidebarEdge.Size = new Size(1, FormHeight);
        _sidebarEdge.BackColor = SidebarBackColor;
        _sidebarEdge.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
    }

    private static string GetInitial(string email)
    {
        var trimmed = email.Trim();
        return trimmed.Length == 0 ? "?" : char.ToUpperInvariant(trimmed[0]).ToString();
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
        if (keyData == (Keys.Control | Keys.K))
        {
            _search.FocusInput();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void BuildPages()
    {
        StyleGrid(_customersGrid);
        StyleGrid(_interactionsGrid);
        StyleGrid(_loyaltyGrid);
        StyleGrid(_ledgerGrid);

        AddGridColumn(_customersGrid, nameof(CustomerRow.Name), "Customer", 220, wrap: true);
        AddGridColumn(_customersGrid, nameof(CustomerRow.Email), "Email", 220, wrap: true);
        AddGridColumn(_customersGrid, nameof(CustomerRow.Phone), "Phone", 120);
        AddGridColumn(_customersGrid, nameof(CustomerRow.Points), "Points", 80);
        AddGridColumn(_customersGrid, nameof(CustomerRow.Interactions), "Interactions", 100);
        AddGridColumn(_customersGrid, nameof(CustomerRow.LastContact), "Last contact", 140, format: "g");
        AddGridColumn(_customersGrid, nameof(CustomerRow.Created), "Created", 140, format: "g");

        AddGridColumn(_interactionsGrid, nameof(InteractionRow.Submitted), "Submitted", 140, format: "g");
        AddGridColumn(_interactionsGrid, nameof(InteractionRow.Customer), "Customer", 180, wrap: true);
        AddGridColumn(_interactionsGrid, nameof(InteractionRow.Type), "Type", 90);
        AddGridColumn(_interactionsGrid, nameof(InteractionRow.Subject), "Subject", 260, wrap: true);
        AddGridColumn(_interactionsGrid, nameof(InteractionRow.Status), "Status", 100);
        AddGridColumn(_interactionsGrid, nameof(InteractionRow.RecordedBy), "Recorded by", 190, wrap: true);
        AddGridColumn(_interactionsGrid, nameof(InteractionRow.Resolution), "Resolution", 260, wrap: true);

        AddGridColumn(_loyaltyGrid, nameof(CustomerRow.Name), "Customer", 220, wrap: true);
        AddGridColumn(_loyaltyGrid, nameof(CustomerRow.Phone), "Phone", 130);
        AddGridColumn(_loyaltyGrid, nameof(CustomerRow.Points), "Points", 80);

        AddGridColumn(_ledgerGrid, nameof(LedgerRow.When), "When", 140, format: "g");
        AddGridColumn(_ledgerGrid, nameof(LedgerRow.Type), "Type", 90);
        AddGridColumn(_ledgerGrid, nameof(LedgerRow.Points), "Points", 80);
        AddGridColumn(_ledgerGrid, nameof(LedgerRow.Balance), "Balance", 80, format: "N0");
        AddGridColumn(_ledgerGrid, nameof(LedgerRow.Reason), "Reason", 200, wrap: true);
        AddGridColumn(_ledgerGrid, nameof(LedgerRow.PerformedBy), "Recorded by", 170, wrap: true);

        _customersGrid.SelectionChanged += (_, _) => UpdateCustomerActions();
        _interactionsGrid.SelectionChanged += (_, _) => UpdateInteractionActions();
        _loyaltyGrid.SelectionChanged += (_, _) =>
        {
            UpdateLoyaltyActions();
            if (!_bindingLoyalty && _activePage == ServicePage.Loyalty)
                _ = LoadSelectedLoyaltyAsync();
        };

        _customersGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowProfileDialogAsync(CurrentCustomer());
        };
        _interactionsGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowInteractionStatusDialog(CurrentInteraction());
        };
        _loyaltyGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowProfileDialogAsync(CurrentLoyaltyCustomer());
        };

        _newCustomer.Size = new Size(140, ButtonHeight);
        _editCustomer.Size = new Size(120, ButtonHeight);
        _viewProfile.Size = new Size(120, ButtonHeight);
        _newCustomer.Click += (_, _) => ShowCustomerDialog(null);
        _editCustomer.Click += (_, _) => ShowCustomerDialog(CurrentCustomer());
        _viewProfile.Click += (_, _) => ShowProfileDialogAsync(CurrentCustomer());
        AddPage(_customersPage, _customersGrid,
            MakeFooter(_customersHint, _newCustomer, _editCustomer, _viewProfile));

        _newInteraction.Size = new Size(160, ButtonHeight);
        _updateInteraction.Size = new Size(140, ButtonHeight);
        _newInteraction.Click += (_, _) => ShowInteractionDialog();
        _updateInteraction.Click += (_, _) => ShowInteractionStatusDialog(CurrentInteraction());
        AddPage(_interactionsPage, _interactionsGrid,
            MakeFooter(_interactionsHint, _newInteraction, _updateInteraction));

        _adjustPoints.Size = new Size(130, ButtonHeight);
        _redeemReward.Size = new Size(140, ButtonHeight);
        _manageRewards.Size = new Size(100, ButtonHeight);
        _awardFromSales.Size = new Size(150, ButtonHeight);
        _policy.Size = new Size(100, ButtonHeight);
        _adjustPoints.Click += (_, _) => ShowAdjustPointsDialog();
        _redeemReward.Click += (_, _) => ShowRedeemDialog();
        _manageRewards.Click += (_, _) => ShowRewardsDialog();
        _awardFromSales.Click += async (_, _) => await AwardFromSalesAsync();
        _policy.Click += (_, _) => ShowPolicyDialog();

        AddLoyaltyPage();
        BuildRetentionPage();
    }

    private void AddLoyaltyPage()
    {
        _loyaltyPage.Dock = DockStyle.Fill;
        _loyaltyPage.BackColor = Palette.BackgroundSecondary.Color;
        _loyaltyPage.Visible = false;

        // Master-detail: pick a customer on the left, their points summary and history fill the right.
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = new Padding(0, 8, 0, 8)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var list = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Palette.BackgroundSecondary.Color };
        StyleSectionHeading(_loyaltyHeading, "CUSTOMERS");
        _loyaltyGrid.Dock = DockStyle.Fill;
        list.Controls.Add(_loyaltyGrid);
        list.Controls.Add(_loyaltyHeading);

        var divider = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Palette.BackgroundSecondary.Color };
        divider.Paint += (_, e) =>
        {
            using var pen = new Pen(Palette.BorderSecondary.Color);
            var x = divider.Width / 2;
            e.Graphics.DrawLine(pen, x, 0, x, divider.Height);
        };

        var detail = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Palette.BackgroundSecondary.Color };

        var summary = new Panel { Dock = DockStyle.Top, Height = 150, BackColor = Palette.BackgroundSecondary.Color };
        _loyaltyName.Dock = DockStyle.Top;
        _loyaltyName.Height = 34;
        _loyaltyName.Font = DetailTitleFont;
        _loyaltyName.ForeColor = Palette.TextPrimary.Color;
        _loyaltyName.BackColor = Color.Transparent;
        _loyaltyName.TextAlign = ContentAlignment.BottomLeft;
        _loyaltyName.AutoEllipsis = true;
        _loyaltyContact.Dock = DockStyle.Top;
        _loyaltyContact.Height = 26;
        _loyaltyContact.Font = DetailCaptionFont;
        _loyaltyContact.ForeColor = Palette.TextSecondary.Color;
        _loyaltyContact.BackColor = Color.Transparent;
        _loyaltyContact.TextAlign = ContentAlignment.MiddleLeft;
        _loyaltyContact.AutoEllipsis = true;

        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 10, 0, 6)
        };
        for (var i = 0; i < 4; i++)
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        stats.Controls.Add(StatTile("POINTS BALANCE", _statBalance, highlight: true), 0, 0);
        stats.Controls.Add(StatTile("TOTAL EARNED", _statEarned), 1, 0);
        stats.Controls.Add(StatTile("TOTAL REDEEMED", _statRedeemed), 2, 0);
        stats.Controls.Add(StatTile("LAST ACTIVITY", _statLastActivity), 3, 0);

        summary.Controls.Add(stats);
        summary.Controls.Add(_loyaltyContact);
        summary.Controls.Add(_loyaltyName);

        StyleSectionHeading(_ledgerHeading, "POINTS HISTORY");
        _ledgerGrid.Dock = DockStyle.Fill;
        detail.Controls.Add(_ledgerGrid);
        detail.Controls.Add(_ledgerHeading);
        detail.Controls.Add(summary);

        layout.Controls.Add(list, 0, 0);
        layout.Controls.Add(divider, 1, 0);
        layout.Controls.Add(detail, 2, 0);

        _loyaltyPage.Controls.Add(layout);
        _loyaltyPage.Controls.Add(MakeFooter(_loyaltyHint,
            _adjustPoints, _redeemReward, _manageRewards, _awardFromSales, _policy));
        _pageHost.Controls.Add(_loyaltyPage);
        ShowLoyaltySummary(null);
    }

    private static void StyleSectionHeading(Label heading, string text)
    {
        heading.Dock = DockStyle.Top;
        heading.Height = 30;
        heading.Font = DetailSectionFont;
        heading.ForeColor = Palette.TextSecondary.Color;
        heading.BackColor = Color.Transparent;
        heading.TextAlign = ContentAlignment.MiddleLeft;
        heading.UseMnemonic = false;
        heading.Text = text;
    }

    private static Control StatTile(string caption, Label value, bool highlight = false)
    {
        var tile = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0), BackColor = Palette.BackgroundPrimary.Color };
        tile.Paint += (_, e) =>
        {
            using var pen = new Pen(highlight ? Palette.Primary.Color : Palette.BorderSecondary.Color);
            e.Graphics.DrawRectangle(pen, 0, 0, tile.Width - 1, tile.Height - 1);
        };
        var label = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            Padding = new Padding(10, 6, 6, 0),
            Font = DetailStatCaptionFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = caption
        };
        value.Dock = DockStyle.Fill;
        value.Padding = new Padding(10, 0, 6, 4);
        value.Font = DetailStatFont;
        value.ForeColor = highlight ? Palette.Primary.Color : Palette.TextPrimary.Color;
        value.BackColor = Color.Transparent;
        value.TextAlign = ContentAlignment.MiddleLeft;
        value.AutoEllipsis = true;
        tile.Controls.Add(value);
        tile.Controls.Add(label);
        return tile;
    }

    private void ShowLoyaltySummary(LoyaltyAccountSummary? summary)
    {
        if (summary is not { } s)
        {
            _loyaltyName.Text = "No customer selected";
            _loyaltyContact.Text = "Choose a customer on the left to see their points and history.";
            _statBalance.Text = "—";
            _statEarned.Text = "—";
            _statRedeemed.Text = "—";
            _statLastActivity.Text = "—";
            _ledgerHeading.Text = "POINTS HISTORY";
            return;
        }

        _loyaltyName.Text = s.Name;
        var contact = new[] { s.Email, s.Phone }.Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
        _loyaltyContact.Text = contact.Count == 0 ? "No email or phone on file." : string.Join("  ·  ", contact);
        _statBalance.Text = $"{s.Balance:N0} pts";
        _statEarned.Text = s.Earned is int earned ? $"{earned:N0}" : "…";
        _statRedeemed.Text = s.Redeemed is int redeemed ? $"{redeemed:N0}" : "…";
        _statLastActivity.Text = s.LastActivity is DateTime last ? $"{last:d MMM yyyy}" : s.Earned is null ? "…" : "None yet";
        _ledgerHeading.Text = s.Entries is int entries
            ? $"POINTS HISTORY · {entries:N0} ENTR{(entries == 1 ? "Y" : "IES")}"
            : "POINTS HISTORY";
    }

    private sealed record LoyaltyAccountSummary(
        string Name, string? Email, string? Phone, int Balance,
        int? Earned = null, int? Redeemed = null, DateTime? LastActivity = null, int? Entries = null);

    private void AddPage(Panel page, DataGridView grid, Panel footer)
    {
        page.Dock = DockStyle.Fill;
        page.BackColor = Palette.BackgroundSecondary.Color;
        page.Visible = false;
        grid.Dock = DockStyle.Fill;
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Palette.BackgroundSecondary.Color };
        card.Controls.Add(grid);
        page.Controls.Add(card);
        page.Controls.Add(footer);
        _pageHost.Controls.Add(page);
    }

    private void ShowPage(ServicePage page)
    {
        _activePage = page;
        _navCustomers.Active = page == ServicePage.Customers;
        _navInteractions.Active = page == ServicePage.Interactions;
        _navLoyalty.Active = page == ServicePage.Loyalty;
        _navRetention.Active = page == ServicePage.Retention;
        _customersPage.Visible = page == ServicePage.Customers;
        _interactionsPage.Visible = page == ServicePage.Interactions;
        _loyaltyPage.Visible = page == ServicePage.Loyalty;
        _retentionPage.Visible = page == ServicePage.Retention;
        _search.Visible = page != ServicePage.Retention;

        switch (page)
        {
            case ServicePage.Customers:
                _title.Text = "Customers";
                _subtitle.Text = "Profiles shared with Sales, with their contact history.";
                _search.PlaceholderText = "Search customers";
                _search.SetSearchText(_customerSearchText);
                break;
            case ServicePage.Interactions:
                _title.Text = "Interactions";
                _subtitle.Text = "Inquiries, complaints and feedback from this branch.";
                _search.PlaceholderText = "Search interactions";
                _search.SetSearchText(_interactionSearchText);
                break;
            case ServicePage.Retention:
                _title.Text = "Retention follow-ups";
                _subtitle.Text = "Assigned retention plans. Record progress and outcomes here.";
                break;
            default:
                _title.Text = "Loyalty & rewards";
                _subtitle.Text = "Points balance, ledger and the rewards a customer can claim.";
                _search.PlaceholderText = "Search customers";
                _search.SetSearchText(_loyaltySearchText);
                break;
        }
    }

    // ---- Data ----

    private async Task RefreshAllAsync(bool announce = false)
    {
        _refresh.Enabled = false;
        SetAllHints("Loading…");

        try
        {
            var customersTask = _api.GetCustomersAsync();
            var interactionsTask = _interactionsApi.GetAllAsync();
            await Task.WhenAll(customersTask, interactionsTask);
            _customers = await customersTask;
            _interactions = await interactionsTask;

            BindCustomers();
            BindInteractions();
            BindLoyaltyCustomers();
            await RefreshRetentionAsync();

            if (_activePage == ServicePage.Loyalty)
                await LoadSelectedLoyaltyAsync();

            _refresh.Enabled = true;
            if (announce)
                SetHintForPage("Up to date.");
        }
        catch (Exception exception)
        {
            ShowLoadError(exception);
        }
        finally
        {
            _refresh.Enabled = true;
        }
    }

    private async Task RefreshCustomersAsync()
    {
        try
        {
            _customers = await _api.GetCustomersAsync();
            BindCustomers();
            BindLoyaltyCustomers();
        }
        catch (Exception exception)
        {
            ShowLoadError(exception);
        }
    }

    private async Task RefreshInteractionsAsync()
    {
        try
        {
            _interactions = await _interactionsApi.GetAllAsync();
            BindInteractions();
        }
        catch (Exception exception)
        {
            ShowLoadError(exception);
        }
    }

    private void BindCustomers(Guid? selectId = null)
    {
        var keep = selectId ?? CurrentCustomer()?.Id;
        var query = _customerSearchText.Trim();
        var rows = _customers
            .Where(customer => Matches(query, customer.Name, customer.Email, customer.Phone))
            .Select(customer => new CustomerRow(
                customer.Name,
                customer.Email ?? "—",
                customer.Phone ?? "—",
                customer.PointsBalance.ToString("N0"),
                $"{customer.InteractionCount} ({customer.OpenInteractionCount} open)",
                customer.LastInteractionAtUtc?.ToLocalTime(),
                customer.CreatedAtUtc.ToLocalTime(),
                customer))
            .ToList();

        _customersGrid.DataSource = null;
        _customersGrid.DataSource = rows;
        SizeColumnsToContent(_customersGrid);

        if (keep is Guid id)
            SelectRow(_customersGrid, row => row is CustomerRow customer && customer.Source.Id == id);
        else
            ClearGridSelection(_customersGrid);

        UpdateCustomerActions();
        _customersHint.Text = rows.Count == 0
            ? query.Length == 0
                ? "No customers yet. Choose New customer to add the first profile."
                : "No customers match that search."
            : $"{rows.Count} customer(s). Sales uses the same records.";
    }

    private void BindInteractions(Guid? selectId = null)
    {
        var keep = selectId ?? CurrentInteraction()?.Id;
        var query = _interactionSearchText.Trim();
        var rows = _interactions
            .Where(interaction => Matches(query,
                interaction.CustomerName,
                interaction.Subject,
                interaction.Details,
                interaction.ResolutionNotes,
                interaction.Type,
                DisplayStatus(interaction.Status)))
            .Select(interaction => new InteractionRow(
                interaction.SubmittedAtUtc.ToLocalTime(),
                interaction.CustomerName ?? "Not linked",
                interaction.Type,
                interaction.Subject,
                DisplayStatus(interaction.Status),
                interaction.RecordedByName ?? "Not recorded",
                string.IsNullOrWhiteSpace(interaction.ResolutionNotes) ? "—" : interaction.ResolutionNotes,
                interaction))
            .ToList();

        _interactionsGrid.DataSource = null;
        _interactionsGrid.DataSource = rows;
        SizeColumnsToContent(_interactionsGrid);

        if (keep is Guid id)
            SelectRow(_interactionsGrid, row => row is InteractionRow item && item.Source.Id == id);
        else
            ClearGridSelection(_interactionsGrid);

        UpdateInteractionActions();
        var open = _interactions.Count(interaction => interaction.Status != "Resolved");
        _interactionsHint.Text = rows.Count == 0
            ? query.Length == 0
                ? "No interactions yet. Choose New interaction to record one."
                : "No interactions match that search."
            : $"{rows.Count} interaction(s); {open} still open.";
    }

    private void BindLoyaltyCustomers(Guid? selectId = null)
    {
        _bindingLoyalty = true;
        try
        {
            var keep = selectId ?? CurrentLoyaltyCustomer()?.Id;
            var query = _loyaltySearchText.Trim();
            var rows = _customers
                .Where(customer => Matches(query, customer.Name, customer.Email, customer.Phone))
                .Select(customer => new CustomerRow(
                    customer.Name,
                    customer.Email ?? "—",
                    customer.Phone ?? "—",
                    customer.PointsBalance.ToString("N0"),
                    string.Empty,
                    customer.LastInteractionAtUtc?.ToLocalTime(),
                    customer.CreatedAtUtc.ToLocalTime(),
                    customer))
                .ToList();

            _loyaltyGrid.DataSource = null;
            _loyaltyGrid.DataSource = rows;
            SizeColumnsToContent(_loyaltyGrid);

            if (keep is Guid id)
                SelectRow(_loyaltyGrid, row => row is CustomerRow customer && customer.Source.Id == id);
            else if (rows.Count > 0)
                SelectRow(_loyaltyGrid, _ => true);
            else
                ClearGridSelection(_loyaltyGrid);
        }
        finally
        {
            _bindingLoyalty = false;
        }

        UpdateLoyaltyActions();
    }

    private async Task LoadSelectedLoyaltyAsync()
    {
        var customer = CurrentLoyaltyCustomer();
        if (customer is null)
        {
            _loyalty = null;
            _ledgerGrid.DataSource = null;
            ShowLoyaltySummary(null);
            _loyaltyHint.Text = _customers.Count == 0
                ? "No customers yet. Add a profile from the Customers page first."
                : "Select a customer to see their points history.";
            return;
        }

        _loyaltyHint.Text = $"Loading {customer.Name}'s loyalty…";
        _ledgerGrid.DataSource = null;
        ShowLoyaltySummary(new LoyaltyAccountSummary(customer.Name, customer.Email, customer.Phone, customer.PointsBalance));
        try
        {
            _loyalty = await _api.GetLoyaltyAsync(customer.Id);
            BindLedger();
        }
        catch (Exception exception)
        {
            _loyalty = null;
            _ledgerGrid.DataSource = null;
            ShowLoyaltySummary(new LoyaltyAccountSummary(customer.Name, customer.Email, customer.Phone, customer.PointsBalance));
            _loyaltyHint.Text = exception.Message;
        }

        UpdateLoyaltyActions();
    }

    private void BindLedger()
    {
        if (_loyalty is not { } loyalty)
            return;

        var rows = loyalty.Transactions
            .Select(transaction => new LedgerRow(
                transaction.OccurredAtUtc.ToLocalTime(),
                transaction.Type,
                transaction.Points > 0 ? $"+{transaction.Points:N0}" : transaction.Points.ToString("N0"),
                transaction.BalanceAfter,
                transaction.Source,
                transaction.Reference,
                string.IsNullOrWhiteSpace(transaction.Reason) ? "—" : transaction.Reason,
                transaction.PerformedBy ?? "—"))
            .ToList();

        _ledgerGrid.DataSource = null;
        _ledgerGrid.DataSource = rows;
        SizeColumnsToContent(_ledgerGrid);

        var selected = CurrentLoyaltyCustomer();
        ShowLoyaltySummary(new LoyaltyAccountSummary(
            loyalty.CustomerName, selected?.Email, selected?.Phone, loyalty.Balance,
            loyalty.Transactions.Where(t => t.Type == "Earned").Sum(t => t.Points),
            -loyalty.Transactions.Where(t => t.Type == "Redeemed").Sum(t => t.Points),
            loyalty.Transactions.Count == 0 ? null : loyalty.Transactions.Max(t => t.OccurredAtUtc).ToLocalTime(),
            rows.Count));
        var policy = loyalty.Policy;
        var policyText = policy.EarningEnabled
            ? $"Earning {policy.PointsPerCurrencyUnit:0.####} point(s) per currency unit on completed sales of {policy.MinimumSaleAmount:N2} or more."
            : "Earning is switched off until a policy is recorded in Settings.";
        _loyaltyHint.Text = policyText;
    }

    private static bool Matches(string query, params string?[] values) =>
        query.Length == 0 || values.Any(value =>
            value is not null && value.Contains(query, StringComparison.OrdinalIgnoreCase));

    private static string DisplayStatus(string status) => status switch
    {
        "InProgress" => "In progress",
        _ => status
    };

    private static string NormalizeStatus(string status) => status switch
    {
        "In progress" => "InProgress",
        _ => status
    };

    // ---- Actions ----

    private CustomerProfileSummaryDto? CurrentCustomer() =>
        _customersGrid.CurrentRow?.DataBoundItem is CustomerRow row ? row.Source : null;

    private CustomerProfileSummaryDto? CurrentLoyaltyCustomer() =>
        _loyaltyGrid.CurrentRow?.DataBoundItem is CustomerRow row ? row.Source : null;

    private CustomerInteractionDto? CurrentInteraction() =>
        _interactionsGrid.CurrentRow?.DataBoundItem is InteractionRow row ? row.Source : null;

    private void UpdateCustomerActions()
    {
        var has = CurrentCustomer() is not null;
        _editCustomer.Enabled = has;
        _viewProfile.Enabled = has;
    }

    private void UpdateInteractionActions()
    {
        var interaction = CurrentInteraction();
        _updateInteraction.Enabled = interaction is { Status: not "Resolved" };
    }

    private void UpdateLoyaltyActions()
    {
        var customer = CurrentLoyaltyCustomer();
        var has = customer is not null;
        _adjustPoints.Enabled = has;
        _redeemReward.Enabled = has && _loyalty is { Rewards.Count: > 0 };
        _awardFromSales.Enabled = has;
        _manageRewards.Enabled = true;
        _policy.Enabled = true;
    }

    private void SetAllHints(string text)
    {
        _customersHint.Text = text;
        _interactionsHint.Text = text;
        _loyaltyHint.Text = text;
        _retentionHint.Text = text;
    }

    private void SetHintForPage(string text)
    {
        switch (_activePage)
        {
            case ServicePage.Customers:
                _customersHint.Text = text;
                break;
            case ServicePage.Interactions:
                _interactionsHint.Text = text;
                break;
            case ServicePage.Retention:
                _retentionHint.Text = text;
                break;
            default:
                _loyaltyHint.Text = text;
                break;
        }
    }

    private void ShowLoadError(Exception exception)
    {
        var message = exception.Message;
        if (message.Length > 220) message = message[..220] + "…";
        SetAllHints($"Could not load customer service data. {message}");
    }

    // ---- Customer profile dialog ----

    private void ShowCustomerDialog(CustomerProfileSummaryDto? existing)
    {
        var name = new TextBox { MaxLength = 160, Text = existing?.Name ?? string.Empty };
        var email = new TextBox { MaxLength = 254, Text = existing?.Email ?? string.Empty };
        var phone = new TextBox { MaxLength = 32, Text = existing?.Phone ?? string.Empty };

        var grid = MakeFormGrid(2);
        AddField(grid, MakeField("Full name", name, required: true), 0, 0, span: 2);
        AddField(grid, MakeField("Email", email), 0, 1);
        AddField(grid, MakeField("Phone", phone), 1, 1);

        using var dialog = new EditorDialog(
            existing is null ? "New customer" : "Edit customer profile",
            "Add a name and at least one contact. Sales uses the same profile.",
            existing is null ? "Create customer" : "Save changes",
            grid,
            FieldRowHeight * 2,
            async () =>
            {
                try
                {
                    var request = new CustomerProfileInput(name.Text, email.Text, phone.Text);
                    var saved = existing is null
                        ? await _api.CreateCustomerAsync(request)
                        : await _api.UpdateCustomerAsync(existing.Id, request);
                    await RefreshCustomersAsync();
                    BindCustomers(saved.Id);
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            },
            initializeInputs: () => name.Focus(),
            width: 560);

        dialog.ShowDialog(this);
    }

    private async void ShowProfileDialogAsync(CustomerProfileSummaryDto? summary)
    {
        if (summary is null)
            return;

        SetHintForPage("Loading profile…");
        CustomerProfileDetailDto detail;
        LoyaltySummaryDto loyalty;
        try
        {
            var detailTask = _api.GetCustomerAsync(summary.Id);
            var loyaltyTask = _api.GetLoyaltyAsync(summary.Id);
            await Task.WhenAll(detailTask, loyaltyTask);
            detail = await detailTask;
            loyalty = await loyaltyTask;
        }
        catch (Exception exception)
        {
            SetHintForPage(exception.Message);
            return;
        }

        const int dialogWidth = 940;
        var innerWidth = dialogWidth - Theme.DialogChrome.Pad * 2;
        var profile = detail.Profile;

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };

        var hero = new Panel
        {
            Dock = DockStyle.Top,
            Height = 66,
            BackColor = Palette.BackgroundSecondary.Color
        };
        var pointsChip = new Label
        {
            AutoSize = false,
            Size = new Size(120, 26),
            Location = new Point(innerWidth - 120, 2),
            Font = DetailValueFont,
            ForeColor = Palette.Primary.Color,
            BackColor = MutedFillColor,
            TextAlign = ContentAlignment.MiddleCenter,
            Text = $"{loyalty.Balance:N0} points"
        };
        hero.Controls.Add(new Label
        {
            AutoSize = false,
            Location = Point.Empty,
            Size = new Size(Math.Max(200, innerWidth - 136), 30),
            Font = DetailTitleFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = profile.Name
        });
        hero.Controls.Add(new Label
        {
            AutoSize = false,
            Location = new Point(0, 32),
            Size = new Size(innerWidth, 18),
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = $"{profile.Email ?? "No email"}  ·  {profile.Phone ?? "No phone"}"
        });
        hero.Controls.Add(new Label
        {
            AutoSize = false,
            Location = new Point(0, 48),
            Size = new Size(innerWidth, 18),
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = $"Customer since {profile.CreatedAtUtc.ToLocalTime():d}  ·  {profile.InteractionCount} interaction(s), {profile.OpenInteractionCount} open"
        });
        hero.Controls.Add(pointsChip);

        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var interactionsGrid = new DataGridView();
        StyleGrid(interactionsGrid);
        AddGridColumn(interactionsGrid, nameof(InteractionRow.Submitted), "Submitted", 120, format: "g");
        AddGridColumn(interactionsGrid, nameof(InteractionRow.Type), "Type", 80);
        AddGridColumn(interactionsGrid, nameof(InteractionRow.Subject), "Subject", 220, wrap: true);
        AddGridColumn(interactionsGrid, nameof(InteractionRow.Status), "Status", 90);
        AddGridColumn(interactionsGrid, nameof(InteractionRow.RecordedBy), "Recorded by", 160, wrap: true);
        interactionsGrid.DataSource = detail.Interactions
            .Select(interaction => new InteractionRow(
                interaction.SubmittedAtUtc.ToLocalTime(),
                interaction.CustomerName ?? "Not linked",
                interaction.Type,
                interaction.Subject,
                DisplayStatus(interaction.Status),
                interaction.RecordedByName ?? "Not recorded",
                string.IsNullOrWhiteSpace(interaction.ResolutionNotes) ? "—" : interaction.ResolutionNotes,
                interaction))
            .ToList();
        SizeColumnsToContent(interactionsGrid);
        split.Controls.Add(Section("INTERACTION HISTORY", interactionsGrid), 0, 0);

        var ledger = new DataGridView();
        StyleGrid(ledger);
        AddGridColumn(ledger, nameof(LedgerRow.When), "When", 120, format: "g");
        AddGridColumn(ledger, nameof(LedgerRow.Type), "Type", 80);
        AddGridColumn(ledger, nameof(LedgerRow.Points), "Points", 70);
        AddGridColumn(ledger, nameof(LedgerRow.Balance), "Balance", 70, format: "N0");
        ledger.DataSource = loyalty.Transactions
            .Select(transaction => new LedgerRow(
                transaction.OccurredAtUtc.ToLocalTime(),
                transaction.Type,
                transaction.Points > 0 ? $"+{transaction.Points:N0}" : transaction.Points.ToString("N0"),
                transaction.BalanceAfter,
                transaction.Source,
                transaction.Reference,
                string.IsNullOrWhiteSpace(transaction.Reason) ? "—" : transaction.Reason,
                transaction.PerformedBy ?? "—"))
            .ToList();
        SizeColumnsToContent(ledger);
        split.Controls.Add(Section("POINTS LEDGER", ledger), 0, 1);

        body.Controls.Add(split);
        body.Controls.Add(hero);

        using var dialog = new EditorDialog(
            "Customer profile",
            $"{profile.InteractionCount} interaction(s) and {loyalty.Transactions.Count} points entr{(loyalty.Transactions.Count == 1 ? "y" : "ies")}.",
            "Done",
            body,
            540,
            () => Task.FromResult<string?>(null),
            cancelText: null,
            minimumContentHeight: 560,
            width: dialogWidth);

        dialog.ShowDialog(this);
        SetHintForPage("Profile loaded.");
    }

    private static Panel Section(string heading, DataGridView grid)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = new Padding(0, 0, 0, 6)
        };
        panel.Controls.Add(grid);
        panel.Controls.Add(new Label
        {
            Dock = DockStyle.Top,
            Height = 24,
            Font = DetailSectionFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = heading
        });
        grid.Dock = DockStyle.Fill;
        return panel;
    }

    // ---- Interaction dialogs ----

    private void ShowInteractionDialog()
    {
        if (_customers.Count == 0)
        {
            _interactionsHint.Text = "Add a customer profile first, or record the interaction without a link.";
        }

        var customer = new SelectBox();
        var choices = new List<CustomerChoice> { new(null, "No customer linked") };
        choices.AddRange(_customers.Select(item => new CustomerChoice(item.Id, item.Name)));
        customer.Items.AddRange(choices.ToArray());
        customer.SelectedIndex = 0;

        var type = new SelectBox();
        type.Items.AddRange(new object[] { "Inquiry", "Complaint", "Feedback" });
        type.SelectedIndex = 0;

        var subject = new TextBox { MaxLength = 160 };
        var details = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            MaxLength = 4000,
            Height = 100
        };

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        AddFieldAt(body, "Customer", customer, 0, 0, 260);
        AddFieldAt(body, "Type", type, 276, 0, 260);
        AddFieldAt(body, "Subject", subject, 0, FieldRowHeight, 520);
        AddFieldAt(body, "Details", details, 0, FieldRowHeight * 2, 520, 120);

        using var dialog = new EditorDialog(
            "New interaction",
            "Record what the customer raised and how they reached the branch.",
            "Save interaction",
            body,
            FieldRowHeight * 2 + 148,
            async () =>
            {
                try
                {
                    var created = await _interactionsApi.CreateAsync(
                        new CreateCustomerInteractionRequest(
                            (customer.SelectedItem as CustomerChoice)?.Id,
                            type.SelectedItem?.ToString() ?? "Inquiry",
                            subject.Text,
                            details.Text));
                    await RefreshInteractionsAsync();
                    BindInteractions(created.Id);
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            },
            initializeInputs: () => subject.Focus(),
            width: 600);

        dialog.ShowDialog(this);
    }

    private void ShowInteractionStatusDialog(CustomerInteractionDto? interaction)
    {
        if (interaction is null)
            return;

        if (interaction.Status == "Resolved")
        {
            _interactionsHint.Text = "This interaction is resolved; its record is kept as history.";
            return;
        }

        var status = new SelectBox();
        status.Items.AddRange(new object[] { "Open", "In progress", "Resolved" });
        status.SelectedItem = DisplayStatus(interaction.Status);

        var resolution = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            MaxLength = 2000,
            Height = 100,
            Text = interaction.ResolutionNotes ?? string.Empty
        };

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        body.Controls.Add(new Label
        {
            AutoSize = false,
            Location = new Point(0, 0),
            Size = new Size(540, 40),
            Font = DetailValueFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = $"{interaction.Subject}  ·  {interaction.CustomerName ?? "Not linked"}"
        });
        AddFieldAt(body, "Status", status, 0, 46, 240);
        AddFieldAt(body, "Resolution notes", resolution, 0, 116, 540, 120);

        void UpdateResolutionState()
        {
            var resolved = status.SelectedItem?.ToString() == "Resolved";
            resolution.Enabled = resolved;
            if (!resolved) resolution.Text = string.Empty;
        }

        status.SelectedIndexChanged += (_, _) => UpdateResolutionState();
        UpdateResolutionState();

        using var dialog = new EditorDialog(
            "Update interaction",
            "Open → In progress → Resolved. Resolved records are final.",
            "Save status",
            body,
            260,
            async () =>
            {
                try
                {
                    var updated = await _interactionsApi.UpdateStatusAsync(
                        interaction.Id,
                        NormalizeStatus(status.SelectedItem?.ToString() ?? "Open"),
                        resolution.Text);
                    await RefreshInteractionsAsync();
                    BindInteractions(updated.Id);
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            },
            width: 620);

        dialog.ShowDialog(this);
    }

    // ---- Loyalty dialogs ----

    private void ShowAdjustPointsDialog()
    {
        var customer = CurrentLoyaltyCustomer();
        if (customer is null)
        {
            _loyaltyHint.Text = "Select a customer first.";
            return;
        }

        var points = new NumericUpDown
        {
            Minimum = -1_000_000,
            Maximum = 1_000_000,
            DecimalPlaces = 0,
            ThousandsSeparator = true,
            Value = 0
        };
        var reason = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            MaxLength = 500,
            Height = 90
        };

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        body.Controls.Add(new Label
        {
            AutoSize = false,
            Location = Point.Empty,
            Size = new Size(500, 34),
            Font = DetailValueFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = $"{customer.Name}  ·  current balance {customer.PointsBalance:N0} points"
        });
        AddFieldAt(body, "Points (use a minus sign to deduct)", points, 0, 40, 240);
        AddFieldAt(body, "Reason", reason, 0, 110, 500, 110);

        using var dialog = new EditorDialog(
            "Adjust points",
            "Each change is recorded with the reason and your account.",
            "Record adjustment",
            body,
            // The reason frame ends at 242 px (label 22 + frame 110 from y=110); the body has to
            // be at least that tall or its bottom border is clipped by the dialog.
            250,
            async () =>
            {
                try
                {
                    await _api.AdjustPointsAsync(customer.Id, (int)points.Value, reason.Text);
                    await LoadSelectedLoyaltyAsync();
                    await RefreshCustomersAsync();
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            },
            initializeInputs: () => points.Focus(),
            width: 580);

        dialog.ShowDialog(this);
    }

    private void ShowRedeemDialog()
    {
        var customer = CurrentLoyaltyCustomer();
        if (customer is null || _loyalty is not { } loyalty)
        {
            _loyaltyHint.Text = "Select a customer first.";
            return;
        }

        if (loyalty.Rewards.Count == 0)
        {
            _loyaltyHint.Text = "No active rewards yet. Choose Rewards to add one.";
            return;
        }

        var reward = new SelectBox();
        var choices = loyalty.Rewards.Select(item => new RewardChoice(item.Id,
            $"{item.Name} · {item.PointsCost:N0} points · {TenantCurrencyFormatter.Format(item.DiscountAmount)} off")).ToList();
        reward.Items.AddRange(choices.ToArray());
        reward.SelectedIndex = 0;

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        body.Controls.Add(new Label
        {
            AutoSize = false,
            Location = Point.Empty,
            Size = new Size(500, 34),
            Font = DetailValueFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = $"{loyalty.CustomerName}  ·  available {loyalty.Balance:N0} points"
        });
        AddFieldAt(body, "Reward", reward, 0, 44, 500);

        using var dialog = new EditorDialog(
            "Redeem reward",
            "Points are deducted now; the reward applies to the next sale.",
            "Redeem",
            body,
            110,
            async () =>
            {
                try
                {
                    if (reward.SelectedItem is not RewardChoice selected)
                        return "Choose a reward.";

                    await _api.RedeemRewardAsync(customer.Id, selected.Id);
                    await LoadSelectedLoyaltyAsync();
                    await RefreshCustomersAsync();
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            },
            width: 560);

        dialog.ShowDialog(this);
    }

    private async void ShowRewardsDialog()
    {
        List<LoyaltyRewardDto> rewards;
        try
        {
            rewards = await _api.GetRewardsAsync();
        }
        catch (Exception exception)
        {
            _loyaltyHint.Text = exception.Message;
            return;
        }

        const int dialogWidth = 760;
        const int bodyHeight = 300;
        const int rowHeight = 44;
        const int left = Theme.DialogChrome.Pad;
        const int bodyTop = Theme.DialogChrome.HeaderHeight + 16;
        var innerWidth = dialogWidth - Theme.DialogChrome.Pad * 2;
        var rows = rewards.Select(RewardRow.From).ToList();
        var rowPanels = new List<(Guid Id, Panel Panel)>();
        Guid? selectedRewardId = null;
        using var toolTip = new ToolTip();

        using var dialog = new Form
        {
            Text = "Rewards",
            ClientSize = new Size(dialogWidth, 514)
        };
        Theme.DialogChrome.Prepare(dialog);
        dialog.SuspendLayout();

        var header = Theme.DialogChrome.CreateHeader(
            dialog, "Rewards", "What points can be exchanged for.", dialogWidth);

        var columnTitles = new[] { "Reward", "Points cost", "Discount", "State", "Description" };
        var columnWidths = new[] { 150, 110, 112, 90, innerWidth - 462 };
        var columnLefts = new int[columnWidths.Length];
        for (var index = 1; index < columnWidths.Length; index++)
            columnLefts[index] = columnLefts[index - 1] + columnWidths[index - 1];

        var columnHeader = new Panel
        {
            BackColor = Color.White,
            Location = new Point(left, bodyTop),
            Size = new Size(innerWidth, 40)
        };
        for (var index = 0; index < columnTitles.Length; index++)
        {
            columnHeader.Controls.Add(new Label
            {
                Text = columnTitles[index],
                Font = GridHeaderFont,
                ForeColor = Color.Black,
                BackColor = Color.Transparent,
                AutoSize = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 6, 0),
                Location = new Point(columnLefts[index], 0),
                Size = new Size(columnWidths[index], 39)
            });
        }
        columnHeader.Controls.Add(new Panel
        {
            BackColor = TableLineColor,
            Location = new Point(0, 39),
            Size = new Size(innerWidth, 1)
        });

        var rowsViewport = new Panel
        {
            BackColor = Color.White,
            Location = new Point(left, bodyTop + 40),
            Size = new Size(innerWidth, 170),
            AutoScroll = true
        };

        var hint = new Label
        {
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "Only active rewards can be redeemed. Values are set by your company.",
            Location = new Point(left, bodyTop + 214),
            Size = new Size(innerWidth, 24)
        };

        var add = MakeSecondaryButton("New reward");
        add.Location = new Point(left, bodyTop + 252);
        add.Size = new Size(130, 40);

        var edit = MakeSecondaryButton("Edit selected");
        edit.Location = new Point(left + 138, bodyTop + 252);
        edit.Size = new Size(150, 40);
        edit.Enabled = false;

        var footerDivider = Theme.DialogChrome.CreateDivider(
            dialogWidth, bodyTop + bodyHeight + 16);
        var done = MakePrimaryButton("Done");
        done.Location = new Point(
            dialogWidth - Theme.DialogChrome.Pad - 110,
            dialog.ClientSize.Height - Theme.DialogChrome.Pad - Theme.DialogChrome.ButtonHeight);
        done.Size = new Size(110, Theme.DialogChrome.ButtonHeight);
        done.Click += (_, _) => dialog.Close();

        void SelectReward(Guid id)
        {
            selectedRewardId = id;
            foreach (var rowPanel in rowPanels)
                rowPanel.Panel.BackColor = rowPanel.Id == id
                    ? Color.FromArgb(220, 231, 250)
                    : Color.White;
            edit.Enabled = true;
        }

        void RenderRows()
        {
            rowsViewport.SuspendLayout();
            foreach (Control child in rowsViewport.Controls.Cast<Control>().ToArray())
            {
                rowsViewport.Controls.Remove(child);
                child.Dispose();
            }
            rowsViewport.AutoScrollMinSize = Size.Empty;
            rowPanels.Clear();
            selectedRewardId = null;
            edit.Enabled = false;

            if (rows.Count == 0)
            {
                rowsViewport.Controls.Add(new Label
                {
                    Text = "No rewards yet. Choose New reward to add one.",
                    Font = SubtitleFont,
                    ForeColor = Palette.TextSecondary.Color,
                    BackColor = Color.Transparent,
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Fill
                });
            }
            else
            {
                rowsViewport.AutoScrollMinSize = new Size(0, rows.Count * rowHeight);
                var rowWidth = Math.Max(1, rowsViewport.ClientSize.Width);
                for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
                {
                    var row = rows[rowIndex];
                    var rowPanel = new Panel
                    {
                        BackColor = Color.White,
                        Location = new Point(0, rowIndex * rowHeight),
                        Size = new Size(rowWidth, rowHeight),
                        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                        Cursor = Cursors.Hand
                    };
                    rowPanel.Paint += (_, e) =>
                    {
                        using var pen = new Pen(TableLineColor);
                        e.Graphics.DrawLine(pen, 0, rowPanel.Height - 1,
                            rowPanel.Width, rowPanel.Height - 1);
                    };

                    var values = new[]
                    {
                        row.Name,
                        row.Cost.ToString("N0"),
                        row.Discount,
                        row.State,
                        row.Description
                    };
                    for (var column = 0; column < values.Length; column++)
                    {
                        var cell = new Label
                        {
                            Text = values[column],
                            Font = GridFont,
                            ForeColor = Palette.TextPrimary.Color,
                            BackColor = Color.Transparent,
                            AutoSize = false,
                            AutoEllipsis = true,
                            TextAlign = ContentAlignment.MiddleLeft,
                            Padding = new Padding(12, 0, 6, 0),
                            Location = new Point(columnLefts[column], 0),
                            Size = new Size(columnWidths[column], rowHeight),
                            Cursor = Cursors.Hand
                        };
                        toolTip.SetToolTip(cell, values[column]);
                        cell.Click += (_, _) => SelectReward(row.Source.Id);
                        rowPanel.Controls.Add(cell);
                    }
                    rowPanel.Click += (_, _) => SelectReward(row.Source.Id);
                    rowsViewport.Controls.Add(rowPanel);
                    rowPanels.Add((row.Source.Id, rowPanel));
                }
            }

            rowsViewport.ResumeLayout(true);
        }

        rowsViewport.Resize += (_, _) => RenderRows();
        RenderRows();

        async Task ReloadAsync()
        {
            var refreshed = await _api.GetRewardsAsync();
            rows.Clear();
            rows.AddRange(refreshed.Select(RewardRow.From));
            RenderRows();
        }

        add.Click += (_, _) => ShowRewardEditor(null, ReloadAsync);
        edit.Click += (_, _) =>
        {
            var selected = rows.FirstOrDefault(row => row.Source.Id == selectedRewardId);
            if (selected is null)
            {
                hint.Text = "Select a reward to edit.";
                return;
            }

            ShowRewardEditor(selected.Source, ReloadAsync);
        };

        dialog.Controls.AddRange(new Control[]
        {
            header, columnHeader, rowsViewport, hint, add, edit, footerDivider, done
        });
        dialog.AutoScaleDimensions = new SizeF(96F, 96F);
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        dialog.ResumeLayout(false);
        dialog.PerformLayout();
        dialog.ShowDialog(this);
        await LoadSelectedLoyaltyAsync();
    }

    private void ShowRewardEditor(LoyaltyRewardDto? existing, Func<Task> reloadAsync)
    {
        var name = new TextBox { MaxLength = 120, Text = existing?.Name ?? string.Empty };
        var cost = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 1_000_000,
            DecimalPlaces = 0,
            ThousandsSeparator = true,
            Value = existing?.PointsCost ?? 100
        };
        var discount = new NumericUpDown
        {
            Minimum = 0.01m,
            Maximum = 1_000_000,
            DecimalPlaces = 2,
            ThousandsSeparator = true,
            Value = existing is null || existing.DiscountAmount <= 0 ? 50 : existing.DiscountAmount
        };
        var description = new TextBox { MaxLength = 500, Text = existing?.Description ?? string.Empty };
        var active = new CheckBox
        {
            Text = "Available for redemption",
            Checked = existing?.IsActive ?? true,
            Font = FieldFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = true
        };

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        AddFieldAt(body, "Reward name", name, 0, 0, 500);
        AddFieldAt(body, "Points cost", cost, 0, FieldRowHeight, 180);
        AddFieldAt(body, "Discount value", discount, 200, FieldRowHeight, 180);
        AddFieldAt(body, "Description", description, 0, FieldRowHeight * 2, 500);
        active.Location = new Point(0, FieldRowHeight * 3 + 6);

        body.Controls.Add(active);
        body.Height = FieldRowHeight * 3 + 40;

        using var dialog = new EditorDialog(
            existing is null ? "New reward" : "Edit reward",
            "Set the points cost and the discount a claim takes off a sale.",
            existing is null ? "Create reward" : "Save reward",
            body,
            FieldRowHeight * 3 + 40,
            async () =>
            {
                try
                {
                    var request = new SaveLoyaltyRewardRequest(
                        name.Text,
                        description.Text,
                        (int)cost.Value,
                        discount.Value,
                        active.Checked);
                    if (existing is null)
                        await _api.CreateRewardAsync(request);
                    else
                        await _api.UpdateRewardAsync(existing.Id, request);

                    await reloadAsync();
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            },
            initializeInputs: () => name.Focus(),
            width: 580);

        dialog.ShowDialog(this);
    }

    private async void ShowPolicyDialog()
    {
        LoyaltyPolicyDto policy;
        try
        {
            policy = await _api.GetPolicyAsync();
        }
        catch (Exception exception)
        {
            _loyaltyHint.Text = exception.Message;
            return;
        }

        var enabled = new CheckBox
        {
            Text = "Award points for eligible completed sales",
            Checked = policy.EarningEnabled,
            Font = FieldFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = true
        };
        var rate = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 1000,
            DecimalPlaces = 4,
            Increment = 0.25m,
            ThousandsSeparator = true,
            Value = policy.PointsPerCurrencyUnit
        };
        var minimum = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 100_000_000,
            DecimalPlaces = 2,
            ThousandsSeparator = true,
            Value = policy.MinimumSaleAmount
        };

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        body.Controls.Add(new Label
        {
            AutoSize = false,
            Location = Point.Empty,
            Size = new Size(560, 44),
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.TopLeft,
            Text = "No rate is set. Points are rounded down from each completed sale; a sale earns once."
        });
        enabled.Location = new Point(0, 50);
        body.Controls.Add(enabled);
        AddFieldAt(body, "Points per currency unit", rate, 0, 84, 220);
        AddFieldAt(body, "Minimum sale amount", minimum, 240, 84, 220);
        body.Controls.Add(new Label
        {
            AutoSize = false,
            Location = new Point(0, 174),
            Size = new Size(560, 40),
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.TopLeft,
            Text = string.IsNullOrWhiteSpace(policy.UpdatedBy)
                ? "This policy has not been recorded yet."
                : $"Last updated {policy.UpdatedAtUtc?.ToLocalTime():g} by {policy.UpdatedBy}."
        });

        using var dialog = new EditorDialog(
            "Loyalty settings",
            "The earning policy is recorded, not assumed.",
            "Save settings",
            body,
            220,
            async () =>
            {
                try
                {
                    await _api.SavePolicyAsync(new SaveLoyaltyPolicyRequest(
                        enabled.Checked,
                        rate.Value,
                        minimum.Value));
                    await LoadSelectedLoyaltyAsync();
                    return null;
                }
                catch (Exception exception)
                {
                    return exception.Message;
                }
            },
            width: 620);

        dialog.ShowDialog(this);
    }

    private async Task AwardFromSalesAsync()
    {
        var customer = CurrentLoyaltyCustomer();
        if (customer is null)
        {
            _loyaltyHint.Text = "Select a customer first.";
            return;
        }

        _awardFromSales.Enabled = false;
        _loyaltyHint.Text = "Checking completed sales…";
        try
        {
            var result = await _api.AwardFromSalesAsync(customer.Id);
            await LoadSelectedLoyaltyAsync();
            await RefreshCustomersAsync();
            _loyaltyHint.Text = result.SalesCount == 0
                ? "No new eligible sales. Points were already awarded."
                : $"Awarded {result.AwardedPoints:N0} points from {result.SalesCount} completed sale(s).";
        }
        catch (Exception exception)
        {
            _loyaltyHint.Text = exception.Message;
        }
        finally
        {
            _awardFromSales.Enabled = true;
        }
    }

    private void LogOut()
    {
        using (var confirm = new Theme.ConfirmDialog("ThreadFlow", "Log out",
            "Are you sure you want to log out?", "Log out"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK) return;
        }

        Hide();
        using var welcome = new WelcomeForm();
        if (welcome.ShowDialog() != DialogResult.OK || ApiSession.Current is null)
        {
            Close();
            return;
        }

        var workspace = Program.CreateWorkspaceForCurrentUser();
        workspace.FormClosed += (_, _) => Close();
        workspace.Show();
    }

    // ---- Layout helpers ----

    private static Panel MakeField(string label, Control input, bool required = false)
    {
        var panel = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        var caption = new Label
        {
            Text = required ? $"{label} *" : label,
            Font = FieldLabelFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 22,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var frame = new FieldFrame(input) { Dock = DockStyle.Top, Height = 38 };
        panel.Controls.Add(frame);
        panel.Controls.Add(caption);
        return panel;
    }

    private static void AddFieldAt(
        Panel body,
        string label,
        Control input,
        int x,
        int y,
        int width,
        int frameHeight = 38)
    {
        var panel = MakeField(label, input);
        panel.SetBounds(x, y, width, 22 + frameHeight);
        var frame = panel.Controls.OfType<FieldFrame>().FirstOrDefault();
        if (frame is not null)
            frame.Height = frameHeight;
        body.Controls.Add(panel);
    }

    private static TableLayoutPanel MakeFormGrid(int rows)
    {
        var grid = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = rows,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (var row = 0; row < rows; row++)
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, FieldRowHeight));
        return grid;
    }

    private static void AddField(TableLayoutPanel grid, Control field, int column, int row, int span = 1)
    {
        field.Dock = DockStyle.Fill;
        field.Margin = span > 1
            ? Padding.Empty
            : column == 0 ? new Padding(0, 0, 8, 0) : new Padding(8, 0, 0, 0);
        grid.Controls.Add(field, column, row);
        if (span > 1) grid.SetColumnSpan(field, span);
    }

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

        var buttonRow = new FlowLayoutPanel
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

        var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = BrandTints.iceBlue.Color };
        footer.Controls.Add(table);
        footer.Controls.Add(divider);
        return footer;
    }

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

    private void StyleGrid(DataGridView grid)
    {
        Theme.GridSelection.Enable(grid);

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
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(12, 0, 12, 0);
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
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

        grid.RowHeadersVisible = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

        // Every column is declared by the caller with a readable header. Without this the grid
        // also invents a column for the record's Source field and titles headers with property
        // names, which is where the stray "Source" column came from.
        grid.AutoGenerateColumns = false;

        // Text is never squeezed to fit: a table wider than the page gets a horizontal bar, and
        // rows grow so a wrapped cell shows all of its lines instead of clipping them.
        grid.ScrollBars = ScrollBars.Both;
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        grid.RowTemplate.Height = 40;
        grid.RowTemplate.MinimumHeight = 40;
    }

    private static void AddGridColumn(DataGridView grid, string property, string header, int fillWeight,
        string? format = null, bool wrap = false)
    {
        var style = new DataGridViewCellStyle
        {
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            WrapMode = wrap ? DataGridViewTriState.True : DataGridViewTriState.False
        };
        if (format is not null) style.Format = format;

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = property,
            DataPropertyName = property,
            HeaderText = header,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            FillWeight = fillWeight,
            MinimumWidth = Math.Max(60, TextRenderer.MeasureText(header, GridHeaderFont).Width + 32),
            DefaultCellStyle = style
        });
    }

    private void SizeColumnsToContent(DataGridView grid)
    {
        var scale = DeviceDpi / 96f;
        var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
        var cellFont = grid.DefaultCellStyle.Font ?? grid.Font;
        var cellPadding = grid.DefaultCellStyle.Padding.Horizontal;
        var headerPadding = grid.ColumnHeadersDefaultCellStyle.Padding.Horizontal;

        var slack = (int)Math.Round(16 * scale);
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var unlimited = new Size(int.MaxValue, int.MaxValue);

        foreach (DataGridViewColumn column in grid.Columns)
        {
            var wraps = column.DefaultCellStyle.WrapMode == DataGridViewTriState.True;
            var headerWidth = TextRenderer.MeasureText(column.HeaderText, headerFont, unlimited, flags).Width
                + headerPadding + slack;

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

    private static void SelectRow(DataGridView grid, Func<object, bool> match)
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.DataBoundItem is not { } item || !match(item)) continue;
            row.Selected = true;
            grid.CurrentCell = row.Cells[0];
            Theme.GridSelection.MarkSelected(grid);
            return;
        }

        ClearGridSelection(grid);
    }

    private static void ClearGridSelection(DataGridView grid)
    {
        grid.ClearSelection();
        grid.CurrentCell = null;
    }

    // ---- Window chrome ----

    private const int WmNcLButtonDown = 0xA1;
    private const int HtCaption = 2;
    private const int WmNcHitTest = 0x84;
    private const int HtClient = 1;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13, HtTopRight = 14;
    private const int HtBottom = 15, HtBottomLeft = 16, HtBottomRight = 17;

    private void TopBarMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || e.Clicks != 1)
            return;

        _ = ReleaseCapture();
        _ = SendMessage(Handle, WmNcLButtonDown, HtCaption, 0);
    }

    private void ToggleMaximize()
    {
        UpdateMaximizedBounds(Screen.FromControl(this));
        WindowState = WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized;
    }

    private void UpdateMaximizedBounds(Screen screen)
    {
        var area = screen.WorkingArea;
        MaximizedBounds = new Rectangle(
            area.X - screen.Bounds.X,
            area.Y - screen.Bounds.Y,
            area.Width,
            area.Height);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _captionMaximize.Glyph = WindowState == FormWindowState.Maximized
            ? CaptionGlyph.Restore
            : CaptionGlyph.Maximize;
    }

    protected override CreateParams CreateParams
    {
        get
        {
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

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        radius = Math.Max(1, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2));
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>A rounded bordered frame that holds one input, as in the other workspaces.</summary>
    private sealed class FieldFrame : Panel
    {
        private readonly Control _input;

        public FieldFrame(Control input)
        {
            _input = input;
            BackColor = Palette.BackgroundSecondary.Color;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            input.Font = FieldFont;
            input.BackColor = BackColor;
            input.ForeColor = Palette.TextPrimary.Color;
            switch (input)
            {
                case TextBox textBox:
                    textBox.BorderStyle = BorderStyle.None;
                    // A single-line box is placed by font height in OnLayout, so the text
                    // line can be centred with room under it for the tails of g, j, p, q, y.
                    textBox.AutoSize = false;
                    break;
                case NumericUpDown numeric:
                    numeric.BorderStyle = BorderStyle.None;
                    break;
                case ComboBox combo:
                    combo.FlatStyle = FlatStyle.Flat;
                    break;
            }

            input.Enter += (_, _) => Invalidate();
            input.Leave += (_, _) => Invalidate();
            Click += (_, _) => _input.Focus();
            Controls.Add(input);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);

            var scale = DeviceDpi / 96f;
            var left = (int)Math.Round(10 * scale);
            var right = (int)Math.Round((_input is ComboBox ? 6 : _input is TextBox ? 10 : 4) * scale);

            if (_input is TextBox { Multiline: false } textBox)
            {
                var box = Theme.InputMetrics.SingleLineBox(
                    Width, Height, textBox.Font, DeviceDpi, left, right);
                textBox.SetBounds(box.X, box.Y, box.Width, box.Height);
                return;
            }

            var height = _input.Height;
            _input.SetBounds(
                left,
                Math.Max(0, (Height - height) / 2),
                Math.Max(10, Width - left - right),
                height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var radius = (int)Math.Round(8 * DeviceDpi / 96f);
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = RoundedRectangle(bounds, radius);
            using var fill = new SolidBrush(BackColor);
            g.FillPath(fill, path);

            var focused = _input.ContainsFocus;
            using var pen = new Pen(focused ? Palette.Primary.Color : BrandTints.powderBlue.Color, 1f);
            g.DrawPath(pen, path);
        }
    }

    private static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
        (int)Math.Round(from.R + (to.R - from.R) * amount),
        (int)Math.Round(from.G + (to.G - from.G) * amount),
        (int)Math.Round(from.B + (to.B - from.B) * amount));

    /// <summary>A footer button: filled blue for the main action, outlined for everything else.</summary>
    private sealed class RoundedButton : Button
    {
        private readonly Color _back;
        private readonly Color _hoverBack;
        private readonly Color _pressedBack;
        private readonly Color _text;
        private readonly Color? _border;
        private bool _hover;
        private bool _pressed;

        public RoundedButton(Color back, Color hoverBack, Color pressedBack, Color textColor, Color? border)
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
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent) { _pressed = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            var parentBack = Parent?.BackColor ?? BackColor;
            g.Clear(parentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var radius = (int)Math.Round(8 * DeviceDpi / 96f);
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            var fillColor = !Enabled ? Blend(_back, parentBack, 0.5f)
                : _pressed ? _pressedBack
                : _hover ? _hoverBack
                : _back;
            var textColor = Enabled ? _text : Blend(_text, parentBack, 0.5f);

            using (var path = RoundedRectangle(bounds, radius))
            using (var fill = new SolidBrush(fillColor))
            {
                g.FillPath(fill, path);
                if (_border is { } borderColor)
                {
                    var edge = Enabled ? borderColor : Blend(borderColor, parentBack, 0.5f);
                    using var pen = new Pen(edge, 1f);
                    g.DrawPath(pen, path);
                }
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>The translucent role badge in the blue header bar.</summary>
    private sealed class RolePill : Control
    {
        public RolePill(string text)
        {
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = RoundedRectangle(bounds, bounds.Height / 2))
            using (var fill = new SolidBrush(Color.FromArgb(80, 0, 20, 90)))
            {
                g.FillPath(fill, path);
            }

            TextRenderer.DrawText(g, Text, PillFont, bounds, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    // ---- Row models ----

    private sealed record RewardRow(string Name, int Cost, string Discount, string State,
        string Description, LoyaltyRewardDto Source)
    {
        public static RewardRow From(LoyaltyRewardDto reward) => new(
            reward.Name,
            reward.PointsCost,
            TenantCurrencyFormatter.Format(reward.DiscountAmount),
            reward.IsActive ? "Active" : "Inactive",
            reward.Description ?? "—",
            reward);
    }

    private sealed record CustomerChoice(Guid? Id, string Display)
    {
        public override string ToString() => Display;
    }

    private sealed record RewardChoice(Guid Id, string Display)
    {
        public override string ToString() => Display;
    }
}
