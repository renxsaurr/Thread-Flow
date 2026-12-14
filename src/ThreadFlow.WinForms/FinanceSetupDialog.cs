using System.ComponentModel;
using System.Globalization;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// One-time finance setup for the Tenant Admin, opened from Company Settings: fiscal year and
/// periods, the chart of accounts, which account each existing module posts to, tax categories
/// with effective-dated rates, and opening balances. Branch tenants share one chart of accounts;
/// only opening balances are entered per branch.
/// </summary>
internal sealed class FinanceSetupDialog : Form
{
    private const int PreferredWidth = 1000;
    private const int PreferredHeight = 700;
    private static readonly Font ActiveTabFont = new("Segoe UI Semibold", 9.5F, FontStyle.Underline);

    private readonly FinanceApiClient _api = new();
    private readonly Label _error = new();
    private readonly Panel _host = new();
    private readonly List<(DialogButton Tab, Panel Page)> _tabs = [];

    // Fiscal year.
    private readonly ComboBox _fiscalMonth = new SelectBox();
    private readonly DateField _booksStart = new();
    private readonly DateField _lockedThrough = new() { AllowClear = true, EmptyText = "Not locked" };
    private readonly Label _settingsNote = PayrollUi.Muted(string.Empty);

    // Accounts, posting rules, taxes.
    private readonly DataGridView _accounts = PayrollUi.Grid();
    private readonly DataGridView _mappings = PayrollUi.Grid();
    private readonly DataGridView _taxes = PayrollUi.Grid();

    // Opening balances.
    private readonly DataGridView _openings = PayrollUi.Grid();
    private readonly ComboBox _openingBranch = new SelectBox();
    private readonly Label _openingTotals = PayrollUi.Muted(string.Empty);
    private readonly Label _openingNote = PayrollUi.Muted(string.Empty);
    private readonly DialogButton _saveOpenings = new("Save opening balances", primary: true);
    private readonly Dictionary<(Guid AccountId, Guid? BranchId), (decimal Debit, decimal Credit)> _openingValues = [];
    private Guid? _shownOpeningBranch;

    private FinanceSetupDto? _setup;

