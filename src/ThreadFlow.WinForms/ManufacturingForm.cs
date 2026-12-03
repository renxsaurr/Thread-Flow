using System.ComponentModel;
using System.Drawing.Drawing2D;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme.Colors;

using ConfirmDialog = ThreadFlow.WinForms.Theme.ConfirmDialog;
using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

/// <summary>
/// Manufacturing workspace: product recipes and production orders for the signed-in user's branch.
/// Recipes freeze onto each order, materials are requested through Inventory/Purchasing, and only
/// the actual output is added to sellable stock when the order is completed.
/// </summary>
public sealed partial class ManufacturingForm : Form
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

    private const string AccountRoleLabel = "MANUFACTURING";
    private const string StatusColumn = "Status";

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
    private static readonly Color TableHeaderLineColor = Color.FromArgb(208, 213, 221);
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

    private readonly ManufacturingApiClient _api = new();

    private readonly Panel _topBar = new ResizeEdgePanel();
    private readonly Panel _content = new ResizeEdgePanel();
    private readonly Panel _sidebar = new ResizeEdgePanel();
    private readonly Panel _sidebarEdge = new();
    private readonly Panel _pageHost = new();
    private readonly Panel _recipesPage = new();
    private readonly Panel _ordersPage = new();
    private readonly DataGridView _recipesGrid = new();
    private readonly DataGridView _ordersGrid = new();
    private readonly Label _title = new();
    private readonly Label _subtitle = new();
    private readonly Label _recipesHint = new();
    private readonly Label _ordersHint = new();
    private readonly BranchBadge _branchBadge = new();
    private readonly HeaderSearchBox _search = new("Search recipes");
    private readonly CaptionButton _captionMinimize = new(CaptionGlyph.Minimize);
    private readonly CaptionButton _captionMaximize = new(CaptionGlyph.Maximize);
    private readonly CaptionButton _captionClose = new(CaptionGlyph.Close);
    private readonly AvatarButton _avatar = new();
    private readonly SidebarNavButton _navRecipes = new("Recipes", NavIcon.Recipe);
    private readonly SidebarNavButton _navOrders = new("Production orders", NavIcon.ProductionOrders);
    private readonly SidebarNavButton _navLogout = new("Log out", NavIcon.LogOut);

    // The account card that drops down from the avatar in the header.
    private string _accountEmail = string.Empty;
    private ProfilePopup? _profilePopup;
    private long _profileClosedTick;
    private bool _ignoreAvatarClick;

    private readonly RoundedButton _refresh = MakeSecondaryButton("Refresh");
    private readonly RoundedButton _newRecipe = MakePrimaryButton("New recipe");
    private readonly RoundedButton _editRecipe = MakeSecondaryButton("Edit recipe");
    private readonly RoundedButton _newOrder = MakePrimaryButton("New production order");
    private readonly RoundedButton _requestMaterials = MakeSecondaryButton("Request materials");
    private readonly RoundedButton _recordProduction = MakeSecondaryButton("Record production");
    private readonly RoundedButton _viewOrder = MakeSecondaryButton("Details");
    private readonly RoundedButton _cancelOrder = MakeSecondaryButton("Cancel order");

    private List<ManufacturingBranchDto> _branches = [];
    private List<ManufacturingProductDto> _products = [];
    private List<ManufacturingMaterialDto> _materials = [];
    private List<ProductRecipeDto> _recipes = [];
    private List<ProductionOrderDto> _orders = [];
    private ManufacturingBranchDto? _selectedBranch;
    private string _recipeSearchText = string.Empty;
    private string _orderSearchText = string.Empty;

    private enum ManufacturingPage
    {
        Recipes,
        Orders
    }

    private ManufacturingPage _activePage = ManufacturingPage.Recipes;

    public ManufacturingForm()
    {
        var user = ApiSession.Current?.User
            ?? throw new InvalidOperationException("Sign in before opening the workspace.");

        Theme.ThreadFlowTheme.Apply(this);

        SuspendLayout();

        _accountEmail = user.Email;
        BuildForm();

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = $"ThreadFlow | Manufacturing | {user.Email}";
        BackColor = Palette.BackgroundSecondary.Color;
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(FormWidth, FormHeight + TopBarHeight);
        StartPosition = FormStartPosition.CenterScreen;
        UpdateMaximizedBounds(Screen.PrimaryScreen ?? Screen.AllScreens[0]);
        WindowState = FormWindowState.Maximized;
        DoubleBuffered = true;

        ResumeLayout(false);
        PerformLayout();

        Load += async (_, _) => await RefreshAllAsync();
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
        _subtitle.Size = new Size(520, 20);

        _refresh.Location = new Point(FormWidth - SideMargin - 110, 40);
        _refresh.Size = new Size(110, 36);
        _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _refresh.Click += async (_, _) => await RefreshAllAsync();

        // The branch is shown read-only in the page header, like every other workspace.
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
            _sidebar, _sidebarEdge, _title, _subtitle, _refresh, _branchBadge, headerDivider, _pageHost
        ]);
        _content.Dock = DockStyle.Fill;
        _content.ResumeLayout(false);

        // Docking order: the Fill panel is added first, the top bar after it.
        Controls.Add(_content);
        BuildTopBar();

        ShowPage(ManufacturingPage.Recipes);
        UpdateRecipeActions();
        UpdateOrderActions();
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
            // The search box only filters the page that is currently open.
            if (_activePage == ManufacturingPage.Recipes)
            {
                _recipeSearchText = _search.SearchText;
                BindRecipes();
            }
            else
            {
                _orderSearchText = _search.SearchText;
                BindOrders();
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

        // Pressing the avatar while the card is open closes the card first; remember that so the
        // click that follows does not immediately reopen it.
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

        var navItems = new[] { _navRecipes, _navOrders };
        for (var i = 0; i < navItems.Length; i++)
        {
            var item = navItems[i];
            item.Location = new Point(0, 16 + i * (NavItemHeight + 4));
            item.Size = new Size(SidebarWidth, NavItemHeight);
            item.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        }

        _navRecipes.Click += async (_, _) =>
        {
            ShowPage(ManufacturingPage.Recipes);
            await RefreshRecipesAsync();
        };
        _navOrders.Click += async (_, _) =>
        {
            ShowPage(ManufacturingPage.Orders);
            await RefreshOrdersAsync();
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

        _sidebar.Controls.AddRange([_navRecipes, _navOrders, navDivider, _navLogout]);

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

    private void BuildPages()
    {
        StyleGrid(_recipesGrid);
        StyleGrid(_ordersGrid);

        AddGridColumn(_recipesGrid, nameof(RecipeRow.Product), "Finished product", 260, wrap: true);
        AddGridColumn(_recipesGrid, nameof(RecipeRow.Sku), "SKU", 110);
        AddGridColumn(_recipesGrid, nameof(RecipeRow.Revision), "Revision", 90);
        AddGridColumn(_recipesGrid, nameof(RecipeRow.Materials), "Materials per unit", 300, wrap: true);
        AddGridColumn(_recipesGrid, nameof(RecipeRow.Updated), "Last updated", 140, format: "g");

        AddGridColumn(_ordersGrid, nameof(OrderRow.Number), "Order", 130);
        AddGridColumn(_ordersGrid, nameof(OrderRow.Product), "Finished product", 220, wrap: true);
        AddGridColumn(_ordersGrid, nameof(OrderRow.Planned), "Planned", 80, format: "N0", right: true);
        AddGridColumn(_ordersGrid, nameof(OrderRow.Completed), "Completed", 90, right: true);
        AddGridColumn(_ordersGrid, StatusColumn, "Status", 110);
        AddGridColumn(_ordersGrid, nameof(OrderRow.Materials), "Materials", 220, wrap: true);
        AddGridColumn(_ordersGrid, nameof(OrderRow.Created), "Created", 130, format: "g");

        _recipesGrid.SelectionChanged += (_, _) => UpdateRecipeActions();
        _ordersGrid.SelectionChanged += (_, _) => UpdateOrderActions();

        _recipesGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowRecipeDialog(CurrentRecipe());
        };
        _ordersGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) ShowOrderDetailsDialog(CurrentOrder());
        };

        _newRecipe.Size = new Size(130, ButtonHeight);
        _editRecipe.Size = new Size(120, ButtonHeight);
        _newRecipe.Click += (_, _) => ShowRecipeDialog(null);
        _editRecipe.Click += (_, _) => ShowRecipeDialog(CurrentRecipe());
        AddPage(_recipesPage, _recipesGrid,
            MakeFooter(_recipesHint, _newRecipe, _editRecipe));

        _newOrder.Size = new Size(190, ButtonHeight);
        _requestMaterials.Size = new Size(160, ButtonHeight);
        _recordProduction.Size = new Size(160, ButtonHeight);
        _viewOrder.Size = new Size(96, ButtonHeight);
        _cancelOrder.Size = new Size(130, ButtonHeight);
        _newOrder.Click += (_, _) => ShowNewOrderDialog();
        _requestMaterials.Click += async (_, _) => await RequestMaterialsAsync();
        _recordProduction.Click += async (_, _) => await RecordProductionAsync();
        _viewOrder.Click += (_, _) => ShowOrderDetailsDialog(CurrentOrder());
        _cancelOrder.Click += async (_, _) => await CancelOrderAsync();
        AddPage(_ordersPage, _ordersGrid,
            MakeFooter(_ordersHint, _newOrder, _requestMaterials, _recordProduction, _viewOrder, _cancelOrder));

        _pageHost.Controls.Add(_recipesPage);
        _pageHost.Controls.Add(_ordersPage);
    }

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
    }

    private void ShowPage(ManufacturingPage page)
    {
        _activePage = page;
        _navRecipes.Active = page == ManufacturingPage.Recipes;
        _navOrders.Active = page == ManufacturingPage.Orders;
        _recipesPage.Visible = page == ManufacturingPage.Recipes;
        _ordersPage.Visible = page == ManufacturingPage.Orders;

        if (page == ManufacturingPage.Recipes)
        {
            _title.Text = "Product recipes";
            _subtitle.Text = "Materials and quantities for one finished product.";
            _search.PlaceholderText = "Search recipes";
            _search.SetSearchText(_recipeSearchText);
        }
        else
        {
            _title.Text = "Production orders";
            _subtitle.Text = "Plan output, request materials, record production.";
            _search.PlaceholderText = "Search production orders";
            _search.SetSearchText(_orderSearchText);
        }
    }

    // ---- Data ----

    private async Task RefreshAllAsync()
    {
        try
        {
            _branches = await _api.GetBranchesAsync();
            _selectedBranch = _branches.FirstOrDefault();
            _branchBadge.BranchName = _selectedBranch?.Name;

            if (_selectedBranch is not { } branch)
            {
                _recipes = [];
                _orders = [];
                _products = [];
                _materials = [];
                BindRecipes();
                BindOrders();
                return;
            }

            var productsTask = _api.GetProductsAsync(branch.Id);
            var materialsTask = _api.GetMaterialsAsync(branch.Id);
            var recipesTask = _api.GetRecipesAsync(branch.Id);
            var ordersTask = _api.GetOrdersAsync(branch.Id);
            await Task.WhenAll(productsTask, materialsTask, recipesTask, ordersTask);
            _products = await productsTask;
            _materials = await materialsTask;
            _recipes = await recipesTask;
            _orders = await ordersTask;

            BindRecipes();
            BindOrders();
        }
        catch (Exception exception)
        {
            ShowError(exception, "Could not load manufacturing data");
        }
    }

    private async Task RefreshRecipesAsync()
    {
        try
        {
            if (_selectedBranch is not { } branch) return;
            _recipes = await _api.GetRecipesAsync(branch.Id);
            BindRecipes();
        }
        catch (Exception exception)
        {
            ShowError(exception, "Could not load recipes");
        }
    }

    private async Task RefreshOrdersAsync()
    {
        try
        {
            if (_selectedBranch is not { } branch) return;
            _orders = await _api.GetOrdersAsync(branch.Id);
            BindOrders();
        }
        catch (Exception exception)
        {
            ShowError(exception, "Could not load production orders");
        }
    }

    private void BindRecipes(Guid? selectProductId = null)
    {
        var keep = selectProductId ?? CurrentRecipe()?.ProductId;
        var query = _recipeSearchText.Trim();
        var rows = _recipes
            .Where(recipe => query.Length == 0 ||
                recipe.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                recipe.ProductSku.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                recipe.Lines.Any(line => line.MaterialName.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .Select(recipe => new RecipeRow(
                recipe.ProductName,
                recipe.ProductSku,
                $"R{recipe.Revision}",
                string.Join(", ", recipe.Lines.Select(line => $"{line.MaterialName} · {line.QuantityPerUnit:0.###} {line.UnitOfMeasure}")),
                recipe.UpdatedAtUtc.ToLocalTime(),
                recipe))
            .ToList();

        _recipesGrid.DataSource = null;
        _recipesGrid.DataSource = rows;
        SizeColumnsToContent(_recipesGrid);
        if (keep is Guid productId)
            SelectRow(_recipesGrid, row => row is RecipeRow recipe && recipe.Source.ProductId == productId);
        else
            ClearGridSelection(_recipesGrid);

        UpdateRecipeActions();
        var recipeLines = _recipes.Sum(recipe => recipe.Lines.Count);
        _recipesHint.Text = _selectedBranch is null
            ? "No available branch was found for this account."
            : rows.Count == 0
                ? "No recipes yet. Choose New recipe to define the first one."
                : $"{rows.Count} recipe(s) · {recipeLines} material line(s). Orders keep their recipe.";
    }

    private void BindOrders(Guid? selectId = null)
    {
        var keep = selectId ?? CurrentOrder()?.Id;
        var query = _orderSearchText.Trim();
        var rows = _orders
            .Where(order => query.Length == 0 ||
                order.Number.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                order.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                order.ProductSku.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                DisplayStatus(order).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (order.MaterialRequest?.Status.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            .Select(order => new OrderRow(
                order.Number,
                order.ProductName,
                order.PlannedQuantity,
                order.CompletedQuantity == 0 ? "—" : order.CompletedQuantity.ToString("N0"),
                DisplayStatus(order),
                DescribeMaterials(order),
                order.CreatedAtUtc.ToLocalTime(),
                order))
            .ToList();

        _ordersGrid.DataSource = null;
        _ordersGrid.DataSource = rows;
        SizeColumnsToContent(_ordersGrid);
        if (keep is Guid id)
            SelectRow(_ordersGrid, row => row is OrderRow order && order.Source.Id == id);
        else
            ClearGridSelection(_ordersGrid);

        UpdateOrderActions();
        _ordersHint.Text = _selectedBranch is null
            ? "No available branch was found for this account."
            : rows.Count == 0
                ? "No production orders yet. Choose New production order to plan output."
                : $"{rows.Count} order(s). Only actual output is added to stock.";
    }

    private static string DescribeMaterials(ProductionOrderDto order) =>
        order.MaterialRequest is not { } request
            ? "Not requested"
            : $"{request.Number} · {request.Status}";

    private static (Color Back, Color Fore) StatusChipColors(string status) => status switch
    {
        "Completed" => (Color.FromArgb(220, 244, 230), Color.FromArgb(22, 101, 52)),
        "Cancelled" or "Materials cancelled" =>
            (Color.FromArgb(254, 226, 226), Color.FromArgb(153, 27, 27)),
        "Materials issued" or "Partially issued" =>
            (Color.FromArgb(219, 234, 254), Color.FromArgb(30, 64, 175)),
        "Draft" => (Color.FromArgb(235, 236, 239), Color.FromArgb(95, 105, 120)),
        _ => (Color.FromArgb(254, 243, 199), Color.FromArgb(146, 64, 14))
    };

    private static string Units(int quantity) => quantity == 1 ? "1 unit" : $"{quantity:N0} units";

    private static string FormatMaterialQuantity(decimal quantity, string? unit) =>
        string.IsNullOrWhiteSpace(unit) ? $"{quantity:N3}" : $"{quantity:N3} {unit}";

    private static string FormatMaterialTotals(IEnumerable<ProductionOrderRequirementDto> requirements,
        Func<ProductionOrderRequirementDto, decimal> quantity)
    {
        var totals = requirements.GroupBy(requirement => requirement.UnitOfMeasure, StringComparer.OrdinalIgnoreCase)
            .Select(group => FormatMaterialQuantity(group.Sum(quantity), group.Key));
        return string.Join(", ", totals);
    }

    private static string DisplayStatus(ProductionOrderDto order)
    {
        if (order.Status is "Completed" or "Cancelled")
            return order.Status;

        if (order.MaterialRequest is not { } request)
            return order.Status;

        return request.Status switch
        {
            "Cancelled" => "Materials cancelled",
            "Issued" => "Materials issued",
            "PartiallyIssued" => "Partially issued",
            "Reserved" => "Reserved",
            "PartiallyReserved" => "Partially reserved",
            _ => "Requested"
        };
    }

    private ProductRecipeDto? CurrentRecipe() =>
        _recipesGrid.CurrentRow?.DataBoundItem is RecipeRow row ? row.Source : null;

    private ProductionOrderDto? CurrentOrder() =>
        _ordersGrid.CurrentRow?.DataBoundItem is OrderRow row ? row.Source : null;

    private void UpdateRecipeActions() => _editRecipe.Enabled = CurrentRecipe() is not null;

    private void UpdateOrderActions()
    {
        var order = CurrentOrder();
        var status = order is null ? null : DisplayStatus(order);
        var issued = order?.Requirements.Any(requirement => requirement.QuantityIssued > requirement.QuantityReturned) == true;

        _viewOrder.Enabled = order is not null;

        // Materials can be requested once, and only while the order is still a plan.
        _requestMaterials.Enabled = order is not null && order.MaterialRequest is null && order.Status == "Draft";

        // Output can only be recorded after Inventory/Purchasing has issued every requested material.
        _recordProduction.Enabled = status == "Materials issued";

        // Cancelling releases reservations, so it stops being available once anything was issued.
        _cancelOrder.Enabled = order is not null && order.Status == "Requested" && !issued;
    }

    // ---- Recipes ----

    private void ShowRecipeDialog(ProductRecipeDto? existing)
    {
        if (_selectedBranch is not { } branch) return;
        if (!_products.Any(product => product.Id == existing?.ProductId) && existing is not null)
        {
            MessageBox.Show(this, "The finished product for this recipe is no longer available.", "Recipe",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var productChoices = existing is null
            ? _products.Where(product => _recipes.All(recipe => recipe.ProductId != product.Id))
                .OrderBy(product => product.Name).ToList()
            : _products.Where(product => product.Id == existing.ProductId).ToList();
        if (productChoices.Count == 0)
        {
            MessageBox.Show(this, "Every active product already has a recipe. Edit that recipe instead.",
                "Recipe", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var materialChoices = _materials.Where(material => material.IsActive).OrderBy(material => material.Name).ToList();
        if (materialChoices.Count == 0)
        {
            MessageBox.Show(this, "No raw materials yet. Ask Inventory/Purchasing to add them.",
                "Recipe", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var product = new SelectBox { Enabled = existing is null };
        foreach (var choice in productChoices) product.Items.Add(new ProductChoice(choice));
        product.SelectedIndex = 0;

        var notes = new TextBox { MaxLength = 1000, Text = existing?.Notes ?? string.Empty };
        var material = new SelectBox();
        foreach (var choice in materialChoices) material.Items.Add(new MaterialChoice(choice));
        material.SelectedIndex = 0;
        var quantity = new NumericUpDown
        {
            DecimalPlaces = 3,
            Minimum = 0.001m,
            Maximum = 999999999999999.999m,
            Value = 1,
            ThousandsSeparator = true
        };
        Label? quantityCaption = null;
        void UpdateQuantityCaption()
        {
            if (quantityCaption is null) return;
            var unit = (material.SelectedItem as MaterialChoice)?.Source.UnitOfMeasure;
            quantityCaption.Text = unit is null
                ? "Quantity per finished unit *"
                : $"Quantity per finished unit ({unit}) *";
        }

        var rows = new BindingList<RecipeLineEditRow>(
            (existing?.Lines ?? []).Select(line =>
                new RecipeLineEditRow(line.MaterialId, line.Sku, line.MaterialName, line.UnitOfMeasure, line.QuantityPerUnit))
            .ToList());
        var grid = new DataGridView();
        StyleGrid(grid);
        AddGridColumn(grid, nameof(RecipeLineEditRow.Sku), "SKU", 100);
        AddGridColumn(grid, nameof(RecipeLineEditRow.Material), "Material", 220, wrap: true);
        AddGridColumn(grid, nameof(RecipeLineEditRow.Quantity), "Quantity per unit", 160, right: true);
        void Bind() { grid.DataSource = null; grid.DataSource = rows; }
        grid.DataSource = rows;

        var add = MakePrimaryButton("Add line");
        add.Size = new Size(110, 36);
        var remove = MakeSecondaryButton("Remove line");
        remove.Size = new Size(130, 36);
        add.Click += (_, _) =>
        {
            if (material.SelectedItem is not MaterialChoice choice) return;
            var value = quantity.Value;
            var index = rows.ToList().FindIndex(line => line.MaterialId == choice.Source.Id);
            if (index < 0)
                rows.Add(new RecipeLineEditRow(choice.Source.Id, choice.Source.Sku, choice.Source.Name,
                    choice.Source.UnitOfMeasure, value));
            else
                rows[index] = new RecipeLineEditRow(rows[index].MaterialId, rows[index].Sku, rows[index].Material,
                    rows[index].Unit, value);
            Bind();
        };
        remove.Click += (_, _) =>
        {
            if (grid.CurrentRow?.DataBoundItem is RecipeLineEditRow row) rows.Remove(row);
        };

        var fields = MakeFormGrid(1);
        AddField(fields, MakeField("Finished product", product, true), 0, 0);
        AddField(fields, MakeField("Notes (optional)", notes), 1, 0);
        fields.Dock = DockStyle.Top;
        fields.Height = FieldRowHeight;

        // The material line docks under the fields, so nothing overlaps inside the card body.
        // The material picker gets the larger share so material names and units remain readable.
        var lineFields = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        lineFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        lineFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        lineFields.RowStyles.Add(new RowStyle(SizeType.Absolute, FieldRowHeight));
        var quantityField = MakeField("Quantity per finished unit", quantity, true);
        quantityCaption = quantityField.Controls.OfType<Label>().FirstOrDefault();
        UpdateQuantityCaption();
        material.SelectedIndexChanged += (_, _) => UpdateQuantityCaption();
        AddField(lineFields, MakeField("Raw material", material, true), 0, 0);
        AddField(lineFields, quantityField, 1, 0);
        lineFields.Dock = DockStyle.Top;
        lineFields.Height = FieldRowHeight;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Palette.BackgroundSecondary.Color
        };
        buttons.Controls.Add(add);
        buttons.Controls.Add(remove);

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        grid.Dock = DockStyle.Fill;
        body.Controls.Add(grid);
        body.Controls.Add(buttons);
        body.Controls.Add(lineFields);
        body.Controls.Add(fields);

        async Task<string?> SaveAsync()
        {
            if (product.SelectedItem is not ProductChoice selectedProduct)
                return "Choose a finished product.";
            if (rows.Count == 0)
                return "Add at least one material line to the recipe.";
            if (rows.Any(line => line.QuantityValue <= 0))
                return "Every recipe quantity must be greater than zero.";
            try
            {
                var saved = await _api.SaveRecipeAsync(existing?.Id, new SaveProductRecipeRequest(
                    branch.Id, selectedProduct.Source.Id, notes.Text.Trim(),
                    rows.Select(line => new SaveRecipeLineRequest(line.MaterialId, line.QuantityValue)).ToList()));
                _recipes.RemoveAll(recipe => recipe.Id == saved.Id);
                _recipes.Add(saved);
                BindRecipes(saved.ProductId);
                return null;
            }
            catch (Exception exception)
            {
                return DescribeError(exception);
            }
        }

        using var dialog = new EditorDialog(
            existing is null ? "New recipe" : "Edit recipe",
            existing is null ? "Define what one unit needs" : $"{existing.ProductName} · revision {existing.Revision}",
            existing is null ? "Save recipe" : "Save revision",
            body,
            2 * FieldRowHeight + 44 + 140,
            SaveAsync,
            minimumContentHeight: 2 * FieldRowHeight + 44 + 40);
        dialog.ShowDialog(this);
    }

    // ---- Production orders ----

    private void ShowNewOrderDialog()
    {
        if (_selectedBranch is not { } branch) return;
        var products = _products.Where(product => _recipes.Any(recipe => recipe.ProductId == product.Id))
            .OrderBy(product => product.Name).ToList();
        if (products.Count == 0)
        {
            MessageBox.Show(this, "Create a recipe for a finished product before planning production.",
                "Production order", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var product = new SelectBox();
        foreach (var choice in products) product.Items.Add(new ProductChoice(choice));
        product.SelectedIndex = 0;
        var planned = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 1_000_000,
            Value = 1,
            ThousandsSeparator = true
        };
        var notes = new TextBox { MaxLength = 1000 };

        var rows = new BindingList<RequirementRow>();
        var grid = new DataGridView();
        StyleGrid(grid);
        AddGridColumn(grid, nameof(RequirementRow.Material), "Material", 200, wrap: true);
        AddGridColumn(grid, nameof(RequirementRow.PerUnit), "Per unit", 135, right: true);
        AddGridColumn(grid, nameof(RequirementRow.Required), "Required", 145, right: true);
        AddGridColumn(grid, nameof(RequirementRow.OnHand), "On hand", 145, right: true);
        AddGridColumn(grid, nameof(RequirementRow.Available), "Available", 145, right: true);
        void BindGrid() { grid.DataSource = null; grid.DataSource = rows; }

        var hint = new Label
        {
            Dock = DockStyle.Top,
            Height = 40,
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Palette.BackgroundSecondary.Color,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "Calculate requirements to see what the plan needs and what is on hand."
        };

        var calculate = MakeSecondaryButton("Calculate requirements");
        calculate.Size = new Size(190, 36);
        async Task CalculateAsync()
        {
            if (product.SelectedItem is not ProductChoice choice) return;
            calculate.Enabled = false;
            try
            {
                var preview = await _api.PreviewRequirementsAsync(branch.Id, choice.Source.Id, (int)planned.Value);
                rows.Clear();
                foreach (var requirement in preview)
                    rows.Add(new RequirementRow(requirement.MaterialName,
                        FormatMaterialQuantity(requirement.QuantityPerUnit, requirement.UnitOfMeasure),
                        FormatMaterialQuantity(requirement.RequiredQuantity, requirement.UnitOfMeasure),
                        FormatMaterialQuantity(requirement.QuantityOnHand, requirement.UnitOfMeasure),
                        FormatMaterialQuantity(requirement.QuantityAvailable, requirement.UnitOfMeasure),
                        requirement.RequiredQuantity));
                BindGrid();
                var shortCount = preview.Count(requirement => requirement.QuantityAvailable < requirement.RequiredQuantity);
                hint.Text = shortCount == 0
                    ? $"All {preview.Count} material(s) are available at {_selectedBranch?.Name}."
                    : $"{shortCount} material(s) are short. Inventory can issue what is available; the rest stays outstanding.";
            }
            catch (Exception exception)
            {
                hint.Text = DescribeError(exception);
            }
            finally
            {
                calculate.Enabled = true;
            }
        }
        calculate.Click += async (_, _) => await CalculateAsync();
        product.SelectedIndexChanged += async (_, _) => await CalculateAsync();
        planned.ValueChanged += async (_, _) => await CalculateAsync();

        var calculateRow = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Palette.BackgroundSecondary.Color };
        calculate.Location = new Point(0, 4);
        calculateRow.Controls.Add(calculate);

        // One row of three fields. It is docked so the row spans the card width and each label has
        // room; an undocked table keeps its default 200 px width and truncates every caption.
        var topRow = new TableLayoutPanel
        {
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Top,
            Height = FieldRowHeight,
            BackColor = Palette.BackgroundSecondary.Color,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
        topRow.RowStyles.Add(new RowStyle(SizeType.Absolute, FieldRowHeight));

        var productField = MakeField("Finished product", product, true);
        productField.Dock = DockStyle.Fill;
        productField.Margin = new Padding(0, 0, 8, 0);
        var plannedField = MakeField("Planned quantity", planned, true);
        plannedField.Dock = DockStyle.Fill;
        plannedField.Margin = new Padding(8, 0, 8, 0);
        var notesField = MakeField("Notes (optional)", notes);
        notesField.Dock = DockStyle.Fill;
        notesField.Margin = new Padding(8, 0, 0, 0);
        topRow.Controls.Add(productField, 0, 0);
        topRow.Controls.Add(plannedField, 1, 0);
        topRow.Controls.Add(notesField, 2, 0);

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        grid.Dock = DockStyle.Fill;
        body.Controls.Add(grid);
        body.Controls.Add(hint);
        body.Controls.Add(calculateRow);
        body.Controls.Add(topRow);

        async Task<string?> SaveAsync()
        {
            if (product.SelectedItem is not ProductChoice choice)
                return "Choose a finished product.";
            if (rows.Count == 0)
                return "Calculate the requirements before submitting the production order.";
            if (rows.Any(row => row.RequiredValue <= 0))
                return "Every requirement must be greater than zero.";
            try
            {
                var order = await _api.CreateOrderAsync(new CreateProductionOrderRequest(
                    branch.Id, choice.Source.Id, (int)planned.Value, notes.Text.Trim()));
                _orders.Insert(0, order);
                BindOrders(order.Id);
                return null;
            }
            catch (Exception exception)
            {
                return DescribeError(exception);
            }
        }

        using var dialog = new EditorDialog(
            "New production order",
            "Plan the output and review material availability",
            "Create order",
            body,
            FieldRowHeight + 46 + 40 + 160,
            SaveAsync,
            minimumContentHeight: FieldRowHeight + 46 + 40 + 90);
        dialog.ShowDialog(this);
    }

    private async Task RequestMaterialsAsync()
    {
        var order = CurrentOrder();
        if (order is null) return;
        if (order.MaterialRequest is not null)
        {
            MessageBox.Show(this, $"Materials were already requested for {order.Number}.",
                "Request materials", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var summary = string.Join(Environment.NewLine,
            order.Requirements.Select(requirement =>
                $"• {requirement.MaterialName}: {requirement.RequiredQuantity:0.###} {requirement.UnitOfMeasure}"));
        using var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Request materials",
            $"Create a material request for {order.Number} with these requirements?{Environment.NewLine}{Environment.NewLine}{summary}",
            "Request materials");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var updated = await _api.RequestMaterialsAsync(order.Id);
            ReplaceOrder(updated);
            BindOrders(updated.Id);
        }
        catch (Exception exception)
        {
            ShowError(exception, "Could not request materials");
        }
    }

    private async Task RecordProductionAsync()
    {
        var order = CurrentOrder();
        if (order is null) return;
        if (order.Status is "Completed" or "Cancelled")
        {
            MessageBox.Show(this, $"This production order is {order.Status.ToLowerInvariant()} and cannot be completed.",
                "Record production", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var actual = new NumericUpDown
        {
            Minimum = 1,
            Maximum = Math.Max(1, order.PlannedQuantity),
            Value = Math.Max(1, order.PlannedQuantity),
            ThousandsSeparator = true
        };
        var notes = new TextBox { MaxLength = 1000 };

        var rows = new BindingList<IssueRow>(order.Requirements.Select(requirement =>
            new IssueRow(requirement.MaterialName,
                FormatMaterialQuantity(requirement.RequiredQuantity, requirement.UnitOfMeasure),
                FormatMaterialQuantity(requirement.QuantityIssued, requirement.UnitOfMeasure),
                FormatMaterialQuantity(requirement.QuantityReturned, requirement.UnitOfMeasure),
                FormatMaterialQuantity(requirement.OutstandingToIssue, requirement.UnitOfMeasure))).ToList());
        var grid = new DataGridView();
        StyleGrid(grid);
        AddGridColumn(grid, nameof(IssueRow.Material), "Material", 210, wrap: true);
        AddGridColumn(grid, nameof(IssueRow.Required), "Required", 140);
        AddGridColumn(grid, nameof(IssueRow.Issued), "Issued", 140);
        AddGridColumn(grid, nameof(IssueRow.Returned), "Returned", 140);
        AddGridColumn(grid, nameof(IssueRow.Outstanding), "Outstanding", 155);
        grid.DataSource = rows;

        var fields = MakeFormGrid(2);
        AddField(fields, MakeField($"Actual quantity completed (planned {order.PlannedQuantity:N0})", actual, true), 0, 0);
        AddField(fields, MakeField("Completion notes (optional)", notes), 1, 0);
        fields.Dock = DockStyle.Top;
        fields.Height = FieldRowHeight;

        var hint = new Label
        {
            Dock = DockStyle.Top,
            Height = 44,
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = MutedFillColor,
            Padding = new Padding(12, 0, 12, 0),
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "Only the actual output is added to stock. Unused issued material is returned through Inventory/Purchasing."
        };

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        grid.Dock = DockStyle.Fill;
        body.Controls.Add(grid);
        body.Controls.Add(hint);
        body.Controls.Add(fields);

        async Task<string?> SaveAsync()
        {
            try
            {
                var updated = await _api.CompleteOrderAsync(order.Id,
                    new CompleteProductionOrderRequest((int)actual.Value, notes.Text.Trim()));
                ReplaceOrder(updated);
                BindOrders(updated.Id);
                return null;
            }
            catch (Exception exception)
            {
                return DescribeError(exception);
            }
        }

        using var dialog = new EditorDialog(
            "Record production",
            $"{order.Number} · {order.ProductName}",
            "Complete order",
            body,
            FieldRowHeight + 44 + 160,
            SaveAsync,
            minimumContentHeight: FieldRowHeight + 44 + 90);
        dialog.ShowDialog(this);
    }

    private async Task CancelOrderAsync()
    {
        var order = CurrentOrder();
        if (order is null) return;
        using var confirm = new ConfirmDialog(
            "ThreadFlow",
            "Cancel production order",
            $"Cancel {order.Number}? Any reserved materials are released; issued materials must be returned first.",
            "Cancel order", "Keep order");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            await _api.CancelOrderAsync(order.Id);
            await RefreshOrdersAsync();
        }
        catch (Exception exception)
        {
            ShowError(exception, "Could not cancel production order");
        }
    }

    private void ShowOrderDetailsDialog(ProductionOrderDto? order)
    {
        if (order is null) return;

        var request = order.MaterialRequest;

        const int dialogWidth = 820;
        const int gutter = 16;
        var innerWidth = dialogWidth - Theme.DialogChrome.Pad * 2;
        var columnWidth = (innerWidth - gutter) / 2;
        var created = order.CreatedAtUtc.ToLocalTime();
        var status = DisplayStatus(order);

        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };

        // ---- What was made, for which order, and how far it got ----
        var chip = new StatusChip(status);
        var hero = new Panel
        {
            BackColor = Palette.BackgroundSecondary.Color,
            Dock = DockStyle.Top,
            Height = 70
        };
        var heroTitle = new Label
        {
            AutoSize = false,
            Location = new Point(0, 0),
            Size = new Size(Math.Max(180, innerWidth - chip.Width - 18), 28),
            Font = DetailTitleFont,
            ForeColor = Palette.TextPrimary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = order.ProductName
        };
        hero.Controls.Add(heroTitle);
        hero.Controls.Add(new Label
        {
            AutoSize = false,
            Location = new Point(0, 30),
            Size = new Size(innerWidth, 18),
            Font = SubtitleFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = $"{order.Number}  ·  {order.ProductSku}"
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
            AutoEllipsis = true,
            Text = $"{order.BranchName}  ·  Started {created:g}"
        });
        hero.Controls.Add(chip);

        // The body loses a scrollbar's width when the card is short, so pin the chip to the hero's
        // real right edge instead of an assumed width; otherwise the chip's right side is clipped.
        hero.Resize += (_, _) =>
        {
            var chipLeft = Math.Max(0, hero.ClientSize.Width - chip.Width - 2);
            chip.Location = new Point(chipLeft, 2);
            heroTitle.Width = Math.Max(80, chipLeft - 16);
        };

        // ---- The three numbers that answer "how is it going?" at a glance ----
        void AddStat(TableLayoutPanel host, string caption, string value, bool gapAfter)
        {
            var tile = new Panel
            {
                BackColor = MutedFillColor,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, gapAfter ? 12 : 0, 0),
                Padding = new Padding(14, 8, 14, 8)
            };
            tile.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                Font = DetailStatFont,
                ForeColor = Palette.TextPrimary.Color,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Text = value
            });
            tile.Controls.Add(new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                Font = DetailStatCaptionFont,
                ForeColor = Palette.TextSecondary.Color,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = caption.ToUpperInvariant()
            });
            host.Controls.Add(tile);
        }

        var stats = new TableLayoutPanel
        {
            BackColor = Palette.BackgroundSecondary.Color,
            Dock = DockStyle.Top,
            Height = 76,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        for (var index = 0; index < 3; index++)
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        AddStat(stats, "Planned output", Units(order.PlannedQuantity), true);
        AddStat(stats, "Actual completed",
            order.Status == "Completed" ? Units(order.CompletedQuantity) : "Not recorded", true);
        AddStat(stats, "Material issued", request is null
            ? "Not requested"
            : FormatMaterialTotals(order.Requirements, requirement => requirement.QuantityIssued), false);

        // ---- Two short fact columns instead of one long list ----
        (Panel Panel, int Height) BuildFacts(string heading, List<(string Caption, string Value)> facts)
        {
            var panel = new Panel
            {
                BackColor = Palette.BackgroundSecondary.Color,
                Location = Point.Empty,
                Size = new Size(columnWidth, 0)
            };
            panel.Controls.Add(new Label
            {
                AutoSize = false,
                Location = Point.Empty,
                Size = new Size(columnWidth, 20),
                Font = DetailSectionFont,
                ForeColor = Palette.TextSecondary.Color,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = heading.ToUpperInvariant()
            });

            var top = 24;
            foreach (var (caption, value) in facts)
            {
                var valueHeight = Theme.DialogChrome.MeasureWrappedHeight(value, DetailValueFont, columnWidth);
                panel.Controls.Add(new Label
                {
                    AutoSize = false,
                    Location = new Point(0, top),
                    Size = new Size(columnWidth, 18),
                    Font = DetailCaptionFont,
                    ForeColor = Palette.TextSecondary.Color,
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Text = caption
                });
                panel.Controls.Add(new Label
                {
                    AutoSize = false,
                    Location = new Point(0, top + 18),
                    Size = new Size(columnWidth, valueHeight),
                    Font = DetailValueFont,
                    ForeColor = Palette.TextPrimary.Color,
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.TopLeft,
                    Text = value
                });
                top += 18 + valueHeight + 8;
            }

            panel.Height = top;
            return (panel, top);
        }

        var orderFacts = new List<(string Caption, string Value)>
        {
            ("Branch", order.BranchName),
            ("Recipe revision", $"R{order.RecipeRevision}"),
            ("Created", created.ToString("f"))
        };
        if (order.CompletedAtUtc is { } completedAt)
            orderFacts.Add(("Completed", completedAt.ToLocalTime().ToString("f")));
        if (!string.IsNullOrWhiteSpace(order.Notes))
            orderFacts.Add(("Order notes", order.Notes));
        if (!string.IsNullOrWhiteSpace(order.CompletionNotes))
            orderFacts.Add(("Completion notes", order.CompletionNotes));

        var materialFacts = request is null
            ? new List<(string Caption, string Value)> { ("Material request", "Not requested yet") }
            : new List<(string Caption, string Value)>
            {
                ("Request number", request.Number),
                ("Request status", request.Status),
                ("Requested", FormatMaterialTotals(order.Requirements, requirement => requirement.RequiredQuantity)),
                ("Issued", FormatMaterialTotals(order.Requirements, requirement => requirement.QuantityIssued)),
                ("Returned", FormatMaterialTotals(order.Requirements, requirement => requirement.QuantityReturned)),
                ("Requested on", request.CreatedAtUtc.ToLocalTime().ToString("f"))
            };

        var (orderFactsPanel, orderFactsHeight) = BuildFacts("Order", orderFacts);
        var (materialFactsPanel, materialFactsHeight) = BuildFacts("Materials", materialFacts);
        var info = new Panel
        {
            BackColor = Palette.BackgroundSecondary.Color,
            Dock = DockStyle.Top,
            Height = Math.Max(orderFactsHeight, materialFactsHeight) + 18
        };
        materialFactsPanel.Location = new Point(columnWidth + gutter, 0);
        info.Controls.Add(orderFactsPanel);
        info.Controls.Add(materialFactsPanel);

        // ---- The recipe snapshot, line by line ----
        var rows = new BindingList<IssueRow>(order.Requirements.Select(requirement =>
            new IssueRow(requirement.MaterialName,
                FormatMaterialQuantity(requirement.RequiredQuantity, requirement.UnitOfMeasure),
                FormatMaterialQuantity(requirement.QuantityIssued, requirement.UnitOfMeasure),
                FormatMaterialQuantity(requirement.QuantityReturned, requirement.UnitOfMeasure),
                FormatMaterialQuantity(requirement.OutstandingToIssue, requirement.UnitOfMeasure))).ToList());
        var grid = new DataGridView();
        StyleGrid(grid);
        AddGridColumn(grid, nameof(IssueRow.Material), "Material", 240, wrap: true);
        AddGridColumn(grid, nameof(IssueRow.Required), "Required", 140);
        AddGridColumn(grid, nameof(IssueRow.Issued), "Issued", 140);
        AddGridColumn(grid, nameof(IssueRow.Returned), "Returned", 140);
        AddGridColumn(grid, nameof(IssueRow.Outstanding), "Outstanding", 155);
        grid.DataSource = rows;
        SizeColumnsToContent(grid);

        var requirements = new Panel
        {
            BackColor = Palette.BackgroundSecondary.Color,
            Dock = DockStyle.Fill
        };
        var requirementsHeading = new Label
        {
            Dock = DockStyle.Top,
            Height = 32,
            Font = DetailSectionFont,
            ForeColor = Palette.TextSecondary.Color,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = $"MATERIAL REQUIREMENTS ({rows.Count})"
        };
        var requirementsDivider = new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = TableLineColor
        };
        grid.Dock = DockStyle.Fill;
        requirements.Controls.Add(grid);
        requirements.Controls.Add(requirementsDivider);
        requirements.Controls.Add(requirementsHeading);

        var summaryHeight = hero.Height + stats.Height + info.Height;
        body.Controls.Add(requirements);
        body.Controls.Add(info);
        body.Controls.Add(stats);
        body.Controls.Add(hero);

        using var dialog = new EditorDialog(
            "Production order details",
            $"{order.Number} · {order.BranchName}",
            "Done",
            body,
            summaryHeight + 12 + 260,
            () => Task.FromResult<string?>(null),
            cancelText: null,
            minimumContentHeight: summaryHeight + 12 + 110,
            width: dialogWidth);
        dialog.ShowDialog(this);
    }

    private void ReplaceOrder(ProductionOrderDto order)
    {
        _orders.RemoveAll(candidate => candidate.Id == order.Id);
        _orders.Insert(0, order);
    }

    // ---- Helpers ----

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

    private static string DescribeError(Exception exception)
    {
        var message = exception.Message;
        if (message.Length > 240) message = message[..240] + "…";
        return $"Could not complete the request. {message}";
    }

    private void ShowError(Exception exception, string caption)
    {
        if (_activePage == ManufacturingPage.Recipes)
            _recipesHint.Text = "Could not complete the request.";
        else
            _ordersHint.Text = "Could not complete the request.";

        MessageBox.Show(this, exception.Message, caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void LogOut()
    {
        using (var confirm = new ConfirmDialog("ThreadFlow", "Log out", "Are you sure you want to log out?", "Log out"))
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

        grid.RowTemplate.Height = 40;
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.Font = GridFont;
        grid.AutoGenerateColumns = false;
        grid.AllowUserToOrderColumns = true;
        grid.ShowCellToolTips = true;

        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0) return;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.Border);

            using var linePen = new Pen(TableHeaderLineColor);
            e.Graphics!.DrawLine(linePen, e.CellBounds.Left, e.CellBounds.Bottom - 1,
                e.CellBounds.Right, e.CellBounds.Bottom - 1);

            if (e.ColumnIndex < grid.Columns.Count - 1)
            {
                var inset = e.CellBounds.Height / 4;
                using var dividerPen = new Pen(TableLineColor);
                e.Graphics.DrawLine(dividerPen, e.CellBounds.Right - 1, e.CellBounds.Top + inset,
                    e.CellBounds.Right - 1, e.CellBounds.Bottom - inset);
            }

            e.Handled = true;
        };
    }

    /// <summary>
    /// Makes sure nothing in the table is ever cut off. Every column fills the available width,
    /// but can never be narrower than its header title and its longest unbreakable piece of
    /// content (a whole order number / SKU / date, or the longest word of a wrapping column).
    /// If the window is too narrow for that, the table scrolls sideways instead of truncating text.
    /// </summary>
    private void SizeColumnsToContent(DataGridView grid)
    {
        var scale = DeviceDpi / 96f;
        var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
        var cellFont = grid.DefaultCellStyle.Font ?? grid.Font;
        var cellPadding = grid.DefaultCellStyle.Padding.Horizontal;
        var headerPadding = grid.ColumnHeadersDefaultCellStyle.Padding.Horizontal;

        // The grid draws text with TextRenderer's default side padding and a border, so measure
        // the same way and keep a safety margin. Too small a margin makes the grid show "...".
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

            // Wider content gets proportionally more room, but long notes are capped so they wrap.
            column.FillWeight = Math.Max(1, Math.Min(idealWidth, (int)Math.Round(240 * scale)));
        }
    }

    private static void AddGridColumn(DataGridView grid, string property, string header, int fillWeight,
        string? format = null, bool right = false, bool wrap = false)
    {
        var style = new DataGridViewCellStyle
        {
            Alignment = right ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft,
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

    // ---- Row and choice models ----

    private sealed record RecipeRow(string Product, string Sku, string Revision, string Materials,
        DateTime Updated, ProductRecipeDto Source);

    private sealed record OrderRow(string Number, string Product, int Planned, string Completed, string Status,
        string Materials, DateTime Created, ProductionOrderDto Source);

    private sealed record RequirementRow(string Material, string PerUnit, string Required, string OnHand,
        string Available, decimal RequiredValue);

    private sealed record IssueRow(string Material, string Required, string Issued,
        string Returned, string Outstanding);

    private sealed class RecipeLineEditRow(Guid materialId, string sku, string material, string unit, decimal quantity)
    {
        public Guid MaterialId { get; } = materialId;
        public string Sku { get; } = sku;
        public string Material { get; } = material;
        public string Unit { get; } = unit;
        public string Quantity { get; } = FormatMaterialQuantity(quantity, unit);
        public decimal QuantityValue { get; } = quantity;
    }

    private sealed record ProductChoice(ManufacturingProductDto Source)
    {
        public override string ToString() => Source.Name;
    }

    private sealed record MaterialChoice(ManufacturingMaterialDto Source)
    {
        public override string ToString() => $"{Source.Name} ({Source.UnitOfMeasure})";
    }

    // ---- Custom controls ----

    /// <summary>Small dark-blue pill with white text, matching the other workspaces.</summary>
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

    /// <summary>A soft rounded label that states where a production order stands.</summary>
    private sealed class StatusChip : Control
    {
        private static readonly Font ChipFont = new("Segoe UI Semibold", 8F);

        public StatusChip(string text)
        {
            Text = text;
            var colors = StatusChipColors(text);
            BackColor = colors.Back;
            ForeColor = colors.Fore;
            Size = new Size(TextRenderer.MeasureText(text, ChipFont).Width + 22, 24);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Palette.BackgroundSecondary.Color);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = RoundedRectangle(bounds, bounds.Height / 2))
            using (var fill = new SolidBrush(BackColor))
            {
                g.FillPath(fill, path);
            }

            TextRenderer.DrawText(g, Text, ChipFont, bounds, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>A rounded bordered frame that holds one input, as in the other dialogs.</summary>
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

    // ---- Window chrome helpers ----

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

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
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

    private static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
        (int)Math.Round(from.R + (to.R - from.R) * amount),
        (int)Math.Round(from.G + (to.G - from.G) * amount),
        (int)Math.Round(from.B + (to.B - from.B) * amount));
}
