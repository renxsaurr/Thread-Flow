using System.ComponentModel;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme.Colors;

// The stock message box is a square Win32 window; every other page confirms in the shared card.
using ConfirmDialog = ThreadFlow.WinForms.Theme.ConfirmDialog;
using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

public sealed partial class InventoryPurchasingForm
{
    private readonly InventoryMaterialsApiClient _materialsApi = new();
    private readonly RoundedButton _newMaterial = MakePrimaryButton("New material");
    private readonly RoundedButton _editMaterial = MakeSecondaryButton("Edit");
    private readonly RoundedButton _materialOffersButton = MakeSecondaryButton("Supplier prices");
    private readonly RoundedButton _materialReorderButton = MakeSecondaryButton("Set reorder level");
    private readonly RoundedButton _materialAdjustButton = MakeSecondaryButton("Adjust stock");
    private readonly RoundedButton _toggleMaterial = MakeSecondaryButton("Deactivate");
    private readonly RoundedButton _reserveMaterials = MakeSecondaryButton("Reserve available");
    private readonly RoundedButton _issueMaterials = MakeSecondaryButton("Issue reserved");
    private readonly RoundedButton _returnMaterials = MakeSecondaryButton("Return unused");
    private readonly RoundedButton _cancelMaterialRequest = MakeSecondaryButton("Cancel request");
    private readonly RoundedButton _newMaterialOrder = MakePrimaryButton("New draft");
    private readonly RoundedButton _editMaterialOrder = MakeSecondaryButton("Edit draft");
    private readonly RoundedButton _submitMaterialOrder = MakeSecondaryButton("Submit for approval");
    private readonly RoundedButton _placeMaterialOrder = MakeSecondaryButton("Place order");
    private readonly RoundedButton _receiveMaterialOrder = MakeSecondaryButton("Receive materials");
    private readonly RoundedButton _cancelMaterialOrder = MakeSecondaryButton("Cancel order");

    private List<MaterialDto> _materials = [];
    private List<MaterialPurchaseOrderDto> _materialOrders = [];
    private List<MaterialRequestDto> _materialRequests = [];
    private string _materialSearchText = string.Empty;
    private string _materialOrderSearchText = string.Empty;
    private string _materialRequestSearchText = string.Empty;

    private void ConfigureMaterialsWorkspaceGrids()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        AddGridColumn(_materialsGrid, nameof(MaterialRow.Sku), "SKU", fit, 100, 80);
        AddGridColumn(_materialsGrid, nameof(MaterialRow.Name), "Material", fill, 160, 120, wrap: true);
        AddGridColumn(_materialsGrid, nameof(MaterialRow.OnHand), "On hand", fit, 125, 110, alignRight: true);
        AddGridColumn(_materialsGrid, nameof(MaterialRow.Reserved), "Reserved", fit, 125, 110, alignRight: true);
        AddGridColumn(_materialsGrid, nameof(MaterialRow.Available), "Available", fit, 125, 110, alignRight: true);
        AddGridColumn(_materialsGrid, nameof(MaterialRow.ReorderAt), "Reorder at", fit, 125, 110, alignRight: true);
        AddGridColumn(_materialsGrid, nameof(MaterialRow.Suppliers), "Suppliers", fit, 90, 85);
        AddGridColumn(_materialsGrid, StatusColumn, "Status", fit, 90, 80);

        AddGridColumn(_materialOrdersGrid, nameof(MaterialOrderRow.Number), "Order", fit, 120, 100);
        AddGridColumn(_materialOrdersGrid, nameof(MaterialOrderRow.Supplier), "Supplier", fill, 150, 120, wrap: true);
        AddGridColumn(_materialOrdersGrid, StatusColumn, "Status", fit, 150, 120);
        AddGridColumn(_materialOrdersGrid, nameof(MaterialOrderRow.Created), "Created", fill, 100, 100, format: "g");
        AddGridColumn(_materialOrdersGrid, nameof(MaterialOrderRow.Expected), "Expected", fill, 100, 100, format: "g");
        AddGridColumn(_materialOrdersGrid, nameof(MaterialOrderRow.Ordered), "Quantity ordered", fit, 190, 140, alignRight: true, wrap: true);
        AddGridColumn(_materialOrdersGrid, nameof(MaterialOrderRow.Received), "Quantity received", fit, 190, 140, alignRight: true, wrap: true);