    private sealed record BranchChoice(Guid? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed class OpeningRow
    {
        public Guid AccountId { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;
        public decimal Debit { get; set; }
        public decimal Credit { get; set; }
    }

    internal FinanceSetupDialog()
    {
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        var pad = DialogChrome.Pad;
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var width = Math.Min(PreferredWidth, Math.Max(520, (int)((area.Width - 48) / scale)));
        var height = Math.Min(PreferredHeight, Math.Max(480, (int)((area.Height - 48) / scale)));
        ClientSize = new Size(width, height);

        var header = DialogChrome.CreateHeader(this, "Finance setup",
            "Set these once. Finance users then work from posted entries; amounts and rates are never preset.", width);

        // Tab strip: wraps onto a second row on a narrow screen.
        var strip = new FlowLayoutPanel
        {
            Location = new Point(pad, DialogChrome.HeaderHeight + 10),
            Size = new Size(width - pad * 2, 44),
            WrapContents = true,
            BackColor = DialogChrome.SurfaceColor
        };
        var names = new[] { "Fiscal year", "Accounts", "Posting rules", "Taxes", "Opening balances" };
        var stripHeight = 44;
        var x = 0;
        foreach (var name in names)
        {
            var tab = new DialogButton(name, primary: false);
            var tabWidth = DialogChrome.MeasureButtonWidth(name, 28);
            tab.Size = new Size(tabWidth, 36);
            tab.Margin = new Padding(0, 0, 8, 8);
            if (x + tabWidth > strip.Width && x > 0)
            {
                stripHeight = 88;
                x = 0;
            }

            x += tabWidth + 8;
            strip.Controls.Add(tab);
            var page = new Panel { Dock = DockStyle.Fill, BackColor = DialogChrome.SurfaceColor, Visible = false };
            _tabs.Add((tab, page));
            _host.Controls.Add(page);
            var index = _tabs.Count - 1;
            tab.Click += (_, _) => SelectTab(index);
        }

        strip.Height = stripHeight;

        var footerTop = height - pad - DialogChrome.ButtonHeight;
        var dividerTop = footerTop - 30;
        _host.Location = new Point(pad, strip.Bottom + 4);
        _host.Size = new Size(width - pad * 2, Math.Max(120, dividerTop - 8 - strip.Bottom - 4));
        _host.BackColor = DialogChrome.SurfaceColor;

        _error.Font = DialogChrome.SubtitleFont;
        _error.ForeColor = Color.FromArgb(185, 28, 28);
        _error.AutoEllipsis = true;
        _error.Location = new Point(pad, dividerTop + 4);
        _error.Size = new Size(width - pad * 2 - 130, 22);
        var errorTip = new ToolTip();
        _error.TextChanged += (_, _) => errorTip.SetToolTip(_error, _error.Text);
        Disposed += (_, _) => errorTip.Dispose();

        var close = new DialogButton("Close", primary: false)
        {
            DialogResult = DialogResult.Cancel,
            Size = new Size(110, DialogChrome.ButtonHeight),
            Location = new Point(width - pad - 110, footerTop)
        };

        BuildFiscalYearTab(_tabs[0].Page);
        BuildAccountsTab(_tabs[1].Page);
        BuildMappingsTab(_tabs[2].Page);
        BuildTaxesTab(_tabs[3].Page);
        BuildOpeningsTab(_tabs[4].Page);

        Controls.AddRange([header, strip, _host, _error, close, DialogChrome.CreateDivider(width, dividerTop)]);
        CancelButton = close;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(false);
        PerformLayout();

        SelectTab(0);
        Load += async (_, _) => await ReloadAsync();
    }

    private void SelectTab(int index)
    {
        CommitOpeningEdits();
        for (var i = 0; i < _tabs.Count; i++)
        {
            _tabs[i].Page.Visible = i == index;
            _tabs[i].Tab.Font = i == index ? ActiveTabFont : DialogChrome.ButtonFont;
        }

        _error.Text = string.Empty;
    }

    private static FlowLayoutPanel ActionRow(params DialogButton[] buttons)
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = DialogChrome.ButtonHeight + 16,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = DialogChrome.SurfaceColor,
            Padding = new Padding(0, 12, 0, 0)
        };
        foreach (var button in buttons)
        {
            button.Size = new Size(Math.Max(110, DialogChrome.MeasureButtonWidth(button.Text)), DialogChrome.ButtonHeight);
            button.Margin = new Padding(12, 0, 0, 0);
            row.Controls.Add(button);
        }

        return row;
    }

    private static Label TopNote(string text)
    {
        var note = PayrollUi.Muted(text);
        note.Dock = DockStyle.Top;
        note.Height = 44;
        note.Padding = new Padding(0, 4, 0, 8);
        return note;
    }

