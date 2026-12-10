using ThreadFlow.WinForms.ApiClient;

namespace ThreadFlow.WinForms;

public sealed partial class BranchManagerForm
{
    private void BuildInventoryReportsPage()
    {
        PreparePage(_inventoryPage);

        _inventoryFrom.Value = DateTime.Today.AddDays(-29);
        _inventoryTo.Value = DateTime.Today;
        _loadInventory.Size = new Size(160, ButtonHeight);
        _loadInventory.Click += async (_, _) => await RefreshInventoryReportAsync();

        _inventoryScroll.Dock = DockStyle.Fill;
        _inventoryScroll.AutoScroll = true;
        _inventoryScroll.AutoScrollMargin = new Size(0, 16);
        _inventoryScroll.BackColor = Palette.BackgroundSecondary.Color;
        var filters = new Panel
        {
            Location = Point.Empty,
            Size = new Size(650, 78),
            BackColor = Palette.BackgroundSecondary.Color,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        filters.Controls.AddRange(MakeField("From date", _inventoryFrom, new Point(0, 0), 200));
        filters.Controls.AddRange(MakeField("To date", _inventoryTo, new Point(210, 0), 200));
        _loadInventory.Location = new Point(420, 22);
        filters.Controls.Add(_loadInventory);
        _inventoryScroll.Controls.Add(filters);

        var stats = new TableLayoutPanel
        {
            Location = new Point(0, 88),
            Size = new Size(800, 112),
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Palette.BackgroundSecondary.Color,
            Padding = new Padding(0, 8, 0, 12),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var tiles = new[] { _inventoryRecords, _inventoryLowStock, _inventoryOutOfStock, _inventoryMovementCount };
        for (var index = 0; index < tiles.Length; index++)
        {
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            tiles[index].Dock = DockStyle.Fill;
            tiles[index].Margin = new Padding(0, 0, index == tiles.Length - 1 ? 0 : 12, 0);
            stats.Controls.Add(tiles[index], index, 0);
        }
        _inventoryScroll.Controls.Add(stats);

        StyleSectionHeading(_inventoryItemsHeading);
        _inventoryItemsHeading.Text = "INVENTORY LEVELS";
        _inventoryItemsHeading.Location = new Point(2, 206);
        _inventoryItemsHeading.Size = new Size(800, 28);
        _inventoryItemsHeading.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _inventoryScroll.Controls.Add(_inventoryItemsHeading);

        StyleGrid(_inventoryItems);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.Type), "Type", DataGridViewAutoSizeColumnMode.Fill, 85, 75);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.Sku), "SKU", DataGridViewAutoSizeColumnMode.Fill, 100, 85);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.Item), "Item", DataGridViewAutoSizeColumnMode.Fill, 190, 135, wrap: true);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.Variant), "Variant", DataGridViewAutoSizeColumnMode.Fill, 110, 85, wrap: true);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.OnHand), "On hand", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "0.##", alignRight: true);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.Reserved), "Reserved", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "0.##", alignRight: true);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.ReorderLevel), "Reorder", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "0.##", alignRight: true);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.Unit), "Unit", DataGridViewAutoSizeColumnMode.Fill, 80, 70);
        AddGridColumn(_inventoryItems, nameof(InventoryReportItemRow.Status), "Status", DataGridViewAutoSizeColumnMode.Fill, 110, 95);
        _inventoryItems.DataBindingComplete += (_, _) =>
        {
            _inventoryItems.ClearSelection();
            _inventoryItems.CurrentCell = null;
        };

        var itemCard = MakeGridCard(_inventoryItems);
        itemCard.Location = new Point(0, 238);
        itemCard.Size = new Size(800, 230);
        itemCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _inventoryScroll.Controls.Add(itemCard);

        StyleSectionHeading(_inventoryMovementsHeading);
        _inventoryMovementsHeading.Text = "STOCK MOVEMENTS";
        _inventoryMovementsHeading.Location = new Point(2, 482);
        _inventoryMovementsHeading.Size = new Size(800, 28);
        _inventoryMovementsHeading.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _inventoryScroll.Controls.Add(_inventoryMovementsHeading);

        StyleGrid(_inventoryMovements);
        AddGridColumn(_inventoryMovements, nameof(InventoryReportMovementRow.Date), "Date", DataGridViewAutoSizeColumnMode.Fill, 130, 110, format: "d MMM yyyy HH:mm");
        AddGridColumn(_inventoryMovements, nameof(InventoryReportMovementRow.Movement), "Movement", DataGridViewAutoSizeColumnMode.Fill, 150, 120, wrap: true);
        AddGridColumn(_inventoryMovements, nameof(InventoryReportMovementRow.Item), "Item", DataGridViewAutoSizeColumnMode.Fill, 160, 120, wrap: true);
        AddGridColumn(_inventoryMovements, nameof(InventoryReportMovementRow.Change), "Change", DataGridViewAutoSizeColumnMode.Fill, 90, 80, format: "+0.##;-0.##;0", alignRight: true);
        AddGridColumn(_inventoryMovements, nameof(InventoryReportMovementRow.Unit), "Unit", DataGridViewAutoSizeColumnMode.Fill, 80, 70);
        AddGridColumn(_inventoryMovements, nameof(InventoryReportMovementRow.Reference), "Reference", DataGridViewAutoSizeColumnMode.Fill, 120, 100, wrap: true);
        AddGridColumn(_inventoryMovements, nameof(InventoryReportMovementRow.Notes), "Notes", DataGridViewAutoSizeColumnMode.Fill, 200, 150, wrap: true);
        _inventoryMovements.DataBindingComplete += (_, _) =>
        {
            _inventoryMovements.ClearSelection();
            _inventoryMovements.CurrentCell = null;
        };

        var movementCard = MakeGridCard(_inventoryMovements);
        movementCard.Location = new Point(0, 514);
        movementCard.Size = new Size(800, 240);
        movementCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        movementCard.Dock = DockStyle.None;
        _inventoryScroll.Controls.Add(movementCard);

        itemCard.Dock = DockStyle.None;
        _inventoryScroll.Resize += (_, _) =>
        {
            var width = Math.Max(0, _inventoryScroll.ClientSize.Width - 18);
            _inventoryScroll.AutoScrollMinSize = new Size(width, 790);
            filters.Width = width;
            stats.Width = width;
            _inventoryItemsHeading.Width = width;
            _inventoryMovementsHeading.Width = width;
            itemCard.Width = width;
            movementCard.Width = width;
        };
        _inventoryScroll.AutoScrollMinSize = new Size(800, 790);

        _inventoryHint.Text = "Choose a date range and load the report.";
        _inventoryPage.Controls.Add(_inventoryScroll);
        _inventoryPage.Controls.Add(MakeFooter(_inventoryHint));
    }

    private async Task RefreshInventoryReportAsync()
    {
        _loadInventory.Enabled = false;
        _inventoryHint.Text = "Loading inventory report…";
        try
        {
            var from = new DateTimeOffset(_inventoryFrom.Value.Date);
            var to = new DateTimeOffset(_inventoryTo.Value.Date.AddDays(1));
            _inventoryReport = await _inventoryReportsApi.GetReportAsync(from, to);
            BindInventoryReportRows();
            _inventoryHint.Text =
                $"{_inventoryReport.Items.Count:N0} stock record(s) · {_branchName} · " +
                $"{_inventoryReport.Movements.Count:N0} movement(s) from {_inventoryFrom.Value:d MMM yyyy} " +
                $"to {_inventoryTo.Value:d MMM yyyy}.";
        }
        catch (HttpRequestException exception)
        {
            _inventoryReport = null;
            BindInventoryReportRows();
            _inventoryHint.Text = "Could not load inventory report.";
            MessageBox.Show(exception.Message, "Inventory report request failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loadInventory.Enabled = true;
        }
    }

    private void BindInventoryReportRows()
    {
        var query = _search.SearchText.Trim();
        _inventoryItemRows.Clear();
        if (_inventoryReport is not null)
        {
            _inventoryItemRows.AddRange(_inventoryReport.Items.Select(item => new InventoryReportItemRow(
                item.ItemType,
                item.Sku,
                item.ItemName,
                item.Variant,
                item.QuantityOnHand,
                item.QuantityReserved,
                item.ReorderLevel,
                item.UnitOfMeasure,
                InventoryReportStatus(item.QuantityOnHand, item.ReorderLevel))));
        }

        _inventoryMovementRows.Clear();
        if (_inventoryReport is not null)
        {
            _inventoryMovementRows.AddRange(_inventoryReport.Movements.Select(movement => new InventoryReportMovementRow(
                movement.OccurredAtUtc.ToLocalTime(),
                $"{movement.ItemType} · {movement.Type}",
                movement.ItemName,
                movement.QuantityChange,
                movement.UnitOfMeasure,
                movement.Reference,
                movement.Notes)));
        }

        var items = string.IsNullOrEmpty(query)
            ? _inventoryItemRows.ToList()
            : _inventoryItemRows.Where(row => MatchesSearch(query,
                row.Type, row.Sku, row.Item, row.Variant, row.OnHand, row.Reserved,
                row.ReorderLevel, row.Unit, row.Status)).ToList();
        var movements = string.IsNullOrEmpty(query)
            ? _inventoryMovementRows.ToList()
            : _inventoryMovementRows.Where(row => MatchesSearch(query,
                row.Date, row.Movement, row.Item, row.Change, row.Unit, row.Reference, row.Notes)).ToList();

        _inventoryItems.DataSource = items;
        _inventoryMovements.DataSource = movements;
        SizeColumnsToContent(_inventoryItems);
        SizeColumnsToContent(_inventoryMovements);
        _inventoryRecords.Value = (_inventoryReport?.Items.Count ?? 0).ToString("N0");
        _inventoryLowStock.Value = (_inventoryReport?.Items.Count(item =>
            item.QuantityOnHand > 0 && item.ReorderLevel > 0 && item.QuantityOnHand <= item.ReorderLevel) ?? 0).ToString("N0");
        _inventoryOutOfStock.Value = (_inventoryReport?.Items.Count(item => item.QuantityOnHand <= 0) ?? 0).ToString("N0");
        _inventoryMovementCount.Value = (_inventoryReport?.Movements.Count ?? 0).ToString("N0");
    }

    private static string InventoryReportStatus(decimal onHand, decimal reorderLevel) =>
        onHand <= 0 ? "Out of stock"
        : reorderLevel > 0 && onHand <= reorderLevel ? "Low stock"
        : "In stock";
}