        AddGridColumn(_materialRequestsGrid, nameof(MaterialRequestRow.Number), "Request", fit, 180, 150);
        AddGridColumn(_materialRequestsGrid, nameof(MaterialRequestRow.ProductionOrder), "Production order", fit, 190, 160);
        AddGridColumn(_materialRequestsGrid, StatusColumn, "Status", fit, 125, 105);
        AddGridColumn(_materialRequestsGrid, nameof(MaterialRequestRow.Created), "Date requested", fill, 130, 115, format: "g");
        AddGridColumn(_materialRequestsGrid, nameof(MaterialRequestRow.Lines), "Materials needed", fill, 230, 190, wrap: true);
    }

    private void BuildMaterialsWorkspacePages()
    {
        var materialsFooter = MakeFooter(_materialsHint, _newMaterial, _editMaterial,
            _materialOffersButton, _materialReorderButton, _materialAdjustButton, _toggleMaterial);
        _newMaterial.Size = new Size(135, ButtonHeight);
        _editMaterial.Size = new Size(80, ButtonHeight);
        _materialOffersButton.Size = new Size(136, ButtonHeight);
        _materialReorderButton.Size = new Size(145, ButtonHeight);
        _materialAdjustButton.Size = new Size(130, ButtonHeight);
        _toggleMaterial.Size = new Size(116, ButtonHeight);
        _newMaterial.Click += (_, _) => ShowMaterialDialog(null);
        _editMaterial.Click += (_, _) => ShowMaterialDialog(CurrentMaterial());
        _materialOffersButton.Click += async (_, _) => await ShowMaterialOffersAsync();
        _materialReorderButton.Click += async (_, _) => await SetMaterialReorderAsync();
        _materialAdjustButton.Click += async (_, _) => await AdjustMaterialStockAsync();
        _toggleMaterial.Click += async (_, _) => await ToggleMaterialAsync();
        AddPage(_materialsPage, MakeGridCard(_materialsGrid), materialsFooter);

        var requestsFooter = MakeFooter(_materialRequestsHint, _reserveMaterials,
            _issueMaterials, _returnMaterials, _cancelMaterialRequest);
        _reserveMaterials.Size = new Size(150, ButtonHeight);
        _issueMaterials.Size = new Size(130, ButtonHeight);
        _returnMaterials.Size = new Size(130, ButtonHeight);
        _cancelMaterialRequest.Size = new Size(140, ButtonHeight);
        _reserveMaterials.Click += async (_, _) => await ReserveMaterialRequestAsync();
        _issueMaterials.Click += async (_, _) => await IssueMaterialRequestAsync();
        _returnMaterials.Click += async (_, _) => await ReturnUnusedMaterialsAsync();
        _cancelMaterialRequest.Click += async (_, _) => await CancelMaterialRequestAsync();
        AddPage(_materialRequestsPage, MakeGridCard(_materialRequestsGrid), requestsFooter);

        var ordersFooter = MakeFooter(_materialOrdersHint, _newMaterialOrder, _receiveMaterialOrder,
            _placeMaterialOrder, _submitMaterialOrder, _editMaterialOrder, _cancelMaterialOrder);
        _newMaterialOrder.Size = new Size(120, ButtonHeight);
        _submitMaterialOrder.Size = new Size(170, ButtonHeight);
        _receiveMaterialOrder.Size = new Size(150, ButtonHeight);
        _placeMaterialOrder.Size = new Size(112, ButtonHeight);
        _editMaterialOrder.Size = new Size(100, ButtonHeight);
        _cancelMaterialOrder.Size = new Size(124, ButtonHeight);
        _newMaterialOrder.Click += async (_, _) => await ShowMaterialOrderDialogAsync(null);
        _editMaterialOrder.Click += async (_, _) => await ShowMaterialOrderDialogAsync(CurrentMaterialOrder());
        _placeMaterialOrder.Click += async (_, _) => await PlaceMaterialOrderAsync();
        _submitMaterialOrder.Click += async (_, _) => await SubmitMaterialOrderForApprovalAsync();
        _receiveMaterialOrder.Click += async (_, _) => await ReceiveMaterialOrderAsync();
        _cancelMaterialOrder.Click += async (_, _) => await CancelMaterialOrderAsync();
        AddPage(_materialOrdersPage, MakeGridCard(_materialOrdersGrid), ordersFooter);
    }

    private async Task RefreshMaterialsAsync(Guid? selectId = null)
    {
        try
        {
            if (_selectedBranch is not { } branch) { _materials = []; BindMaterials(); return; }
            _materials = await _materialsApi.GetMaterialsAsync(branch.Id);
            BindMaterials(selectId);
        }
        catch (Exception ex) { ShowError(ex, "Could not load materials", InventoryPage.Materials); }
    }

    private async Task RefreshMaterialOrdersAsync()
    {
        try
        {
            if (_selectedBranch is not { } branch) { _materialOrders = []; BindMaterialOrders(); return; }
            _materialOrders = await _materialsApi.GetOrdersAsync(branch.Id);
            BindMaterialOrders();
        }
        catch (Exception ex) { ShowError(ex, "Could not load material orders", InventoryPage.MaterialOrders); }
    }

    private async Task RefreshMaterialRequestsAsync()
    {
        try
        {
            if (_selectedBranch is not { } branch) { _materialRequests = []; BindMaterialRequests(); return; }
            _materialRequests = await _materialsApi.GetRequestsAsync(branch.Id);
            BindMaterialRequests();
        }
        catch (Exception ex) { ShowError(ex, "Could not load material requests", InventoryPage.MaterialRequests); }
    }

    private void BindMaterials(Guid? selectId = null)
    {
        if (selectId is not null) _userSelectedGrids.Add(_materialsGrid);
        var keep = selectId ?? (_userSelectedGrids.Contains(_materialsGrid) ? CurrentMaterial()?.Id : null);
        var query = _materialSearchText.Trim();
        var rows = _materials.Where(x => string.IsNullOrEmpty(query) ||
                x.Sku.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                x.UnitOfMeasure.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(x => new MaterialRow(x.Sku, x.Name,
                FormatMaterialQuantity(x.QuantityOnHand, x.UnitOfMeasure),
                FormatMaterialQuantity(x.QuantityReserved, x.UnitOfMeasure),
                FormatMaterialQuantity(x.QuantityAvailable, x.UnitOfMeasure),
                FormatMaterialQuantity(x.ReorderLevel, x.UnitOfMeasure),
                x.SupplierCount == 1 ? "1 supplier" : $"{x.SupplierCount} suppliers",
                x.IsActive ? "Active" : "Inactive", x)).ToList();
        _materialsGrid.DataSource = null;
        _materialsGrid.DataSource = rows;
        SizeColumnsToContent(_materialsGrid);
        if (keep is Guid id) SelectRow<MaterialRow>(_materialsGrid, row => row.Source.Id == id); else ClearGridSelection(_materialsGrid);
        UpdateMaterialActions();
        _materialsHintText = _selectedBranch is null ? "No available branch was found for this account."
            : query.Length == 0 ? $"{rows.Count} material(s) at {_selectedBranch.Name}."
            : $"Showing {rows.Count} material(s) matching \"{query}\".";
        RefreshHints();
    }

    private void BindMaterialOrders()
    {
        var query = _materialOrderSearchText.Trim();
        var rows = _materialOrders.Where(x => string.IsNullOrEmpty(query) ||
                x.Number.Contains(query, StringComparison.OrdinalIgnoreCase) || x.SupplierName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                x.Status.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(x => new MaterialOrderRow(x.Number, x.SupplierName, x.Status, x.CreatedAtUtc.ToLocalTime(),
                x.ExpectedAtUtc?.ToLocalTime(),
                FormatMaterialOrderTotals(x.Lines, line => line.QuantityOrdered),
                FormatMaterialOrderTotals(x.Lines, line => line.QuantityReceived), x)).ToList();
        var keep = _userSelectedGrids.Contains(_materialOrdersGrid) ? CurrentMaterialOrder()?.Id : null;
        _materialOrdersGrid.DataSource = null; _materialOrdersGrid.DataSource = rows;
        SizeColumnsToContent(_materialOrdersGrid);
        if (keep is Guid id) SelectRow<MaterialOrderRow>(_materialOrdersGrid, row => row.Source.Id == id); else ClearGridSelection(_materialOrdersGrid);
        UpdateMaterialOrderActions();
        _materialOrdersHintText = _selectedBranch is null ? "No available branch was found for this account."
            : rows.Count == 0 ? "No material purchase orders yet. Choose New draft to create one."
            : $"Drafts need {OrderApproverLabel} approval.";
        RefreshHints();
    }

    private void BindMaterialRequests()
    {
        var query = _materialRequestSearchText.Trim();
        var rows = _materialRequests.Where(x => string.IsNullOrEmpty(query) ||
                x.Number.Contains(query, StringComparison.OrdinalIgnoreCase) || x.ProductionOrderReference.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                x.Status.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Lines.Any(line => line.MaterialName.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .Select(x => new MaterialRequestRow(CompactRequestReference(x.Number),
                CompactRequestReference(x.ProductionOrderReference),
                x.Status, x.CreatedAtUtc.ToLocalTime(), string.Join(Environment.NewLine, x.Lines.Select(line =>
                    $"{line.MaterialName} — {FormatMaterialQuantity(line.QuantityRequested, line.UnitOfMeasure)} needed")), x)).ToList();
        var keep = _userSelectedGrids.Contains(_materialRequestsGrid) ? CurrentMaterialRequest()?.Id : null;
        _materialRequestsGrid.DataSource = null; _materialRequestsGrid.DataSource = rows;
        SizeColumnsToContent(_materialRequestsGrid);
        for (var i = 0; i < rows.Count && i < _materialRequestsGrid.Rows.Count; i++)
        {
            _materialRequestsGrid.Rows[i].Cells[nameof(MaterialRequestRow.Number)].ToolTipText = rows[i].Source.Number;
            _materialRequestsGrid.Rows[i].Cells[nameof(MaterialRequestRow.ProductionOrder)].ToolTipText = rows[i].Source.ProductionOrderReference;
        }
        if (keep is Guid id) SelectRow<MaterialRequestRow>(_materialRequestsGrid, row => row.Source.Id == id); else ClearGridSelection(_materialRequestsGrid);
        UpdateMaterialRequestActions();
        _materialRequestsHintText = _selectedBranch is null ? "No available branch was found for this account."
            : rows.Count == 0 ? "No material requests yet. New requests from Manufacturing will appear here."
            : $"{rows.Count} request(s). Reserved stock stays until issued.";
        RefreshHints();
    }

    private MaterialDto? CurrentMaterial() => _materialsGrid.CurrentRow?.DataBoundItem is MaterialRow row ? row.Source : null;
    private MaterialPurchaseOrderDto? CurrentMaterialOrder() => _materialOrdersGrid.CurrentRow?.DataBoundItem is MaterialOrderRow row ? row.Source : null;
    private MaterialRequestDto? CurrentMaterialRequest() => _materialRequestsGrid.CurrentRow?.DataBoundItem is MaterialRequestRow row ? row.Source : null;

    private void UpdateMaterialActions()
    {
        var item = CurrentMaterial();
        _editMaterial.Enabled = item is not null;
        _materialOffersButton.Enabled = item is not null;
        _materialReorderButton.Enabled = item is not null;
        _materialAdjustButton.Enabled = item is not null && item.IsActive;
        _toggleMaterial.Enabled = item is not null;
        _toggleMaterial.Text = item?.IsActive == true ? "Deactivate" : "Activate";
    }
    private void UpdateMaterialOrderActions()
    {
        var order = CurrentMaterialOrder();
        _editMaterialOrder.Enabled = order?.Status is "Draft" or "Rejected" or "PendingApproval" or "Approved";
        _submitMaterialOrder.Enabled = order?.Status is "Draft" or "Rejected";
        _placeMaterialOrder.Enabled = order?.Status == "Approved";
        _receiveMaterialOrder.Enabled = order?.Status is "Ordered" or "PartiallyReceived";
        _cancelMaterialOrder.Enabled = order is not null && order.Status is not ("Received" or "Cancelled");
    }
    private void UpdateMaterialRequestActions()
    {
        var request = CurrentMaterialRequest();
        _reserveMaterials.Enabled = request is not null && request.Status is not ("Issued" or "Cancelled");
        _issueMaterials.Enabled = request?.Lines.Any(x => x.QuantityReserved > 0) == true && request.Status != "Cancelled";
        _returnMaterials.Enabled = request?.Lines.Any(x => x.QuantityIssued > x.QuantityReturned) == true;
        _cancelMaterialRequest.Enabled = request is not null && request.Status is not ("Issued" or "Cancelled");
    }

    private void ShowMaterialDialog(MaterialDto? existing)
    {
        if (_selectedBranch is not { } branch) return;
        var sku = new TextBox { MaxLength = 48, Text = existing?.Sku ?? string.Empty };
        var name = new TextBox { MaxLength = 160, Text = existing?.Name ?? string.Empty };
        var unit = new TextBox { MaxLength = 24, Text = existing?.UnitOfMeasure ?? string.Empty, PlaceholderText = "e.g. m, pcs, roll" };
        var form = MakeFormGrid(2);
        AddField(form, MakeField("SKU", sku, true), 0, 0);
        AddField(form, MakeField("Material name", name, true), 1, 0);
        AddField(form, MakeField("Unit of measure", unit, true), 0, 1, span: 2);
        async Task<string?> SaveAsync()
        {
            if (string.IsNullOrWhiteSpace(sku.Text) || string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(unit.Text))
                return "SKU, material name, and unit of measure are required.";
            try
            {
                var saved = await _materialsApi.SaveMaterialAsync(existing?.Id,
                    new SaveMaterialRequest(branch.Id, sku.Text.Trim(), name.Text.Trim(), unit.Text.Trim()));
                await RefreshMaterialsAsync(saved.Id);
                _materialsHintText = $"Saved {saved.Sku} — {saved.Name}."; RefreshHints(); return null;
            }
            catch (Exception ex) { return DescribeError(ex); }
        }
        using var dialog = new EditorDialog(existing is null ? "New material" : "Edit material",
            existing is null ? "New raw material" : "Edit raw material",
            "Tracked apart from finished goods; not sold at the cashier.",
            "Save material", form, 2 * FieldRowHeight, SaveAsync);
        dialog.ShowDialog(this);
    }

    private async Task ShowMaterialOffersAsync()
    {
        var material = CurrentMaterial();
        if (material is null) return;
        var activeSuppliers = _suppliers.Where(x => x.IsActive).OrderBy(x => x.Name).ToList();
        if (activeSuppliers.Count == 0) { MessageBox.Show(this, "Add an active supplier first.", "Supplier prices", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        List<MaterialOfferDto> existing;
        try { existing = await _materialsApi.GetOffersAsync(material.Id); }
        catch (Exception ex) { ShowError(ex, "Could not load material supplier prices", InventoryPage.Materials); return; }
        var edits = existing.Select(x => new MaterialOfferEditRow(x.SupplierId, x.SupplierName, x.UnitCost)).ToList();
        // A bound ComboBox only reports its items once its native handle exists, so no index can be
        // selected here: doing it while the dialog is being built throws because Items is still empty.
        // The bound list settles on its first row ("Choose a supplier") by itself once it is shown.
        var supplier = new SelectBox
        {
            DataSource = activeSuppliers.Select(x => new SupplierChoice(x.Id, x.Name)).ToList(),
            DisplayMember = nameof(SupplierChoice.Label),
            ValueMember = nameof(SupplierChoice.Id)
        };
        var price = new NumericUpDown { DecimalPlaces = 2, Minimum = 0, Maximum = 999999999999999.99m, ThousandsSeparator = true };
        var grid = new DataGridView(); StyleGrid(grid);
        AddGridColumn(grid, nameof(MaterialOfferEditRow.Supplier), "Supplier", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(grid, nameof(MaterialOfferEditRow.UnitCost), $"Quoted cost / {material.UnitOfMeasure}", DataGridViewAutoSizeColumnMode.AllCells, 160, 135, format: "C2", alignRight: true);
        void Bind() { grid.DataSource = null; grid.DataSource = edits.Select(x => new { x.Supplier, x.UnitCost }).ToList(); }
        Bind();
        var add = MakeSecondaryButton("Add / update price"); add.Size = new Size(180, 36);
        var remove = MakeSecondaryButton("Remove supplier"); remove.Size = new Size(145, 36);
        add.Click += (_, _) =>
        {
            if (supplier.SelectedItem is not SupplierChoice { Id: Guid supplierId } selected)
            {
                MessageBox.Show(this, "Choose a supplier first.", "Supplier prices", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (price.Value <= 0)
            {
                MessageBox.Show(this, "Enter a quoted unit cost greater than zero.", "Supplier prices", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var row = edits.FirstOrDefault(x => x.SupplierId == supplierId);
            if (row is null) edits.Add(new MaterialOfferEditRow(supplierId, selected.Label, price.Value)); else row.UnitCost = price.Value;
            Bind();
            supplier.SelectedIndex = 0;
            price.Value = 0;
        };
        remove.Click += (_, _) => { var i = grid.CurrentRow?.Index ?? -1; if (i >= 0 && i < edits.Count) { edits.RemoveAt(i); Bind(); } };
        var fields = MakeFormGrid(1);
        AddField(fields, MakeField("Supplier", supplier), 0, 0);
        AddField(fields, MakeField(TenantCurrencyFormatter.FieldLabel($"Quoted cost per {material.UnitOfMeasure}"), price), 1, 0);
        fields.Dock = DockStyle.Top;
        fields.Height = FieldRowHeight;
        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Palette.BackgroundSecondary.Color };
        buttons.Controls.Add(remove); buttons.Controls.Add(add); grid.Dock = DockStyle.Fill; body.Controls.Add(grid); body.Controls.Add(buttons); body.Controls.Add(fields);
        async Task<string?> SaveAsync()
        {
            if (edits.Any(x => x.UnitCost <= 0))
                return "Every quote must be above zero. Fix or remove zero-priced quotes.";
            try { await _materialsApi.SaveOffersAsync(material.Id, edits.Select(x => new MaterialOfferRequest(x.SupplierId, x.UnitCost)).ToList()); await RefreshMaterialsAsync(material.Id); return null; }
            catch (Exception ex) { return DescribeError(ex); }
        }
        using var dialog = new EditorDialog(material.Name, "Material supplier prices",
            $"Set supplier prices per {material.UnitOfMeasure}.",
            "Save prices", body, 44 + FieldRowHeight + 180, SaveAsync);
        dialog.ShowDialog(this);
    }

    private async Task ToggleMaterialAsync()
    {
        var material = CurrentMaterial(); if (material is null) return;
        var action = material.IsActive ? "deactivate" : "activate";
        if (MessageBox.Show(this, $"Do you want to {action} {material.Name}?", "Materials", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { await _materialsApi.SetMaterialStatusAsync(material.Id, !material.IsActive); await RefreshMaterialsAsync(material.Id); }
        catch (Exception ex) { ShowError(ex, "Could not update material", InventoryPage.Materials); }
    }

    private async Task SetMaterialReorderAsync()
    {
        if (_selectedBranch is not { } branch || CurrentMaterial() is not { } material) return;
        var level = new NumericUpDown { DecimalPlaces = 3, Minimum = 0, Maximum = 999999999999999.999m, ThousandsSeparator = true, Value = Math.Clamp(material.ReorderLevel, 0, 999999999999999.999m) };
        var form = MakeFormGrid(1); AddField(form, MakeField($"Alert when available stock reaches this {material.UnitOfMeasure} level", level), 0, 0, span: 2);
        async Task<string?> SaveAsync() { try { await _materialsApi.SetReorderLevelAsync(material.Id, branch.Id, level.Value); await RefreshMaterialsAsync(material.Id); return null; } catch (Exception ex) { return DescribeError(ex); } }
        using var dialog = new EditorDialog("Set material reorder level", material.Name, "The alert is based on available stock after reservations.", "Save level", form, FieldRowHeight, SaveAsync);
        dialog.ShowDialog(this);
    }

    private async Task AdjustMaterialStockAsync()
    {
        if (_selectedBranch is not { } branch || CurrentMaterial() is not { } material) return;
        var change = new NumericUpDown { DecimalPlaces = 3, Minimum = -999999999999999.999m, Maximum = 999999999999999.999m, Value = 0, ThousandsSeparator = true };
        var reason = new TextBox { MaxLength = 500 };
        var form = MakeFormGrid(2);
        AddField(form, MakeField($"Quantity change (+ adds, − removes) ({material.UnitOfMeasure})", change, true), 0, 0, span: 2);
        AddField(form, MakeField("Reason", reason, true), 0, 1, span: 2);
        async Task<string?> SaveAsync() { try { var result = await _materialsApi.AdjustStockAsync(new AdjustMaterialStockRequest(branch.Id, material.Id, change.Value, reason.Text.Trim())); await RefreshMaterialsAsync(material.Id); await RefreshMaterialRequestsAsync(); _materialsHintText = $"Adjusted {material.Sku} by {FormatMaterialQuantity(change.Value, material.UnitOfMeasure)}. Ref: {result.Reference}."; RefreshHints(); return null; } catch (Exception ex) { return DescribeError(ex); } }
        using var dialog = new EditorDialog("Adjust material stock", material.Name, $"On hand: {material.QuantityOnHand:0.###} {material.UnitOfMeasure}; reserved: {material.QuantityReserved:0.###} {material.UnitOfMeasure}. Reference generated automatically.", "Save adjustment", form, 2 * FieldRowHeight, SaveAsync);
        dialog.ShowDialog(this);
    }

    private async Task ReserveMaterialRequestAsync()
    {
        if (CurrentMaterialRequest() is not { } request) return;
        try { await _materialsApi.ReserveAvailableAsync(request.Id); await RefreshMaterialsAsync(); await RefreshMaterialRequestsAsync(); }
        catch (Exception ex) { ShowError(ex, "Could not reserve materials", InventoryPage.MaterialRequests); }
    }
    private async Task IssueMaterialRequestAsync()
    {
        if (CurrentMaterialRequest() is not { } request) return;
        if (MessageBox.Show(this, "Issue the reserved materials to production? On-hand stock will decrease and the movement will be recorded.", "Issue materials", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { await _materialsApi.IssueReservedAsync(request.Id); await RefreshMaterialsAsync(); await RefreshMaterialRequestsAsync(); }
        catch (Exception ex) { ShowError(ex, "Could not issue materials", InventoryPage.MaterialRequests); }
    }
    private async Task ReturnUnusedMaterialsAsync()
    {
        if (CurrentMaterialRequest() is not { } request) return;
        var open = request.Lines.Where(x => x.QuantityIssued > x.QuantityReturned).ToList();
        if (open.Count == 0) return;
        var fields = MakeFormGrid(open.Count);
        var inputs = new Dictionary<Guid, NumericUpDown>();
        for (var i = 0; i < open.Count; i++)
        {
            var line = open[i]; var outstanding = line.QuantityIssued - line.QuantityReturned;
            var amount = new NumericUpDown { DecimalPlaces = 3, Minimum = 0, Maximum = outstanding, Value = outstanding, ThousandsSeparator = true };
            inputs[line.Id] = amount;
            AddField(fields, MakeField($"{line.MaterialName}; up to {FormatMaterialQuantity(outstanding, line.UnitOfMeasure)}", amount), 0, i, span: 2);
        }
        async Task<string?> SaveAsync() { var selected = inputs.Where(x => x.Value.Value > 0).Select(x => new ReturnUnusedMaterialLine(x.Key, x.Value.Value)).ToList(); if (selected.Count == 0) return "Enter at least one return quantity."; try { await _materialsApi.ReturnUnusedAsync(request.Id, new ReturnUnusedMaterialsRequest(selected)); await RefreshMaterialsAsync(); await RefreshMaterialRequestsAsync(); return null; } catch (Exception ex) { return DescribeError(ex); } }
        using var dialog = new EditorDialog("Return unused materials", request.Number, "Enter quantities returned from production to branch inventory.", "Record return", fields, open.Count * FieldRowHeight, SaveAsync);
        dialog.ShowDialog(this);
    }
    private async Task CancelMaterialRequestAsync()
    {
        if (CurrentMaterialRequest() is not { } request) return;
        if (MessageBox.Show(this, $"Cancel {request.Number}? Any reserved materials will be released. Materials already issued must be returned first.", "Cancel request", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { await _materialsApi.CancelRequestAsync(request.Id); await RefreshMaterialsAsync(); await RefreshMaterialRequestsAsync(); }
        catch (Exception ex) { ShowError(ex, "Could not cancel material request", InventoryPage.MaterialRequests); }
    }

    private async Task ShowMaterialOrderDialogAsync(MaterialPurchaseOrderDto? existing)
    {
        if (_selectedBranch is not { } branch) return;
        if (existing is not null && existing.Status is not ("Draft" or "Rejected" or "PendingApproval" or "Approved")) return;
        var suppliers = _suppliers.Where(x => x.IsActive || x.Id == existing?.SupplierId).OrderBy(x => x.Name).ToList();
        if (suppliers.Count == 0) { MessageBox.Show(this, "Add an active supplier before creating a material purchase order.", "Material orders", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        var initialSupplierId = existing?.SupplierId ?? suppliers[0].Id;
        Dictionary<Guid, decimal> quotes;
        try { quotes = (await Task.WhenAll(_materials.Where(x => x.SupplierCount > 0).Select(async material => (material.Id, Offers: await _materialsApi.GetOffersAsync(material.Id))))).SelectMany(x => x.Offers.Where(o => o.SupplierId == initialSupplierId).Select(o => (x.Id, o.UnitCost))).ToDictionary(x => x.Id, x => x.UnitCost); }
        catch (Exception ex) { ShowError(ex, "Could not load material supplier prices", InventoryPage.MaterialOrders); return; }
        var supplierBox = new SelectBox { DataSource = suppliers.Select(x => new SupplierChoice(x.Id, x.Name)).ToList(), DisplayMember = nameof(SupplierChoice.Label), ValueMember = nameof(SupplierChoice.Id) };
        var expected = new DateField { AllowClear = true, Value = existing?.ExpectedAtUtc?.ToLocalTime() };
        var notes = new TextBox { MaxLength = 1000, Text = existing?.Notes ?? string.Empty };
        var materialBox = new SelectBox();
        var quantity = new NumericUpDown { DecimalPlaces = 3, Minimum = 0.001m, Maximum = 999999999999999.999m, Value = 1, ThousandsSeparator = true };
        var quote = new TextBox { ReadOnly = true, TabStop = false, TextAlign = HorizontalAlignment.Right, ForeColor = Palette.TextSecondary.Color };
        var lines = existing?.Lines.Select(x => new SaveMaterialPurchaseOrderLineRequest(x.MaterialId, x.QuantityOrdered)).ToList() ?? [];
        supplierBox.Enabled = lines.Count == 0;
        Guid? selectedMaterialId = null;
        Label? quantityCaption = null;
        Label? quoteCaption = null;
        void UpdateQuantityCaption()
        {
            var selected = _materials.FirstOrDefault(x => x.Id == selectedMaterialId);
            if (quantityCaption is not null)
                quantityCaption.Text = selected is null ? "Quantity *" : $"Quantity ({selected.UnitOfMeasure}) *";
            if (quoteCaption is not null)
                quoteCaption.Text = TenantCurrencyFormatter.FieldLabel(selected is null
                    ? "Supplier quote (read-only)"
                    : $"Supplier quote per {selected.UnitOfMeasure} (read-only)");
        }
        List<MaterialDto> BuildChoices() => _materials.Where(x => (x.IsActive || existing?.Lines.Any(line => line.MaterialId == x.Id) == true) && quotes.ContainsKey(x.Id))
            .OrderBy(x => x.Name).ToList();
        void BindChoices(Guid? keep = null) { var options = BuildChoices(); materialBox.DataSource = null; materialBox.DataSource = options; materialBox.DisplayMember = nameof(MaterialDto.Name); materialBox.ValueMember = nameof(MaterialDto.Id); var i = keep is Guid id ? options.FindIndex(x => x.Id == id) : -1; if (i < 0) i = 0; if (materialBox.IsHandleCreated && options.Count > 0) materialBox.SelectedIndex = i; selectedMaterialId = options.Count == 0 ? null : options[i].Id; quote.Text = selectedMaterialId is Guid mid && quotes.TryGetValue(mid, out var cost) ? TenantCurrencyFormatter.Format(cost) : "No saved supplier price"; UpdateQuantityCaption(); }
        BindChoices();
        var grid = new DataGridView(); StyleGrid(grid);
        AddGridColumn(grid, nameof(MaterialOrderLineEditRow.Sku), "SKU", DataGridViewAutoSizeColumnMode.AllCells, 100, 80);
        AddGridColumn(grid, nameof(MaterialOrderLineEditRow.Material), "Material", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(grid, nameof(MaterialOrderLineEditRow.Quantity), "Quantity", DataGridViewAutoSizeColumnMode.AllCells, 140, 120, alignRight: true);
        AddGridColumn(grid, nameof(MaterialOrderLineEditRow.UnitCost), "Unit cost", DataGridViewAutoSizeColumnMode.AllCells, 105, 95, format: "C2", alignRight: true);
        void BindLines() { grid.DataSource = null; grid.DataSource = lines.Select(line => { var m = _materials.FirstOrDefault(x => x.Id == line.MaterialId); return new MaterialOrderLineEditRow(m?.Sku ?? "—", m?.Name ?? "Unknown material", FormatMaterialQuantity(line.Quantity, m?.UnitOfMeasure), quotes.GetValueOrDefault(line.MaterialId, existing?.Lines.FirstOrDefault(x => x.MaterialId == line.MaterialId)?.UnitCost ?? 0m)); }).ToList(); }
        BindLines();
        var quantityField = MakeField("Quantity", quantity, true);
        quantityCaption = quantityField.Controls.OfType<Label>().FirstOrDefault();
        var quoteField = MakeField(TenantCurrencyFormatter.FieldLabel("Supplier quote (read-only)"), quote);
        quoteCaption = quoteField.Controls.OfType<Label>().FirstOrDefault();
        UpdateQuantityCaption();
        materialBox.SelectedIndexChanged += (_, _) => { if (materialBox.SelectedItem is MaterialDto selected) selectedMaterialId = selected.Id; quote.Text = selectedMaterialId is Guid mid && quotes.TryGetValue(mid, out var cost) ? TenantCurrencyFormatter.Format(cost) : "No saved supplier price"; UpdateQuantityCaption(); };
        var supplierSelectionReady = false;
        supplierBox.SelectedIndexChanged += async (_, _) =>
        {
            if (!supplierSelectionReady || lines.Count > 0 || supplierBox.SelectedItem is not SupplierChoice selected || selected.Id is not Guid selectedSupplierId) return;
            quotes.Clear();
            try
            {
                var offersByMaterial = await Task.WhenAll(_materials.Where(x => x.IsActive).Select(async material =>
                    (material.Id, Offer: (await _materialsApi.GetOffersAsync(material.Id)).FirstOrDefault(x => x.SupplierId == selectedSupplierId))));
                foreach (var item in offersByMaterial)
                    if (item.Offer is not null) quotes[item.Id] = item.Offer.UnitCost;
                BindChoices(selectedMaterialId);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not load supplier prices", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        var add = MakePrimaryButton("Add line"); add.Size = new Size(110, 36);
        var remove = MakeSecondaryButton("Remove line"); remove.Size = new Size(125, 36);
        add.Click += (_, _) => { if (selectedMaterialId is not Guid id) return; if (lines.Any(x => x.MaterialId == id)) { MessageBox.Show(this, "That material is already on this order.", "Material order", MessageBoxButtons.OK, MessageBoxIcon.Information); return; } lines.Add(new SaveMaterialPurchaseOrderLineRequest(id, quantity.Value)); supplierBox.Enabled = false; BindLines(); };
        remove.Click += (_, _) => { var i = grid.CurrentRow?.Index ?? -1; if (i >= 0 && i < lines.Count) { lines.RemoveAt(i); supplierBox.Enabled = lines.Count == 0; BindLines(); } };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Palette.BackgroundSecondary.Color };
        buttons.Controls.Add(add); buttons.Controls.Add(remove);
        var fields = MakeFormGrid(4);
        AddField(fields, MakeField("Supplier", supplierBox, true), 0, 0);
        AddField(fields, MakeField("Expected delivery (optional)", expected), 1, 0);
        AddField(fields, MakeField("Material to add", materialBox, true), 0, 1, span: 2);
        AddField(fields, quantityField, 0, 2);
        AddField(fields, quoteField, 1, 2);
        AddField(fields, MakeField("Notes (optional)", notes), 0, 3, span: 2);
        fields.Dock = DockStyle.Top;
        fields.Height = 4 * FieldRowHeight;
        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color }; grid.Dock = DockStyle.Fill; body.Controls.Add(grid); body.Controls.Add(buttons); body.Controls.Add(fields);
        async Task<string?> SaveAsync()
        {
            if (supplierBox.SelectedItem is not SupplierChoice supplierChoice || supplierChoice.Id is not Guid supplierId) return "Choose a supplier.";
            if (expected.Value is DateTime d && d.Date < DateTime.Today) return "Expected delivery cannot be before today.";
            if (lines.Count == 0) return "Add at least one material line.";
            try
            {
                var saved = await _materialsApi.SaveOrderAsync(existing?.Id, new SaveMaterialPurchaseOrderRequest(branch.Id, supplierId, expected.Value?.ToUniversalTime(), notes.Text.Trim(), lines));
                await RefreshMaterialOrdersAsync();
                _materialOrdersHintText = existing is not null && existing.Status is "PendingApproval" or "Approved"
                    ? $"Updated {saved.Number}. Submit it for approval again."
                    : existing is null ? $"Saved draft {saved.Number}." : $"Updated draft {saved.Number}.";
                RefreshHints();
                return null;
            }
            catch (Exception ex) { return DescribeError(ex); }
        }
        using var dialog = new EditorDialog(existing is null ? "New material purchase order" : "Edit material purchase order",
            existing is null ? "New draft" : "Edit draft", $"{branch.Name}. Choose a supplier and add materials.", "Save draft", body, 4 * FieldRowHeight + 44 + 110, SaveAsync,
            () =>
            {
                supplierBox.SelectedValue = initialSupplierId;
                supplierSelectionReady = true;
            });
        dialog.ShowDialog(this);
    }

    private async Task SubmitMaterialOrderForApprovalAsync()
    {
        if (CurrentMaterialOrder() is not { } order) return;
        // Same as the purchase order dialog: the frame follows the taller note box so the box
        // cannot paint over the rounded top and bottom edges of its outline.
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
                await _materialsApi.SubmitOrderForApprovalAsync(order.Id, note.Text.Trim());
                await RefreshMaterialOrdersAsync();
                _materialOrdersHintText = $"{order.Number} is waiting for approval from the {OrderApproverLabel}.";
                RefreshHints();
                return null;
            }
            catch (Exception ex) { return DescribeError(ex); }
        }
        using var dialog = new EditorDialog("Submit material order", order.Number,
            $"Needs {OrderApproverLabel} approval before placing.",
            "Submit for approval", form, 22 + noteFrameHeight + 12, SaveAsync);
        dialog.ShowDialog(this);
    }

    private async Task PlaceMaterialOrderAsync()
    {
        if (CurrentMaterialOrder() is not { } order) return;
        if (order.Status != "Approved") return;
        if (MessageBox.Show(this, $"Place material order {order.Number} with {order.SupplierName}?",
                "Place material order", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try
        {
            await _materialsApi.PlaceOrderAsync(order.Id);
            await RefreshMaterialOrdersAsync();
            _materialOrdersHintText = $"Placed {order.Number}. Waiting for delivery.";
            RefreshHints();
        }
        catch (Exception ex) { ShowError(ex, "Could not place material order", InventoryPage.MaterialOrders); }
    }
    private async Task CancelMaterialOrderAsync()
    {
        if (CurrentMaterialOrder() is not { } order) return;
        if (MessageBox.Show(this, $"Cancel material order {order.Number}?", "Cancel order", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { await _materialsApi.CancelOrderAsync(order.Id); await RefreshMaterialOrdersAsync(); }
        catch (Exception ex) { ShowError(ex, "Could not cancel material order", InventoryPage.MaterialOrders); }
    }
    private async Task ReceiveMaterialOrderAsync()
    {
        if (CurrentMaterialOrder() is not { } order) return;
        if (order.Status is not ("Ordered" or "PartiallyReceived"))
        {
            MessageBox.Show(this, "Place the material order before receiving materials.",
                "Receive materials", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var open = order.Lines.Where(x => x.QuantityOrdered > x.QuantityReceived).ToList();
        if (open.Count == 0)
        {
            MessageBox.Show(this, "Every material on this order has already been received.",
                "Receive materials", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var reference = new TextBox { MaxLength = 80 };
        var grid = new DataGridView(); StyleGrid(grid);
        grid.ReadOnly = false;
        grid.EditMode = DataGridViewEditMode.EditOnEnter;
        AddGridColumn(grid, nameof(MaterialReceiveRow.Sku), "SKU", DataGridViewAutoSizeColumnMode.AllCells, 100, 80);
        AddGridColumn(grid, nameof(MaterialReceiveRow.Material), "Material", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(grid, nameof(MaterialReceiveRow.Unit), "Unit", DataGridViewAutoSizeColumnMode.AllCells, 90, 75);
        AddGridColumn(grid, nameof(MaterialReceiveRow.RemainingDisplay), "Remaining", DataGridViewAutoSizeColumnMode.AllCells, 150, 130, alignRight: true);
        // Auto-size to the header and values: a fixed width clips "Received" at larger font scaling.
        var receiveColumn = new DataGridViewTextBoxColumn { Name = nameof(MaterialReceiveRow.ReceiveNow), HeaderText = "Received", DataPropertyName = nameof(MaterialReceiveRow.ReceiveNow), AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells, MinimumWidth = 100, DefaultCellStyle = { Format = "N3", Alignment = DataGridViewContentAlignment.MiddleRight } };
        receiveColumn.ReadOnly = false;
        grid.Columns.Add(receiveColumn);
        foreach (DataGridViewColumn column in grid.Columns)
            column.ReadOnly = column.Name != nameof(MaterialReceiveRow.ReceiveNow);
        var rows = open.Select(x => new MaterialReceiveRow(x.Id, x.Sku, x.MaterialName, x.UnitOfMeasure, x.QuantityOrdered - x.QuantityReceived, 0m)).ToList();
        grid.DataSource = new BindingList<MaterialReceiveRow>(rows);
        var fields = MakeFormGrid(1); AddField(fields, MakeField("Delivery reference (optional)", reference), 0, 0, span: 2);
        fields.Dock = DockStyle.Top;
        fields.Height = FieldRowHeight;
        var body = new Panel { BackColor = Palette.BackgroundSecondary.Color }; grid.Dock = DockStyle.Fill; body.Controls.Add(grid); body.Controls.Add(fields);
        async Task<string?> SaveAsync()
        {
            grid.EndEdit();
            var lines = rows.Where(x => x.ReceiveNow > 0).Select(x => new ReceiveMaterialPurchaseOrderLineRequest(x.LineId, x.ReceiveNow)).ToList();
            if (lines.Count == 0) return "Enter at least one received quantity.";
            if (lines.Any(x => x.Quantity > rows.Single(y => y.LineId == x.PurchaseOrderLineId).RemainingQuantity)) return "A received quantity cannot exceed the remaining amount.";
            try
            {
                await _materialsApi.ReceiveOrderAsync(order.Id, new ReceiveMaterialPurchaseOrderRequest(reference.Text.Trim(), lines));
                await RefreshMaterialsAsync();
                await RefreshMaterialOrdersAsync();
                _materialOrdersHintText = $"Received materials for {order.Number}.";
                RefreshHints();
                return null;
            }
            catch (Exception ex) { return DescribeError(ex); }
        }
        using var dialog = new EditorDialog("Receive materials", $"Receive materials — {order.Number}",
            $"{order.SupplierName}. Enter accepted quantities.", "Record receipt", body, FieldRowHeight + 240, SaveAsync);
        dialog.ShowDialog(this);
    }

    private static string FormatMaterialQuantity(decimal quantity, string? unit) =>
        string.IsNullOrWhiteSpace(unit) ? $"{quantity:N3}" : $"{quantity:N3} {unit}";

    private static string FormatMaterialOrderTotals(IEnumerable<MaterialPurchaseOrderLineDto> lines,
        Func<MaterialPurchaseOrderLineDto, decimal> quantity)
    {
        var totals = lines.GroupBy(line => line.UnitOfMeasure, StringComparer.OrdinalIgnoreCase)
            .Select(group => FormatMaterialQuantity(group.Sum(quantity), group.Key));
        return string.Join(", ", totals);
    }

    private static string CompactRequestReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return "—";
        var parts = reference.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3 && parts[1].Length == 14 && parts[2].Length >= 4 && parts[1].All(char.IsDigit))
            return $"{parts[0]}-{parts[1][..8]}-{parts[1][8..]}-{parts[2][..4]}";
        return reference;
    }

    private sealed record MaterialRow(string Sku, string Name, string OnHand, string Reserved, string Available, string ReorderAt, string Suppliers, string Status, MaterialDto Source);
    private sealed record MaterialOrderRow(string Number, string Supplier, string Status, DateTime Created, DateTime? Expected, string Ordered, string Received, MaterialPurchaseOrderDto Source);
    private sealed record MaterialRequestRow(string Number, string ProductionOrder, string Status, DateTime Created, string Lines, MaterialRequestDto Source);
    private sealed record MaterialOrderLineEditRow(string Sku, string Material, string Quantity, decimal UnitCost);
    private sealed class MaterialReceiveRow(Guid lineId, string sku, string material, string unit, decimal remaining, decimal receiveNow)
    {
        public Guid LineId { get; } = lineId;
        public string Sku { get; } = sku;
        public string Material { get; } = material;
        public string Unit { get; } = unit;
        public decimal RemainingQuantity { get; } = remaining;
        public string RemainingDisplay => FormatMaterialQuantity(RemainingQuantity, Unit);
        public decimal ReceiveNow { get; set; } = receiveNow;
    }
    private sealed class MaterialOfferEditRow(Guid supplierId, string supplier, decimal unitCost)
    {
        public Guid SupplierId { get; } = supplierId;
        public string Supplier { get; } = supplier;
        public decimal UnitCost { get; set; } = unitCost;
    }
}