    private async Task RunAsync(Func<Task> action, string? done = null)
    {
        _error.Text = string.Empty;
        UseWaitCursor = true;
        try
        {
            await action();
            await ReloadAsync();
            if (done is not null)
            {
                _error.ForeColor = DialogChrome.MutedColor;
                _error.Text = done;
            }
        }
        catch (Exception exception)
        {
            _error.ForeColor = Color.FromArgb(185, 28, 28);
            _error.Text = exception.Message;
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private async Task ReloadAsync()
    {
        try
        {
            _setup = await _api.GetSetupAsync();
        }
        catch (Exception exception)
        {
            _error.ForeColor = Color.FromArgb(185, 28, 28);
            _error.Text = "The finance setup could not be loaded: " + exception.Message;
            return;
        }

        var setup = _setup;
        var settings = setup.Settings;
        _fiscalMonth.SelectedIndex = Math.Clamp(settings.FiscalYearStartMonth, 1, 12) - 1;
        _booksStart.Value = settings.BooksStartDate ?? new DateTime(DateTime.Today.Year, 1, 1);
        _lockedThrough.Value = settings.LockedThroughDate;
        _settingsNote.Text = settings.IsConfigured
            ? $"Last saved by {settings.UpdatedBy} on {settings.UpdatedAtUtc?.ToLocalTime():MMM d, yyyy h:mm tt}." +
              (setup.JournalHasPostings ? " Entries have been posted, so the books start date can no longer change." : string.Empty)
            : "Not set up yet. Save the fiscal year first, then add accounts, posting rules, taxes and opening balances.";

        _accounts.DataSource = new BindingList<FinanceAccountDto>(setup.Accounts);
        _mappings.DataSource = new BindingList<FinanceMappingDto>(setup.Mappings);
        _taxes.DataSource = setup.TaxCategories.Select(category => new
        {
            category.Id,
            category.Code,
            category.Name,
            AppliesTo = category.Direction == "Output" ? "Sales (output)" : "Purchases (input)",
            Amounts = category.PriceBasis == "Included" ? "Tax included" : "Tax added",
            Rates = category.Rates.Count == 0
                ? "No rate yet"
                : string.Join("; ", category.Rates.Select(rate => $"{rate.RatePercent:0.####}% from {rate.EffectiveFrom:MMM d, yyyy}")),
            Active = category.IsActive ? "Yes" : "No"
        }).ToList();

        _openingValues.Clear();
        foreach (var balance in setup.OpeningBalances)
            _openingValues[(balance.AccountId, balance.BranchId)] = (balance.Debit, balance.Credit);

        var previous = (_openingBranch.SelectedItem as BranchChoice)?.Id;
        _openingBranch.Items.Clear();
        _openingBranch.Items.Add(new BranchChoice(null, setup.BranchEnabled ? "Company-level (not a branch)" : "Company"));
        foreach (var branch in setup.Branches)
            _openingBranch.Items.Add(new BranchChoice(branch.Id, branch.Name));
        _openingBranch.Enabled = setup.BranchEnabled;
        _shownOpeningBranch = null;
        var index = _openingBranch.Items.Cast<BranchChoice>().ToList().FindIndex(item => item.Id == previous);
        _openingBranch.SelectedIndex = Math.Max(0, index);
        ShowOpenings();

        var locked = setup.JournalHasPostings;
        _openings.ReadOnly = locked;
        _saveOpenings.Enabled = !locked;
        _openingNote.Text = locked
            ? "Opening balances are locked because entries have been posted. Correct them with an adjustment entry in the Finance workspace."
            : setup.BranchEnabled
                ? "Enter balances as of the books start date. Choose each branch in turn; amounts that belong to no branch go under Company-level. Debits and credits must balance across the company."
                : "Enter balances as of the books start date. Debits and credits must balance.";
    }

    // ---- Fiscal year ----

    private void BuildFiscalYearTab(Panel page)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = DialogChrome.SurfaceColor };
        for (var month = 1; month <= 12; month++)
            _fiscalMonth.Items.Add(CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(month));

        var width = Math.Min(360, _host.Width - 24);
        var y = 0;
        void Field(string caption, Control input, string help)
        {
            var label = PayrollUi.Caption(caption);
            label.Location = new Point(0, y);
            label.Size = new Size(width, 20);
            var field = new CardField(input) { Location = new Point(0, y + 22), Size = new Size(width, 38) };
            var helpLabel = PayrollUi.Muted(help);
            var helpWidth = Math.Max(200, _host.Width - 24);
            helpLabel.Location = new Point(0, y + 64);
            helpLabel.Size = new Size(helpWidth, DialogChrome.MeasureWrappedHeight(help, helpLabel.Font, helpWidth) + 4);
            scroll.Controls.AddRange([label, field, helpLabel]);
            y = helpLabel.Bottom + 16;
        }

        Field("Fiscal year starts in", _fiscalMonth,
            "Accounting periods are calendar months. Budgets and the \"fiscal year\" period filters follow this start month.");
        Field("Books start on", _booksStart,
            "Opening balances are stated as of this date. Source transactions before it are not brought in.");
        Field("Books locked through (optional)", _lockedThrough,
            "Entries cannot be posted or reversed on or before this date. Clear it, or choose an earlier date, to reopen a period.");
        _settingsNote.Location = new Point(0, y);
        _settingsNote.Size = new Size(Math.Max(200, _host.Width - 24), 44);
        scroll.Controls.Add(_settingsNote);
        scroll.AutoScrollMinSize = new Size(0, y + 48);

        var save = new DialogButton("Save fiscal year", primary: true);
        save.Click += async (_, _) =>
        {
            if (_booksStart.Value is not DateTime start)
            {
                _error.Text = "Choose the date the books start.";
                return;
            }

            await RunAsync(() => _api.SaveSettingsAsync(_fiscalMonth.SelectedIndex + 1, start, _lockedThrough.Value), "Fiscal year saved.");
        };

        page.Controls.Add(scroll);
        page.Controls.Add(ActionRow(save));
    }

    // ---- Accounts ----

