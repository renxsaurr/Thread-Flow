using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme.Colors;

using ConfirmDialog = ThreadFlow.WinForms.Theme.ConfirmDialog;
using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms
{

    /// <summary>
    /// Inventory/Purchasing Staff workspace for the product catalog, suppliers, stock receipts,
    /// purchase orders, stock control and stock history. Every section is a page in this one shell:
    /// blue header bar with search, sidebar navigation and Docker Desktop-style tables. Creating and
    /// editing records happens in focused dialogs instead of forms squeezed under the table.
    /// </summary>
    public sealed partial class InventoryPurchasingForm : Form
    {
        // All sizes below are written for 96 DPI (100% scaling).
        // AutoScaleMode.Dpi scales them up on higher-DPI screens, like the auth screens.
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
        private const int FieldRowHeight = 70;
        private const int AvatarSize = 40;
        private const int AvatarGap = 8;

        // The role shown in the header pill and in the account card.
        private const string AccountRoleLabel = "INVENTORY / PURCHASING";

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
        private static readonly Color OrderedPillBack = Color.FromArgb(219, 234, 254);
        private static readonly Color OrderedPillText = Color.FromArgb(30, 64, 175);
        private static readonly Color PartialPillBack = Color.FromArgb(254, 243, 199);
        private static readonly Color PartialPillText = Color.FromArgb(146, 64, 14);
        private static readonly Color CancelledPillBack = Color.FromArgb(254, 226, 226);
        private static readonly Color CancelledPillText = Color.FromArgb(153, 27, 27);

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
        private static readonly Font FieldLabelFont = new("Segoe UI Semibold", 9F);

        private const string StatusColumn = "Status";

        private readonly InventoryCatalogApiClient _api = new();
        private readonly bool _canTransferBranches;
        private readonly bool _supportsSupplyChain;
        private string OrderApproverLabel => _canTransferBranches ? "Branch Manager" : "Tenant Owner";

        private readonly DataGridView _productsGrid = new();
        private readonly DataGridView _suppliersGrid = new();
        private readonly DataGridView _receiptsGrid = new();
        private readonly DataGridView _ordersGrid = new();
        private readonly DataGridView _stockGrid = new();
        private readonly DataGridView _movementsGrid = new();
        private readonly DataGridView _materialsGrid = new();
        private readonly DataGridView _materialOrdersGrid = new();
        private readonly DataGridView _materialRequestsGrid = new();
        private readonly BranchBadge _branchBadge = new();

        private readonly RoundedButton _refresh = MakeSecondaryButton("Refresh");
        private readonly RoundedButton _newProduct = MakePrimaryButton("New product");
        private readonly RoundedButton _editProduct = MakeSecondaryButton("Edit");
        private readonly RoundedButton _viewProductOffers = MakeSecondaryButton("View supplier offers");
        private readonly RoundedButton _toggleProduct = MakeSecondaryButton("Deactivate");
        private readonly RoundedButton _printSkuLabels = MakeSecondaryButton("Print SKU labels");
        private readonly RoundedButton _newSupplier = MakePrimaryButton("New supplier");
        private readonly RoundedButton _editSupplier = MakeSecondaryButton("Edit");
        private readonly RoundedButton _toggleSupplier = MakeSecondaryButton("Deactivate");
        private readonly RoundedButton _supplierProducts = MakeSecondaryButton("Products and pricing");
        private readonly RoundedButton _newOrder = MakePrimaryButton("New draft");
        private readonly RoundedButton _editOrder = MakeSecondaryButton("Edit draft");
        private readonly RoundedButton _placeOrder = MakeSecondaryButton("Place order");
        private readonly RoundedButton _receiveOrder = MakeSecondaryButton("Receive items");
        private readonly RoundedButton _cancelOrder = MakeSecondaryButton("Cancel order");
        private readonly RoundedButton _setReorderLevel = MakeSecondaryButton("Set reorder level");
        private readonly RoundedButton _adjustStock = MakePrimaryButton("Adjust inventory");
        private readonly RoundedButton _physicalCount = MakeSecondaryButton("Physical count");
        private readonly RoundedButton _returnToSupplier = MakeSecondaryButton("Return to supplier");
        private readonly RoundedButton _transferBranch = MakeSecondaryButton("Transfer branch");
        private readonly RoundedButton _submitOrder = MakeSecondaryButton("Submit for approval");

        private readonly SidebarNavButton _navProducts = new("Products", NavIcon.Products);
        private readonly SidebarNavButton _navSuppliers = new("Suppliers", NavIcon.Suppliers);
        private readonly SidebarNavButton _navReceipts = new("Stock Receipts", NavIcon.Receipts);
        private readonly SidebarNavButton _navOrders = new("Purchase Orders", NavIcon.Orders);
        private readonly SidebarNavButton _navStockControl = new("Stock Control", NavIcon.StockControl);
        private readonly SidebarNavButton _navStockHistory = new("Stock History", NavIcon.StockHistory);
        private readonly SidebarNavButton _navMaterials = new("Materials", NavIcon.Materials);
        private readonly SidebarNavButton _navMaterialRequests = new("Material requests", NavIcon.MaterialRequests);
        private readonly SidebarNavButton _navMaterialOrders = new("Material orders", NavIcon.MaterialOrders);
        private readonly SidebarNavButton _navLogout = new("Log out", NavIcon.LogOut);

        private readonly Panel _topBar = new ResizeEdgePanel();
        private readonly Panel _content = new ResizeEdgePanel();
        private readonly Panel _sidebar = new ResizeEdgePanel();
        private readonly Panel _sidebarEdge = new();
        private readonly HeaderSearchBox _search = new("Search products");
        private readonly CaptionButton _captionMinimize = new(CaptionGlyph.Minimize);
        private readonly CaptionButton _captionMaximize = new(CaptionGlyph.Maximize);
        private readonly CaptionButton _captionClose = new(CaptionGlyph.Close);
        private readonly AvatarButton _avatar = new();

        // The account card that drops down from the avatar in the header.
        private string _accountEmail = string.Empty;
        private ProfilePopup? _profilePopup;
        private long _profileClosedTick;
        private bool _ignoreAvatarClick;

        private readonly Label _title = new();
        private readonly Label _subtitle = new();
        private readonly Panel _pageHost = new();
        private readonly Panel _productsPage = new();
        private readonly Panel _suppliersPage = new();
        private readonly Panel _receiptsPage = new();
        private readonly Panel _ordersPage = new();
        private readonly Panel _stockPage = new();
        private readonly Panel _movementsPage = new();
        private readonly Panel _materialsPage = new();
        private readonly Panel _materialOrdersPage = new();
        private readonly Panel _materialRequestsPage = new();
        private readonly Label _productsHint = new();
        private readonly Label _suppliersHint = new();
        private readonly Label _receiptsHint = new();
        private readonly Label _ordersHint = new();
        private readonly Label _stockHint = new();
        private readonly Label _movementsHint = new();
        private readonly Label _materialsHint = new();
        private readonly Label _materialOrdersHint = new();
        private readonly Label _materialRequestsHint = new();

        // Filters Stock Control down to items that have reached their reorder level.
        private readonly CheckBox _lowStockOnly = new()
        {
            Text = "Low stock only",
            AutoSize = true,
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Cursor = Cursors.Hand
        };

        private List<InventoryProductDto> _products = [];
        private List<InventorySupplierDto> _suppliers = [];
        private List<InventoryBranchDto> _branches = [];
        private List<InventoryStockReceiptDto> _receipts = [];
        private List<InventoryPurchaseOrderDto> _orders = [];
        private List<InventoryStockMovementDto> _movements = [];

        private string _productSearchText = string.Empty;
        private string _supplierSearchText = string.Empty;
        private string _receiptSearchText = string.Empty;
        private string _orderSearchText = string.Empty;
        private string _stockSearchText = string.Empty;
        private string _movementSearchText = string.Empty;
        private string _productsHintText = string.Empty;
        private string _suppliersHintText = string.Empty;
        private string _receiptsHintText = string.Empty;
        private string _ordersHintText = string.Empty;
        private string _stockHintText = string.Empty;
        private string _movementsHintText = string.Empty;
        private string _materialsHintText = string.Empty;
        private string _materialOrdersHintText = string.Empty;
        private string _materialRequestsHintText = string.Empty;

        private InventoryPage _activePage = InventoryPage.Products;
        private long _lastOrderRefreshTick;
        // Staff are assigned to their own branch, so it is shown (not picked) in the page header.
        private InventoryBranchChoice? _selectedBranch;

        private enum InventoryPage
        {
            Products,
            Suppliers,
            Receipts,
            Orders,
            StockControl,
            StockHistory,
            Materials,
            MaterialRequests,
            MaterialOrders
        }

        private enum NavIcon
        {
            Products,
            Suppliers,
            Receipts,
            Orders,
            StockControl,
            StockHistory,
            Materials,
            MaterialRequests,
            MaterialOrders,
            LogOut
        }

        public InventoryPurchasingForm()
        {
            var user = ApiSession.Current?.User
                ?? throw new InvalidOperationException("Sign in before opening the workspace.");
            _canTransferBranches = string.Equals(user.CompanySize, "Medium", StringComparison.OrdinalIgnoreCase);
            _supportsSupplyChain = string.Equals(user.CompanySize, "Small", StringComparison.OrdinalIgnoreCase) ||
                _canTransferBranches;
            _transferBranch.Visible = _canTransferBranches;

            // Apply the shared palette first, then style our own controls the same way the
            // welcome and sign-in screens do.
            Theme.ThreadFlowTheme.Apply(this);

            SuspendLayout();

            _accountEmail = user.Email;
            BuildForm();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            Text = $"ThreadFlow | Inventory and Purchasing | {user.Email}";
            BackColor = Palette.BackgroundSecondary.Color;

            // Borderless window with our own blue header bar (like Docker Desktop).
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
                    var currencyCode = await new TenantCurrencyApiClient().GetCurrencyCodeAsync();
                    TenantCurrencyFormatter.SetCurrencyCode(currencyCode);
                    TenantCurrencyFormatter.ConfigureCurrencyColumn(
                        _productsGrid, nameof(ProductRow.UnitPrice));
                }
                catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException)
                {
                    _productsHintText = "Could not load tenant currency settings; prices use PHP.";
                }

                await RefreshAllAsync();
            };

            // A Branch Manager may decide an order in another session. Coming back to this window
            // reloads the orders that are showing so Place order reflects the new status.
            Activated += async (_, _) =>
            {
                if (Environment.TickCount64 - _lastOrderRefreshTick < 5_000)
                    return;
                _lastOrderRefreshTick = Environment.TickCount64;
                if (_activePage == InventoryPage.Orders)
                    await RefreshOrdersAsync();
                else if (_activePage == InventoryPage.MaterialOrders)
                    await RefreshMaterialOrdersAsync();
            };
        }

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
            _refresh.Click += async (_, _) => await RefreshActiveViewAsync();

            // Branch badge: stock levels and receipts belong to the branch this employee is assigned
            // to, so it is shown read-only in the page header on every page (the Suppliers page shows
            // it too, so the header stays the same shape everywhere). The badge keeps its right edge
            // next to Refresh.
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

            StyleGrid(_productsGrid);
            StyleGrid(_suppliersGrid);
            StyleGrid(_receiptsGrid);
            StyleGrid(_ordersGrid);
            StyleGrid(_stockGrid);
            StyleGrid(_movementsGrid);
            StyleGrid(_materialsGrid);
            StyleGrid(_materialOrdersGrid);
            StyleGrid(_materialRequestsGrid);
            ConfigureProductsGrid();
            ConfigureSuppliersGrid();
            ConfigureReceiptsGrid();
            ConfigureOrdersGrid();
            ConfigureStockGrid();
            ConfigureMovementsGrid();
            ConfigureMaterialsWorkspaceGrids();

            TrackUserSelection(_productsGrid);
            TrackUserSelection(_suppliersGrid);
            TrackUserSelection(_receiptsGrid);
            TrackUserSelection(_ordersGrid);
            TrackUserSelection(_stockGrid);
            TrackUserSelection(_movementsGrid);
            TrackUserSelection(_materialsGrid);
            TrackUserSelection(_materialOrdersGrid);
            TrackUserSelection(_materialRequestsGrid);

            _productsGrid.SelectionChanged += (_, _) => UpdateProductActions();
            _productsGrid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    ShowProductDialog(CurrentProduct());
            };
            _suppliersGrid.SelectionChanged += (_, _) => UpdateSupplierActions();
            _suppliersGrid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    ShowSupplierDialog(CurrentSupplier());
            };
            _receiptsGrid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    ShowSelectedReceiptDetails();
            };
            _ordersGrid.SelectionChanged += (_, _) => UpdateOrderActions();
            _ordersGrid.CellDoubleClick += async (_, e) =>
            {
                if (e.RowIndex >= 0)
                    await ShowOrderDialogAsync(CurrentOrder());
            };
            _stockGrid.SelectionChanged += (_, _) => UpdateStockActions();
            _stockGrid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    ShowSelectedStockDetails();
            };
            _movementsGrid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    ShowSelectedMovementDetails();
            };
            _materialsGrid.SelectionChanged += (_, _) => UpdateMaterialActions();
            _materialOrdersGrid.SelectionChanged += (_, _) => UpdateMaterialOrderActions();
            _materialRequestsGrid.SelectionChanged += (_, _) => UpdateMaterialRequestActions();

            BuildProductsPage();
            BuildSuppliersPage();
            BuildReceiptsPage();
            BuildOrdersPage();
            BuildStockControlPage();
            BuildStockHistoryPage();
            BuildMaterialsWorkspacePages();

            _pageHost.Location = new Point(ContentLeft, HeaderHeight);
            _pageHost.Size = new Size(contentWidth, FormHeight - HeaderHeight);
            _pageHost.BackColor = Palette.BackgroundSecondary.Color;
            _pageHost.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _pageHost.Controls.AddRange([
                _productsPage, _suppliersPage, _receiptsPage, _ordersPage, _stockPage, _movementsPage,
                _materialsPage, _materialOrdersPage, _materialRequestsPage
            ]);

            _content.Controls.AddRange([
                _sidebar, _sidebarEdge, _title, _subtitle, _refresh, _branchBadge,
            headerDivider, _pageHost
            ]);
            _content.Dock = DockStyle.Fill;
            _content.ResumeLayout(false);

            // Order matters for docking: the Fill panel is added first, the top bar after it.
            Controls.Add(_content);
            BuildTopBar();

            ShowPage(InventoryPage.Products);
            UpdateProductActions();
            UpdateSupplierActions();
            UpdateOrderActions();
            UpdateStockActions();
            UpdateMaterialActions();
            UpdateMaterialOrderActions();
            UpdateMaterialRequestActions();
        }

        // ---- Pages ----

        private void BuildProductsPage()
        {
            var card = MakeGridCard(_productsGrid);
            var footer = MakeFooter(
                _productsHint,
                _newProduct, _editProduct, _viewProductOffers, _toggleProduct, _printSkuLabels);

            _newProduct.Size = new Size(130, ButtonHeight);
            _editProduct.Size = new Size(80, ButtonHeight);
            _viewProductOffers.Size = new Size(168, ButtonHeight);
            _viewProductOffers.Visible = _supportsSupplyChain;
            _toggleProduct.Size = new Size(116, ButtonHeight);
            _printSkuLabels.Size = new Size(142, ButtonHeight);

            _newProduct.Click += (_, _) => ShowProductDialog(null);
            _editProduct.Click += (_, _) => ShowProductDialog(CurrentProduct());
            _viewProductOffers.Click += async (_, _) => await ShowProductSupplierOffersAsync();
            _toggleProduct.Click += async (_, _) => await ToggleProductAsync();
            _printSkuLabels.Click += (_, _) => PrintCurrentProductLabels();

            AddPage(_productsPage, card, footer);
        }

        private void BuildSuppliersPage()
        {
            var card = MakeGridCard(_suppliersGrid);
            var footer = MakeFooter(_suppliersHint, _newSupplier, _editSupplier, _toggleSupplier, _supplierProducts);

            _newSupplier.Size = new Size(140, ButtonHeight);
            _editSupplier.Size = new Size(80, ButtonHeight);
            _toggleSupplier.Size = new Size(116, ButtonHeight);
            _supplierProducts.Size = new Size(170, ButtonHeight);

            _newSupplier.Click += (_, _) => ShowSupplierDialog(null);
            _editSupplier.Click += (_, _) => ShowSupplierDialog(CurrentSupplier());
            _toggleSupplier.Click += async (_, _) => await ToggleSupplierAsync();
            _supplierProducts.Click += async (_, _) => await ShowSupplierProductsDialogAsync();

            AddPage(_suppliersPage, card, footer);
        }

        private void BuildReceiptsPage()
        {
            var card = MakeGridCard(_receiptsGrid);
            var footer = MakeFooter(_receiptsHint);

            AddPage(_receiptsPage, card, footer);
        }

        private void BuildOrdersPage()
        {
            var card = MakeGridCard(_ordersGrid);
            var footer = MakeFooter(
                _ordersHint,
                _newOrder, _receiveOrder, _placeOrder, _submitOrder, _editOrder, _cancelOrder);

            _submitOrder.Size = new Size(170, ButtonHeight);
            _newOrder.Size = new Size(120, ButtonHeight);
            _receiveOrder.Size = new Size(130, ButtonHeight);
            _placeOrder.Size = new Size(112, ButtonHeight);
            _editOrder.Size = new Size(100, ButtonHeight);
            _cancelOrder.Size = new Size(124, ButtonHeight);

            _newOrder.Click += async (_, _) => await ShowOrderDialogAsync(null);
            _editOrder.Click += async (_, _) => await ShowOrderDialogAsync(CurrentOrder());
            _placeOrder.Click += async (_, _) => await PlaceOrderAsync();
            _submitOrder.Click += async (_, _) => await SubmitOrderForApprovalAsync();
            _receiveOrder.Click += async (_, _) => await ReceiveOrderAsync();
            _cancelOrder.Click += async (_, _) => await CancelOrderAsync();

            AddPage(_ordersPage, card, footer);
        }

        private void BuildStockControlPage()
        {
            var card = MakeGridCard(_stockGrid);
            var footer = MakeFilterFooter(
                _stockHint, _lowStockOnly,
                _setReorderLevel, _adjustStock, _physicalCount, _returnToSupplier, _transferBranch);

            _setReorderLevel.Size = new Size(140, ButtonHeight);
            _adjustStock.Size = new Size(150, ButtonHeight);
            _physicalCount.Size = new Size(124, ButtonHeight);
            _returnToSupplier.Size = new Size(140, ButtonHeight);
            _returnToSupplier.Visible = _supportsSupplyChain;
            _transferBranch.Size = new Size(128, ButtonHeight);

            _lowStockOnly.CheckedChanged += (_, _) => BindStock();

            _setReorderLevel.Click += async (_, _) => await SetReorderLevelAsync();
            _adjustStock.Click += async (_, _) => await AdjustStockAsync();
            _physicalCount.Click += async (_, _) => await RecordStockCountAsync();
            _returnToSupplier.Click += async (_, _) => await ReturnToSupplierAsync();
            _transferBranch.Click += async (_, _) => await TransferBranchAsync();

            AddPage(_stockPage, card, footer);
        }

        private void BuildStockHistoryPage()
        {
            var card = MakeGridCard(_movementsGrid);
            // Stock adjustments and branch transfers keep their direct Stock Control actions; the
            // Branch Manager approval path applies only to supplier orders.
            var footer = MakeFooter(_movementsHint);

            AddPage(_movementsPage, card, footer);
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
        /// The strip under every table: a short message on the left and that page's actions on the
        /// right (the first button passed in ends up right-most, like Approve in Platform Admin).
        /// </summary>
        private static Panel MakeFooter(Label hint, params RoundedButton[] buttons) =>
            BuildFooter(hint, null, buttons);

        /// <summary>
        /// The same strip as MakeFooter, with a small filter control (for example "Low stock only")
        /// pinned to the right of the hint text.
        /// </summary>
        private static Panel MakeFilterFooter(Label hint, Control filter, params RoundedButton[] buttons) =>
            BuildFooter(hint, filter, buttons);

        private static Panel BuildFooter(Label hint, Control? filter, RoundedButton[] buttons)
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
            if (filter is null)
            {
                table.Controls.Add(hint, 0, 0);
            }
            else
            {
                // The hint keeps the remaining room; the filter keeps its natural width.
                var hintRow = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    ColumnCount = 2,
                    RowCount = 1,
                    BackColor = Palette.BackgroundSecondary.Color,
                    Margin = Padding.Empty,
                    Padding = Padding.Empty
                };
                hintRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                hintRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                hintRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

                filter.Anchor = AnchorStyles.Left;
                filter.Margin = new Padding(0, 0, 4, 0);

                hintRow.Controls.Add(hint, 0, 0);
                hintRow.Controls.Add(filter, 1, 0);
                table.Controls.Add(hintRow, 0, 0);
            }
            table.Controls.Add(buttonRow, 1, 0);

            var divider = new Panel
            {
                Dock = DockStyle.Top,
                Height = 1,
                BackColor = BrandTints.iceBlue.Color
            };

            // Docking runs from the last control added: the divider takes the top edge first,
            // then the table fills what is left.
            footer.Controls.Add(table);
            footer.Controls.Add(divider);
            return footer;
        }

        private static void AddPage(Panel page, Panel card, Panel footer)
        {
            page.Dock = DockStyle.Fill;
            page.BackColor = Palette.BackgroundSecondary.Color;
            page.Visible = false;

            // The Fill card is added first so the footer docks to the bottom before it fills the rest.
            page.Controls.Add(card);
            page.Controls.Add(footer);
        }

        private void ShowPage(InventoryPage page)
        {
            _activePage = page;
            _navProducts.Active = page == InventoryPage.Products;
            _navSuppliers.Active = page == InventoryPage.Suppliers;
            _navReceipts.Active = page == InventoryPage.Receipts;
            _navOrders.Active = page == InventoryPage.Orders;
            _navStockControl.Active = page == InventoryPage.StockControl;
            _navStockHistory.Active = page == InventoryPage.StockHistory;
            _navMaterials.Active = page == InventoryPage.Materials;
            _navMaterialRequests.Active = page == InventoryPage.MaterialRequests;
            _navMaterialOrders.Active = page == InventoryPage.MaterialOrders;

            _productsPage.Visible = page == InventoryPage.Products;
            _suppliersPage.Visible = page == InventoryPage.Suppliers;
            _receiptsPage.Visible = page == InventoryPage.Receipts;
            _ordersPage.Visible = page == InventoryPage.Orders;
            _stockPage.Visible = page == InventoryPage.StockControl;
            _movementsPage.Visible = page == InventoryPage.StockHistory;
            _materialsPage.Visible = page == InventoryPage.Materials;
            _materialRequestsPage.Visible = page == InventoryPage.MaterialRequests;
            _materialOrdersPage.Visible = page == InventoryPage.MaterialOrders;

            // The badge is part of every page header, including the supplier directory.
            _branchBadge.Visible = true;

            switch (page)
            {
                case InventoryPage.Products:
                    _title.Text = "Products";
                    _subtitle.Text = "Product catalog and stock on hand.";
                    _productsGrid.Focus();
                    break;
                case InventoryPage.Suppliers:
                    _title.Text = "Suppliers";
                    _subtitle.Text = "Vendors you purchase stock from.";
                    _suppliersGrid.Focus();
                    break;
                case InventoryPage.Orders:
                    _title.Text = "Purchase orders";
                    _subtitle.Text = "Orders from draft to delivery.";
                    _ordersGrid.Focus();
                    break;
                case InventoryPage.StockControl:
                    _title.Text = "Stock control";
                    _subtitle.Text = "On-hand stock and reorder alerts.";
                    _stockGrid.Focus();
                    break;
                case InventoryPage.StockHistory:
                    _title.Text = "Stock history";
                    _subtitle.Text = "Stock movements at this branch.";
                    _movementsGrid.Focus();
                    break;
                case InventoryPage.Materials:
                    _title.Text = "Materials";
                    _subtitle.Text = "Raw materials for production.";
                    _materialsGrid.Focus();
                    break;
                case InventoryPage.MaterialRequests:
                    _title.Text = "Material requests";
                    _subtitle.Text = "Requests from Manufacturing.";
                    _materialRequestsGrid.Focus();
                    break;
                case InventoryPage.MaterialOrders:
                    _title.Text = "Material purchase orders";
                    _subtitle.Text = "Raw materials from suppliers.";
                    _materialOrdersGrid.Focus();
                    break;
                default:
                    _title.Text = "Stock receipts";
                    _subtitle.Text = "Deliveries against purchase orders.";
                    _receiptsGrid.Focus();
                    break;
            }

            SwitchSearchContext(page);
        }

        private void SwitchSearchContext(InventoryPage page)
        {
            switch (page)
            {
                case InventoryPage.Products:
                    _search.PlaceholderText = "Search products";
                    _search.SetSearchText(_productSearchText);
                    break;
                case InventoryPage.Suppliers:
                    _search.PlaceholderText = "Search suppliers";
                    _search.SetSearchText(_supplierSearchText);
                    break;
                case InventoryPage.Orders:
                    _search.PlaceholderText = "Search purchase orders";
                    _search.SetSearchText(_orderSearchText);
                    break;
                case InventoryPage.StockControl:
                    _search.PlaceholderText = "Search stock";
                    _search.SetSearchText(_stockSearchText);
                    break;
                case InventoryPage.StockHistory:
                    _search.PlaceholderText = "Search stock history";
                    _search.SetSearchText(_movementSearchText);
                    break;
                case InventoryPage.Materials:
                    _search.PlaceholderText = "Search materials";
                    _search.SetSearchText(_materialSearchText);
                    break;
                case InventoryPage.MaterialRequests:
                    _search.PlaceholderText = "Search material requests";
                    _search.SetSearchText(_materialRequestSearchText);
                    break;
                case InventoryPage.MaterialOrders:
                    _search.PlaceholderText = "Search material orders";
                    _search.SetSearchText(_materialOrderSearchText);
                    break;
                default:
                    _search.PlaceholderText = "Search stock receipts";
                    _search.SetSearchText(_receiptSearchText);
                    break;
            }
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
                Font = TopBarBrandFont,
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
                // The search box only filters the page that is currently open.
                switch (_activePage)
                {
                    case InventoryPage.Products:
                        _productSearchText = _search.SearchText;
                        BindProducts();
                        break;
                    case InventoryPage.Suppliers:
                        _supplierSearchText = _search.SearchText;
                        BindSuppliers();
                        break;
                    case InventoryPage.Orders:
                        _orderSearchText = _search.SearchText;
                        BindOrders();
                        break;
                    case InventoryPage.StockControl:
                        _stockSearchText = _search.SearchText;
                        BindStock();
                        break;
                    case InventoryPage.StockHistory:
                        _movementSearchText = _search.SearchText;
                        BindMovements();
                        break;
                    case InventoryPage.Materials:
                        _materialSearchText = _search.SearchText;
                        BindMaterials();
                        break;
                    case InventoryPage.MaterialRequests:
                        _materialRequestSearchText = _search.SearchText;
                        BindMaterialRequests();
                        break;
                    case InventoryPage.MaterialOrders:
                        _materialOrderSearchText = _search.SearchText;
                        BindMaterialOrders();
                        break;
                    default:
                        _receiptSearchText = _search.SearchText;
                        BindReceipts();
                        break;
                }
            };

            // Keep the search box centred in the bar, clear of the brand, the avatar and the window buttons.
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

            // Round avatar with the first letter of the signed-in email, just left of the window buttons.
            _avatar.Text = GetInitial(_accountEmail);
            _avatar.Size = new Size(AvatarSize, AvatarSize);
            _avatar.Location = new Point(
                FormWidth - captionWidth * 3 - AvatarGap - AvatarSize,
                (TopBarHeight - AvatarSize) / 2);
            _avatar.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            // Pressing the avatar while the card is open takes focus away from the card first (which
            // closes it), so remember that here and let the click that follows just close it, not reopen it.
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

            var navItems = new List<SidebarNavButton> { _navProducts };
            if (_supportsSupplyChain)
                navItems.AddRange([_navSuppliers, _navReceipts, _navOrders]);
            navItems.AddRange([_navStockControl, _navStockHistory]);
            if (_supportsSupplyChain)
                navItems.AddRange([_navMaterials, _navMaterialRequests, _navMaterialOrders]);
            for (var i = 0; i < navItems.Count; i++)
            {
                var item = navItems[i];
                item.Location = new Point(0, 16 + i * (NavItemHeight + 4));
                item.Size = new Size(SidebarWidth, NavItemHeight);
                item.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            }

            _navProducts.Click += (_, _) => ShowPage(InventoryPage.Products);
            _navSuppliers.Click += (_, _) => ShowPage(InventoryPage.Suppliers);
            _navReceipts.Click += (_, _) => ShowPage(InventoryPage.Receipts);
            _navOrders.Click += async (_, _) => { ShowPage(InventoryPage.Orders); await RefreshOrdersAsync(); };
            _navStockControl.Click += (_, _) => ShowPage(InventoryPage.StockControl);
            _navStockHistory.Click += (_, _) => ShowPage(InventoryPage.StockHistory);
            _navMaterials.Click += async (_, _) => { ShowPage(InventoryPage.Materials); await RefreshMaterialsAsync(); };
            _navMaterialRequests.Click += async (_, _) => { ShowPage(InventoryPage.MaterialRequests); await RefreshMaterialRequestsAsync(); };
            _navMaterialOrders.Click += async (_, _) => { ShowPage(InventoryPage.MaterialOrders); await RefreshMaterialOrdersAsync(); };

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
            _navLogout.Click += (_, _) => LogOut();

            _sidebar.Controls.AddRange([.. navItems, navDivider, _navLogout]);

            _sidebarEdge.Location = new Point(SidebarWidth, 0);
            _sidebarEdge.Size = new Size(1, FormHeight);
            _sidebarEdge.BackColor = SidebarBackColor; // no visible edge, like Docker Desktop
            _sidebarEdge.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        }

        private static string GetInitial(string email)
        {
            var trimmed = email.Trim();
            return trimmed.Length == 0 ? "?" : char.ToUpperInvariant(trimmed[0]).ToString();
        }

        // Opens the account card under the avatar, lined up with the avatar's right edge.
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

        private static Color Lighten(Color color, float amount) => Color.FromArgb(
            color.R + (int)((255 - color.R) * amount),
            color.G + (int)((255 - color.G) * amount),
            color.B + (int)((255 - color.B) * amount));

        private static bool MatchesSearch(string query, params object?[] fields)
        {
            var terms = query.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length == 0)
                return true;

            var culture = System.Globalization.CultureInfo.CurrentCulture;
            var haystack = string.Join('\n', fields.Select(field => field switch
            {
                null => string.Empty,
                DateTime date => date.ToString("g", culture),
                DateTimeOffset date => date.ToString("g", culture),
                _ => field.ToString() ?? string.Empty
            }));

            // Every word typed must appear somewhere in the row (in any column).
            return terms.All(term => haystack.Contains(term, StringComparison.CurrentCultureIgnoreCase));
        }

        // Grids that the person has actually clicked or typed in. Until then, any row the
        // DataGridView highlights by itself (it picks the first row when first shown) is cleared.
        private readonly HashSet<DataGridView> _userSelectedGrids = [];

        private void TrackUserSelection(DataGridView grid)
        {
            grid.MouseDown += (_, e) =>
            {
                if (grid.HitTest(e.X, e.Y).RowIndex >= 0)
                    _userSelectedGrids.Add(grid);
            };
            grid.KeyDown += (_, _) => _userSelectedGrids.Add(grid);

            void ClearIfUntouched()
            {
                if (!_userSelectedGrids.Contains(grid))
                    ClearGridSelection(grid);
            }

            // The automatic selection happens after the grid is shown/laid out, so clear it
            // once the current message has finished processing.
            void ClearIfUntouchedLater()
            {
                if (grid.IsHandleCreated)
                    grid.BeginInvoke(ClearIfUntouched);
            }

            grid.DataBindingComplete += (_, _) => ClearIfUntouched();
            grid.HandleCreated += (_, _) => ClearIfUntouchedLater();
            grid.VisibleChanged += (_, _) =>
            {
                if (grid.Visible)
                    ClearIfUntouchedLater();
            };
        }

        private static void ClearGridSelection(DataGridView grid)
        {
            // Nothing is highlighted until the person clicks a row.
            grid.ClearSelection();
            grid.CurrentCell = null;
        }

        private void TopBarMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.Clicks != 1)
                return;

            ReleaseCapture();
            _ = SendMessage(Handle, WmNcLButtonDown, HtCaption, 0);
        }

        private void ToggleMaximize()
        {
            UpdateMaximizedBounds(Screen.FromControl(this));
            WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
        }

        // A borderless window would otherwise cover the taskbar when maximized.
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

        private void StyleGrid(DataGridView grid)
        {
            // No row is highlighted until one is clicked, and clicking away drops it.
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
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(12, 0, 12, 0);
            grid.ColumnHeadersHeight = 40;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

            // Every row is white. Only the selected row gets a very light blue tint,
            // so it is still clear which application Approve / Reject will act on.
            // (No AlternatingRowsDefaultCellStyle: alternating rows reuse this same style.)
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

            // Docker Desktop-style header: a line under the whole header row and a short divider
            // between header cells.
            grid.CellPainting += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex].Name == StatusColumn)
                {
                    PaintStatusPill(e);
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
        }

        /// <summary>
        /// Makes sure nothing in the table is ever cut off. Every column fills the available width,
        /// but can never be narrower than its header title and its longest unbreakable piece of
        /// content (a whole email / phone / code, or the longest word of a wrapping column). If the
        /// window is too narrow for that, the table scrolls sideways instead of truncating text.
        /// </summary>
        private void SizeColumnsToContent(DataGridView grid)
        {
            var scale = DeviceDpi / 96f;
            var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
            var cellFont = grid.DefaultCellStyle.Font ?? grid.Font;
            var cellPadding = grid.DefaultCellStyle.Padding.Horizontal;
            var headerPadding = grid.ColumnHeadersDefaultCellStyle.Padding.Horizontal;
            var sortGlyph = (int)Math.Round(14 * scale);

            // The grid draws text with TextRenderer's default side padding and a border, so measure
            // the same way and keep a safety margin. Too small a margin makes the grid show "...".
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

                // Wider content gets proportionally more room, but long notes are capped so they wrap.
                column.FillWeight = Math.Max(1, Math.Min(idealWidth, (int)Math.Round(240 * scale)));
            }
        }

        private void ApplyGridMetrics(DataGridView grid)
        {
            var scale = DeviceDpi / 96f;
            var horizontal = (int)Math.Round(10 * scale);
            var vertical = (int)Math.Round(8 * scale);

            grid.ColumnHeadersHeight = (int)Math.Round(40 * scale);
            grid.RowTemplate.Height = (int)Math.Round(44 * scale);
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(horizontal, 0, horizontal, 0);
            grid.DefaultCellStyle.Padding = new Padding(horizontal, vertical, horizontal, vertical);

            // Column minimum widths are not scaled automatically, so scale them for this screen.
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (column.Tag is int designMinimum)
                {
                    var minimum = (int)Math.Round(designMinimum * scale);

                    // Never let a column get narrower than its own header title:
                    // header text + left/right padding + room for the sort arrow.
                    var headerTextWidth = TextRenderer.MeasureText(
                        column.HeaderText,
                        grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font,
                        new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                    var sortGlyph = (int)Math.Round(14 * scale);
                    var headerMinimum = headerTextWidth + (horizontal * 2) + sortGlyph;

                    column.MinimumWidth = Math.Max(minimum, headerMinimum);
                }
            }
        }

        // ---- Tables ----

        private void ConfigureProductsGrid()
        {
            // Unbreakable values (SKU, prices, numbers) size to their content so they are never cut off.
            // Names and suppliers share the leftover space and wrap onto more lines.
            const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
            const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

            AddGridColumn(_productsGrid, nameof(ProductRow.Sku), "SKU", fit, 100, 80);
            AddGridColumn(_productsGrid, nameof(ProductRow.Name), "Product", fill, 160, 120, wrap: true);
            AddGridColumn(_productsGrid, nameof(ProductRow.Color), "Color", fit, 100, 70);
            AddGridColumn(_productsGrid, nameof(ProductRow.Size), "Size", fit, 100, 60);
            AddGridColumn(_productsGrid, nameof(ProductRow.UnitPrice), "Unit price", fit, 100, 90, format: "C2", alignRight: true);
            AddGridColumn(_productsGrid, nameof(ProductRow.Supplier), "Suppliers", fit, 100, 90);
            if (_productsGrid.Columns[nameof(ProductRow.Supplier)] is { } supplierColumn)
                supplierColumn.Visible = _supportsSupplyChain;
            AddGridColumn(_productsGrid, nameof(ProductRow.OnHand), "On hand", fit, 100, 80, format: "N0", alignRight: true);
            AddGridColumn(_productsGrid, StatusColumn, "Status", fit, 100, 90);
        }

        private void ConfigureSuppliersGrid()
        {
            const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
            const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

            AddGridColumn(_suppliersGrid, nameof(SupplierRow.Name), "Supplier", fill, 140, 110, wrap: true);
            AddGridColumn(_suppliersGrid, nameof(SupplierRow.Contact), "Contact", fill, 110, 100, wrap: true);
            AddGridColumn(_suppliersGrid, nameof(SupplierRow.Email), "Email", fit, 100, 120);
            AddGridColumn(_suppliersGrid, nameof(SupplierRow.Phone), "Phone", fit, 100, 90);
            AddGridColumn(_suppliersGrid, nameof(SupplierRow.Address), "Address", fill, 200, 130, wrap: true);
            AddGridColumn(_suppliersGrid, StatusColumn, "Status", fit, 100, 90);
        }

        private void ConfigureReceiptsGrid()
        {
            const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
            const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

            AddGridColumn(_receiptsGrid, nameof(ReceiptRow.ReceivedAt), "Received", fill, 90, 95, wrap: true, format: "g");
            AddGridColumn(_receiptsGrid, nameof(ReceiptRow.Sku), "SKU", fit, 100, 80);
            AddGridColumn(_receiptsGrid, nameof(ReceiptRow.Product), "Product", fill, 150, 120, wrap: true);
            AddGridColumn(_receiptsGrid, nameof(ReceiptRow.Branch), "Branch", fill, 100, 90, wrap: true);
            AddGridColumn(_receiptsGrid, nameof(ReceiptRow.Supplier), "Supplier", fill, 110, 100, wrap: true);
            AddGridColumn(_receiptsGrid, nameof(ReceiptRow.Quantity), "Quantity", fit, 100, 80, format: "N0", alignRight: true);
            AddGridColumn(_receiptsGrid, nameof(ReceiptRow.Reference), "Reference", fill, 120, 100, wrap: true);
        }

        private void ConfigureOrdersGrid()
        {
            const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
            const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

            AddGridColumn(_ordersGrid, nameof(OrderRow.Number), "Order", fit, 110, 90);
            AddGridColumn(_ordersGrid, nameof(OrderRow.Supplier), "Supplier", fill, 140, 110, wrap: true);
            AddGridColumn(_ordersGrid, StatusColumn, "Status", fit, 130, 110);
            AddGridColumn(_ordersGrid, nameof(OrderRow.Created), "Created", fill, 90, 95, wrap: true, format: "g");
            AddGridColumn(_ordersGrid, nameof(OrderRow.Expected), "Expected", fill, 90, 95, wrap: true, format: "g");
            AddGridColumn(_ordersGrid, nameof(OrderRow.UnitsOrdered), "Units ordered", fit, 100, 100, format: "N0", alignRight: true);
            AddGridColumn(_ordersGrid, nameof(OrderRow.UnitsReceived), "Units received", fit, 100, 105, format: "N0", alignRight: true);
        }

        private void ConfigureStockGrid()
        {
            const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
            const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

            AddGridColumn(_stockGrid, nameof(StockRow.Sku), "SKU", fit, 100, 80);
            AddGridColumn(_stockGrid, nameof(StockRow.Product), "Product", fill, 160, 120, wrap: true);
            AddGridColumn(_stockGrid, nameof(StockRow.Color), "Color", fit, 100, 70);
            AddGridColumn(_stockGrid, nameof(StockRow.Size), "Size", fit, 100, 60);
            AddGridColumn(_stockGrid, nameof(StockRow.OnHand), "On hand", fit, 100, 80, format: "N0", alignRight: true);
            AddGridColumn(_stockGrid, nameof(StockRow.ReorderLevel), "Reorder at", fit, 100, 90, format: "N0", alignRight: true);
            AddGridColumn(_stockGrid, nameof(StockRow.Supplier), "Suppliers", fill, 150, 120, wrap: true);
            AddGridColumn(_stockGrid, StatusColumn, "Status", fit, 100, 90);
        }

        private void ConfigureMovementsGrid()
        {
            const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
            const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

            AddGridColumn(_movementsGrid, nameof(MovementRow.When), "When", fill, 90, 95, wrap: true, format: "g");
            AddGridColumn(_movementsGrid, nameof(MovementRow.Type), "Type", fit, 110, 95, wrap: true);
            AddGridColumn(_movementsGrid, nameof(MovementRow.Sku), "SKU", fit, 100, 80);
            AddGridColumn(_movementsGrid, nameof(MovementRow.Item), "Item", fill, 150, 120, wrap: true);
            AddGridColumn(_movementsGrid, nameof(MovementRow.Branch), "Branch", fill, 100, 90, wrap: true);
            AddGridColumn(_movementsGrid, nameof(MovementRow.Destination), "To branch", fill, 100, 90, wrap: true);
            if (_movementsGrid.Columns[nameof(MovementRow.Destination)] is { } destinationColumn)
                destinationColumn.Visible = _canTransferBranches;
            AddGridColumn(_movementsGrid, nameof(MovementRow.Quantity), "Quantity", fit, 140, 120, alignRight: true);
            AddGridColumn(_movementsGrid, nameof(MovementRow.Change), "Change", fit, 140, 120, alignRight: true);
            AddGridColumn(_movementsGrid, nameof(MovementRow.Reference), "Reference", fill, 120, 100, wrap: true);
            AddGridColumn(_movementsGrid, nameof(MovementRow.Notes), "Notes", fill, 160, 120, wrap: true);
        }

        private static void AddGridColumn(
            DataGridView grid,
            string property,
            string title,
            DataGridViewAutoSizeColumnMode sizeMode,
            float fillWeight,
            int minimumWidth,
            bool wrap = false,
            string? format = null,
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
                MinimumWidth = minimumWidth,
                Tag = minimumWidth,
                SortMode = DataGridViewColumnSortMode.Automatic,
                DefaultCellStyle =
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

        // The Active / Inactive cell is drawn as a small rounded pill instead of plain text.
        private void PaintStatusPill(DataGridViewCellPaintingEventArgs e)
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

        /// <summary>
        /// Pill colours for the Status column: catalog rows show Active/Inactive, purchase orders
        /// show their lifecycle state, so each state gets its own tint.
        /// </summary>
        private static (Color Back, Color Text) StatusPillColors(string status) => status switch
        {
            "Active" or "Received" or "Approved" => (ActivePillBack, ActivePillText),
            "Ordered" => (OrderedPillBack, OrderedPillText),
            "PendingApproval" => (PartialPillBack, PartialPillText),
            "PartiallyReceived" or "Partially received" => (PartialPillBack, PartialPillText),
            "Rejected" or "Cancelled" or "Canceled" => (CancelledPillBack, CancelledPillText),
            _ => (InactivePillBack, InactivePillText)
        };

        private static void SelectRow<T>(DataGridView grid, Func<T, bool> match) where T : class
        {
            var firstVisible = grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
            if (firstVisible is not null)
            {
                foreach (DataGridViewRow row in grid.Rows)
                {
                    if (row.DataBoundItem is T item && match(item))
                    {
                        grid.CurrentCell = row.Cells[firstVisible.Index];
                        row.Selected = true;
                        Theme.GridSelection.MarkSelected(grid);
                        return;
                    }
                }
            }

            ClearGridSelection(grid);
        }

        // ---- Data: loading ----

        private async Task RefreshAllAsync(Guid? selectSupplierId = null)
        {
            await RefreshBranchesAsync();
            await RefreshProductsAsync();
            await RefreshMovementsAsync();
            if (_supportsSupplyChain)
            {
                await RefreshSuppliersAsync(selectSupplierId);
                await RefreshReceiptsAsync();
                await RefreshOrdersAsync();
            }
            else
            {
                _suppliers = [];
                _receipts = [];
                _orders = [];
                BindSuppliers();
                BindReceipts();
                BindOrders();
            }
        }

        private async Task RefreshActiveViewAsync()
        {
            _refresh.Enabled = false;
            try
            {
                switch (_activePage)
                {
                    case InventoryPage.Products:
                        await RefreshProductsAsync();
                        break;
                    case InventoryPage.Suppliers:
                        await RefreshSuppliersAsync();
                        break;
                    case InventoryPage.Orders:
                        await RefreshOrdersAsync();
                        break;
                    case InventoryPage.StockControl:
                        await RefreshProductsAsync();
                        break;
                    case InventoryPage.StockHistory:
                        await RefreshMovementsAsync();
                        break;
                    case InventoryPage.Materials:
                        await RefreshMaterialsAsync();
                        break;
                    case InventoryPage.MaterialOrders:
                        await RefreshMaterialOrdersAsync();
                        break;
                    case InventoryPage.MaterialRequests:
                        await RefreshMaterialRequestsAsync();
                        break;
                    default:
                        await RefreshReceiptsAsync();
                        break;
                }
            }
            finally
            {
                _refresh.Enabled = true;
            }
        }

        private async Task RefreshBranchesAsync()
        {
            try
            {
                _branches = await _api.GetBranchesAsync();

                // Keep the branch the person was already looking at when the list is reloaded;
                // otherwise use the first (normally only) branch they are assigned to.
                var previous = _selectedBranch?.Id;
                var choices = _branches.Select(branch => new InventoryBranchChoice(branch.Id, branch.Name)).ToList();
                _selectedBranch = choices.FirstOrDefault(choice => choice.Id == previous) ?? choices.FirstOrDefault();
                _branchBadge.BranchName = _selectedBranch?.Name;
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load branches", InventoryPage.Products);
            }
        }

        private async Task RefreshProductsAsync(Guid? selectId = null)
        {
            try
            {
                if (_selectedBranch is not { } branch)
                {
                    _products = [];
                    BindProducts();
                    return;
                }

                _products = await _api.GetProductsAsync(branch.Id);
                BindProducts(selectId);
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load products", InventoryPage.Products);
            }
        }

        private async Task RefreshSuppliersAsync(Guid? selectId = null)
        {
            try
            {
                _suppliers = await _api.GetSuppliersAsync();
                BindSuppliers(selectId);
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load suppliers", InventoryPage.Suppliers);
            }
        }

        private async Task RefreshReceiptsAsync()
        {
            try
            {
                if (_selectedBranch is not { } branch)
                {
                    _receipts = [];
                    BindReceipts();
                    return;
                }

                _receipts = await _api.GetReceiptsAsync(branch.Id);
                BindReceipts();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load stock receipts", InventoryPage.Receipts);
            }
        }

        private async Task RefreshOrdersAsync()
        {
            try
            {
                if (_selectedBranch is not { } branch)
                {
                    _orders = [];
                    BindOrders();
                    return;
                }

                _orders = await _api.GetPurchaseOrdersAsync(branch.Id);
                BindOrders();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load purchase orders", InventoryPage.Orders);
            }
        }

        private async Task RefreshMovementsAsync()
        {
            try
            {
                if (_selectedBranch is not { } branch)
                {
                    _movements = [];
                    BindMovements();
                    return;
                }

                _movements = await _api.GetMovementsAsync(branch.Id);
                BindMovements();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load stock history", InventoryPage.StockHistory);
            }
        }

        // ---- Data: binding to the tables ----

        private void RefreshHints()
        {
            _productsHint.Text = _productsHintText;
            _suppliersHint.Text = _suppliersHintText;
            _receiptsHint.Text = _receiptsHintText;
            _ordersHint.Text = _ordersHintText;
            _stockHint.Text = _stockHintText;
            _movementsHint.Text = _movementsHintText;
            _materialsHint.Text = _materialsHintText;
            _materialOrdersHint.Text = _materialOrdersHintText;
            _materialRequestsHint.Text = _materialRequestsHintText;
        }

        private void BindProducts(Guid? selectId = null)
        {
            if (selectId is not null)
                _userSelectedGrids.Add(_productsGrid);
            var keep = selectId ?? (_userSelectedGrids.Contains(_productsGrid) ? CurrentProduct()?.Id : null);
            var query = _productSearchText.Trim();
            var searching = query.Length > 0;

            var rows = _products
                .Where(product => !searching || MatchesSearch(
                    query,
                    product.Sku,
                    product.Name,
                    product.Color,
                    product.Size,
                    TenantCurrencyFormatter.Format(product.UnitPrice),
                    product.SupplierName,
                    product.QuantityOnHand,
                    product.IsActive ? "Active" : "Inactive"))
                .Select(ToProductRow)
                .ToList();

            _productsGrid.DataSource = null;
            _productsGrid.DataSource = rows;
            SizeColumnsToContent(_productsGrid);
            if (keep is Guid id)
                SelectRow<ProductRow>(_productsGrid, row => row.Source.Id == id);
            else
                ClearGridSelection(_productsGrid);

            _productsHintText = _selectedBranch is null
                ? "No available branch was found for this account."
                : searching
                    ? rows.Count == 0
                        ? $"No products match \"{query}\"."
                        : $"Showing {rows.Count} matching product(s). Double-click a row to edit."
                    : rows.Count == 0
                        ? "No products yet. Choose New product to add one."
                        : $"{rows.Count} product(s). Double-click a row to edit.";
            RefreshHints();
            UpdateProductActions();

            // Stock Control shows the same products, so it follows every catalog reload.
            BindStock();
        }

        private void BindSuppliers(Guid? selectId = null)
        {
            if (selectId is not null)
                _userSelectedGrids.Add(_suppliersGrid);
            var keep = selectId ?? (_userSelectedGrids.Contains(_suppliersGrid) ? CurrentSupplier()?.Id : null);
            var query = _supplierSearchText.Trim();
            var searching = query.Length > 0;

            var rows = _suppliers
                .Where(supplier => !searching || MatchesSearch(
                    query,
                    supplier.Name,
                    supplier.ContactName,
                    supplier.Email,
                    supplier.Phone,
                    supplier.Address,
                    supplier.IsActive ? "Active" : "Inactive"))
                .Select(ToSupplierRow)
                .ToList();

            _suppliersGrid.DataSource = null;
            _suppliersGrid.DataSource = rows;
            SizeColumnsToContent(_suppliersGrid);
            if (keep is Guid id)
                SelectRow<SupplierRow>(_suppliersGrid, row => row.Source.Id == id);
            else
                ClearGridSelection(_suppliersGrid);

            _suppliersHintText = searching
                ? rows.Count == 0
                    ? $"No suppliers match \"{query}\"."
                    : $"{rows.Count} matching supplier(s). Double-click to edit."
                : rows.Count == 0
                    ? "No suppliers yet. Choose New supplier to add one."
                    : $"{rows.Count} supplier(s). Double-click a row to edit.";
            RefreshHints();
            UpdateSupplierActions();
        }

        private void BindReceipts()
        {
            var query = _receiptSearchText.Trim();
            var searching = query.Length > 0;

            var rows = _receipts
                .Where(receipt => !searching || MatchesSearch(
                    query,
                    receipt.ReceivedAtUtc.ToLocalTime(),
                    receipt.Sku,
                    receipt.ProductName,
                    receipt.BranchName,
                    receipt.SupplierName,
                    receipt.Quantity,
                    receipt.Reference))
                .Select(ToReceiptRow)
                .ToList();

            _receiptsGrid.DataSource = null;
            _receiptsGrid.DataSource = rows;
            SizeColumnsToContent(_receiptsGrid);
            ClearGridSelection(_receiptsGrid);

            var branchName = _selectedBranch?.Name;
            _receiptsHintText = branchName is null
                ? "No available branch was found for this account."
                : searching
                    ? rows.Count == 0
                        ? $"No stock receipts match \"{query}\"."
                        : $"{rows.Count} matching receipt(s) for {branchName}. Double-click for details."
                    : rows.Count == 0
                        ? $"No stock receipts yet for {branchName}."
                        : $"{rows.Count} stock receipt(s) for {branchName}. Double-click for details.";
            RefreshHints();
        }

        private void BindOrders()
        {
            var query = _orderSearchText.Trim();
            var searching = query.Length > 0;

            var rows = _orders
                .Where(order => !searching || MatchesSearch(
                    query,
                    order.Number,
                    order.SupplierName,
                    order.Status,
                    order.CreatedAtUtc.ToLocalTime(),
                    order.ExpectedAtUtc?.ToLocalTime(),
                    order.Lines.Sum(line => line.QuantityOrdered),
                    order.Lines.Sum(line => line.QuantityReceived)))
                .Select(ToOrderRow)
                .ToList();

            var keep = _userSelectedGrids.Contains(_ordersGrid) ? CurrentOrder()?.Id : null;

            _ordersGrid.DataSource = null;
            _ordersGrid.DataSource = rows;
            SizeColumnsToContent(_ordersGrid);
            if (keep is Guid id)
                SelectRow<OrderRow>(_ordersGrid, row => row.Source.Id == id);
            else
                ClearGridSelection(_ordersGrid);

            _ordersHintText = _selectedBranch is null
                ? "No available branch was found for this account."
                : searching
                    ? rows.Count == 0
                        ? $"No purchase orders match \"{query}\"."
                        : $"{rows.Count} matching order(s). Select one to act on it."
                    : rows.Count == 0
                        ? "No purchase orders yet. Choose New draft to create one."
                        : $"Drafts need {OrderApproverLabel} approval.";
            RefreshHints();
            UpdateOrderActions();
        }

        private void BindStock()
        {
            var query = _stockSearchText.Trim();
            var searching = query.Length > 0;
            var branchName = _selectedBranch?.Name;

            var lowStock = _products
                .Where(product => product.ReorderLevel > 0 && product.QuantityOnHand <= product.ReorderLevel)
                .ToList();
            var source = _lowStockOnly.Checked ? lowStock : _products;

            var rows = source
                .Where(product => !searching || MatchesSearch(
                    query,
                    product.Sku,
                    product.Name,
                    product.Color,
                    product.Size,
                    product.QuantityOnHand,
                    product.ReorderLevel,
                    product.SupplierName,
                    product.IsActive ? "Active" : "Inactive"))
                .Select(ToStockRow)
                .ToList();

            var keep = _userSelectedGrids.Contains(_stockGrid) ? CurrentStock()?.Id : null;

            _stockGrid.DataSource = null;
            _stockGrid.DataSource = rows;
            SizeColumnsToContent(_stockGrid);
            if (keep is Guid id)
                SelectRow<StockRow>(_stockGrid, row => row.Source.Id == id);
            else
                ClearGridSelection(_stockGrid);

            var summary = _lowStockOnly.Checked
                ? lowStock.Count == 0
                    ? $"{branchName} has no items at or below their reorder level."
                    : $"{lowStock.Count} item(s) at or below reorder level."
                : lowStock.Count == 0
                    ? $"{rows.Count} product(s) at {branchName}."
                    : $"{rows.Count} product(s). {lowStock.Count} need reordering.";

            _stockHintText = branchName is null
                ? "No available branch was found for this account."
                : searching
                    ? rows.Count == 0
                        ? $"No stock items match \"{query}\"."
                        : $"{rows.Count} matching item(s). Double-click for details."
                    : summary;
            RefreshHints();
            UpdateStockActions();
        }

        private void BindMovements()
        {
            var query = _movementSearchText.Trim();
            var searching = query.Length > 0;

            var rows = _movements
                .Where(movement => !searching || MatchesSearch(
                    query,
                    movement.OccurredAtUtc.ToLocalTime(),
                    movement.Type,
                    movement.Sku,
                    movement.ItemName,
                    movement.BranchName,
                    movement.DestinationBranchName,
                    movement.Quantity,
                    movement.QuantityChange,
                    movement.UnitOfMeasure,
                    movement.Reference,
                    movement.Notes))
                .Select(ToMovementRow)
                .ToList();

            _movementsGrid.DataSource = null;
            _movementsGrid.DataSource = rows;
            SizeColumnsToContent(_movementsGrid);
            ClearGridSelection(_movementsGrid);

            var branchName = _selectedBranch?.Name;
            _movementsHintText = branchName is null
                ? "No available branch was found for this account."
                : searching
                    ? rows.Count == 0
                        ? $"No stock movements match \"{query}\"."
                        : $"{rows.Count} matching movement(s). Double-click for details."
                    : rows.Count == 0
                        ? $"No stock movements recorded yet for {branchName}."
                        : $"{rows.Count} stock movement(s) for {branchName}. Double-click for details.";
            RefreshHints();
        }

        private static ProductRow ToProductRow(InventoryProductDto product) => new(
            product.Sku,
            product.Name,
            product.Color ?? string.Empty,
            product.Size ?? string.Empty,
            product.UnitPrice,
            FormatSupplierCount(product.SupplierCount),
            product.QuantityOnHand,
            product.IsActive ? "Active" : "Inactive",
            product);

        private static SupplierRow ToSupplierRow(InventorySupplierDto supplier) => new(
            supplier.Name,
            supplier.ContactName ?? string.Empty,
            supplier.Email ?? string.Empty,
            supplier.Phone ?? string.Empty,
            supplier.Address ?? string.Empty,
            supplier.IsActive ? "Active" : "Inactive",
            supplier);

        private static ReceiptRow ToReceiptRow(InventoryStockReceiptDto receipt) => new(
            receipt.ReceivedAtUtc.ToLocalTime(),
            receipt.Sku,
            receipt.ProductName,
            receipt.BranchName,
            string.IsNullOrWhiteSpace(receipt.SupplierName) ? "—" : receipt.SupplierName,
            receipt.Quantity,
            receipt.Reference ?? string.Empty,
            receipt);

        private static OrderRow ToOrderRow(InventoryPurchaseOrderDto order) => new(
            order.Number,
            order.SupplierName,
            order.Status,
            order.CreatedAtUtc.ToLocalTime(),
            order.ExpectedAtUtc?.ToLocalTime(),
            order.Lines.Sum(line => line.QuantityOrdered),
            order.Lines.Sum(line => line.QuantityReceived),
            order);

        private static StockRow ToStockRow(InventoryProductDto product) => new(
            product.Sku,
            product.Name,
            product.Color ?? string.Empty,
            product.Size ?? string.Empty,
            product.QuantityOnHand,
            product.ReorderLevel,
            FormatSupplierCount(product.SupplierCount),
            product.IsActive ? "Active" : "Inactive",
            product);

        private static MovementRow ToMovementRow(InventoryStockMovementDto movement) => new(
            movement.OccurredAtUtc.ToLocalTime(),
            movement.Type,
            movement.Sku,
            movement.ItemName,
            movement.BranchName,
            string.IsNullOrWhiteSpace(movement.DestinationBranchName) ? "—" : movement.DestinationBranchName,
            FormatMovementQuantity(movement.Quantity, movement.UnitOfMeasure),
            FormatMovementChange(movement.QuantityChange, movement.UnitOfMeasure),
            movement.Reference ?? string.Empty,
            movement.Notes ?? string.Empty,
            movement);

        private static string FormatMovementQuantity(decimal quantity, string? unit) =>
            string.IsNullOrWhiteSpace(unit) ? $"{quantity:#,##0.###}" : $"{quantity:#,##0.###} {unit}";

        private static string FormatMovementChange(decimal quantityChange, string? unit) =>
            string.IsNullOrWhiteSpace(unit)
                ? quantityChange.ToString("+#,##0.###;-#,##0.###;0")
                : $"{quantityChange:+#,##0.###;-#,##0.###;0} {unit}";

        // ---- Selection and button state ----

        private InventoryProductDto? CurrentProduct() =>
            (_productsGrid.CurrentRow?.DataBoundItem as ProductRow)?.Source;

        private InventorySupplierDto? CurrentSupplier() =>
            (_suppliersGrid.CurrentRow?.DataBoundItem as SupplierRow)?.Source;

        private InventoryPurchaseOrderDto? CurrentOrder() =>
            (_ordersGrid.CurrentRow?.DataBoundItem as OrderRow)?.Source;

        private InventoryProductDto? CurrentStock() =>
            (_stockGrid.CurrentRow?.DataBoundItem as StockRow)?.Source;

        private void UpdateOrderActions()
        {
            var order = CurrentOrder();
            var editable = order?.Status is "Draft" or "Rejected" or "PendingApproval" or "Approved";
            var submittable = order?.Status is "Draft" or "Rejected";
            var approved = order?.Status == "Approved";
            var isReceivable = order is not null && order.Status is "Ordered" or "PartiallyReceived";

            _newOrder.Enabled = _selectedBranch is not null;
            _editOrder.Enabled = editable;
            _submitOrder.Enabled = submittable;
            _placeOrder.Enabled = approved;
            _receiveOrder.Enabled = isReceivable;
            _cancelOrder.Enabled = order is not null && order.Status is not ("Received" or "Cancelled");
        }

        private void UpdateStockActions()
        {
            var canAdjust = _selectedBranch is not null && CurrentStock() is not null;
            _setReorderLevel.Enabled = canAdjust;
            _adjustStock.Enabled = canAdjust;
            _physicalCount.Enabled = canAdjust;
            _returnToSupplier.Enabled = canAdjust;
            _transferBranch.Visible = _canTransferBranches;
            _transferBranch.Enabled = _canTransferBranches && canAdjust;
        }

        private void PrintCurrentProductLabels()
        {
            // The button is disabled without a selection, so there is nothing to explain here.
            if (CurrentProduct() is not { } product)
                return;

            var quantity = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 500,
                Value = 1,
                ThousandsSeparator = true
            };

            var form = MakeFormGrid(2);
            AddField(form, MakeField("Number of labels", quantity, required: true), 0, 0, span: 2);
            AddField(form, MakeHintPanel(
                "Each label includes the SKU, product name, color, size, and selling price."), 0, 1, span: 2);

            var labelsToPrint = 1;

            Task<string?> SaveAsync()
            {
                labelsToPrint = decimal.ToInt32(quantity.Value);
                return Task.FromResult<string?>(null);
            }

            using var dialog = new EditorDialog(
                "Products",
                "Print SKU labels",
                $"{product.Sku} — {product.Name}",
                "Print labels",
                form,
                2 * FieldRowHeight,
                SaveAsync);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                using var document = new PrintDocument { DocumentName = $"SKU labels — {product.Sku}" };
                if (!document.PrinterSettings.IsValid)
                {
                    MessageBox.Show(this, "No printer is configured on this computer.", "Print SKU labels", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                var remaining = labelsToPrint;
                document.BeginPrint += (_, _) => remaining = labelsToPrint;
                document.DefaultPageSettings.Margins = new Margins(LabelMargin, LabelMargin, LabelMargin, LabelMargin);
                document.PrintPage += (_, e) =>
                {
                    var graphics = e.Graphics;
                    if (graphics is null)
                    {
                        e.Cancel = true;
                        return;
                    }
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    var printed = Math.Min(remaining, LabelsPerPage(e.MarginBounds));
                    DrawSkuLabelSheet(graphics, e.MarginBounds, product, printed);
                    remaining -= printed;
                    e.HasMorePages = remaining > 0;
                };

                // Show the sheet as it will print before any paper is used.
                using (var preview = new LabelPreviewDialog(document, product, labelsToPrint))
                {
                    if (preview.ShowDialog(this) != DialogResult.OK)
                        return;
                }

                using var printDialog = new PrintDialog
                {
                    Document = document,
                    UseEXDialog = true,
                    AllowPrintToFile = false,
                    AllowSelection = false,
                    AllowSomePages = false
                };
                if (printDialog.ShowDialog(this) != DialogResult.OK)
                    return;

                document.Print();
                _productsHintText = $"Sent {labelsToPrint} label(s) for {product.Sku} to the printer.";
                RefreshHints();
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, exception.Message, "Could not prepare SKU labels", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---- SKU labels ----

        // Three labels across the printable width and as many rows as fit. The preview and the
        // printer both read these figures, so the sheet shown is the sheet that comes out.
        private const int LabelColumns = 3;
        private const int LabelHeight = 108;
        private const int LabelMargin = 24;

        // Type and spacing inside one label, in the printer's hundredths of an inch. Fonts are
        // built in those same units rather than in points, so the preview and the printer draw
        // text at the same physical size and the preview can render it at any resolution crisply.
        private const int LabelInset = 9;
        private const int LabelBandHeight = 32;
        private const float LabelSkuSize = 15f;
        private const float LabelPriceSize = 14f;
        private const float LabelNameSize = 12.5f;
        private const float LabelDetailSize = 11f;

        private static Font LabelFont(float size, FontStyle style, string family = "Segoe UI") =>
            new(family, size, style, GraphicsUnit.Pixel);

        private static int LabelsPerPage(Rectangle bounds) =>
            LabelColumns * Math.Max(1, bounds.Height / LabelHeight);

        /// <summary>The sheet minus its margins, in hundredths of an inch, as a page will use it.</summary>
        private static Rectangle PrintableBounds(PageSettings settings)
        {
            var page = settings.Bounds;
            var margins = settings.Margins;
            return new Rectangle(
                page.Left + margins.Left,
                page.Top + margins.Top,
                Math.Max(1, page.Width - margins.Left - margins.Right),
                Math.Max(1, page.Height - margins.Top - margins.Bottom));
        }

        /// <summary>
        /// Draws one sheet of SKU labels into the given rectangle. Every measure is in the
        /// printer's hundredths of an inch, which is also the unit the preview page is drawn in.
        /// </summary>
        private static void DrawSkuLabelSheet(Graphics graphics, Rectangle bounds, InventoryProductDto product, int labels)
        {
            if (labels <= 0)
                return;

            var labelWidth = bounds.Width / LabelColumns;
            using var border = new Pen(TableHeaderLineColor, 1f);
            using var bandBrush = new SolidBrush(Color.FromArgb(240, 244, 252));
            using var skuFont = LabelFont(LabelSkuSize, FontStyle.Bold);
            using var priceFont = LabelFont(LabelPriceSize, FontStyle.Bold);
            using var nameFont = LabelFont(LabelNameSize, FontStyle.Regular, "Segoe UI Semibold");
            using var detailFont = LabelFont(LabelDetailSize, FontStyle.Regular);
            using var detailBrush = new SolidBrush(Color.FromArgb(92, 99, 112));
            using var left = new StringFormat
            {
                FormatFlags = StringFormatFlags.NoWrap,
                Trimming = StringTrimming.EllipsisCharacter,
                HotkeyPrefix = HotkeyPrefix.None,
                LineAlignment = StringAlignment.Center
            };
            using var right = (StringFormat)left.Clone();
            right.Alignment = StringAlignment.Far;

            var variation = string.Join(" · ", new[] { product.Color, product.Size }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var price = TenantCurrencyFormatter.Format(product.UnitPrice);
            var priceWidth = (int)Math.Ceiling(graphics.MeasureString(price, priceFont, int.MaxValue, left).Width) + 4;

            for (var index = 0; index < labels; index++)
            {
                // Gutters keep neighbouring labels from reading as one block on the sheet.
                var rect = new Rectangle(
                    bounds.Left + (index % LabelColumns) * labelWidth + 6,
                    bounds.Top + (index / LabelColumns) * LabelHeight + 6,
                    labelWidth - 12,
                    LabelHeight - 12);
                var band = new Rectangle(rect.X, rect.Y, rect.Width, LabelBandHeight);
                graphics.FillRectangle(bandBrush, band);
                graphics.DrawRectangle(border, rect);
                graphics.DrawLine(border, band.Left, band.Bottom, band.Right, band.Bottom);

                // The price reserves exactly the room its digits need on the right of the band,
                // so a wide amount can never run into the SKU or be clipped by the border.
                var priceBox = new Rectangle(band.Right - LabelInset - priceWidth, band.Y, priceWidth, band.Height);
                var skuBox = new Rectangle(band.X + LabelInset, band.Y,
                    Math.Max(1, priceBox.Left - 8 - (band.X + LabelInset)), band.Height);
                graphics.DrawString(product.Sku, skuFont, Brushes.Black, skuBox, left);
                graphics.DrawString(price, priceFont, Brushes.Black, priceBox, right);

                var nameBox = new Rectangle(rect.X + LabelInset, rect.Y + LabelBandHeight + 8,
                    rect.Width - LabelInset * 2, 24);
                graphics.DrawString(product.Name, nameFont, Brushes.Black, nameBox, left);

                if (variation.Length > 0)
                {
                    var variationBox = new Rectangle(rect.X + LabelInset, nameBox.Bottom + 2,
                        rect.Width - LabelInset * 2, 22);
                    graphics.DrawString(variation, detailFont, detailBrush, variationBox, left);
                }
            }
        }

        private void UpdateProductActions()
        {
            var product = CurrentProduct();
            _editProduct.Enabled = product is not null;
            _viewProductOffers.Enabled = product is not null;
            _toggleProduct.Enabled = product is not null;
            _printSkuLabels.Enabled = product is not null;
            _toggleProduct.Text = product is { IsActive: false } ? "Reactivate" : "Deactivate";
        }

        private static string FormatSupplierCount(int count) => count switch
        {
            0 => "0 suppliers",
            1 => "1 supplier",
            _ => $"{count} suppliers"
        };

        private void UpdateSupplierActions()
        {
            var supplier = CurrentSupplier();
            _editSupplier.Enabled = supplier is not null;
            _toggleSupplier.Enabled = supplier is not null;
            _supplierProducts.Enabled = supplier is { IsActive: true };
            _toggleSupplier.Text = supplier is { IsActive: false } ? "Reactivate" : "Deactivate";
        }

        // ---- Actions ----

        private async Task ToggleProductAsync()
        {
            if (CurrentProduct() is not { } product)
                return;

            if (product.IsActive)
            {
                var answer = MessageBox.Show(
                    this,
                    $"Deactivate {product.Sku} — {product.Name}?\r\n\r\n" +
                    "Deactivating keeps the product on record, so existing sales stay intact. " +
                    "You can reactivate it at any time.",
                    "Confirm deactivation",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                    return;
            }

            _toggleProduct.Enabled = false;
            try
            {
                await _api.SetProductStatusAsync(product.Id, !product.IsActive);
                await RefreshProductsAsync(product.Id);
                _productsHintText = product.IsActive ? "Product deactivated." : "Product reactivated.";
                RefreshHints();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Inventory request failed", InventoryPage.Products);
            }
            finally
            {
                UpdateProductActions();
            }
        }

        private async Task ToggleSupplierAsync()
        {
            if (CurrentSupplier() is not { } supplier)
                return;

            if (supplier.IsActive)
            {
                var answer = MessageBox.Show(
                    this,
                    $"Deactivate {supplier.Name}?\r\n\r\n" +
                    "Deactivating keeps the supplier's links to existing products. " +
                    "You can reactivate it at any time.",
                    "Confirm deactivation",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                    return;
            }

            _toggleSupplier.Enabled = false;
            try
            {
                await _api.SetSupplierStatusAsync(supplier.Id, !supplier.IsActive);
                await RefreshAllAsync(supplier.Id);
                _suppliersHintText = supplier.IsActive ? "Supplier deactivated." : "Supplier reactivated.";
                RefreshHints();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Inventory request failed", InventoryPage.Suppliers);
            }
            finally
            {
                UpdateSupplierActions();
            }
        }

        private void ShowSelectedReceiptDetails()
        {
            if (_receiptsGrid.CurrentRow?.DataBoundItem is not ReceiptRow row)
                return;

            var receipt = row.Source;
            MessageBox.Show(this,
                $"Received: {receipt.ReceivedAtUtc.ToLocalTime():f}\r\n" +
                $"SKU: {receipt.Sku}\r\n" +
                $"Product: {receipt.ProductName}\r\n" +
                $"Branch: {receipt.BranchName}\r\n" +
                $"Supplier: {(string.IsNullOrWhiteSpace(receipt.SupplierName) ? "Unspecified" : receipt.SupplierName)}\r\n" +
                $"Quantity: {receipt.Quantity}\r\n" +
                $"Reference: {(string.IsNullOrWhiteSpace(receipt.Reference) ? "None" : receipt.Reference)}\r\n" +
                $"Receipt ID: {receipt.Id}",
                "Stock receipt details", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---- Dialogs (create / edit / receive) ----

        private void ShowProductDialog(InventoryProductDto? existing)
        {
            var isNew = existing is null;
            var sku = new TextBox { MaxLength = 48, Text = existing?.Sku ?? string.Empty };
            var name = new TextBox { MaxLength = 160, Text = existing?.Name ?? string.Empty };
            var color = new TextBox { MaxLength = 48, Text = existing?.Color ?? string.Empty };
            var size = new TextBox { MaxLength = 32, Text = existing?.Size ?? string.Empty };
            var price = new NumericUpDown
            {
                DecimalPlaces = 2,
                ThousandsSeparator = true,
                Minimum = 0,
                Maximum = 999999999999999999m
            };
            price.Value = existing is null
                ? 0
                : Math.Min(price.Maximum, Math.Max(price.Minimum, existing.UnitPrice));
            var form = MakeFormGrid(3);
            AddField(form, MakeField("SKU", sku, required: true), 0, 0);
            AddField(form, MakeField(TenantCurrencyFormatter.FieldLabel("Unit price"), price), 1, 0);
            AddField(form, MakeField("Product name", name, required: true), 0, 1, span: 2);
            AddField(form, MakeField("Color", color), 0, 2);
            AddField(form, MakeField("Size", size), 1, 2);

            async Task<string?> SaveAsync()
            {
                if (string.IsNullOrWhiteSpace(sku.Text) || string.IsNullOrWhiteSpace(name.Text))
                    return "SKU and product name are required.";

                try
                {
                    var request = new SaveInventoryProductRequest(
                        sku.Text.Trim(),
                        name.Text.Trim(),
                        color.Text.Trim(),
                        size.Text.Trim(),
                        price.Value,
                        existing?.SupplierId);
                    var saved = await _api.SaveProductAsync(existing?.Id, request);
                    await RefreshProductsAsync(saved.Id);
                    _productsHintText = $"Saved {saved.Sku} — {saved.Name}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                isNew ? "New product" : "Edit product",
                isNew ? "New product" : "Edit product",
                isNew ? "Enter the product details and save." : "Update the product details and save.",
                "Save product",
                form,
                3 * FieldRowHeight,
                SaveAsync);
            dialog.ShowDialog(this);
        }

        private async Task ShowProductSupplierOffersAsync()
        {
            if (CurrentProduct() is not { } product)
                return;

            try
            {
                var offers = await _api.GetProductSupplierOffersAsync(product.Id);
                var grid = new DataGridView();
                StyleGrid(grid);
                AddGridColumn(grid, nameof(ProductSupplierOfferRow.Supplier), "Supplier", DataGridViewAutoSizeColumnMode.Fill, 180, 140, wrap: true);
                AddGridColumn(grid, nameof(ProductSupplierOfferRow.UnitCost), "Quoted unit cost", DataGridViewAutoSizeColumnMode.AllCells, 130, 125, format: "C2", alignRight: true);
                AddGridColumn(grid, nameof(ProductSupplierOfferRow.UpdatedAt), "Price updated", DataGridViewAutoSizeColumnMode.AllCells, 140, 130, format: "g");
                grid.DataSource = offers.Select(item => new ProductSupplierOfferRow(
                    item.SupplierName, item.UnitCost, item.UpdatedAtUtc.ToLocalTime())).ToList();
                ClearGridSelection(grid);

                var body = new Panel
                {
                    BackColor = Palette.BackgroundSecondary.Color,
                    Size = new Size(552, 190)
                };
                grid.Dock = DockStyle.Fill;
                body.Controls.Add(grid);

                Task<string?> DoneAsync() => Task.FromResult<string?>(null);
                using var dialog = new EditorDialog(
                    "Supplier offers",
                    $"Suppliers for {product.Sku}",
                    $"{offers.Count} linked supplier(s). Manage them on the Suppliers page.",
                    "Done",
                    body,
                    190,
                    DoneAsync);
                dialog.ShowDialog(this);
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, exception.Message, "Could not load supplier offers", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowSupplierDialog(InventorySupplierDto? existing)
        {
            var isNew = existing is null;
            var name = new TextBox { MaxLength = 160, Text = existing?.Name ?? string.Empty };
            var contact = new TextBox { MaxLength = 160, Text = existing?.ContactName ?? string.Empty };
            var phone = new TextBox { MaxLength = 32, Text = existing?.Phone ?? string.Empty };
            var email = new TextBox { MaxLength = 254, Text = existing?.Email ?? string.Empty };
            var address = new TextBox { MaxLength = 300, Text = existing?.Address ?? string.Empty };

            var form = MakeFormGrid(4);
            AddField(form, MakeField("Supplier name", name, required: true), 0, 0, span: 2);
            AddField(form, MakeField("Contact name", contact), 0, 1);
            AddField(form, MakeField("Phone", phone), 1, 1);
            AddField(form, MakeField("Email", email), 0, 2, span: 2);
            AddField(form, MakeField("Address", address), 0, 3, span: 2);

            async Task<string?> SaveAsync()
            {
                if (string.IsNullOrWhiteSpace(name.Text))
                    return "Supplier name is required.";

                try
                {
                    var request = new SaveInventorySupplierRequest(
                        name.Text.Trim(),
                        contact.Text.Trim(),
                        email.Text.Trim(),
                        phone.Text.Trim(),
                        address.Text.Trim());
                    var saved = await _api.SaveSupplierAsync(existing?.Id, request);

                    // Supplier names also appear on products and receipts, so everything is reloaded.
                    await RefreshAllAsync(saved.Id);
                    _suppliersHintText = $"Saved supplier {saved.Name}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                isNew ? "New supplier" : "Edit supplier",
                isNew ? "New supplier" : "Edit supplier",
                isNew ? "Enter the supplier details and save." : "Update the supplier details and save.",
                "Save supplier",
                form,
                4 * FieldRowHeight,
                SaveAsync);
            dialog.ShowDialog(this);
        }

        private async Task ShowSupplierProductsDialogAsync()
        {
            if (CurrentSupplier() is not { IsActive: true } supplier)
                return;

            List<InventorySupplierProductDto> linked;
            try
            {
                linked = await _api.GetSupplierProductsAsync(supplier.Id);
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load supplier products", InventoryPage.Suppliers);
                return;
            }

            var grid = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoGenerateColumns = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false
            };
            StyleGrid(grid);
            grid.ReadOnly = true;
            AddGridColumn(grid, nameof(SupplierProductEditRow.Sku), "SKU",
                DataGridViewAutoSizeColumnMode.AllCells, 100, 75);
            AddGridColumn(grid, nameof(SupplierProductEditRow.Product), "Product",
                DataGridViewAutoSizeColumnMode.Fill, 160, 100, wrap: true);
            AddGridColumn(grid, nameof(SupplierProductEditRow.UnitCost), "Quoted unit cost",
                DataGridViewAutoSizeColumnMode.AllCells, 120, 105, format: "C2", alignRight: true);
            AddGridColumn(grid, nameof(SupplierProductEditRow.ProductId), "Product id",
                DataGridViewAutoSizeColumnMode.None, 2, 2);
            var linkedRows = linked.Select(item => new SupplierProductEditRow(
                item.ProductId, item.Sku, FormatProductName(item.ProductName, item.Color, item.Size), item.UnitCost)).ToList();

            void BindRows()
            {
                grid.DataSource = null;
                grid.DataSource = linkedRows.ToList();
                if (grid.Columns[nameof(SupplierProductEditRow.ProductId)] is { } idColumn)
                    idColumn.Visible = false;
                if (grid.Columns[nameof(SupplierProductEditRow.Sku)] is { } skuColumn)
                    skuColumn.ReadOnly = true;
                if (grid.Columns[nameof(SupplierProductEditRow.Product)] is { } productColumn)
                    productColumn.ReadOnly = true;
                if (grid.Columns[nameof(SupplierProductEditRow.UnitCost)] is { } costColumn)
                    costColumn.ReadOnly = true;
                if (grid.Columns[nameof(SupplierProductEditRow.ProductId)] is { } hiddenIdColumn)
                    hiddenIdColumn.ReadOnly = true;
            }

            var productChoices = _products
                .Where(item => item.IsActive || linkedRows.Any(row => row.ProductId == item.Id))
                .OrderBy(item => item.Name)
                .Select(item => new ProductChoice(item.Id, FormatProductName(item.Name, item.Color, item.Size), item.SupplierId))
                .ToList();
            var product = new SelectBox { DropDownStyle = ComboBoxStyle.DropDownList };
            product.DataSource = productChoices;
            product.DisplayMember = nameof(ProductChoice.Label);
            product.ValueMember = nameof(ProductChoice.Id);
            var unitCost = new NumericUpDown
            {
                DecimalPlaces = 2,
                ThousandsSeparator = true,
                Minimum = 0,
                Maximum = 100000000
            };
            var saveProductPrice = MakeSecondaryButton("Add product");
            saveProductPrice.Size = new Size(140, ButtonHeight);
            var remove = MakeSecondaryButton("Remove product");
            remove.Size = new Size(145, ButtonHeight);
            void SyncPriceEditor(Guid? selectedProductId = null)
            {
                if (selectedProductId is Guid id && product.IsHandleCreated)
                    product.SelectedValue = id;
                var choice = product.SelectedItem as ProductChoice;
                var existingPrice = choice is null
                    ? null
                    : linkedRows.FirstOrDefault(row => row.ProductId == choice.Id);
                unitCost.Value = existingPrice is null
                    ? 0
                    : Math.Clamp(existingPrice.UnitCost, unitCost.Minimum, unitCost.Maximum);
                saveProductPrice.Text = existingPrice is null ? "Add product" : "Update price";
                remove.Enabled = existingPrice is not null;
            }

            product.SelectionChangeCommitted += (_, _) => SyncPriceEditor();
            grid.SelectionChanged += (_, _) =>
            {
                if (grid.CurrentRow?.DataBoundItem is SupplierProductEditRow selected)
                    SyncPriceEditor(selected.ProductId);
            };
            grid.CellClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && grid.Rows[e.RowIndex].DataBoundItem is SupplierProductEditRow selected)
                    SyncPriceEditor(selected.ProductId);
            };

            saveProductPrice.Click += (_, _) =>
            {
                if (product.SelectedItem is not ProductChoice choice)
                    return;
                var item = _products.FirstOrDefault(value => value.Id == choice.Id);
                if (item is null)
                    return;

                var existingPrice = linkedRows.FirstOrDefault(row => row.ProductId == item.Id);
                if (existingPrice is null)
                {
                    linkedRows.Add(new SupplierProductEditRow(
                        item.Id, item.Sku, FormatProductName(item.Name, item.Color, item.Size), unitCost.Value));
                }
                else
                {
                    existingPrice.UnitCost = unitCost.Value;
                }

                BindRows();
                var rowIndex = linkedRows.FindIndex(row => row.ProductId == item.Id);
                if (rowIndex >= 0 && rowIndex < grid.Rows.Count)
                {
                    grid.CurrentCell = grid.Rows[rowIndex].Cells[nameof(SupplierProductEditRow.UnitCost)];
                    grid.Rows[rowIndex].Selected = true;
                }
                SyncPriceEditor(item.Id);
            };
            remove.Click += (_, _) =>
            {
                var selected = product.SelectedItem is ProductChoice choice
                    ? linkedRows.FirstOrDefault(row => row.ProductId == choice.Id)
                    : null;
                if (selected is null)
                    return;
                linkedRows.RemoveAll(row => row.ProductId == selected.ProductId);
                BindRows();
                SyncPriceEditor(selected.ProductId);
            };

            // The linked list on top, then an "add a catalog product" band with its own button row.
            const int bodyWidth = 552;
            const int gridHeight = 176;
            const int bandTop = gridHeight + 22;
            const int actionTop = bandTop + FieldRowHeight + 6;

            grid.Location = new Point(0, 0);
            grid.Size = new Size(bodyWidth, gridHeight);
            grid.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            var bandDivider = new Panel
            {
                BackColor = BrandTints.iceBlue.Color,
                Location = new Point(0, gridHeight + 12),
                Size = new Size(bodyWidth, 1),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            var addProductFields = MakeFormGrid(1);
            addProductFields.Location = new Point(0, bandTop);
            addProductFields.Size = new Size(bodyWidth, FieldRowHeight);
            addProductFields.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            AddField(addProductFields, MakeField("Catalog product", product), 0, 0);
            AddField(addProductFields, MakeField(TenantCurrencyFormatter.FieldLabel("Quoted unit cost"), unitCost), 1, 0);

            saveProductPrice.Location = new Point(bodyWidth - 8 - remove.Width - 10 - saveProductPrice.Width, actionTop);
            remove.Location = new Point(bodyWidth - 8 - remove.Width, actionTop);

            var body = new Panel
            {
                BackColor = Palette.BackgroundSecondary.Color,
                Size = new Size(bodyWidth, actionTop + ButtonHeight + 8)
            };
            body.Controls.Add(grid);
            body.Controls.Add(bandDivider);
            body.Controls.Add(addProductFields);
            body.Controls.Add(saveProductPrice);
            body.Controls.Add(remove);
            BindRows();
            SyncPriceEditor();

            async Task<string?> SaveAsync()
            {
                try
                {
                    grid.EndEdit();
                    var rows = new List<SupplierProductLineRequest>();
                    foreach (DataGridViewRow row in grid.Rows)
                    {
                        if (row.Cells[nameof(SupplierProductEditRow.ProductId)].Value is not Guid productId ||
                            !decimal.TryParse(Convert.ToString(row.Cells[nameof(SupplierProductEditRow.UnitCost)].Value), out var cost) ||
                            cost < 0)
                            return "Enter a valid non-negative quoted unit cost for every linked product.";
                        rows.Add(new SupplierProductLineRequest(productId, cost));
                    }

                    await _api.SaveSupplierProductsAsync(supplier.Id, rows);
                    _suppliersHintText = $"Saved {rows.Count} product price(s) for {supplier.Name}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                $"Products and pricing — {supplier.Name}",
                "Supplier products and prices",
                "Link catalog products and keep this supplier's prices current.",
                "Save prices",
                body,
                body.Height,
                SaveAsync);

            dialog.ShowDialog(this);
        }

        private static string FormatProductName(string name, string? color, string? size)
        {
            var details = string.Join(" / ", new[] { color, size }.Where(value => !string.IsNullOrWhiteSpace(value)));
            return string.IsNullOrWhiteSpace(details) ? name : $"{name} ({details})";
        }

        // ---- Purchase orders ----

        private void ShowSelectedStockDetails()
        {
            if (_stockGrid.CurrentRow?.DataBoundItem is not StockRow row)
                return;

            var product = row.Source;
            MessageBox.Show(this,
                $"SKU: {product.Sku}\r\n" +
                $"Product: {product.Name}\r\n" +
                $"Color: {(string.IsNullOrWhiteSpace(product.Color) ? "—" : product.Color)}\r\n" +
                $"Size: {(string.IsNullOrWhiteSpace(product.Size) ? "—" : product.Size)}\r\n" +
                $"On hand: {product.QuantityOnHand}\r\n" +
                $"Reorder alert at: {(product.ReorderLevel > 0 ? product.ReorderLevel.ToString() : "Not set")}\r\n" +
                $"Suppliers: {FormatSupplierCount(product.SupplierCount)}\r\n" +
                $"Unit price: {TenantCurrencyFormatter.Format(product.UnitPrice)}\r\n" +
                $"Status: {(product.IsActive ? "Active" : "Inactive")}",
                "Stock details", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowSelectedMovementDetails()
        {
            if (_movementsGrid.CurrentRow?.DataBoundItem is not MovementRow row)
                return;

            var movement = row.Source;
            MessageBox.Show(this,
                $"When: {movement.OccurredAtUtc.ToLocalTime():f}\r\n" +
                $"Type: {movement.Type}\r\n" +
                $"SKU: {movement.Sku}\r\n" +
                $"Item: {movement.ItemName}\r\n" +
                $"Branch: {movement.BranchName}\r\n" +
                (_canTransferBranches
                    ? $"To branch: {(string.IsNullOrWhiteSpace(movement.DestinationBranchName) ? "—" : movement.DestinationBranchName)}\r\n"
                    : string.Empty) +
                $"Quantity: {FormatMovementQuantity(movement.Quantity, movement.UnitOfMeasure)}\r\n" +
                $"Change: {FormatMovementChange(movement.QuantityChange, movement.UnitOfMeasure)}\r\n" +
                $"Reference: {(string.IsNullOrWhiteSpace(movement.Reference) ? "None" : movement.Reference)}\r\n" +
                $"Notes: {(string.IsNullOrWhiteSpace(movement.Notes) ? "None" : movement.Notes)}",
                "Stock movement details", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private async Task ShowOrderDialogAsync(InventoryPurchaseOrderDto? existing)
        {
            if (_selectedBranch is not { } branch)
            {
                MessageBox.Show(this, "No assigned branch is available for this account.",
                    "Purchase orders", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (existing is not null && existing.Status is not ("Draft" or "Rejected" or "PendingApproval" or "Approved"))
            {
                MessageBox.Show(this, "Only draft, rejected, pending or approved orders can be edited.",
                    "Purchase orders", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var supplierChoices = _suppliers
                .Where(supplier => supplier.IsActive || supplier.Id == existing?.SupplierId)
                .OrderBy(supplier => supplier.Name)
                .Select(supplier => new SupplierChoice(
                    supplier.Id,
                    supplier.IsActive ? supplier.Name : $"{supplier.Name} (inactive)"))
                .ToList();
            if (supplierChoices.Count == 0)
            {
                MessageBox.Show(this, "Add an active supplier before creating a purchase order.",
                    "Purchase orders", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var initialSupplierId = existing?.SupplierId ?? supplierChoices[0].Id ?? Guid.Empty;
            Dictionary<Guid, decimal> supplierUnitCosts;
            try
            {
                supplierUnitCosts = (await _api.GetSupplierProductsAsync(initialSupplierId))
                    .ToDictionary(item => item.ProductId, item => item.UnitCost);
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load supplier prices", InventoryPage.Orders);
                return;
            }

            List<ProductChoice> BuildProductChoices() => _products
                .Where(item => (item.IsActive || existing?.Lines.Any(line => line.ProductId == item.Id) == true) &&
                    (supplierUnitCosts.ContainsKey(item.Id) || existing?.Lines.Any(line => line.ProductId == item.Id) == true))
                .OrderBy(item => item.Name)
                .Select(item => new ProductChoice(item.Id, FormatProductName(item.Name, item.Color, item.Size), item.SupplierId))
                .ToList();

            var productChoices = BuildProductChoices();
            if (productChoices.Count == 0)
            {
                MessageBox.Show(this,
                    "No linked products yet. Add them on the Suppliers page first.",
                    "Purchase orders", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var supplier = new SelectBox();
            supplier.DataSource = supplierChoices;
            supplier.DisplayMember = nameof(SupplierChoice.Label);
            supplier.ValueMember = nameof(SupplierChoice.Id);

            var lines = new List<SavePurchaseOrderLineRequest>();
            if (existing is not null)
            {
                foreach (var line in existing.Lines)
                    lines.Add(new SavePurchaseOrderLineRequest(line.ProductId, line.QuantityOrdered));
            }

            var expected = new DateField { AllowClear = true };

            var notes = new TextBox { MaxLength = 1000 };

            var product = new SelectBox();

            var quantity = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 1000000,
                ThousandsSeparator = true
            };
            quantity.Value = 1;

            var unitCost = new TextBox
            {
                ReadOnly = true,
                TabStop = false,
                TextAlign = HorizontalAlignment.Right,
                ForeColor = Palette.TextSecondary.Color
            };
            var supplierPricesLoading = false;

            // The quote follows the product the drop-down shows, which is tracked here: the box's
            // own SelectedItem stays empty until its window handle exists, so reading it while the
            // dialog is being built missed the very first product and left the field on its placeholder.
            Guid? quotedProductId = null;

            void UpdateSupplierPriceDisplay()
            {
                if (supplierPricesLoading)
                {
                    unitCost.Text = "Loading supplier prices…";
                    return;
                }

                unitCost.Text = quotedProductId is Guid productId &&
                    supplierUnitCosts.TryGetValue(productId, out var savedCost)
                        ? TenantCurrencyFormatter.Format(savedCost)
                        : "No saved supplier price";
            }

            void BindProductChoices(Guid? keepProductId = null)
            {
                var choices = BuildProductChoices();
                product.DataSource = null;
                product.DataSource = choices;
                product.DisplayMember = nameof(ProductChoice.Label);
                product.ValueMember = nameof(ProductChoice.Id);

                var selectedIndex = keepProductId is Guid id
                    ? choices.FindIndex(item => item.Id == id)
                    : -1;
                if (selectedIndex < 0)
                    selectedIndex = 0;

                quotedProductId = choices.Count > 0 ? choices[selectedIndex].Id : null;
                if (product.IsHandleCreated && product.Items.Count > 0)
                    product.SelectedIndex = selectedIndex;

                UpdateSupplierPriceDisplay();
            }

            BindProductChoices();

            product.SelectedIndexChanged += (_, _) =>
            {
                if (product.SelectedItem is ProductChoice chosen)
                    quotedProductId = chosen.Id;

                UpdateSupplierPriceDisplay();
            };

            supplier.SelectionChangeCommitted += async (_, _) =>
            {
                // A purchase order is issued to one supplier. Keep existing lines and their
                // supplier quotes together; create a separate draft for another supplier.
                if (lines.Count > 0)
                    return;

                if (supplier.SelectedItem is not SupplierChoice choice || choice.Id is not Guid supplierId)
                    return;

                // Say straight away that the saved prices behind the quote are being reloaded.
                supplierPricesLoading = true;
                UpdateSupplierPriceDisplay();
                try
                {
                    var prices = await _api.GetSupplierProductsAsync(supplierId);
                    supplierUnitCosts.Clear();
                    foreach (var price in prices)
                        supplierUnitCosts[price.ProductId] = price.UnitCost;
                    supplierPricesLoading = false;
                    BindProductChoices(quotedProductId);
                }
                catch (Exception exception)
                {
                    supplierUnitCosts.Clear();
                    MessageBox.Show(this, DescribeError(exception), "Could not load supplier prices",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    supplierPricesLoading = false;
                    UpdateSupplierPriceDisplay();
                }
            };

            var linesGrid = new DataGridView();
            StyleGrid(linesGrid);
            AddGridColumn(linesGrid, nameof(OrderLineRow.Sku), "SKU",
                DataGridViewAutoSizeColumnMode.AllCells, 100, 70);
            AddGridColumn(linesGrid, nameof(OrderLineRow.Product), "Product",
                DataGridViewAutoSizeColumnMode.Fill, 160, 110, wrap: true);
            AddGridColumn(linesGrid, nameof(OrderLineRow.Quantity), "Quantity",
                DataGridViewAutoSizeColumnMode.AllCells, 100, 80, format: "N0", alignRight: true);
            AddGridColumn(linesGrid, nameof(OrderLineRow.UnitCost), "Unit cost",
                DataGridViewAutoSizeColumnMode.AllCells, 100, 90, format: "C2", alignRight: true);

            void BindLines()
            {
                supplier.Enabled = lines.Count == 0;
                linesGrid.DataSource = null;
                linesGrid.DataSource = lines
                    .Select(line =>
                    {
                        var match = _products.FirstOrDefault(item => item.Id == line.ProductId);
                        return new OrderLineRow(
                            match?.Sku ?? "—",
                            match?.Name ?? "Unknown product",
                            line.Quantity,
                            supplierUnitCosts.TryGetValue(line.ProductId, out var savedCost)
                                ? savedCost
                                : existing?.Lines.FirstOrDefault(item => item.ProductId == line.ProductId)?.UnitCost ?? 0m);
                    })
                    .ToList();
            }

            BindLines();

            var addLine = MakePrimaryButton("Add line");
            addLine.Size = new Size(104, 36);
            addLine.Margin = new Padding(8, 0, 0, 0);

            var removeLine = MakeSecondaryButton("Remove line");
            removeLine.Size = new Size(120, 36);
            removeLine.Margin = Padding.Empty;

            addLine.Click += (_, _) =>
            {
                if (supplierPricesLoading)
                {
                    MessageBox.Show(addLine.FindForm(), "Wait for this supplier's saved prices to load.",
                        "Purchase order", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (product.SelectedItem is not ProductChoice choice)
                {
                    MessageBox.Show(addLine.FindForm(),
                        "No linked products yet. Add one on the Suppliers page first.",
                        "Purchase order", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (lines.Any(line => line.ProductId == choice.Id))
                {
                    MessageBox.Show(addLine.FindForm(),
                        "This product is already on the order. Remove its line first.",
                        "Purchase order", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                lines.Add(new SavePurchaseOrderLineRequest(
                    choice.Id, decimal.ToInt32(quantity.Value)));
                BindLines();
            };

            removeLine.Click += (_, _) =>
            {
                var index = linesGrid.CurrentRow?.Index ?? -1;
                if (index < 0 || index >= lines.Count)
                    return;

                lines.RemoveAt(index);
                BindLines();
            };

            var lineButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = Palette.BackgroundSecondary.Color,
                Margin = Padding.Empty,
                Padding = new Padding(0, 4, 0, 4)
            };
            lineButtons.Controls.Add(addLine);
            lineButtons.Controls.Add(removeLine);

            var fields = MakeFormGrid(4);
            AddField(fields, MakeField("Supplier", supplier, required: true), 0, 0);
            AddField(fields, MakeField("Expected delivery (optional)", expected), 1, 0);
            AddField(fields, MakeField("Item to add", product, required: true), 0, 1, span: 2);
            AddField(fields, MakeField("Quantity", quantity, required: true), 0, 2);
            AddField(fields, MakeField(TenantCurrencyFormatter.FieldLabel("Supplier quote (read-only)"), unitCost), 1, 2);
            AddField(fields, MakeField("Notes (optional)", notes), 0, 3, span: 2);
            fields.Dock = DockStyle.Top;
            fields.Height = 4 * FieldRowHeight;

            var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
            linesGrid.Dock = DockStyle.Fill;
            body.Controls.Add(linesGrid);
            body.Controls.Add(lineButtons);
            body.Controls.Add(fields);

            async Task<string?> SaveAsync()
            {
                if (supplier.SelectedItem is not SupplierChoice choice || choice.Id is not Guid supplierId)
                    return "Choose the supplier for this order.";
                if (expected.Value is DateTime expectedDate && expectedDate.Date < DateTime.Today)
                    return "Expected delivery cannot be before today.";
                if (lines.Count == 0)
                    return "Add at least one product line.";

                try
                {
                    var request = new SavePurchaseOrderRequest(
                        branch.Id,
                        supplierId,
                        expected.Value is DateTime expectedAt ? expectedAt.ToUniversalTime() : null,
                        notes.Text.Trim(),
                        lines.ToList());
                    var saved = await _api.SavePurchaseOrderAsync(existing?.Id, request);
                    await RefreshOrdersAsync();
                    _ordersHintText = existing is null
                        ? $"Saved draft {saved.Number}."
                        : existing.Status is "PendingApproval" or "Approved"
                            ? $"Updated {saved.Number}. Submit it for approval again."
                            : $"Updated draft {saved.Number}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                existing is null ? "New purchase order" : "Edit purchase order",
                existing is null ? "New draft" : "Edit draft",
                existing is null
                    ? "One supplier per draft. Prices come from saved quotes."
                    : $"Updating {existing.Number} for {branch.Name}.",
                "Save draft",
                body,
                4 * FieldRowHeight + 44 + 150,
                SaveAsync,
                () =>
                {
                    if (existing is not null)
                    {
                        var index = supplierChoices.FindIndex(choice => choice.Id == existing.SupplierId);
                        if (index >= 0)
                            supplier.SelectedIndex = index;

                        notes.Text = existing.Notes;
                        if (existing.ExpectedAtUtc is DateTime expectedAt)
                            expected.Value = expectedAt.ToLocalTime();
                    }

                    BindLines();
                });
            dialog.ShowDialog(this);
        }

        private async Task SubmitOrderForApprovalAsync()
        {
            if (CurrentOrder() is not { } order)
                return;

            // The note box is taller than the default field, so the frame is sized from it: a frame
            // shorter than the box would let the box paint over the rounded top and bottom edges.
            const int noteFrameHeight = 108;
            var note = new TextBox
            {
                MaxLength = 500,
                Multiline = true,
                Height = 88,
                ScrollBars = ScrollBars.Vertical
            };
            var form = MakeFormGrid(1);
            form.RowStyles[0] = new RowStyle(SizeType.Absolute, 22 + noteFrameHeight + 4);
            AddField(form, MakeField($"Note for the {OrderApproverLabel}", note, required: true, frameHeight: noteFrameHeight), 0, 0, span: 2);

            async Task<string?> SaveAsync()
            {
                if (note.Text.Trim().Length < 3)
                    return $"Enter a note of at least 3 characters so the {OrderApproverLabel} can review the request.";
                try
                {
                    await _api.SubmitPurchaseOrderForApprovalAsync(order.Id, note.Text.Trim());
                    await RefreshOrdersAsync();
                    _ordersHintText = $"{order.Number} is waiting for approval from the {OrderApproverLabel}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog("Submit purchase order", order.Number,
                $"Needs {OrderApproverLabel} approval before placing · " +
                $"{TenantCurrencyFormatter.Format(order.Lines.Sum(line => line.QuantityOrdered * line.UnitCost))}.",
                "Submit for approval", form, 22 + noteFrameHeight + 12, SaveAsync);
            dialog.ShowDialog(this);
        }

        private async Task PlaceOrderAsync()
        {
            if (CurrentOrder() is not { } order)
                return;

            if (MessageBox.Show(this,
                    $"Place purchase order {order.Number} with {order.SupplierName}?",
                    "Place purchase order", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                await _api.PlacePurchaseOrderAsync(order.Id);
                await RefreshOrdersAsync();
                _ordersHintText = $"Placed {order.Number}. Waiting for the delivery.";
                RefreshHints();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not place the purchase order", InventoryPage.Orders);
            }
        }

        private async Task CancelOrderAsync()
        {
            if (CurrentOrder() is not { } order)
                return;

            if (MessageBox.Show(this, $"Cancel purchase order {order.Number}?",
                    "Cancel purchase order", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                await _api.CancelPurchaseOrderAsync(order.Id);
                await RefreshOrdersAsync();
                _ordersHintText = $"Cancelled {order.Number}.";
                RefreshHints();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not cancel the purchase order", InventoryPage.Orders);
            }
        }

        private async Task ReceiveOrderAsync()
        {
            if (CurrentOrder() is not { } order)
                return;

            if (order.Status is not ("Ordered" or "PartiallyReceived"))
            {
                MessageBox.Show(this, "Place the order before receiving items.",
                    "Receive items", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var openLines = order.Lines
                .Where(line => line.QuantityOrdered > line.QuantityReceived)
                .ToList();
            if (openLines.Count == 0)
            {
                MessageBox.Show(this, "Every line on this order has already been received.",
                    "Receive items", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var grid = new DataGridView();
            StyleGrid(grid);
            grid.ReadOnly = false;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            AddGridColumn(grid, "Sku", "SKU", DataGridViewAutoSizeColumnMode.AllCells, 100, 70);
            AddGridColumn(grid, "Product", "Product", DataGridViewAutoSizeColumnMode.Fill, 160, 110, wrap: true);
            AddGridColumn(grid, "Remaining", "Remaining", DataGridViewAutoSizeColumnMode.AllCells, 100, 90, format: "N0", alignRight: true);
            AddGridColumn(grid, "ReceiveNow", "Receive now", DataGridViewAutoSizeColumnMode.AllCells, 100, 95, format: "N0", alignRight: true);

            foreach (DataGridViewColumn column in grid.Columns)
                column.ReadOnly = column.Name != "ReceiveNow";

            foreach (var line in openLines)
                grid.Rows.Add(line.Sku, line.ProductName, line.QuantityOrdered - line.QuantityReceived, 0);

            var reference = new TextBox { MaxLength = 80 };
            var fields = MakeFormGrid(1);
            AddField(fields, MakeField("Delivery reference (optional)", reference), 0, 0, span: 2);
            fields.Dock = DockStyle.Top;
            fields.Height = FieldRowHeight;

            var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
            grid.Dock = DockStyle.Fill;
            body.Controls.Add(grid);
            body.Controls.Add(fields);

            async Task<string?> SaveAsync()
            {
                grid.EndEdit();

                var requests = new List<ReceivePurchaseOrderLineRequest>();
                for (var index = 0; index < openLines.Count; index++)
                {
                    var raw = Convert.ToString(grid.Rows[index].Cells["ReceiveNow"].Value);
                    if (string.IsNullOrWhiteSpace(raw))
                        continue;

                    if (!int.TryParse(raw, out var received))
                        return "Enter whole numbers in Receive now.";

                    var remaining = openLines[index].QuantityOrdered - openLines[index].QuantityReceived;
                    if (received < 0 || received > remaining)
                        return $"Receive now for {openLines[index].Sku} must be between 0 and {remaining}.";

                    if (received > 0)
                        requests.Add(new ReceivePurchaseOrderLineRequest(openLines[index].Id, received));
                }

                if (requests.Count == 0)
                    return "Enter at least one received quantity.";

                try
                {
                    await _api.ReceivePurchaseOrderAsync(
                        order.Id, new ReceivePurchaseOrderRequest(reference.Text.Trim(), requests));
                    await RefreshAllAsync();
                    _ordersHintText = $"Received items for {order.Number}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                "Receive items",
                $"Receive items — {order.Number}",
                $"{order.SupplierName}. Enter what actually arrived.",
                "Record receipt",
                body,
                FieldRowHeight + 240,
                SaveAsync);
            dialog.ShowDialog(this);
        }

        // ---- Stock control ----

        private async Task SetReorderLevelAsync()
        {
            if (_selectedBranch is not { } branch || CurrentStock() is not { } product)
                return;

            var level = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 1000000,
                ThousandsSeparator = true
            };
            level.Value = Math.Clamp(product.ReorderLevel, 0, 1000000);

            var form = MakeFormGrid(1);
            AddField(form, MakeField("Alert when on-hand reaches or falls below", level, required: true), 0, 0, span: 2);

            async Task<string?> SaveAsync()
            {
                try
                {
                    var value = decimal.ToInt32(level.Value);
                    await _api.SetReorderLevelAsync(branch.Id, product.Id, value);
                    await RefreshProductsAsync(product.Id);
                    _stockHintText = $"{product.Sku} now alerts at or below {value} unit(s).";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                "Stock control",
                "Set low-stock alert",
                $"{product.Sku} — {product.Name}",
                "Save",
                form,
                FieldRowHeight,
                SaveAsync);
            dialog.ShowDialog(this);
        }

        private async Task AdjustStockAsync()
        {
            if (_selectedBranch is not { } branch || CurrentStock() is not { } product)
                return;

            var change = new NumericUpDown
            {
                Minimum = -1000000,
                Maximum = 1000000,
                ThousandsSeparator = true
            };
            change.Value = 1;

            var reason = new TextBox { MaxLength = 500 };

            var form = MakeFormGrid(2);
            AddField(form, MakeField("Quantity change (+ adds, − removes)", change, required: true), 0, 0, span: 2);
            AddField(form, MakeField("Reason", reason, required: true), 0, 1, span: 2);

            async Task<string?> SaveAsync()
            {
                var quantity = decimal.ToInt32(change.Value);
                if (quantity == 0)
                    return "Enter a non-zero adjustment.";
                if (string.IsNullOrWhiteSpace(reason.Text))
                    return "Enter the reason for the adjustment.";

                try
                {
                    var result = await _api.AdjustStockAsync(new AdjustInventoryStockRequest(
                        branch.Id, product.Id, quantity, reason.Text.Trim()));
                    await RefreshAllAsync();
                    _stockHintText = $"Adjusted {product.Sku} by {quantity:+#;-#;0}. Reference: {result.Reference}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                "Stock control",
                "Inventory adjustment",
                $"{product.Sku} — {product.Name}. On hand: {product.QuantityOnHand}. Reference generated automatically.",
                "Save adjustment",
                form,
                2 * FieldRowHeight,
                SaveAsync);
            dialog.ShowDialog(this);
        }

        private async Task RecordStockCountAsync()
        {
            if (_selectedBranch is not { } branch || CurrentStock() is not { } product)
                return;

            var counted = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 1000000,
                ThousandsSeparator = true
            };
            counted.Value = Math.Clamp(product.QuantityOnHand, 0, 1000000);

            var reference = new TextBox { MaxLength = 80 };
            var notes = new TextBox { MaxLength = 500 };

            var form = MakeFormGrid(3);
            AddField(form, MakeField("Quantity physically counted", counted, required: true), 0, 0, span: 2);
            AddField(form, MakeField("Reference (optional)", reference), 0, 1, span: 2);
            AddField(form, MakeField("Notes (optional)", notes), 0, 2, span: 2);

            async Task<string?> SaveAsync()
            {
                try
                {
                    var value = decimal.ToInt32(counted.Value);
                    await _api.RecordStockCountAsync(new RecordInventoryStockCountRequest(
                        branch.Id, product.Id, value, reference.Text.Trim(), notes.Text.Trim()));
                    await RefreshAllAsync();
                    _stockHintText = $"Counted {value} unit(s) of {product.Sku} at {branch.Name}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                "Stock control",
                "Physical stock count",
                $"{product.Sku} — {product.Name}. On hand: {product.QuantityOnHand}.",
                "Record count",
                form,
                3 * FieldRowHeight,
                SaveAsync);
            dialog.ShowDialog(this);
        }

        private async Task ReturnToSupplierAsync()
        {
            if (_selectedBranch is not { } branch || CurrentStock() is not { } product)
                return;

            if (product.QuantityOnHand <= 0)
            {
                MessageBox.Show(this, "There is no stock on hand to return.",
                    "Return to supplier", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var supplierChoices = _suppliers
                .Where(supplier => supplier.IsActive)
                .OrderBy(supplier => supplier.Name)
                .Select(supplier => new SupplierChoice(supplier.Id, supplier.Name))
                .ToList();
            if (supplierChoices.Count == 0)
            {
                MessageBox.Show(this, "Add an active supplier before returning stock.",
                    "Return to supplier", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var supplier = new SelectBox();
            supplier.DataSource = supplierChoices;
            supplier.DisplayMember = nameof(SupplierChoice.Label);
            supplier.ValueMember = nameof(SupplierChoice.Id);

            var quantity = new NumericUpDown
            {
                Minimum = 1,
                Maximum = Math.Max(1, product.QuantityOnHand),
                ThousandsSeparator = true
            };
            quantity.Value = 1;

            var reason = new TextBox { MaxLength = 500 };
            var reference = new TextBox { MaxLength = 80 };

            var form = MakeFormGrid(4);
            AddField(form, MakeField("Supplier", supplier, required: true), 0, 0, span: 2);
            AddField(form, MakeField("Quantity", quantity, required: true), 0, 1, span: 2);
            AddField(form, MakeField("Reason", reason, required: true), 0, 2, span: 2);
            AddField(form, MakeField("Reference (optional)", reference), 0, 3, span: 2);

            async Task<string?> SaveAsync()
            {
                if (supplier.SelectedItem is not SupplierChoice choice || choice.Id is not Guid supplierId)
                    return "Choose the supplier the goods go back to.";
                if (string.IsNullOrWhiteSpace(reason.Text))
                    return "Enter the reason for the return.";

                try
                {
                    var value = decimal.ToInt32(quantity.Value);
                    await _api.ReturnStockAsync(new ReturnInventoryStockRequest(
                        branch.Id, product.Id, supplierId, value, reason.Text.Trim(), reference.Text.Trim()));
                    await RefreshAllAsync();
                    _stockHintText = $"Returned {value} unit(s) of {product.Sku} to {choice.Label}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                "Stock control",
                "Return to supplier",
                $"{product.Sku} — {product.Name}. On hand: {product.QuantityOnHand}.",
                "Record return",
                form,
                4 * FieldRowHeight,
                SaveAsync,
                () =>
                {
                    var index = supplierChoices.FindIndex(choice => choice.Id == product.SupplierId);
                    if (index >= 0)
                        supplier.SelectedIndex = index;
                });
            dialog.ShowDialog(this);
        }

        private async Task TransferBranchAsync()
        {
            if (!_canTransferBranches)
                return;

            if (_selectedBranch is not { } branch || CurrentStock() is not { } product)
                return;

            if (product.QuantityOnHand <= 0)
            {
                MessageBox.Show(this, "There is no stock on hand to transfer.",
                    "Transfer branch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<InventoryBranchDto> destinations;
            try
            {
                destinations = await _api.GetTransferDestinationsAsync();
            }
            catch (Exception exception)
            {
                ShowError(exception, "Could not load branch destinations", InventoryPage.StockControl);
                return;
            }

            var targets = destinations
                .Where(destination => destination.Id != branch.Id)
                .Select(destination => new InventoryBranchChoice(destination.Id, destination.Name))
                .ToList();
            if (targets.Count == 0)
            {
                MessageBox.Show(this, "No other active branches are available for transfer.",
                    "Transfer branch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var destinationBox = new SelectBox();
            destinationBox.DataSource = targets;
            destinationBox.DisplayMember = nameof(InventoryBranchChoice.Name);
            destinationBox.ValueMember = nameof(InventoryBranchChoice.Id);

            var quantity = new NumericUpDown
            {
                Minimum = 1,
                Maximum = Math.Max(1, product.QuantityOnHand),
                ThousandsSeparator = true
            };
            quantity.Value = 1;

            var reference = new TextBox { MaxLength = 80 };
            var notes = new TextBox { MaxLength = 500 };

            var form = MakeFormGrid(4);
            AddField(form, MakeField("Destination branch", destinationBox, required: true), 0, 0, span: 2);
            AddField(form, MakeField("Quantity", quantity, required: true), 0, 1, span: 2);
            AddField(form, MakeField("Reference (optional)", reference), 0, 2, span: 2);
            AddField(form, MakeField("Notes (optional)", notes), 0, 3, span: 2);

            async Task<string?> SaveAsync()
            {
                if (destinationBox.SelectedItem is not InventoryBranchChoice target)
                    return "Choose the branch that receives the stock.";

                try
                {
                    var value = decimal.ToInt32(quantity.Value);
                    await _api.TransferStockAsync(new TransferInventoryStockRequest(
                        branch.Id, target.Id, product.Id, value, reference.Text.Trim(), notes.Text.Trim()));
                    await RefreshAllAsync();
                    _stockHintText = $"Transferred {value} unit(s) of {product.Sku} to {target.Name}.";
                    RefreshHints();
                    return null;
                }
                catch (Exception exception)
                {
                    return DescribeError(exception);
                }
            }

            using var dialog = new EditorDialog(
                "Stock control",
                "Transfer branch",
                $"{product.Sku} — {product.Name}. On hand: {product.QuantityOnHand}.",
                "Transfer",
                form,
                4 * FieldRowHeight,
                SaveAsync);
            dialog.ShowDialog(this);
        }

        private void BindSupplierChoices(ComboBox combo, Guid? selectedId, string emptyLabel)
        {
            // Inactive suppliers are hidden unless they are the one already linked.
            var choices = new List<SupplierChoice> { new(null, emptyLabel) };
            choices.AddRange(_suppliers
                .Where(supplier => supplier.IsActive || supplier.Id == selectedId)
                .OrderBy(supplier => supplier.Name)
                .Select(supplier => new SupplierChoice(
                    supplier.Id,
                    supplier.IsActive ? supplier.Name : $"{supplier.Name} (inactive)")));

            combo.DataSource = choices;
            combo.DisplayMember = nameof(SupplierChoice.Label);
            combo.ValueMember = nameof(SupplierChoice.Id);
            // Dialog inputs are initially bound before they have a native handle. Selecting an
            // index at that point can throw because the ComboBox still reports zero native items.
            if (combo.IsHandleCreated)
                SelectSupplierChoice(combo, selectedId);
        }

        private static void SelectSupplierChoice(ComboBox combo, Guid? selectedId)
        {
            if (!combo.IsHandleCreated || combo.Items.Count == 0)
                return;

            var hasSelectedSupplier = selectedId is Guid id &&
                combo.DataSource is IEnumerable<SupplierChoice> choices &&
                choices.Any(choice => choice.Id == id);
            if (hasSelectedSupplier && selectedId is Guid supplierId)
            {
                combo.SelectedValue = supplierId;
            }
            else
                combo.SelectedIndex = 0;
        }

        // ---- Form building helpers ----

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
            if (span > 1)
                grid.SetColumnSpan(field, span);
        }

        /// <summary>A caption above a rounded input, the same pattern for every field in every dialog.</summary>
        private static Panel MakeField(string label, Control input, bool required = false, int frameHeight = 38)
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
            var frame = new FieldFrame(input) { Dock = DockStyle.Top, Height = frameHeight };

            // Docking runs from the last control added: the caption takes the top, the input sits below.
            panel.Controls.Add(frame);
            panel.Controls.Add(caption);
            return panel;
        }

        /// <summary>A muted note under a field, so a dialog can explain itself without adding an input.</summary>
        private static Panel MakeHintPanel(string text)
        {
            var panel = new Panel
            {
                BackColor = BrandTints.iceBlue.Color,
                Padding = new Padding(12, 0, 12, 0)
            };
            var note = new Label
            {
                Text = text,
                Font = SubtitleFont,
                ForeColor = Palette.TextSecondary.Color,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            panel.Controls.Add(note);
            return panel;
        }

        private static string DescribeError(Exception exception)
        {
            var message = exception.Message;
            if (message.Length > 240)
                message = message[..240] + "…";

            return $"Could not complete the request. {message}";
        }

        private void ShowError(Exception exception, string caption, InventoryPage page)
        {
            switch (page)
            {
                case InventoryPage.Products:
                    _productsHintText = "Could not complete the request.";
                    break;
                case InventoryPage.Suppliers:
                    _suppliersHintText = "Could not complete the request.";
                    break;
                case InventoryPage.Orders:
                    _ordersHintText = "Could not complete the request.";
                    break;
                case InventoryPage.StockControl:
                    _stockHintText = "Could not complete the request.";
                    break;
                case InventoryPage.StockHistory:
                    _movementsHintText = "Could not complete the request.";
                    break;
                case InventoryPage.Materials:
                    _materialsHintText = "Could not complete the request.";
                    break;
                case InventoryPage.MaterialOrders:
                    _materialOrdersHintText = "Could not complete the request.";
                    break;
                case InventoryPage.MaterialRequests:
                    _materialRequestsHintText = "Could not complete the request.";
                    break;
                default:
                    _receiptsHintText = "Could not complete the request.";
                    break;
            }

            RefreshHints();
            MessageBox.Show(this, exception.Message, caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        // ---- Square window corners (Windows 11 rounds them by default) ----

        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwcpDoNotRound = 1;
        private const int DwmwcpRound = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            ApplyGridMetrics(_productsGrid);
            ApplyGridMetrics(_suppliersGrid);
            ApplyGridMetrics(_receiptsGrid);
            ApplyGridMetrics(_ordersGrid);
            ApplyGridMetrics(_stockGrid);
            ApplyGridMetrics(_movementsGrid);

            // Windows 11 (build 22000+) rounds window corners by default; ask for square corners.
            // Older versions ignore this.
            if (Environment.OSVersion.Version.Build >= 22000)
            {
                var preference = DwmwcpDoNotRound;
                _ = DwmSetWindowAttribute(Handle, DwmwaWindowCornerPreference, ref preference, sizeof(int));
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            var scale = DeviceDpi / 96f;
            MinimumSize = new Size(
                (int)Math.Round(1040 * scale),
                (int)Math.Round(480 * scale));
        }

        // ---- Row models (what the tables show) and dropdown choices ----

        private sealed record ProductRow(
            string Sku,
            string Name,
            string Color,
            string Size,
            decimal UnitPrice,
            string Supplier,
            int OnHand,
            string Status,
            InventoryProductDto Source);

        private sealed record ProductSupplierOfferRow(string Supplier, decimal UnitCost, DateTime UpdatedAt);

        private sealed record SupplierRow(
            string Name,
            string Contact,
            string Email,
            string Phone,
            string Address,
            string Status,
            InventorySupplierDto Source);

        private sealed record ReceiptRow(
            DateTime ReceivedAt,
            string Sku,
            string Product,
            string Branch,
            string Supplier,
            int Quantity,
            string Reference,
            InventoryStockReceiptDto Source);

        private sealed record OrderRow(
            string Number,
            string Supplier,
            string Status,
            DateTime Created,
            DateTime? Expected,
            int UnitsOrdered,
            int UnitsReceived,
            InventoryPurchaseOrderDto Source);

        private sealed record StockRow(
            string Sku,
            string Product,
            string Color,
            string Size,
            int OnHand,
            int ReorderLevel,
            string Supplier,
            string Status,
            InventoryProductDto Source);

        private sealed record MovementRow(
            DateTime When,
            string Type,
            string Sku,
            string Item,
            string Branch,
            string Destination,
            string Quantity,
            string Change,
            string Reference,
            string Notes,
            InventoryStockMovementDto Source);

        private sealed record OrderLineRow(
            string Sku,
            string Product,
            int Quantity,
            decimal UnitCost);

        private sealed class SupplierProductEditRow(Guid productId, string sku, string product, decimal unitCost)
        {
            public Guid ProductId { get; } = productId;
            public string Sku { get; } = sku;
            public string Product { get; } = product;
            public decimal UnitCost { get; set; } = unitCost;
        }

        private sealed record SupplierChoice(Guid? Id, string Label);
        private sealed record ProductChoice(Guid Id, string Label, Guid? SupplierId);
        private sealed record InventoryBranchChoice(Guid Id, string Name);

        /// <summary>
        /// A rounded outline around a plain input (text box, number box, drop-down). The outline turns
        /// blue while the input has focus, like the search box in the header bar.
        /// </summary>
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
                var right = (int)Math.Round((_input is ComboBox ? 12 : _input is TextBox ? 10 : 4) * scale);

                if (_input is TextBox { Multiline: false } textBox)
                {
                    // Size the box from the font, not its default height: a default-height box
                    // leaves a single pixel under the glyphs and cuts the tails off g, j, p, q, y.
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

        /// <summary>
        /// A drop-down list that paints itself flat, with a thin chevron and the sidebar's pale-blue
        /// highlight for the hovered item. It is still a ComboBox: Items, SelectedItem, Text and
        /// SelectedIndex all work as usual. Put it inside a FieldFrame for the rounded outline.
        /// </summary>
        private sealed class SelectBox : ComboBox
        {
            private const uint SwpNoSize = 0x0001;
            private const uint SwpNoZOrder = 0x0004;
            private const uint SwpNoActivate = 0x0010;

            // The open list is a separate window, so Windows leaves it where it appeared even when the
            // box scrolls away underneath it. While the list is open, this timer moves it along.
            private readonly System.Windows.Forms.Timer _followTimer = new() { Interval = 15 };
            private Point _dropAnchor;

            public SelectBox()
            {
                DropDownStyle = ComboBoxStyle.DropDownList;
                FlatStyle = FlatStyle.Flat;
                DrawMode = DrawMode.OwnerDrawFixed;
                Cursor = Cursors.Hand;

                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true);

                _followTimer.Tick += (_, _) => FollowBox();
            }

            protected override void OnDropDown(EventArgs e)
            {
                _dropAnchor = PointToScreen(Point.Empty);
                _followTimer.Start();
                base.OnDropDown(e);
            }

            protected override void OnDropDownClosed(EventArgs e)
            {
                _followTimer.Stop();
                base.OnDropDownClosed(e);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    _followTimer.Dispose();

                base.Dispose(disposing);
            }

            private void FollowBox()
            {
                if (!IsHandleCreated || !DroppedDown)
                {
                    _followTimer.Stop();
                    return;
                }

                // If the box has been scrolled out of sight, close the list instead of leaving it floating.
                if (!IsMostlyVisible())
                {
                    DroppedDown = false;
                    return;
                }

                var current = PointToScreen(Point.Empty);
                var dx = current.X - _dropAnchor.X;
                var dy = current.Y - _dropAnchor.Y;
                if (dx == 0 && dy == 0)
                    return;

                var info = new ComboBoxInfo { cbSize = Marshal.SizeOf<ComboBoxInfo>() };
                if (GetComboBoxInfo(Handle, ref info) &&
                    info.hwndList != IntPtr.Zero &&
                    GetWindowRect(info.hwndList, out var rect))
                {
                    _ = SetWindowPos(
                        info.hwndList, IntPtr.Zero, rect.Left + dx, rect.Top + dy, 0, 0,
                        SwpNoSize | SwpNoZOrder | SwpNoActivate);
                }

                _dropAnchor = current;
            }

            // True while at least half of the box is inside every panel it sits in (not scrolled away).
            private bool IsMostlyVisible()
            {
                var visible = RectangleToScreen(ClientRectangle);
                for (var parent = Parent; parent is not null && !visible.IsEmpty; parent = parent.Parent)
                    visible.Intersect(parent.RectangleToScreen(parent.ClientRectangle));

                return visible.Height >= Height / 2;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct NativeRect
            {
                public int Left, Top, Right, Bottom;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct ComboBoxInfo
            {
                public int cbSize;
                public NativeRect rcItem;
                public NativeRect rcButton;
                public int stateButton;
                public IntPtr hwndCombo;
                public IntPtr hwndItem;
                public IntPtr hwndList;
            }

            [DllImport("user32.dll")]
            private static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref ComboBoxInfo info);

            [DllImport("user32.dll")]
            private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

            [DllImport("user32.dll")]
            private static extern bool SetWindowPos(
                IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);

                // Comfortable row height in the open list.
                ItemHeight = (int)Math.Round(26 * DeviceDpi / 96f);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var scale = DeviceDpi / 96f;
                var chevronArea = (int)Math.Round(26 * scale);

                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    new Rectangle(0, 0, Math.Max(1, Width - chevronArea), Height),
                    ForeColor,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);

                var cx = Width - chevronArea / 2f - 2f * scale;
                var cy = Height / 2f;
                using var pen = new Pen(Palette.TextSecondary.Color, Math.Max(1f, 1.4f * scale))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLines(pen, [
                    new PointF(cx - 4f * scale, cy - 2f * scale),
                    new PointF(cx, cy + 2f * scale),
                    new PointF(cx + 4f * scale, cy - 2f * scale)
                ]);
            }

            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0)
                    return;

                var highlighted = (e.State & DrawItemState.Selected) != 0;
                using (var fill = new SolidBrush(highlighted ? SidebarActiveColor : Palette.BackgroundSecondary.Color))
                {
                    e.Graphics.FillRectangle(fill, e.Bounds);
                }

                var textBounds = Rectangle.Inflate(e.Bounds, -(int)Math.Round(10 * DeviceDpi / 96f), 0);
                TextRenderer.DrawText(
                    e.Graphics,
                    GetItemText(Items[e.Index]),
                    Font,
                    textBounds,
                    Palette.TextPrimary.Color,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);
            }
        }

        /// <summary>
        /// The dialog date input: a rounded box that reads like every other field, shows the chosen
        /// day, and opens a themed month calendar. An optional date is cleared with the small × at
        /// the right, so there is no checkbox whose meaning has to be guessed.
        /// </summary>
        private sealed class DateField : Control
        {
            private DateTime? _value;
            private CalendarPopup? _popup;
            private Rectangle _clearBounds;
            private bool _hover;

            public DateField()
            {
                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.Selectable |
                    ControlStyles.StandardClick,
                    true);

                BackColor = Palette.BackgroundSecondary.Color;
                Font = FieldFont;
                TabStop = true;
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.PushButton;
                Size = new Size(240, 30);
            }

            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public DateTime? Value
            {
                get => _value;
                set
                {
                    _value = value?.Date;
                    Invalidate();
                }
            }

            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public bool AllowClear { get; set; }

            public event EventHandler? ValueChanged;

            protected override void OnMouseEnter(EventArgs e)
            {
                _hover = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hover = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left)
                    return;

                if (!_clearBounds.IsEmpty && _clearBounds.Contains(e.Location))
                {
                    SetValue(null);
                    return;
                }

                Focus();
                ToggleCalendar();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode is Keys.Space or Keys.Enter or Keys.Down)
                {
                    ToggleCalendar();
                    e.Handled = true;
                }
                else if (e.KeyCode is Keys.Delete or Keys.Back && AllowClear)
                {
                    SetValue(null);
                    e.Handled = true;
                }

                base.OnKeyDown(e);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    _popup?.Close();

                base.Dispose(disposing);
            }

            private void SetValue(DateTime? value)
            {
                if (_value == value)
                    return;

                _value = value;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }

            private void ToggleCalendar()
            {
                if (_popup is { Visible: true })
                {
                    _popup.Close();
                    return;
                }

                var owner = FindForm();
                if (owner is null)
                    return;

                var popup = new CalendarPopup(_value, AllowClear);
                popup.DayChosen += date =>
                {
                    SetValue(date);
                    popup.Close();
                };
                popup.Cleared += () =>
                {
                    SetValue(null);
                    popup.Close();
                };
                popup.FormClosed += (_, _) =>
                {
                    if (ReferenceEquals(_popup, popup))
                        _popup = null;

                    if (!IsDisposed)
                        Focus();
                };

                _popup = popup;
                popup.Show(owner);
                popup.PlaceBelow(this);
                popup.Activate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent?.BackColor ?? BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var scale = DeviceDpi / 96f;
                var pad = (int)Math.Round(8 * scale);
                var glyphSize = (int)Math.Round(16 * scale);
                var clearSize = (int)Math.Round(18 * scale);

                var glyphBounds = new Rectangle(
                    Width - pad - glyphSize,
                    (Height - glyphSize) / 2,
                    glyphSize,
                    glyphSize);

                _clearBounds = AllowClear && _value is not null
                    ? new Rectangle(
                        glyphBounds.Left - pad - clearSize,
                        (Height - clearSize) / 2,
                        clearSize,
                        clearSize)
                    : Rectangle.Empty;

                var textRight = (_clearBounds.IsEmpty ? glyphBounds.Left : _clearBounds.Left) - pad;
                var textBounds = new Rectangle(pad, 0, Math.Max(10, textRight - pad), Height);
                var text = _value is DateTime date
                    ? date.ToString("ddd, d MMM yyyy")
                    : "No delivery date";

                TextRenderer.DrawText(
                    g,
                    text,
                    Font,
                    textBounds,
                    _value is null ? Palette.TextSecondary.Color : Palette.TextPrimary.Color,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);

                // Calendar glyph: a rounded page with two rings and a header rule.
                var glyphColor = _hover ? Palette.Primary.Color : Palette.TextSecondary.Color;
                using (var pen = new Pen(glyphColor, MathF.Max(1f, 1.2f * scale))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                })
                {
                    var body = new Rectangle(
                        glyphBounds.Left,
                        glyphBounds.Top + (int)Math.Round(2 * scale),
                        glyphBounds.Width,
                        glyphBounds.Height - (int)Math.Round(2 * scale));
                    using (var path = RoundedRectangle(body, (int)Math.Round(3 * scale)))
                        g.DrawPath(pen, path);

                    var ringTop = body.Top - (int)Math.Round(1 * scale);
                    var ringBottom = body.Top + (int)Math.Round(4 * scale);
                    g.DrawLine(pen, body.Left + body.Width / 3f, ringTop, body.Left + body.Width / 3f, ringBottom);
                    g.DrawLine(pen, body.Right - body.Width / 3f, ringTop, body.Right - body.Width / 3f, ringBottom);
                    var ruleY = body.Top + body.Height / 3f;
                    g.DrawLine(pen, body.Left, ruleY, body.Right, ruleY);
                }

                if (!_clearBounds.IsEmpty)
                {
                    using var clearPen = new Pen(
                        _hover ? Palette.TextPrimary.Color : Palette.TextSecondary.Color,
                        MathF.Max(1f, 1.3f * scale))
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round
                    };
                    var inset = _clearBounds.Width / 4f;
                    g.DrawLine(clearPen,
                        _clearBounds.Left + inset, _clearBounds.Top + inset,
                        _clearBounds.Right - inset, _clearBounds.Bottom - inset);
                    g.DrawLine(clearPen,
                        _clearBounds.Right - inset, _clearBounds.Top + inset,
                        _clearBounds.Left + inset, _clearBounds.Bottom - inset);
                }
            }
        }

        /// <summary>
        /// The month calendar that drops out of a DateField: Monday-first grid, ‹ › month steps,
        /// today ringed, the chosen day filled, and Today / Clear date in the footer.
        /// </summary>
        private sealed class CalendarPopup : Form
        {
            private const int Pad = 12;
            private const int CellWidth = 38;
            private const int CellHeight = 30;
            private const int HeaderHeight = 40;
            private const int WeekdayHeight = 22;
            private const int FooterHeight = 54;
            private const int Columns = 7;
            private const int Rows = 6;

            private static readonly string[] WeekdayLabels = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];
            private static readonly Font MonthFont = new("Segoe UI Semibold", 10F);
            private static readonly Font WeekdayFont = new("Segoe UI Semibold", 7.5F);
            private static readonly Font DayFont = new("Segoe UI", 9F);
            private static readonly Font DayBoldFont = new("Segoe UI Semibold", 9F);
            private static readonly Font LinkFont = new("Segoe UI Semibold", 9F);

            private readonly DateTime? _selected;
            private readonly bool _allowClear;

            private DateTime _month;
            private int _hoverIndex = -1;
            private bool _activated;

            private Rectangle _todayBounds;
            private Rectangle _clearBounds;
            private Rectangle _previousBounds;
            private Rectangle _nextBounds;

            public event Action<DateTime>? DayChosen;
            public event Action? Cleared;

            public CalendarPopup(DateTime? selected, bool allowClear)
            {
                _selected = selected?.Date;
                _allowClear = allowClear;
                var anchor = _selected is DateTime selectedDate && selectedDate.Date >= DateTime.Today
                    ? selectedDate
                    : DateTime.Today;
                _month = new DateTime(anchor.Year, anchor.Month, 1);

                Theme.ThreadFlowTheme.Apply(this);

                Text = "Choose a date";
                BackColor = Palette.BackgroundSecondary.Color;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Font = DayFont;
                KeyPreview = true;
                DoubleBuffered = true;
                ClientSize = new Size(
                    Pad * 2 + CellWidth * Columns,
                    Pad + HeaderHeight + WeekdayHeight + CellHeight * Rows + FooterHeight);

                AutoScaleDimensions = new SizeF(96F, 96F);
                AutoScaleMode = AutoScaleMode.Dpi;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    var creation = base.CreateParams;
                    creation.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: no taskbar or Alt+Tab entry.
                    creation.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                    return creation;
                }
            }

            /// <summary>Opens under the field, flipping above it when there is no room below.</summary>
            public void PlaceBelow(Control anchor)
            {
                var below = anchor.PointToScreen(new Point(0, anchor.Height + 2));
                var screen = Screen.FromPoint(below).WorkingArea;

                var y = below.Y;
                if (y + Height > screen.Bottom)
                {
                    var above = anchor.PointToScreen(Point.Empty);
                    y = above.Y - Height - 2;
                }

                var x = Math.Min(below.X, screen.Right - Width);
                Location = new Point(Math.Max(screen.Left, x), Math.Max(screen.Top, y));
            }

            protected override void OnActivated(EventArgs e)
            {
                _activated = true;
                base.OnActivated(e);
            }

            protected override void OnDeactivate(EventArgs e)
            {
                base.OnDeactivate(e);
                // Only treat this as "the user clicked away" once the calendar actually had focus,
                // so it cannot vanish in the moment it opens.
                if (_activated)
                    Close();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Close();
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.PageUp)
                    ShiftMonth(-1);
                else if (e.KeyCode == Keys.PageDown)
                    ShiftMonth(1);

                base.OnKeyDown(e);
            }

            private float DpiScale => DeviceDpi / 96f;
            private int PadPixels => (int)Math.Round(Pad * DpiScale);
            private int CellPixelsWide => (int)Math.Round(CellWidth * DpiScale);
            private int CellPixelsHigh => (int)Math.Round(CellHeight * DpiScale);
            private int GridTop => PadPixels + (int)Math.Round((HeaderHeight + WeekdayHeight) * DpiScale);
            private int GridLeft => PadPixels;

            private DateTime FirstCell => _month.AddDays(-(((int)_month.DayOfWeek + 6) % 7));

            private Rectangle CellBounds(int index) => new(
                GridLeft + index % Columns * CellPixelsWide,
                GridTop + index / Columns * CellPixelsHigh,
                CellPixelsWide,
                CellPixelsHigh);

            private int DayIndexAt(Point point)
            {
                for (var index = 0; index < Rows * Columns; index++)
                {
                    if (CellBounds(index).Contains(point))
                        return index;
                }

                return -1;
            }

            private void ShiftMonth(int months)
            {
                if (months < 0 && _month <= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1))
                    return;
                if (months > 0 && _month.Year == DateTime.MaxValue.Year && _month.Month == DateTime.MaxValue.Month)
                    return;

                _month = _month.AddMonths(months);
                _hoverIndex = -1;
                Invalidate();
            }

            private void Choose(DateTime date)
            {
                DayChosen?.Invoke(date.Date);
                Close();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                var index = DayIndexAt(e.Location);
                if (index != _hoverIndex)
                {
                    _hoverIndex = index;
                    Invalidate();
                }

                var overAction = _previousBounds.Contains(e.Location) ||
                    _nextBounds.Contains(e.Location) ||
                    _todayBounds.Contains(e.Location) ||
                    (!_clearBounds.IsEmpty && _clearBounds.Contains(e.Location));
                var dayIsSelectable = index >= 0 && FirstCell.AddDays(index).Date >= DateTime.Today;
                Cursor = overAction || dayIsSelectable ? Cursors.Hand : Cursors.Default;
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hoverIndex = -1;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left)
                    return;

                if (_previousBounds.Contains(e.Location))
                {
                    if (_month > new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1))
                        ShiftMonth(-1);
                    return;
                }

                if (_nextBounds.Contains(e.Location))
                {
                    ShiftMonth(1);
                    return;
                }

                if (!_clearBounds.IsEmpty && _clearBounds.Contains(e.Location))
                {
                    Cleared?.Invoke();
                    return;
                }

                if (_todayBounds.Contains(e.Location))
                {
                    Choose(DateTime.Today);
                    return;
                }

                var index = DayIndexAt(e.Location);
                if (index >= 0)
                {
                    var date = FirstCell.AddDays(index);
                    if (date.Date >= DateTime.Today)
                        Choose(date);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var scale = DpiScale;
                var pad = PadPixels;

                using (var border = new Pen(BrandTints.powderBlue.Color, 1f))
                    g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

                // Month caption and the ‹ › steps.
                var headerHeight = (int)Math.Round(HeaderHeight * scale);
                var step = (int)Math.Round(26 * scale);
                var stepTop = pad + (headerHeight - step) / 2;
                _nextBounds = new Rectangle(ClientSize.Width - pad - step, stepTop, step, step);
                _previousBounds = new Rectangle(_nextBounds.Left - step - (int)Math.Round(8 * scale), stepTop, step, step);

                TextRenderer.DrawText(
                    g,
                    _month.ToString("MMMM yyyy"),
                    MonthFont,
                    new Rectangle(pad, pad, _previousBounds.Left - pad, headerHeight),
                    Palette.TextPrimary.Color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                PaintChevron(g, _previousBounds, pointsLeft: true,
                    enabled: _month > new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
                PaintChevron(g, _nextBounds, pointsLeft: false,
                    enabled: !(_month.Year == DateTime.MaxValue.Year && _month.Month == DateTime.MaxValue.Month));

                // Weekday captions.
                var weekdayTop = pad + headerHeight;
                var weekdayHeight = (int)Math.Round(WeekdayHeight * scale);
                for (var column = 0; column < Columns; column++)
                {
                    var bounds = new Rectangle(
                        GridLeft + column * CellPixelsWide,
                        weekdayTop,
                        CellPixelsWide,
                        weekdayHeight);
                    TextRenderer.DrawText(
                        g,
                        WeekdayLabels[column],
                        WeekdayFont,
                        bounds,
                        Palette.TextSecondary.Color,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }

                // Days.
                var diameter = (int)Math.Round(26 * scale);
                var first = FirstCell;
                for (var index = 0; index < Rows * Columns; index++)
                {
                    var date = first.AddDays(index);
                    var cell = CellBounds(index);
                    var inMonth = date.Month == _month.Month && date.Year == _month.Year;
                    var isPast = date.Date < DateTime.Today;
                    var selected = !isPast && _selected == date.Date;
                    var today = date == DateTime.Today;
                    var circle = new Rectangle(
                        cell.X + (cell.Width - diameter) / 2,
                        cell.Y + (cell.Height - diameter) / 2,
                        diameter,
                        diameter);

                    if (selected)
                    {
                        using var fill = new SolidBrush(Palette.Primary.Color);
                        g.FillEllipse(fill, circle);
                    }
                    else if (!isPast && index == _hoverIndex)
                    {
                        using var fill = new SolidBrush(BrandTints.iceBlue.Color);
                        g.FillEllipse(fill, circle);
                    }
                    else if (today)
                    {
                        using var ring = new Pen(Palette.Primary.Color, 1f);
                        g.DrawEllipse(ring, circle);
                    }

                    var color = selected ? Palette.BackgroundSecondary.Color
                        : isPast ? Palette.TextSecondary.Color
                        : inMonth ? Palette.TextPrimary.Color
                        : Palette.TextSecondary.Color;
                    TextRenderer.DrawText(
                        g,
                        date.Day.ToString(),
                        today && !selected ? DayBoldFont : DayFont,
                        cell,
                        color,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }

                // Footer: divider, Today, and (for optional dates) Clear date.
                var gridBottom = GridTop + Rows * CellPixelsHigh;
                using (var divider = new Pen(TableHeaderLineColor, 1f))
                    g.DrawLine(divider, pad, gridBottom + (int)Math.Round(6 * scale), ClientSize.Width - pad, gridBottom + (int)Math.Round(6 * scale));

                var footerHeight = (int)Math.Round(30 * scale);
                var footerTop = gridBottom + (int)Math.Round(10 * scale);
                _todayBounds = PaintLink(g, "Today", pad, footerTop, footerHeight, rightAlign: false);
                _clearBounds = _allowClear
                    ? PaintLink(g, "Clear date", ClientSize.Width - pad, footerTop, footerHeight, rightAlign: true)
                    : Rectangle.Empty;
            }

            private Rectangle PaintLink(Graphics g, string text, int x, int top, int height, bool rightAlign)
            {
                var size = TextRenderer.MeasureText(
                    g,
                    text,
                    LinkFont,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                var bounds = new Rectangle(
                    rightAlign ? x - size.Width : x,
                    top,
                    size.Width,
                    Math.Max(height, size.Height));

                TextRenderer.DrawText(
                    g,
                    text,
                    LinkFont,
                    bounds,
                    Palette.Primary.Color,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoClipping);

                return bounds;
            }

            private void PaintChevron(Graphics g, Rectangle bounds, bool pointsLeft, bool enabled)
            {
                var scale = DpiScale;
                using var pen = new Pen(enabled ? Palette.TextSecondary.Color : TableLineColor, MathF.Max(1f, 1.4f * scale))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };

                var cx = bounds.Left + bounds.Width / 2f;
                var cy = bounds.Top + bounds.Height / 2f;
                var half = 3.5f * scale;
                var direction = pointsLeft ? -1f : 1f;

                g.DrawLines(pen, [
                    new PointF(cx - direction * half / 2f, cy - half),
                    new PointF(cx + direction * half / 2f, cy),
                    new PointF(cx - direction * half / 2f, cy + half)
                ]);
            }
        }

        /// <summary>
        /// A rounded white card dialog: heading and subtitle at the top, the caller's body in the
        /// middle and Cancel / Save in a footer, floating over a dimmed backdrop. Save runs the
        /// supplied action; if it returns an error message the dialog stays open and shows it, so
        /// nothing typed is lost.
        /// </summary>
        private sealed class EditorDialog : Form
        {
            private const int DialogWidth = 600;
            private const int ErrorHeight = 44;

            private readonly Func<Task<string?>> _saveAsync;
            private readonly Label _error = new();
            private readonly RoundedButton _save;
            private readonly RoundedButton _cancel;
            private readonly Panel? _bodyScroll;

            public EditorDialog(
                string headerText,
                string title,
                string subtitle,
                string saveText,
                Control body,
                int bodyHeight,
                Func<Task<string?>> saveAsync,
                Action? initializeInputs = null)
            {
                _saveAsync = saveAsync;

                Theme.ThreadFlowTheme.Apply(this);
                DoubleBuffered = true;
                Theme.DialogChrome.Prepare(this);

                SuspendLayout();

                var pad = Theme.DialogChrome.Pad;
                var innerWidth = DialogWidth - pad * 2;
                var bodyTop = Theme.DialogChrome.HeaderHeight + 20;

                // Keep the whole dialog on screen: a tall body would otherwise push the
                // Cancel / Save buttons past the bottom of the working area.
                var availableHeight = AvailableClientHeight();
                var fixedHeight = bodyTop + 8 + 8 + ErrorHeight + 8 + ButtonHeight + pad;
                var requestedBodyHeight = bodyHeight;
                if (fixedHeight + bodyHeight > availableHeight)
                    bodyHeight = Math.Max(200, availableHeight - fixedHeight);

                var footerDividerTop = bodyTop + bodyHeight + 8;
                var errorTop = footerDividerTop + 8;
                var buttonTop = errorTop + ErrorHeight + 8;

                Text = string.IsNullOrWhiteSpace(headerText) ? title : headerText;
                ClientSize = new Size(DialogWidth, buttonTop + ButtonHeight + pad);

                var heading = string.IsNullOrWhiteSpace(headerText) ? title : headerText;
                var header = Theme.DialogChrome.CreateHeader(this, heading, subtitle, DialogWidth);

                Control bodySlot;
                if (bodyHeight < requestedBodyHeight)
                {
                    // The screen is too short for the full body: keep the dialog on screen and
                    // let the content scroll, so the buttons stay visible and no field is lost.
                    var scroll = new Panel
                    {
                        BackColor = Palette.BackgroundSecondary.Color,
                        Location = new Point(pad, bodyTop),
                        Size = new Size(innerWidth, bodyHeight),
                        AutoScroll = true
                    };
                    body.Location = Point.Empty;
                    body.Size = new Size(
                        innerWidth - SystemInformation.VerticalScrollBarWidth,
                        requestedBodyHeight);
                    scroll.Controls.Add(body);
                    _bodyScroll = scroll;
                    bodySlot = scroll;
                }
                else
                {
                    body.Location = new Point(pad, bodyTop);
                    body.Size = new Size(innerWidth, bodyHeight);
                    bodySlot = body;
                }

                _error.Font = SubtitleFont;
                _error.ForeColor = ErrorTextColor;
                _error.BackColor = Color.Transparent;
                _error.AutoSize = false;
                _error.TextAlign = ContentAlignment.TopLeft;
                _error.Location = new Point(pad, errorTop);
                _error.Size = new Size(innerWidth, ErrorHeight);

                _save = MakePrimaryButton(saveText);
                _save.Size = new Size(150, ButtonHeight);
                _save.Location = new Point(DialogWidth - pad - 150, buttonTop);
                _save.Click += async (_, _) => await SubmitAsync();

                _cancel = MakeSecondaryButton("Cancel");
                _cancel.Size = new Size(110, ButtonHeight);
                _cancel.Location = new Point(_save.Left - 12 - 110, buttonTop);
                _cancel.DialogResult = DialogResult.Cancel;

                var footerDivider = Theme.DialogChrome.CreateDivider(DialogWidth, footerDividerTop);

                Controls.AddRange([header, bodySlot, footerDivider, _error, _save, _cancel]);

                AutoScaleDimensions = new SizeF(96F, 96F);
                AutoScaleMode = AutoScaleMode.Dpi;

                ResumeLayout(false);
                PerformLayout();

                AcceptButton = _save;
                CancelButton = _cancel;

                Shown += (_, _) =>
                {
                    initializeInputs?.Invoke();
                    if (FindFirstInput(body) is { } input)
                    {
                        input.Focus();
                        if (input is TextBox textBox)
                            textBox.SelectAll();
                    }

                    // Focusing the first input makes the scrolling body reveal it, which can leave
                    // the top captions scrolled out of sight. Always open at the top.
                    if (_bodyScroll is not null)
                    {
                        _bodyScroll.AutoScrollPosition = Point.Empty;
                        BeginInvoke(new Action(() =>
                        {
                            if (!IsDisposed && _bodyScroll is { IsDisposed: false })
                                _bodyScroll.AutoScrollPosition = Point.Empty;
                        }));
                    }
                };
            }

            /// <summary>
            /// The tallest client height that still fits on the screen, expressed in the
            /// 96-DPI units this dialog's layout is written in.
            /// </summary>
            private int AvailableClientHeight()
            {
                var workArea = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.WorkingArea;
                var dpi = DeviceDpi > 0 ? DeviceDpi : 96;
                var logical = (int)Math.Round(workArea.Height * 96f / dpi);
                return Math.Max(320, logical - 48);
            }

            private static Control? FindFirstInput(Control parent)
            {
                foreach (Control child in parent.Controls)
                {
                    if (child is TextBox or ComboBox or NumericUpDown)
                        return child;

                    if (FindFirstInput(child) is { } found)
                        return found;
                }

                return null;
            }

            private async Task SubmitAsync()
            {
                _error.Text = string.Empty;
                _save.Enabled = false;
                _cancel.Enabled = false;
                try
                {
                    var error = await _saveAsync();
                    if (error is null)
                    {
                        DialogResult = DialogResult.OK;
                        return;
                    }

                    _error.Text = error;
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
        }

        /// <summary>
        /// The label sheet as it will come out of the printer, page by page, before any paper is
        /// used. Closing keeps everything untouched; Print labels carries on to the printer.
        /// </summary>
        private sealed class LabelPreviewDialog : Form
        {
            private const int DialogWidth = 860;
            private const int PreferredPreviewHeight = 500;
            private static readonly Color PreviewSurface = Color.FromArgb(236, 240, 247);

            private readonly PrintDocument _document;
            private readonly InventoryProductDto _product;
            private readonly int _labels;
            private readonly int _perPage;
            private readonly int _pages;
            private readonly Panel _paper;
            private readonly LabelSheetView _sheet = new();
            private readonly Label _pageLabel = new();
            private readonly Theme.DialogButton _previous = new("Previous", primary: false);
            private readonly Theme.DialogButton _next = new("Next", primary: false);
            private int _pageIndex;

            internal LabelPreviewDialog(PrintDocument document, InventoryProductDto product, int labels)
            {
                _document = document;
                _product = product;
                _labels = labels;

                var printable = PrintableBounds(document.DefaultPageSettings);
                _perPage = Math.Max(1, LabelsPerPage(printable));
                _pages = Math.Max(1, (labels + _perPage - 1) / _perPage);

                Theme.DialogChrome.Prepare(this);
                SuspendLayout();

                var pad = Theme.DialogChrome.Pad;
                var innerWidth = DialogWidth - pad * 2;
                var bodyTop = Theme.DialogChrome.HeaderHeight + 20;

                // Keep the card on screen: on a short display the sheet area gives up the room
                // the footer needs, instead of pushing the buttons off the card.
                var previewHeight = PreferredPreviewHeight;
                var workArea = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.WorkingArea;
                var dpi = DeviceDpi > 0 ? DeviceDpi : 96;
                var maxHeight = Math.Max(480, (int)Math.Round(workArea.Height * 96f / dpi) - 48);
                var fixedHeight = bodyTop + 12 + 30 + 12 + 1 + 20 + Theme.DialogChrome.ButtonHeight + pad;
                if (fixedHeight + previewHeight > maxHeight)
                    previewHeight = Math.Max(240, maxHeight - fixedHeight);

                var pagerTop = bodyTop + previewHeight + 12;
                var dividerTop = pagerTop + 30 + 12;
                var buttonTop = dividerTop + 20;

                Text = "Print SKU labels";
                ClientSize = new Size(DialogWidth, buttonTop + Theme.DialogChrome.ButtonHeight + pad);

                var header = Theme.DialogChrome.CreateHeader(
                    this,
                    "SKU labels",
                    $"{product.Sku} — {product.Name} · {labels} label(s) · {_perPage} fit on a page",
                    DialogWidth);

                // Paper at close to its real size: as wide as the card allows, with the rest of
                // the sheet reached by the scrollbar instead of shrinking the labels to nothing.
                var paperSize = document.DefaultPageSettings.PaperSize;
                var scale = Math.Min(1f, (innerWidth - 24 - SystemInformation.VerticalScrollBarWidth) / (float)Math.Max(1, paperSize.Width));

                _paper = new Panel
                {
                    Location = new Point(pad, bodyTop),
                    Size = new Size(innerWidth, previewHeight),
                    BackColor = PreviewSurface,
                    AutoScroll = true
                };

                _sheet.Location = new Point(6, 6);
                _sheet.Size = new Size(
                    Math.Max(1, (int)Math.Round(paperSize.Width * scale)),
                    Math.Max(1, (int)Math.Round(paperSize.Height * scale)));
                _paper.Controls.Add(_sheet);

                _pageLabel.Font = Theme.DialogChrome.SubtitleFont;
                _pageLabel.ForeColor = Theme.DialogChrome.MutedColor;
                _pageLabel.BackColor = Color.Transparent;
                _pageLabel.AutoSize = false;
                _pageLabel.TextAlign = ContentAlignment.MiddleLeft;
                _pageLabel.Location = new Point(pad, pagerTop);
                _pageLabel.Size = new Size(120, 30);

                _previous.Size = new Size(96, 30);
                _previous.Location = new Point(pad + 124, pagerTop);
                _previous.Click += (_, _) => ShowPage(_pageIndex - 1);

                _next.Size = new Size(96, 30);
                _next.Location = new Point(pad + 124 + 96 + 8, pagerTop);
                _next.Click += (_, _) => ShowPage(_pageIndex + 1);

                var print = new Theme.DialogButton("Print labels", primary: true) { DialogResult = DialogResult.OK };
                print.Location = new Point(DialogWidth - pad - print.Width, buttonTop);

                var close = new Theme.DialogButton("Close", primary: false) { DialogResult = DialogResult.Cancel };
                close.Location = new Point(print.Left - 12 - close.Width, buttonTop);

                var divider = Theme.DialogChrome.CreateDivider(DialogWidth, dividerTop);

                Controls.AddRange([header, _paper, _pageLabel, _previous, _next, divider, close, print]);

                AutoScaleDimensions = new SizeF(96F, 96F);
                AutoScaleMode = AutoScaleMode.Dpi;

                ResumeLayout(false);
                PerformLayout();

                AcceptButton = print;
                CancelButton = close;

                ShowPage(0);
            }

            private void ShowPage(int index)
            {
                _pageIndex = Math.Clamp(index, 0, _pages - 1);
                _pageLabel.Text = _pages == 1 ? "1 page" : $"Page {_pageIndex + 1} of {_pages}";
                _previous.Enabled = _pageIndex > 0;
                _next.Enabled = _pageIndex < _pages - 1;

                // The last page usually carries fewer labels than a full sheet.
                var labelsOnPage = Math.Min(_perPage, _labels - _pageIndex * _perPage);
                _sheet.ShowPage(RenderSheet(labelsOnPage));

                // Every page starts at the top of the paper.
                _paper.AutoScrollPosition = Point.Empty;
            }

            private Bitmap RenderSheet(int labelsOnPage)
            {
                var settings = _document.DefaultPageSettings;
                var paperSize = settings.PaperSize;

                // Rendered well above screen resolution and scaled back down by the control, so
                // the small label type stays sharp instead of looking blocky on screen.
                const float SuperSample = 2.5f;
                var page = new Bitmap(
                    Math.Max(1, (int)Math.Round(paperSize.Width * SuperSample)),
                    Math.Max(1, (int)Math.Round(paperSize.Height * SuperSample)));
                page.SetResolution(100f * SuperSample, 100f * SuperSample);
                using (var graphics = Graphics.FromImage(page))
                {
                    // Bitmap world units are pixels, so this maps the sheet's hundredths of an
                    // inch onto the supersampled pixels the preview is drawn with.
                    graphics.ScaleTransform(SuperSample, SuperSample);
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    graphics.Clear(Color.White);
                    DrawSkuLabelSheet(graphics, PrintableBounds(settings), _product, labelsOnPage);
                }

                return page;
            }

            /// <summary>The white sheet itself, drawn from the same renderer the printer uses.</summary>
            private sealed class LabelSheetView : Control
            {
                private Bitmap? _page;

                internal LabelSheetView()
                {
                    SetStyle(
                        ControlStyles.UserPaint |
                        ControlStyles.AllPaintingInWmPaint |
                        ControlStyles.OptimizedDoubleBuffer |
                        ControlStyles.ResizeRedraw,
                        true);
                    BackColor = Color.White;
                }

                internal void ShowPage(Bitmap page)
                {
                    var previous = _page;
                    _page = page;
                    previous?.Dispose();
                    Invalidate();
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    if (_page is null)
                    {
                        e.Graphics.Clear(BackColor);
                        return;
                    }

                    e.Graphics.DrawImage(_page, new Rectangle(Point.Empty, ClientSize));
                }

                protected override void Dispose(bool disposing)
                {
                    if (disposing)
                    {
                        _page?.Dispose();
                        _page = null;
                    }

                    base.Dispose(disposing);
                }
            }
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

        private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            // Keep the corners from being larger than the shape itself.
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

        // ---- Custom controls ----

        /// <summary>
        /// A sidebar row with a line icon. The active page gets a full-width light-blue
        /// highlight, matching the navigation style used by the platform tools.
        /// </summary>
        private sealed class SidebarNavButton : Button
        {
            private readonly NavIcon _icon;
            private bool _active;
            private bool _hover;

            public SidebarNavButton(string text, NavIcon icon)
            {
                Text = text;
                _icon = icon;
                Font = NavFont;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.PushButton;

                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true);
            }

            [DefaultValue(false)]
            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public bool Active
            {
                get => _active;
                set
                {
                    _active = value;
                    Invalidate();
                }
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
                Invalidate();
                base.OnMouseLeave(e);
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

            protected override void OnPaint(PaintEventArgs pevent)
            {
                var g = pevent.Graphics;
                var parentBack = Parent?.BackColor ?? BackColor;
                g.Clear(parentBack);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var scale = DeviceDpi / 96f;
                var inset = (int)Math.Round(NavInset * scale);

                // The highlight is an inset bar (not full width), like Docker Desktop.
                var barBounds = new Rectangle(inset, 0, Math.Max(1, Width - inset * 2), Height);
                var fillColor = _active
                    ? SidebarActiveColor
                    : _hover ? SidebarHoverColor : parentBack;
                using (var fill = new SolidBrush(fillColor))
                {
                    g.FillRectangle(fill, barBounds);
                }

                var iconSize = (int)Math.Round(18 * scale);
                var iconBounds = new Rectangle(
                    inset + (int)Math.Round(16 * scale),
                    (Height - iconSize) / 2,
                    iconSize,
                    iconSize);
                var iconColor = NavIconColor; // thin gray line icons, even when selected
                DrawIcon(g, _icon, iconBounds, iconColor, scale);

                var textX = inset + (int)Math.Round(48 * scale);
                var textBounds = new Rectangle(
                    textX,
                    0,
                    Math.Max(10, Width - textX - (int)Math.Round(16 * scale)),
                    Height);
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    textBounds,
                    Color.Black,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);

                if (Focused && ShowFocusCues)
                {
                    using var focusPen = new Pen(Color.FromArgb(120, Palette.Primary.Color), 1f);
                    g.DrawRectangle(focusPen, inset + 2, 2, Width - inset * 2 - 5, Height - 5);
                }
            }

            private static void DrawIcon(Graphics g, NavIcon icon, Rectangle bounds, Color color, float scale)
            {
                // Thin outline icons in the style of Docker Desktop.
                using var pen = new Pen(color, Math.Max(1f, 1.25f * scale))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };

                float cx = bounds.X + bounds.Width / 2f;
                float cy = bounds.Y + bounds.Height / 2f;
                float r = bounds.Width / 2f;

                switch (icon)
                {
                    case NavIcon.Products:
                        {
                            // Isometric cube (like the Containers icon in Docker Desktop).
                            var top = new PointF(cx, cy - r);
                            var upperRight = new PointF(cx + r * 0.87f, cy - r * 0.5f);
                            var lowerRight = new PointF(cx + r * 0.87f, cy + r * 0.5f);
                            var bottom = new PointF(cx, cy + r);
                            var lowerLeft = new PointF(cx - r * 0.87f, cy + r * 0.5f);
                            var upperLeft = new PointF(cx - r * 0.87f, cy - r * 0.5f);
                            var center = new PointF(cx, cy);

                            g.DrawPolygon(pen, [top, upperRight, lowerRight, bottom, lowerLeft, upperLeft]);
                            g.DrawLine(pen, upperLeft, center);
                            g.DrawLine(pen, upperRight, center);
                            g.DrawLine(pen, center, bottom);
                            break;
                        }

                    case NavIcon.Suppliers:
                        {
                            // Delivery truck: cargo box, cab and two wheels.
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            g.DrawRectangle(pen, x0 + 1f * u, y0 + 3.5f * u, 9f * u, 8f * u);
                            g.DrawLines(pen, [
                                new PointF(x0 + 10f * u, y0 + 6.5f * u),
                            new PointF(x0 + 14f * u, y0 + 6.5f * u),
                            new PointF(x0 + 17f * u, y0 + 9.5f * u),
                            new PointF(x0 + 17f * u, y0 + 11.5f * u),
                            new PointF(x0 + 10f * u, y0 + 11.5f * u)
                            ]);
                            g.DrawEllipse(pen, x0 + 3f * u, y0 + 11f * u, 4f * u, 4f * u);
                            g.DrawEllipse(pen, x0 + 11f * u, y0 + 11f * u, 4f * u, 4f * u);
                            break;
                        }

                    case NavIcon.Receipts:
                        {
                            // Inbox tray with an arrow dropping in (stock coming in).
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            g.DrawPolygon(pen, [
                                new PointF(x0 + 1f * u, y0 + 10f * u),
                            new PointF(x0 + 1f * u, y0 + 16f * u),
                            new PointF(x0 + 17f * u, y0 + 16f * u),
                            new PointF(x0 + 17f * u, y0 + 10f * u),
                            new PointF(x0 + 12f * u, y0 + 10f * u),
                            new PointF(x0 + 11f * u, y0 + 12.5f * u),
                            new PointF(x0 + 7f * u, y0 + 12.5f * u),
                            new PointF(x0 + 6f * u, y0 + 10f * u)
                            ]);
                            g.DrawLine(pen, x0 + 9f * u, y0 + 1.5f * u, x0 + 9f * u, y0 + 8.5f * u);
                            g.DrawLines(pen, [
                                new PointF(x0 + 6f * u, y0 + 5.5f * u),
                            new PointF(x0 + 9f * u, y0 + 8.5f * u),
                            new PointF(x0 + 12f * u, y0 + 5.5f * u)
                            ]);
                            break;
                        }

                    case NavIcon.Orders:
                        {
                            // Purchase order: a sheet with lines and a stamp.
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            g.DrawRectangle(pen, x0 + 3f * u, y0 + 1.5f * u, 12f * u, 15f * u);
                            for (var i = 0; i < 3; i++)
                            {
                                var lineY = y0 + (5f + i * 3.2f) * u;
                                g.DrawLine(pen, x0 + 5.5f * u, lineY, x0 + (i == 2 ? 9f : 12.5f) * u, lineY);
                            }
                            break;
                        }

                    case NavIcon.StockControl:
                        {
                            // Stacked stock shelves.
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            for (var i = 0; i < 3; i++)
                            {
                                var shelfTop = y0 + (2f + i * 5f) * u;
                                g.DrawRectangle(pen, x0 + 2f * u, shelfTop, 14f * u, 3.6f * u);
                            }
                            break;
                        }

                    case NavIcon.StockHistory:
                        {
                            // Clock face with hands: the record of past movements.
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            g.DrawEllipse(pen, x0 + 2.5f * u, y0 + 2.5f * u, 13f * u, 13f * u);
                            g.DrawLine(pen, cx, cy, cx, cy - 4f * u);
                            g.DrawLine(pen, cx, cy, cx + 3.5f * u, cy + 1.5f * u);
                            break;
                        }

                                        case NavIcon.Materials:
                        {
                            // Thread spool: the raw material the production line consumes.
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            g.DrawPolygon(pen, [
                                new PointF(x0 + 3f * u, y0 + 3f * u),
                            new PointF(x0 + 15f * u, y0 + 3f * u),
                            new PointF(x0 + 15f * u, y0 + 5.5f * u),
                            new PointF(x0 + 13f * u, y0 + 5.5f * u),
                            new PointF(x0 + 13f * u, y0 + 12.5f * u),
                            new PointF(x0 + 15f * u, y0 + 12.5f * u),
                            new PointF(x0 + 15f * u, y0 + 15f * u),
                            new PointF(x0 + 3f * u, y0 + 15f * u),
                            new PointF(x0 + 3f * u, y0 + 12.5f * u),
                            new PointF(x0 + 5f * u, y0 + 12.5f * u),
                            new PointF(x0 + 5f * u, y0 + 5.5f * u),
                            new PointF(x0 + 3f * u, y0 + 5.5f * u)
                            ]);
                            // Thread wound around the barrel.
                            g.DrawLine(pen, x0 + 5f * u, y0 + 8.5f * u, x0 + 13f * u, y0 + 6.5f * u);
                            g.DrawLine(pen, x0 + 5f * u, y0 + 11.5f * u, x0 + 13f * u, y0 + 9.5f * u);
                            break;
                        }

                    case NavIcon.MaterialRequests:
                        {
                            // Requisition clipboard: materials production has asked for.
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            g.DrawRectangle(pen, x0 + 3.5f * u, y0 + 2.5f * u, 11f * u, 14f * u);
                            g.DrawRectangle(pen, x0 + 6.5f * u, y0 + 1f * u, 5f * u, 3f * u);
                            g.DrawLine(pen, x0 + 6f * u, y0 + 7f * u, x0 + 12f * u, y0 + 7f * u);
                            g.DrawLine(pen, x0 + 6f * u, y0 + 10f * u, x0 + 12f * u, y0 + 10f * u);
                            g.DrawLines(pen, [
                                new PointF(x0 + 6f * u, y0 + 13f * u),
                            new PointF(x0 + 8f * u, y0 + 14.5f * u),
                            new PointF(x0 + 12f * u, y0 + 12f * u)
                            ]);
                            break;
                        }

                    case NavIcon.MaterialOrders:
                        {
                            // Taped supplier parcel: the order that brings raw material in.
                            var u = bounds.Width / 18f;
                            var x0 = bounds.X;
                            var y0 = bounds.Y;
                            g.DrawRectangle(pen, x0 + 2f * u, y0 + 5f * u, 14f * u, 11f * u);
                            g.DrawLines(pen, [
                                new PointF(x0 + 2f * u, y0 + 5f * u),
                            new PointF(x0 + 9f * u, y0 + 1.5f * u),
                            new PointF(x0 + 16f * u, y0 + 5f * u)
                            ]);
                            g.DrawLine(pen, x0 + 9f * u, y0 + 1.5f * u, x0 + 9f * u, y0 + 16f * u);
                            break;
                        }

                    case NavIcon.LogOut:
                    {
                        // Open door bracket with an arrow leaving it.
                            var left = bounds.X + (int)Math.Round(1 * scale);
                            var top = bounds.Y + (int)Math.Round(1 * scale);
                            var bottom = bounds.Bottom - (int)Math.Round(1 * scale);
                            var doorRight = bounds.X + (int)Math.Round(10 * scale);

                            g.DrawLines(pen, [
                                new Point(doorRight, top),
                            new Point(left, top),
                            new Point(left, bottom),
                            new Point(doorRight, bottom)
                            ]);

                            var midY = bounds.Y + bounds.Height / 2;
                            var arrowStart = bounds.X + (int)Math.Round(6 * scale);
                            var arrowEnd = bounds.Right - (int)Math.Round(1 * scale);
                            g.DrawLine(pen, arrowStart, midY, arrowEnd, midY);

                            var head = (int)Math.Round(3.5f * scale);
                            g.DrawLine(pen, arrowEnd - head, midY - head, arrowEnd, midY);
                            g.DrawLine(pen, arrowEnd - head, midY + head, arrowEnd, midY);
                            break;
                        }
                }
            }
        }

        /// <summary>
        /// A panel that lets mouse hit-testing fall through at the window edges, so the borderless
        /// form underneath can offer its resize handles even though panels cover its whole surface.
        /// </summary>
        private sealed class ResizeEdgePanel : Panel
        {
            private const int WmNcHitTest = 0x84;
            private const int HtTransparent = -1;

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WmNcHitTest && FindForm() is { WindowState: FormWindowState.Normal } form)
                {
                    var screenPoint = new Point(
                        (short)(m.LParam.ToInt64() & 0xFFFF),
                        (short)((m.LParam.ToInt64() >> 16) & 0xFFFF));
                    var point = form.PointToClient(screenPoint);
                    var grip = (int)Math.Round(6 * form.DeviceDpi / 96f);

                    if (point.X < grip || point.X >= form.ClientSize.Width - grip ||
                        point.Y < grip || point.Y >= form.ClientSize.Height - grip)
                    {
                        m.Result = HtTransparent;
                        return;
                    }
                }

                base.WndProc(ref m);
            }
        }

        private enum CaptionGlyph
        {
            Minimize,
            Maximize,
            Restore,
            Close
        }

        /// <summary>
        /// White minimize / maximize / close button for the blue header bar. Hover shows a soft
        /// highlight; the close button turns red like a standard Windows title bar.
        /// </summary>
        private sealed class CaptionButton : Control
        {
            private CaptionGlyph _glyph;
            private bool _hover;

            // White by default (for the blue header bars); light headers can set a dark colour.
            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public Color GlyphColor { get; set; } = Color.White;

            public CaptionButton(CaptionGlyph glyph)
            {
                _glyph = glyph;
                TabStop = false;
                Cursor = Cursors.Default;
                AccessibleRole = AccessibleRole.PushButton;
                AccessibleName = glyph.ToString();

                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.StandardClick,
                    true);
            }

            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public CaptionGlyph Glyph
            {
                get => _glyph;
                set
                {
                    _glyph = value;
                    AccessibleName = value.ToString();
                    Invalidate();
                }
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
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent?.BackColor ?? BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                if (_hover)
                {
                    var hoverColor = _glyph == CaptionGlyph.Close
                        ? Color.FromArgb(232, 17, 35)
                        : Color.FromArgb(46, Color.White);
                    using var hoverBrush = new SolidBrush(hoverColor);
                    g.FillRectangle(hoverBrush, ClientRectangle);
                }

                var scale = DeviceDpi / 96f;
                var glyphColor = _hover && _glyph == CaptionGlyph.Close ? Color.White : GlyphColor;
                using var pen = new Pen(glyphColor, Math.Max(1f, 1.2f * scale))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };

                var half = 5f * scale;
                var cx = Width / 2f;
                var cy = Height / 2f;

                switch (_glyph)
                {
                    case CaptionGlyph.Minimize:
                        g.DrawLine(pen, cx - half, cy, cx + half, cy);
                        break;

                    case CaptionGlyph.Maximize:
                        g.DrawRectangle(pen, cx - half, cy - half, half * 2, half * 2);
                        break;

                    case CaptionGlyph.Restore:
                        {
                            var offset = 2.5f * scale;
                            g.DrawRectangle(pen, cx - half, cy - half + offset, half * 2 - offset, half * 2 - offset);
                            g.DrawLines(pen, [
                                new PointF(cx - half + offset, cy - half + offset),
                            new PointF(cx - half + offset, cy - half),
                            new PointF(cx + half, cy - half),
                            new PointF(cx + half, cy + half - offset),
                            new PointF(cx + half - offset, cy + half - offset)
                            ]);
                            break;
                        }

                    case CaptionGlyph.Close:
                        g.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
                        g.DrawLine(pen, cx - half, cy + half, cx + half, cy - half);
                        break;
                }
            }
        }

        /// <summary>
        /// Round account button for the blue header bar: a dark circle with the first letter of the
        /// signed-in email. A soft light ring shows while the mouse is over it or its card is open.
        /// </summary>
        private sealed class AvatarButton : Control
        {
            private bool _hover;
            private bool _open;

            public AvatarButton()
            {
                TabStop = false;
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.PushButton;
                AccessibleName = "Account";

                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.StandardClick,
                    true);
            }

            [DefaultValue(false)]
            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public bool Open
            {
                get => _open;
                set
                {
                    if (_open == value)
                        return;

                    _open = value;
                    Invalidate();
                }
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
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent?.BackColor ?? BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var scale = DeviceDpi / 96f;
                var diameter = Math.Min(Width, Height) - 1;
                var outer = new Rectangle((Width - diameter) / 2, (Height - diameter) / 2, diameter, diameter);

                if (_open || _hover)
                {
                    using var halo = new SolidBrush(Color.FromArgb(_open ? 70 : 40, Color.White));
                    g.FillEllipse(halo, outer);
                }

                var inset = (int)Math.Round(4 * scale);
                var inner = Rectangle.Inflate(outer, -inset, -inset);
                using (var fill = new SolidBrush(AvatarFillColor))
                {
                    g.FillEllipse(fill, inner);
                }

                TextRenderer.DrawText(
                    g,
                    Text,
                    AvatarFont,
                    inner,
                    Color.White,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix);
            }
        }

        /// <summary>
        /// The account card that drops down from the header avatar: a colourful banner, a big avatar
        /// with the first letter of the email, the role in an oval and the email underneath.
        /// It closes when the person clicks anywhere else or presses Esc.
        /// </summary>
        private sealed class ProfilePopup : Form
        {
            private const int CsDropShadow = 0x00020000;

            private readonly string _initial;
            private readonly string _email;
            private readonly string _role;
            private readonly float _scale;

            public ProfilePopup(string initial, string email, string role, float scale)
            {
                _initial = initial;
                _email = email;
                _role = role;
                _scale = scale;

                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                BackColor = Palette.BackgroundSecondary.Color;
                DoubleBuffered = true;

                // Wide enough for the whole email, within sensible limits.
                var emailWidth = TextRenderer.MeasureText(email, ProfileEmailFont).Width;
                var width = Math.Clamp(emailWidth + Px(72), Px(280), Px(460));
                ClientSize = new Size(width, Px(196));
            }

            private int Px(float designUnits) => (int)Math.Round(designUnits * _scale);

            protected override CreateParams CreateParams
            {
                get
                {
                    // Soft drop shadow around the card.
                    var parameters = base.CreateParams;
                    parameters.ClassStyle |= CsDropShadow;
                    return parameters;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);

                // Rounded corners on Windows 11 (build 22000+); older versions keep square corners.
                if (Environment.OSVersion.Version.Build >= 22000)
                {
                    var preference = DwmwcpRound;
                    _ = DwmSetWindowAttribute(Handle, DwmwaWindowCornerPreference, ref preference, sizeof(int));
                }
            }

            // Clicking anywhere outside the card (or switching to another window) closes it.
            protected override void OnDeactivate(EventArgs e)
            {
                base.OnDeactivate(e);
                Close();
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == Keys.Escape)
                {
                    Close();
                    return true;
                }

                return base.ProcessCmdKey(ref msg, keyData);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Palette.BackgroundSecondary.Color);

                const TextFormatFlags centered =
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix;

                var bannerHeight = Px(68);
                PaintBanner(g, new Rectangle(0, 0, ClientSize.Width, bannerHeight));

                // Big avatar, centred on the lower edge of the banner.
                var avatarSize = Px(72);
                var avatar = new Rectangle(
                    (ClientSize.Width - avatarSize) / 2,
                    bannerHeight - avatarSize / 2,
                    avatarSize,
                    avatarSize);
                using (var fill = new SolidBrush(Palette.Primary.Color))
                {
                    g.FillEllipse(fill, avatar);
                }

                TextRenderer.DrawText(g, _initial, ProfileInitialFont, avatar, Color.White, centered);

                // Role in an oval.
                var roleTextWidth = TextRenderer.MeasureText(
                    _role,
                    ProfileRoleFont,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                var pillWidth = roleTextWidth + Px(20);
                var pillHeight = Px(22);
                var pill = new Rectangle(
                    (ClientSize.Width - pillWidth) / 2,
                    avatar.Bottom + Px(14),
                    pillWidth,
                    pillHeight);
                using (var path = RoundedRectangle(pill, pill.Height / 2))
                using (var fill = new SolidBrush(ProfileRolePillColor))
                {
                    g.FillPath(fill, path);
                }

                TextRenderer.DrawText(g, _role, ProfileRoleFont, pill, Color.White, centered);

                // Email.
                var emailBounds = new Rectangle(Px(16), pill.Bottom + Px(10), ClientSize.Width - Px(32), Px(26));
                TextRenderer.DrawText(
                    g,
                    _email,
                    ProfileEmailFont,
                    emailBounds,
                    Palette.TextPrimary.Color,
                    centered | TextFormatFlags.EndEllipsis);
            }

            // Orange, yellow, sky blue and purple washes with a pale swoosh across them.
            private static void PaintBanner(Graphics g, Rectangle bounds)
            {
                var state = g.Save();
                g.SetClip(bounds);

                using (var sky = new LinearGradientBrush(bounds, Color.White, Color.White, 10f))
                {
                    sky.InterpolationColors = new ColorBlend
                    {
                        Positions = [0f, 0.28f, 0.5f, 0.75f, 1f],
                        Colors =
                        [
                            Color.FromArgb(235, 125, 25),
                            Color.FromArgb(252, 215, 120),
                            Color.FromArgb(52, 170, 235),
                            Color.FromArgb(96, 72, 232),
                            Color.FromArgb(126, 34, 200)
                        ]
                    };
                    g.FillRectangle(sky, bounds);
                }

                using (var cyan = new SolidBrush(Color.FromArgb(190, 20, 170, 232)))
                {
                    g.FillEllipse(
                        cyan,
                        bounds.Left - bounds.Width * 0.12f,
                        bounds.Top + bounds.Height * 0.45f,
                        bounds.Width * 0.5f,
                        bounds.Height * 1.1f);
                }

                using (var violet = new SolidBrush(Color.FromArgb(150, 150, 40, 210)))
                {
                    g.FillEllipse(
                        violet,
                        bounds.Left + bounds.Width * 0.62f,
                        bounds.Top - bounds.Height * 0.4f,
                        bounds.Width * 0.5f,
                        bounds.Height * 1.2f);
                }

                using (var swoosh = new GraphicsPath())
                {
                    swoosh.AddBezier(
                        bounds.Left, bounds.Bottom - bounds.Height * 0.1f,
                        bounds.Left + bounds.Width * 0.30f, bounds.Top - bounds.Height * 0.05f,
                        bounds.Left + bounds.Width * 0.60f, bounds.Bottom + bounds.Height * 0.15f,
                        bounds.Right, bounds.Top + bounds.Height * 0.30f);
                    swoosh.AddLine(bounds.Right, bounds.Top + bounds.Height * 0.30f, bounds.Right, bounds.Bottom);
                    swoosh.AddLine(bounds.Right, bounds.Bottom, bounds.Left, bounds.Bottom);
                    swoosh.CloseFigure();

                    using var wash = new SolidBrush(Color.FromArgb(48, Color.White));
                    g.FillPath(wash, swoosh);
                }

                g.Restore(state);
            }
        }

        /// <summary>
        /// Read-only branch badge for the page header: a rounded outline holding a small grey
        /// "BRANCH" label, a thin divider and the branch name. Its right edge stays put when the
        /// name changes (it grows towards the left), so it never drifts into the Refresh button.
        /// </summary>
        private sealed class BranchBadge : Control
        {
            private static readonly Font CaptionFont = new("Segoe UI", 8.5F);
            private static readonly Font NameFont = new("Segoe UI Semibold", 11F);

            private string? _branchName;

            public BranchBadge()
            {
                TabStop = false;
                AccessibleRole = AccessibleRole.StaticText;
                AccessibleName = "Branch";

                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true);
            }

            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public string? BranchName
            {
                get => _branchName;
                set
                {
                    _branchName = value;
                    AccessibleName = string.IsNullOrWhiteSpace(value) ? "Branch" : $"Branch: {value}";
                    FitToText();
                    Invalidate();
                }
            }

            private string DisplayName => string.IsNullOrWhiteSpace(_branchName) ? "No branch available" : _branchName;

            private const TextFormatFlags MeasureFlags =
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

            private void FitToText()
            {
                var scale = DeviceDpi / 96f;
                var width = Px(18, scale) * 2 + Px(12, scale) * 2 + 1
                    + TextRenderer.MeasureText("BRANCH", CaptionFont, new Size(int.MaxValue, int.MaxValue), MeasureFlags).Width
                    + TextRenderer.MeasureText(DisplayName, NameFont, new Size(int.MaxValue, int.MaxValue), MeasureFlags).Width;

                // Keep the right edge where it is; the badge grows or shrinks towards the left.
                SetBounds(Right - width, Top, width, Height);
            }

            private static int Px(float designUnits, float scale) => (int)Math.Round(designUnits * scale);

            protected override void OnDpiChangedAfterParent(EventArgs e)
            {
                base.OnDpiChangedAfterParent(e);
                FitToText();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent?.BackColor ?? BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var scale = DeviceDpi / 96f;
                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = RoundedRectangle(bounds, bounds.Height / 2))
                using (var fill = new SolidBrush(Palette.BackgroundSecondary.Color))
                using (var border = new Pen(BrandTints.powderBlue.Color, 1f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(border, path);
                }

                var padding = Px(18, scale);
                var gap = Px(12, scale);
                var captionWidth = TextRenderer.MeasureText(
                    "BRANCH", CaptionFont, new Size(int.MaxValue, int.MaxValue), MeasureFlags).Width;

                const TextFormatFlags flags =
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoPadding;

                var captionBounds = new Rectangle(padding, 0, captionWidth, Height);
                TextRenderer.DrawText(g, "BRANCH", CaptionFont, captionBounds, Palette.TextSecondary.Color, flags);

                var dividerX = captionBounds.Right + gap;
                var dividerInset = Height / 4;
                using (var divider = new Pen(BrandTints.powderBlue.Color, 1f))
                {
                    g.DrawLine(divider, dividerX, dividerInset, dividerX, Height - dividerInset - 1);
                }

                var nameBounds = new Rectangle(
                    dividerX + 1 + gap, 0, Math.Max(1, Width - (dividerX + 1 + gap) - padding), Height);
                TextRenderer.DrawText(
                    g, DisplayName, NameFont, nameBounds, Palette.TextPrimary.Color, flags | TextFormatFlags.EndEllipsis);
            }
        }

        /// <summary>Small dark-blue pill with white text (the "PERSONAL" badge in Docker Desktop).</summary>
        private sealed class RolePill : Control
        {
            public RolePill(string text)
            {
                Text = text;
                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true);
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

                TextRenderer.DrawText(
                    g,
                    Text,
                    PillFont,
                    bounds,
                    Color.White,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix);
            }
        }

        /// <summary>
        /// Search field for the blue header bar: magnifier icon, white text, a "Ctrl+K" badge while
        /// empty and a clear (x) button once something is typed.
        /// </summary>
        private sealed class HeaderSearchBox : Control
        {
            private readonly TextBox _input = new();
            private readonly Label _hint = new();
            private bool _silent;
            private bool _clearHover;

            public HeaderSearchBox(string placeholder)
            {
                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true);
                Cursor = Cursors.IBeam;

                _input.BorderStyle = BorderStyle.None;
                _input.AutoSize = false; // we set the height ourselves so letter tails (g, y, p) are not clipped
                _input.Font = SearchFont;
                _input.ForeColor = Color.White;
                _input.BackColor = SearchFillColor;
                _input.MaxLength = 100;
                _input.AccessibleName = "Search";
                _input.TextChanged += (_, _) =>
                {
                    UpdateHint();
                    Invalidate();
                    if (!_silent)
                        SearchChanged?.Invoke(this, EventArgs.Empty);
                };
                _input.GotFocus += (_, _) => { UpdateHint(); Invalidate(); };
                _input.LostFocus += (_, _) => { UpdateHint(); Invalidate(); };
                _input.KeyDown += (_, e) =>
                {
                    if (e.KeyCode == Keys.Escape && _input.TextLength > 0)
                    {
                        _input.Clear();
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                };

                _hint.Text = placeholder;
                _hint.Font = SearchFont;
                _hint.ForeColor = Color.FromArgb(214, 227, 252);
                _hint.BackColor = SearchFillColor;
                _hint.AutoSize = false;
                _hint.TextAlign = ContentAlignment.MiddleLeft;
                _hint.Cursor = Cursors.IBeam;
                _hint.Click += (_, _) => _input.Focus();

                Controls.Add(_input);
                Controls.Add(_hint);
                _hint.BringToFront();
            }

            public event EventHandler? SearchChanged;

            public string SearchText => _input.Text;

            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public string PlaceholderText
            {
                get => _hint.Text;
                set => _hint.Text = value;
            }

            /// <summary>Changes the text without raising SearchChanged.</summary>
            public void SetSearchText(string text)
            {
                _silent = true;
                try
                {
                    _input.Text = text;
                }
                finally
                {
                    _silent = false;
                }
            }

            public void FocusInput()
            {
                _input.Focus();
                _input.SelectAll();
            }

            // The hint hides while the box has focus so the text caret stays visible.
            private void UpdateHint() => _hint.Visible = _input.TextLength == 0 && !_input.Focused;

            private Rectangle ClearBounds()
            {
                var scale = DeviceDpi / 96f;
                var size = (int)Math.Round(22 * scale);
                return new Rectangle(Width - size - (int)Math.Round(10 * scale), (Height - size) / 2, size, size);
            }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);

                var scale = DeviceDpi / 96f;
                var left = (int)Math.Round(40 * scale);
                var rightArea = (int)Math.Round(74 * scale);
                var width = Math.Max(10, Width - left - rightArea);
                var lineHeight = (int)Math.Ceiling(_input.Font.GetHeight(DeviceDpi));
                var inputHeight = lineHeight + (int)Math.Round(10 * scale);
                var inputTop = Height / 2 - lineHeight / 2 - (int)Math.Round(2 * scale);

                _input.SetBounds(left, inputTop, width, inputHeight);
                _hint.SetBounds(left, 0, width, Height);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                var hover = _input.TextLength > 0 && ClearBounds().Contains(e.Location);
                if (hover != _clearHover)
                {
                    _clearHover = hover;
                    Cursor = hover ? Cursors.Hand : Cursors.IBeam;
                    Invalidate();
                }

                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (_clearHover)
                {
                    _clearHover = false;
                    Cursor = Cursors.IBeam;
                    Invalidate();
                }

                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (_input.TextLength > 0 && ClearBounds().Contains(e.Location))
                    _input.Clear();

                _input.Focus();
                base.OnMouseDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent?.BackColor ?? BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var scale = DeviceDpi / 96f;
                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                var radius = (int)Math.Round(6 * scale);

                using (var path = RoundedRectangle(bounds, radius))
                using (var fill = new SolidBrush(SearchFillColor))
                {
                    g.FillPath(fill, path);
                    if (_input.Focused)
                    {
                        using var outline = new Pen(Color.FromArgb(170, Color.White), 1f);
                        g.DrawPath(outline, path);
                    }
                }

                // Magnifier icon.
                using (var pen = new Pen(Color.White, Math.Max(1f, 1.4f * scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    var lens = 11f * scale;
                    var lensX = 13f * scale;
                    var lensY = (Height - lens) / 2f - 1f * scale;
                    g.DrawEllipse(pen, lensX, lensY, lens, lens);
                    g.DrawLine(pen, lensX + lens * 0.86f, lensY + lens * 0.86f, lensX + lens + 3f * scale, lensY + lens + 3f * scale);
                }

                if (_input.TextLength > 0)
                {
                    var clear = ClearBounds();
                    if (_clearHover)
                    {
                        using var hoverBrush = new SolidBrush(Color.FromArgb(50, Color.White));
                        g.FillEllipse(hoverBrush, clear);
                    }

                    using var pen = new Pen(Color.White, Math.Max(1f, 1.3f * scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    var inset = 7f * scale;
                    g.DrawLine(pen, clear.Left + inset, clear.Top + inset, clear.Right - inset, clear.Bottom - inset);
                    g.DrawLine(pen, clear.Left + inset, clear.Bottom - inset, clear.Right - inset, clear.Top + inset);
                }
                else
                {
                    var badgeWidth = (int)Math.Round(52 * scale);
                    var badgeHeight = (int)Math.Round(22 * scale);
                    var badge = new Rectangle(
                        Width - badgeWidth - (int)Math.Round(10 * scale),
                        (Height - badgeHeight) / 2,
                        badgeWidth,
                        badgeHeight);

                    using var badgePath = RoundedRectangle(badge, (int)Math.Round(4 * scale));
                    using var badgePen = new Pen(Color.FromArgb(200, Color.White), 1f);
                    g.DrawPath(badgePen, badgePath);
                    TextRenderer.DrawText(
                        g,
                        "Ctrl+K",
                        PillFont,
                        badge,
                        Color.White,
                        TextFormatFlags.HorizontalCenter |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine |
                        TextFormatFlags.NoPrefix);
                }
            }
        }

        /// <summary>
        /// A normal Button that paints itself with smooth rounded corners.
        /// Works with Click, Enabled, and keyboard focus like any other Button.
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

                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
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

            protected override void OnMouseDown(MouseEventArgs mevent)
            {
                if (mevent.Button == MouseButtons.Left)
                {
                    _pressed = true;
                    Invalidate();
                }

                base.OnMouseDown(mevent);
            }

            protected override void OnMouseUp(MouseEventArgs mevent)
            {
                _pressed = false;
                Invalidate();
                base.OnMouseUp(mevent);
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

            protected override void OnPaint(PaintEventArgs pevent)
            {
                var g = pevent.Graphics;
                var parentBack = Parent?.BackColor ?? BackColor;
                g.Clear(parentBack);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var radius = (int)Math.Round(8 * DeviceDpi / 96f);
                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);

                // A disabled button (for example while applications are loading) is shown faded.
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
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);
            }

            private static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }
    }
}

namespace ThreadFlow.WinForms.ApiClient
{
    public sealed class InventoryCatalogApiClient
    {
        private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5086/") };

        public async Task<List<InventoryBranchDto>> GetBranchesAsync(CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryBranchDto>>(
                "api/inventory/branches", cancellationToken) ?? [];
        }

        public async Task<List<InventoryProductDto>> GetProductsAsync(Guid branchId, CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryProductDto>>(
                $"api/inventory/products?branchId={branchId}", cancellationToken) ?? [];
        }

        public async Task<List<InventoryProductSupplierOfferDto>> GetProductSupplierOffersAsync(
            Guid productId, CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryProductSupplierOfferDto>>(
                $"api/inventory/products/{productId}/suppliers", cancellationToken) ?? [];
        }

        public async Task<List<InventoryStockReceiptDto>> GetReceiptsAsync(Guid branchId, CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryStockReceiptDto>>(
                $"api/inventory/receipts?branchId={branchId}", cancellationToken) ?? [];
        }

        public async Task<List<InventorySupplierDto>> GetSuppliersAsync(CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventorySupplierDto>>(
                "api/inventory/suppliers", cancellationToken) ?? [];
        }

        public async Task<List<InventorySupplierProductDto>> GetSupplierProductsAsync(
            Guid supplierId, CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventorySupplierProductDto>>(
                $"api/inventory/suppliers/{supplierId}/products", cancellationToken) ?? [];
        }

        public Task SaveSupplierProductsAsync(
            Guid supplierId, List<SupplierProductLineRequest> products,
            CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PutAsJsonAsync(
                $"api/inventory/suppliers/{supplierId}/products",
                new ReplaceSupplierProductsRequest(products), cancellationToken), cancellationToken);

        public async Task<List<InventoryBranchDto>> GetTransferDestinationsAsync(CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryBranchDto>>("api/inventory/transfer-destinations", cancellationToken) ?? [];
        }

        public async Task<List<InventoryPurchaseOrderDto>> GetPurchaseOrdersAsync(Guid branchId, CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryPurchaseOrderDto>>($"api/inventory/purchase-orders?branchId={branchId}", cancellationToken) ?? [];
        }

        public Task<InventoryPurchaseOrderDto> SavePurchaseOrderAsync(Guid? id, SavePurchaseOrderRequest request, CancellationToken cancellationToken = default) =>
            SendAsync<InventoryPurchaseOrderDto>(() => id is Guid orderId
                ? Http.PutAsJsonAsync($"api/inventory/purchase-orders/{orderId}", request, cancellationToken)
                : Http.PostAsJsonAsync("api/inventory/purchase-orders", request, cancellationToken), cancellationToken);

        public Task SubmitPurchaseOrderForApprovalAsync(Guid id, string note, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PostAsJsonAsync(
                $"api/inventory/purchase-orders/{id}/submit-approval",
                new SubmitOrderApprovalRequest(note), cancellationToken), cancellationToken);
        public Task PlacePurchaseOrderAsync(Guid id, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PostAsync($"api/inventory/purchase-orders/{id}/place", null, cancellationToken), cancellationToken);
        public Task CancelPurchaseOrderAsync(Guid id, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PostAsync($"api/inventory/purchase-orders/{id}/cancel", null, cancellationToken), cancellationToken);
        public Task<InventoryPurchaseOrderDto> ReceivePurchaseOrderAsync(Guid id, ReceivePurchaseOrderRequest request, CancellationToken cancellationToken = default) =>
            SendAsync<InventoryPurchaseOrderDto>(() => Http.PostAsJsonAsync($"api/inventory/purchase-orders/{id}/receive", request, cancellationToken), cancellationToken);

        public async Task<List<InventoryLowStockDto>> GetLowStockAsync(Guid branchId, CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryLowStockDto>>($"api/inventory/low-stock?branchId={branchId}", cancellationToken) ?? [];
        }
        public Task SetReorderLevelAsync(Guid branchId, Guid productId, int level, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PutAsJsonAsync($"api/inventory/stock/{branchId}/{productId}/reorder-level", new SetInventoryReorderLevelRequest(level), cancellationToken), cancellationToken);
        public Task<AdjustInventoryStockResponse> AdjustStockAsync(
            AdjustInventoryStockRequest request, CancellationToken cancellationToken = default) =>
            SendAsync<AdjustInventoryStockResponse>(
                () => Http.PostAsJsonAsync("api/inventory/stock/adjustments", request, cancellationToken), cancellationToken);
        public Task RecordStockCountAsync(RecordInventoryStockCountRequest request, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PostAsJsonAsync("api/inventory/stock/counts", request, cancellationToken), cancellationToken);
        public Task ReturnStockAsync(ReturnInventoryStockRequest request, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PostAsJsonAsync("api/inventory/stock/returns", request, cancellationToken), cancellationToken);
        public Task TransferStockAsync(TransferInventoryStockRequest request, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PostAsJsonAsync("api/inventory/stock/transfers", request, cancellationToken), cancellationToken);
        public async Task<List<InventoryStockMovementDto>> GetMovementsAsync(Guid branchId, CancellationToken cancellationToken = default)
        {
            ApiSession.ApplyAuthorization(Http);
            return await Http.GetFromJsonAsync<List<InventoryStockMovementDto>>($"api/inventory/stock/movements?branchId={branchId}", cancellationToken) ?? [];
        }

        public Task<InventoryProductDto> SaveProductAsync(
            Guid? id, SaveInventoryProductRequest request, CancellationToken cancellationToken = default) =>
            SendAsync<InventoryProductDto>(
                () => id is Guid productId
                    ? Http.PutAsJsonAsync($"api/inventory/products/{productId}", request, cancellationToken)
                    : Http.PostAsJsonAsync("api/inventory/products", request, cancellationToken),
                cancellationToken);

        public Task<InventorySupplierDto> SaveSupplierAsync(
            Guid? id, SaveInventorySupplierRequest request, CancellationToken cancellationToken = default) =>
            SendAsync<InventorySupplierDto>(
                () => id is Guid supplierId
                    ? Http.PutAsJsonAsync($"api/inventory/suppliers/{supplierId}", request, cancellationToken)
                    : Http.PostAsJsonAsync("api/inventory/suppliers", request, cancellationToken),
                cancellationToken);

        public Task SetProductStatusAsync(Guid id, bool isActive, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PatchAsJsonAsync(
                $"api/inventory/products/{id}/status", new SetCatalogStatusRequest(isActive), cancellationToken),
                cancellationToken);

        public Task SetSupplierStatusAsync(Guid id, bool isActive, CancellationToken cancellationToken = default) =>
            SendNoContentAsync(() => Http.PatchAsJsonAsync(
                $"api/inventory/suppliers/{id}/status", new SetCatalogStatusRequest(isActive), cancellationToken),
                cancellationToken);

        private static async Task<T> SendAsync<T>(Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
        {
            ApiSession.ApplyAuthorization(Http);
            using var response = await send();
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"The API returned {(int)response.StatusCode}: {body}", null, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("The API returned an empty response.");
        }

        private static async Task SendNoContentAsync(Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
        {
            ApiSession.ApplyAuthorization(Http);
            using var response = await send();
            if (response.IsSuccessStatusCode)
                return;
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"The API returned {(int)response.StatusCode}: {body}", null, response.StatusCode);
        }
    }

    public sealed record InventoryProductDto(
        Guid Id, string Sku, string Name, string Color, string Size,
        decimal UnitPrice, Guid? SupplierId, string? SupplierName, int QuantityOnHand, int ReorderLevel, bool IsActive,
        int SupplierCount = 0);

    public sealed record InventoryProductSupplierOfferDto(
        Guid SupplierId, string SupplierName, decimal UnitCost, DateTime UpdatedAtUtc);

    public sealed record InventoryBranchDto(Guid Id, string Code, string Name);

    public sealed record InventoryStockReceiptDto(
        Guid Id, string Sku, string ProductName, string BranchName,
        string? SupplierName, int Quantity, string Reference, DateTime ReceivedAtUtc);

    public sealed record SaveInventoryProductRequest(
        string Sku, string Name, string? Color, string? Size, decimal UnitPrice, Guid? SupplierId);

    public sealed record InventorySupplierDto(
        Guid Id, string Name, string ContactName, string Email, string Phone, string Address, bool IsActive);

    public sealed record InventorySupplierProductDto(
        Guid ProductId, string Sku, string ProductName, string Color, string Size,
        decimal UnitCost, DateTime UpdatedAtUtc, bool IsActive);

    public sealed record SupplierProductLineRequest(Guid ProductId, decimal UnitCost);

    public sealed record ReplaceSupplierProductsRequest(List<SupplierProductLineRequest> Products);

    public sealed record SaveInventorySupplierRequest(
        string Name, string? ContactName, string? Email, string? Phone, string? Address);

    public sealed record SetCatalogStatusRequest(bool IsActive);

    public sealed record InventoryPurchaseOrderLineDto(Guid Id, Guid ProductId, string Sku, string ProductName, int QuantityOrdered, int QuantityReceived, decimal UnitCost);
    public sealed record InventoryPurchaseOrderDto(Guid Id, string Number, Guid BranchId, Guid SupplierId, string SupplierName, string Status, DateTime CreatedAtUtc, DateTime? ExpectedAtUtc, DateTime? OrderedAtUtc, string Notes, IReadOnlyList<InventoryPurchaseOrderLineDto> Lines);
    public sealed record SubmitOrderApprovalRequest(string? Note);
    public sealed record SavePurchaseOrderLineRequest(Guid ProductId, int Quantity);
    public sealed record SavePurchaseOrderRequest(Guid BranchId, Guid SupplierId, DateTime? ExpectedAtUtc, string? Notes, List<SavePurchaseOrderLineRequest> Lines);
    public sealed record ReceivePurchaseOrderLineRequest(Guid PurchaseOrderLineId, int Quantity);
    public sealed record ReceivePurchaseOrderRequest(string? Reference, List<ReceivePurchaseOrderLineRequest> Lines);
    public sealed record InventoryLowStockDto(Guid ProductId, string Sku, string ProductName, int QuantityOnHand, int ReorderLevel);
    public sealed record SetInventoryReorderLevelRequest(int ReorderLevel);
    public sealed record AdjustInventoryStockRequest(Guid BranchId, Guid ProductId, int QuantityChange, string Reason);
    public sealed record AdjustInventoryStockResponse(string Reference);
    public sealed record RecordInventoryStockCountRequest(Guid BranchId, Guid ProductId, int CountedQuantity, string? Reference, string? Notes);
    public sealed record ReturnInventoryStockRequest(Guid BranchId, Guid ProductId, Guid SupplierId, int Quantity, string Reason, string? Reference);
    public sealed record TransferInventoryStockRequest(Guid FromBranchId, Guid ToBranchId, Guid ProductId, int Quantity, string? Reference, string? Notes);
    public sealed record InventoryStockMovementDto(Guid Id, string Type, string Sku, string ItemName, string BranchName, string? DestinationBranchName, decimal Quantity, decimal QuantityChange, string Reference, string Notes, DateTime OccurredAtUtc, string? UnitOfMeasure = null);
}