    private void BuildAccountsTab(Panel page)
    {
        PayrollUi.AddColumn(_accounts, nameof(FinanceAccountDto.Code), "Code", 50, 60);
        PayrollUi.AddColumn(_accounts, nameof(FinanceAccountDto.Name), "Account", 200, 160, wrap: true);
        PayrollUi.AddColumn(_accounts, nameof(FinanceAccountDto.Type), "Type", 70, 80);
        PayrollUi.AddColumn(_accounts, nameof(FinanceAccountDto.IsCash), "Cash", 40, 50);
        PayrollUi.AddColumn(_accounts, nameof(FinanceAccountDto.CashFlowSection), "Cash flow section", 90, 120);
        PayrollUi.AddColumn(_accounts, nameof(FinanceAccountDto.TaxCategoryName), "Tax category", 100, 100, wrap: true);
        PayrollUi.AddColumn(_accounts, nameof(FinanceAccountDto.IsActive), "Active", 40, 60);
        _accounts.CellFormatting += (_, e) =>
        {
            if (e.Value is bool flag)
            {
                e.Value = flag ? "Yes" : "No";
                e.FormattingApplied = true;
            }
        };
        _accounts.Dock = DockStyle.Fill;

        var preset = new DialogButton("Add preset accounts", primary: false);
        preset.Click += async (_, _) => await RunAsync(() => _api.ApplyPresetAsync(),
            "Preset accounts added and unmapped posting rules mapped. Existing accounts were not changed.");
        var add = new DialogButton("Add account", primary: false);
        add.Click += async (_, _) => await EditAccountAsync(null);
        var edit = new DialogButton("Edit account", primary: true);
        edit.Click += async (_, _) => await EditAccountAsync(_accounts.CurrentRow?.DataBoundItem as FinanceAccountDto);
        _accounts.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await EditAccountAsync(_accounts.Rows[e.RowIndex].DataBoundItem as FinanceAccountDto);
        };

        page.Controls.Add(_accounts);
        page.Controls.Add(TopNote("One chart of accounts for the whole company. Start from the preset list, then rename or add accounts. " +
                                  "Link revenue and purchase accounts to a tax category for the tax summary."));
        page.Controls.Add(ActionRow(edit, add, preset));
    }

    private async Task EditAccountAsync(FinanceAccountDto? account)
    {
        if (_setup is null)
            return;
        using var dialog = new FinanceAccountDialog(account, _setup.TaxCategories);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } command)
            await RunAsync(() => _api.SaveAccountAsync(command), "Account saved.");
    }

    // ---- Posting rules ----

    private void BuildMappingsTab(Panel page)
    {
        PayrollUi.AddColumn(_mappings, nameof(FinanceMappingDto.Label), "Posting rule", 150, 150, wrap: true);
        PayrollUi.AddColumn(_mappings, nameof(FinanceMappingDto.Description), "When it is used", 220, 180, wrap: true);
        PayrollUi.AddColumn(_mappings, nameof(FinanceMappingDto.ExpectedType), "Needs", 70, 80);
        PayrollUi.AddColumn(_mappings, nameof(FinanceMappingDto.AccountName), "Account", 160, 140, wrap: true);
        _mappings.Dock = DockStyle.Fill;

        var change = new DialogButton("Change account", primary: true);
        change.Click += async (_, _) => await ChangeMappingAsync();
        _mappings.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await ChangeMappingAsync();
        };

        page.Controls.Add(_mappings);
        page.Controls.Add(TopNote("Which account each existing module posts to. Sales, refunds, received purchase orders and finalized payroll use these; " +
                                  "an unmapped rule is reported as an exception instead of posting."));
        page.Controls.Add(ActionRow(change));
    }

    private async Task ChangeMappingAsync()
    {
        if (_setup is null || _mappings.CurrentRow?.DataBoundItem is not FinanceMappingDto mapping)
            return;
        var needsCash = mapping.Key.EndsWith("Receipts", StringComparison.Ordinal) || mapping.Key.EndsWith("PaidFrom", StringComparison.Ordinal);
        var choices = _setup.Accounts.Where(account => account.IsActive && account.Type == mapping.ExpectedType && (!needsCash || account.IsCash)).ToList();
        using var dialog = new FinancePickAccountDialog(mapping, choices, needsCash);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Selected is { } account)
            await RunAsync(() => _api.SaveMappingsAsync([new FinanceMappingChangeDto(mapping.Key, account.Id)]), "Posting rule saved.");
    }

    // ---- Taxes ----

    private void BuildTaxesTab(Panel page)
    {
        PayrollUi.AddColumn(_taxes, "Code", "Code", 50, 60);
        PayrollUi.AddColumn(_taxes, "Name", "Tax category", 140, 130, wrap: true);
        PayrollUi.AddColumn(_taxes, "AppliesTo", "Applies to", 90, 110);
        PayrollUi.AddColumn(_taxes, "Amounts", "Amounts are", 90, 100);
        PayrollUi.AddColumn(_taxes, "Rates", "Rates (effective-dated)", 220, 180, wrap: true);
        PayrollUi.AddColumn(_taxes, "Active", "Active", 40, 60);
        _taxes.Dock = DockStyle.Fill;

        var add = new DialogButton("Add category", primary: false);
        add.Click += async (_, _) => await EditTaxCategoryAsync(null);
        var edit = new DialogButton("Edit category", primary: false);
        edit.Click += async (_, _) => await EditTaxCategoryAsync(SelectedTaxCategory());
        var rate = new DialogButton("Add rate", primary: true);
        rate.Click += async (_, _) =>
        {
            if (SelectedTaxCategory() is not { } category)
            {
                _error.Text = "Choose a tax category first.";
                return;
            }

            using var dialog = new FinanceTaxRateDialog(category);
            if (dialog.ShowDialog(this) == DialogResult.OK)
                await RunAsync(() => _api.AddTaxRateAsync(category.Id, dialog.Rate, dialog.EffectiveFrom, dialog.Note), "Rate added. Earlier rates still apply to earlier dates.");
        };

        page.Controls.Add(_taxes);
        page.Controls.Add(TopNote("Tenant-level tax categories. A new rate applies from its date; earlier periods keep the rate in effect then. " +
                                  "Finance prepares summaries only and does not file taxes."));
        page.Controls.Add(ActionRow(rate, edit, add));
    }

    private TaxCategoryDto? SelectedTaxCategory()
    {
        if (_setup is null || _taxes.CurrentRow?.DataBoundItem is null)
            return null;
        var id = (Guid)_taxes.CurrentRow.DataBoundItem.GetType().GetProperty("Id")!.GetValue(_taxes.CurrentRow.DataBoundItem)!;
        return _setup.TaxCategories.FirstOrDefault(category => category.Id == id);
    }

    private async Task EditTaxCategoryAsync(TaxCategoryDto? category)
    {
        using var dialog = new FinanceTaxCategoryDialog(category);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } command)
            await RunAsync(() => _api.SaveTaxCategoryAsync(command), "Tax category saved.");
    }

    // ---- Opening balances ----

    private void BuildOpeningsTab(Panel page)
    {
        _openings.ReadOnly = false;
        _openings.EditMode = DataGridViewEditMode.EditOnEnter;
        PayrollUi.AddColumn(_openings, nameof(OpeningRow.Code), "Code", 50, 60);
        PayrollUi.AddColumn(_openings, nameof(OpeningRow.Name), "Account", 200, 160, wrap: true);
        PayrollUi.AddColumn(_openings, nameof(OpeningRow.Type), "Type", 70, 80);
        PayrollUi.AddColumn(_openings, nameof(OpeningRow.Debit), "Debit", 100, 110, "N2", alignRight: true);
        PayrollUi.AddColumn(_openings, nameof(OpeningRow.Credit), "Credit", 100, 110, "N2", alignRight: true);
        foreach (DataGridViewColumn column in _openings.Columns)
            column.ReadOnly = column.Name is not (nameof(OpeningRow.Debit) or nameof(OpeningRow.Credit));
        _openings.Columns[nameof(OpeningRow.Debit)]!.HeaderText = TenantCurrencyFormatter.FieldLabel("Debit");
        _openings.Columns[nameof(OpeningRow.Credit)]!.HeaderText = TenantCurrencyFormatter.FieldLabel("Credit");
        _openings.CellValidating += (_, e) =>
        {
            var name = _openings.Columns[e.ColumnIndex].Name;
            if (name is not (nameof(OpeningRow.Debit) or nameof(OpeningRow.Credit)))
                return;
            var text = Convert.ToString(e.FormattedValue)?.Trim() ?? string.Empty;
            if (text.Length == 0)
                return;
            if (!decimal.TryParse(text, NumberStyles.Number, TenantCurrencyFormatter.Culture, out var value) || value < 0)
            {
                _error.Text = "Enter an opening balance as a number of zero or more.";
                e.Cancel = true;
            }
        };
        _openings.CellParsing += (_, e) =>
        {
            var text = Convert.ToString(e.Value)?.Trim() ?? string.Empty;
            e.Value = text.Length == 0 ? 0m : decimal.Parse(text, NumberStyles.Number, TenantCurrencyFormatter.Culture);
            e.ParsingApplied = true;
        };
        _openings.CellEndEdit += (_, _) =>
        {
            CommitOpeningEdits();
            UpdateOpeningTotals();
        };
        _openings.DataError += (_, e) =>
        {
            _error.Text = "Enter an opening balance as a number of zero or more.";
            e.ThrowException = false;
        };
        _openings.Dock = DockStyle.Fill;

        var branchRow = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = DialogChrome.SurfaceColor };
        var caption = PayrollUi.Caption("Balances for");
        caption.Location = new Point(0, 0);
        caption.Size = new Size(300, 20);
        branchRow.Controls.Add(caption);
        branchRow.Controls.Add(new CardField(_openingBranch) { Location = new Point(0, 22), Size = new Size(300, 38) });
        _openingBranch.SelectedIndexChanged += (_, _) => ShowOpenings();

        _openingNote.Dock = DockStyle.Top;
        _openingNote.Height = 40;
        _openingTotals.Dock = DockStyle.Bottom;
        _openingTotals.Height = 26;
        _openingTotals.ForeColor = DialogChrome.TitleColor;

        _saveOpenings.Click += async (_, _) =>
        {
            CommitOpeningEdits();
            var changes = _openingValues
                .Where(item => item.Value.Debit != 0 || item.Value.Credit != 0)
                .Select(item => new OpeningBalanceChangeDto(item.Key.AccountId, item.Key.BranchId, item.Value.Debit, item.Value.Credit))
                .ToList();
            if (changes.Any(item => item.Debit > 0 && item.Credit > 0))
            {
                _error.Text = "Enter each account's opening balance as a debit or a credit, not both.";
                return;
            }

            await RunAsync(() => _api.SaveOpeningBalancesAsync(changes), "Opening balances saved.");
        };

        page.Controls.Add(_openings);
        page.Controls.Add(branchRow);
        page.Controls.Add(_openingNote);
        page.Controls.Add(_openingTotals);
        page.Controls.Add(ActionRow(_saveOpenings));
    }

    private void ShowOpenings()
    {
        CommitOpeningEdits();
        if (_setup is null)
            return;
        var branch = (_openingBranch.SelectedItem as BranchChoice)?.Id;
        _shownOpeningBranch = branch;
        _openings.DataSource = new BindingList<OpeningRow>(_setup.Accounts
            .Where(account => account.IsActive || _openingValues.ContainsKey((account.Id, branch)))
            .Select(account =>
            {
                var value = _openingValues.GetValueOrDefault((account.Id, branch));
                return new OpeningRow
                {
                    AccountId = account.Id,
                    Code = account.Code,
                    Name = account.Name,
                    Type = account.Type,
                    Debit = value.Debit,
                    Credit = value.Credit
                };
            }).ToList());
        UpdateOpeningTotals();
    }

    private void CommitOpeningEdits()
    {
        if (_openings.DataSource is not BindingList<OpeningRow> rows)
            return;
        if (_openings.IsCurrentCellInEditMode)
            _openings.EndEdit();
        foreach (var row in rows)
        {
            var key = (row.AccountId, _shownOpeningBranch);
            if (row.Debit == 0 && row.Credit == 0)
                _openingValues.Remove(key);
            else
                _openingValues[key] = (decimal.Round(row.Debit, 2), decimal.Round(row.Credit, 2));
        }
    }

    private void UpdateOpeningTotals()
    {
        var debits = _openingValues.Values.Sum(value => value.Debit);
        var credits = _openingValues.Values.Sum(value => value.Credit);
        var difference = debits - credits;
        _openingTotals.Text = $"Company totals: debits {TenantCurrencyFormatter.Format(debits)} · credits {TenantCurrencyFormatter.Format(credits)}" +
                              (difference == 0 ? " · balanced" : $" · out of balance by {TenantCurrencyFormatter.Format(Math.Abs(difference))}");
        _openingTotals.ForeColor = difference == 0 ? DialogChrome.TitleColor : Color.FromArgb(185, 28, 28);
    }
}

/// <summary>Adds or edits one account in the company's chart.</summary>
internal sealed class FinanceAccountDialog : FinanceCardDialog
{
    private readonly TextBox _code = new();
    private readonly TextBox _name = new();
    private readonly ComboBox _type = new SelectBox();
    private readonly ComboBox _section = new SelectBox();
    private readonly ComboBox _tax = new SelectBox();
    private readonly CheckBox _cash = new() { Text = "Cash or bank account (used for the cash flow statement)", Font = new Font("Segoe UI", 9.5F) };
    private readonly CheckBox _active = new() { Text = "Active", Font = new Font("Segoe UI", 9.5F), Checked = true };

    internal SaveFinanceAccountDto? Result { get; private set; }

    private sealed record TaxChoice(Guid? Id, string Name)
    {
        public override string ToString() => Name;
    }

    internal FinanceAccountDialog(FinanceAccountDto? account, IReadOnlyList<TaxCategoryDto> categories)
        : base(account is null ? "Add account" : "Edit account",
            account is null ? "Accounts are shared by every branch." : $"{account.Code} {account.Name}", 600)
    {
        _type.Items.AddRange(["Asset", "Liability", "Equity", "Revenue", "Expense"]);
        _section.Items.AddRange(["Operating", "Investing", "Financing"]);
        _tax.Items.Add(new TaxChoice(null, "No tax category"));
        foreach (var category in categories)
            _tax.Items.Add(new TaxChoice(category.Id, category.Name));

        _code.Text = account?.Code ?? string.Empty;
        _name.Text = account?.Name ?? string.Empty;
        _type.SelectedItem = account?.Type ?? "Expense";
        _section.SelectedItem = account?.CashFlowSection ?? "Operating";
        _tax.SelectedIndex = Math.Max(0, _tax.Items.Cast<TaxChoice>().ToList().FindIndex(item => item.Id == account?.TaxCategoryId));
        _cash.Checked = account?.IsCash ?? false;
        _active.Checked = account?.IsActive ?? true;

        AddFieldPair("Code", _code, "Type", _type);
        AddField("Name", _name);
        AddFieldPair("Cash flow section", _section, "Tax category", _tax);
        AddNote("The cash flow section applies to balance sheet accounts; revenue and expense accounts are always operating.");
        AddBlock(_cash, 26);
        AddBlock(_active, 26);

        AddButton("Save account", primary: true, (_, _) =>
        {
            if (_code.Text.Trim().Length == 0 || _name.Text.Trim().Length == 0)
            {
                ErrorLabel.Text = "Enter the account code and name.";
                return;
            }

            Result = new SaveFinanceAccountDto(account?.Id, _code.Text.Trim(), _name.Text.Trim(),
                _type.SelectedItem?.ToString() ?? "Expense", _cash.Checked, _section.SelectedItem?.ToString() ?? "Operating",
                (_tax.SelectedItem as TaxChoice)?.Id, _active.Checked);
            DialogResult = DialogResult.OK;
            Close();
        });
        AddButton("Cancel", primary: false, result: DialogResult.Cancel);
        Finish();
    }
}

/// <summary>Chooses the account a posting rule uses, limited to accounts of the type it needs.</summary>
internal sealed class FinancePickAccountDialog : FinanceCardDialog
{
    private readonly ComboBox _account = new SelectBox();

    internal FinanceAccountDto? Selected => _account.SelectedItem as FinanceAccountDto;

    internal FinancePickAccountDialog(FinanceMappingDto mapping, IReadOnlyList<FinanceAccountDto> choices, bool needsCash)
        : base("Change posting account", mapping.Label, 560)
    {
        AddNote(mapping.Description);
        foreach (var choice in choices)
            _account.Items.Add(choice);
        var current = choices.ToList().FindIndex(choice => choice.Id == mapping.AccountId);
        if (_account.Items.Count > 0)
            _account.SelectedIndex = Math.Max(0, current);
        AddField($"{mapping.ExpectedType} account{(needsCash ? " marked as cash" : string.Empty)}", _account);
        if (choices.Count == 0)
            AddNote($"There is no active {mapping.ExpectedType.ToLowerInvariant()} account{(needsCash ? " marked as cash" : string.Empty)}. Add one on the Accounts tab first.",
                Color.FromArgb(185, 28, 28));

        AddButton("Use this account", primary: true, (_, _) =>
        {
            if (Selected is null)
            {
                ErrorLabel.Text = "Choose an account.";
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        });
        AddButton("Cancel", primary: false, result: DialogResult.Cancel);
        Finish();
    }
}

/// <summary>Adds or edits a tax category. Rates are added separately with their effective date.</summary>
internal sealed class FinanceTaxCategoryDialog : FinanceCardDialog
{
    private readonly TextBox _code = new();
    private readonly TextBox _name = new();
    private readonly ComboBox _direction = new SelectBox();
    private readonly ComboBox _basis = new SelectBox();
    private readonly CheckBox _active = new() { Text = "Active", Font = new Font("Segoe UI", 9.5F), Checked = true };

    internal SaveTaxCategoryDto? Result { get; private set; }

    internal FinanceTaxCategoryDialog(TaxCategoryDto? category)
        : base(category is null ? "Add tax category" : "Edit tax category", "Link accounts to it on the Accounts tab.", 600)
    {
        _direction.Items.AddRange(["Collected on sales (output)", "Paid on purchases (input)"]);
        _basis.Items.AddRange(["Amounts already include the tax", "Tax is added on top of amounts"]);
        _code.Text = category?.Code ?? string.Empty;
        _name.Text = category?.Name ?? string.Empty;
        _direction.SelectedIndex = category?.Direction == "Input" ? 1 : 0;
        _basis.SelectedIndex = category?.PriceBasis == "Added" ? 1 : 0;
        _active.Checked = category?.IsActive ?? true;

        AddFieldPair("Code", _code, "Name", _name);
        AddField("Applies to", _direction);
        AddField("Posted amounts", _basis);
        AddBlock(_active, 26);

        AddButton("Save category", primary: true, (_, _) =>
        {
            if (_code.Text.Trim().Length == 0 || _name.Text.Trim().Length == 0)
            {
                ErrorLabel.Text = "Enter the code and name.";
                return;
            }

            Result = new SaveTaxCategoryDto(category?.Id, _code.Text.Trim(), _name.Text.Trim(),
                _direction.SelectedIndex == 1 ? "Input" : "Output", _basis.SelectedIndex == 1 ? "Added" : "Included", _active.Checked);
            DialogResult = DialogResult.OK;
            Close();
        });
        AddButton("Cancel", primary: false, result: DialogResult.Cancel);
        Finish();
    }
}

/// <summary>Adds a rate from a date. Earlier rates stay and still apply to earlier dates.</summary>
internal sealed class FinanceTaxRateDialog : FinanceCardDialog
{
    private readonly TextBox _rate = new();
    private readonly DateField _from = new();
    private readonly TextBox _note = new();

    internal decimal Rate { get; private set; }
    internal DateTime EffectiveFrom { get; private set; }
    internal string Note => _note.Text.Trim();

    internal FinanceTaxRateDialog(TaxCategoryDto category)
        : base("Add tax rate", category.Name, 560)
    {
        var history = category.Rates.Count == 0
            ? "No rate yet."
            : "Current rates: " + string.Join("; ", category.Rates.Select(rate => $"{rate.RatePercent:0.####}% from {rate.EffectiveFrom:MMM d, yyyy}"));
        AddNote(history);
        _from.Value = DateTime.Today;
        AddFieldPair("Rate (%)", _rate, "Effective from", _from);
        AddField("Note (for example, the regulation)", _note);

        AddButton("Add rate", primary: true, (_, _) =>
        {
            if (!decimal.TryParse(_rate.Text.Trim().TrimEnd('%'), NumberStyles.Number, CultureInfo.CurrentCulture, out var rate) &&
                !decimal.TryParse(_rate.Text.Trim().TrimEnd('%'), NumberStyles.Number, CultureInfo.InvariantCulture, out rate))
            {
                ErrorLabel.Text = "Enter the rate as a number, for example 12.";
                return;
            }

            if (rate is < 0 or > 100)
            {
                ErrorLabel.Text = "Enter a rate between 0 and 100.";
                return;
            }

            if (_from.Value is not DateTime from)
            {
                ErrorLabel.Text = "Choose the date the rate takes effect.";
                return;
            }

            Rate = rate;
            EffectiveFrom = from;
            DialogResult = DialogResult.OK;
            Close();
        });
        AddButton("Cancel", primary: false, result: DialogResult.Cancel);
        Finish();
    }
}
