using System.Drawing.Drawing2D;
using System.Globalization;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// Platform BI: a read-only overview of tenant onboarding, subscriptions and platform
/// administrative activity, built only from master-database platform records. Nothing on
/// this page changes tenant, application or subscription data.
/// </summary>
public sealed partial class PlatformAdminForm
{
    private static readonly Font BiSectionFont = new("Segoe UI Semibold", 11F);
    private static readonly Font BiCaptionFont = new("Segoe UI Semibold", 9F);
    private static readonly Font BiCardValueFont = new("Segoe UI", 20F, FontStyle.Bold);
    private static readonly Font BiSmallFont = new("Segoe UI", 8.5F);
    private static readonly Color BiErrorColor = Color.FromArgb(185, 28, 28);
    private static readonly Color BiCardBorderColor = Color.FromArgb(222, 226, 233);
    private static readonly Color BiReviewedColor = Color.FromArgb(148, 163, 184);
    private static readonly Color BiProvisioningColor = Color.FromArgb(217, 119, 6);
    private static readonly Color BiOtherStatusColor = Color.FromArgb(156, 163, 175);

    private readonly PlatformBiApiClient _biApi = new();
    private readonly SidebarNavButton _navBi = new("Platform BI", NavIcon.Insights);
    private readonly Panel _biPanel = new();
    private readonly DateField _biFrom = new();
    private readonly DateField _biTo = new();
    private readonly SelectBox _biPlan = new();
    private readonly SelectBox _biStatus = new();
    private readonly Label _biState = new();
    private readonly Label _biRangeNote = new();
    private readonly BiStatCard _biTotalCard = new("Total tenants");
    private readonly BiStatCard _biActiveCard = new("Active tenants");
    private readonly BiStatCard _biPendingCard = new("Pending applications");
    private readonly BiStatCard _biSubscriptionCard = new("Active subscriptions");
    private readonly OnboardingChart _biOnboarding = new();
    private readonly SubscriptionChart _biSubscriptions = new();
    private readonly Label _biTenantTitle = new();
    private readonly Label _biTenantHint = new();
    private readonly DataGridView _biTenantGrid = new();
    private readonly Label _biActivityTitle = new();
    private readonly Label _biActivityHint = new();
    private readonly DataGridView _biActivityGrid = new();
    private readonly List<Control> _biFilterControls = [];

    private PlatformBiDto? _biData;
    private string _biSearchText = string.Empty;
    private bool _biViewActive;
    private bool _biLoaded;
    private bool _biSuppressFilterEvents;
    private int _biRequestVersion;

    private sealed record BiTenantRow(
        string Company,
        string TenantCode,
        string Plan,
        string Status,
        string Subscription,
        string ApplicationSubmitted,
        DateTime Created,
        string Activated);

    private sealed record BiActivityRow(
        DateTime OccurredAt,
        string Tenant,
        string Action,
        string RecordType,
        string Summary);

    private sealed record PlanChoice(string? Value, string Label)
    {
        public override string ToString() => Label;
    }

    private int BiScale(int value) => (int)Math.Round(value * DeviceDpi / 96f);

    /// <summary>Builds the Platform BI page and its sidebar item. Called once from the constructor.</summary>
    private void BuildBiView()
    {
        _navBi.Location = new Point(0, 16 + (NavItemHeight + 4) * 2);
        _navBi.Size = new Size(SidebarWidth, NavItemHeight);
        _navBi.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _navBi.Click += async (_, _) => await ShowBiViewAsync();
        _sidebar.Controls.Add(_navBi);

        var contentWidth = FormWidth - ContentLeft - SideMargin;
        _biPanel.Location = new Point(ContentLeft, HeaderHeight);
        _biPanel.Size = new Size(contentWidth, FormHeight - HeaderHeight - 16);
        _biPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _biPanel.BackColor = Palette.BackgroundSecondary.Color;
        _biPanel.AutoScroll = true;
        _biPanel.Visible = false;
        _biPanel.Resize += (_, _) => LayoutBiView();

        // Filters: the default range is the current month and the eleven before it.
        var today = DateTime.Today;
        _biFrom.Value = new DateTime(today.Year, today.Month, 1).AddMonths(-11);
        _biTo.Value = today;
        _biFrom.ValueChanged += async (_, _) => await OnBiFilterChangedAsync();
        _biTo.ValueChanged += async (_, _) => await OnBiFilterChangedAsync();
        _biPlan.Items.Add(new PlanChoice(null, "All plans"));
        _biPlan.SelectedIndex = 0;
        _biPlan.SelectedIndexChanged += async (_, _) => await OnBiFilterChangedAsync();
        _biStatus.Items.AddRange([new PlanChoice(null, "All statuses"), new PlanChoice("Active", "Active"), new PlanChoice("Inactive", "Inactive")]);
        _biStatus.SelectedIndex = 0;
        _biStatus.SelectedIndexChanged += async (_, _) => await OnBiFilterChangedAsync();

        foreach (var (caption, input) in new (string, Control)[]
                 {
                     ("From", _biFrom), ("To", _biTo), ("Plan", _biPlan), ("Tenant status", _biStatus)
                 })
        {
            var label = BiLabel(caption, BiCaptionFont, Palette.TextPrimary.Color);
            var field = new CardField(input);
            _biFilterControls.Add(label);
            _biFilterControls.Add(field);
        }

        _biState.Font = SubtitleFont;
        _biState.ForeColor = Palette.TextSecondary.Color;
        _biState.AutoSize = false;
        _biState.TextAlign = ContentAlignment.TopLeft;

        _biRangeNote.Font = BiSmallFont;
        _biRangeNote.ForeColor = Palette.TextSecondary.Color;
        _biRangeNote.AutoSize = false;

        SetBiSectionTitle(_biTenantTitle, "Tenants");
        SetBiSectionTitle(_biActivityTitle, "Recent platform activity");
        foreach (var hint in new[] { _biTenantHint, _biActivityHint })
        {
            hint.Font = BiSmallFont;
            hint.ForeColor = Palette.TextSecondary.Color;
            hint.AutoSize = false;
        }

        StyleGrid(_biTenantGrid);
        StyleGrid(_biActivityGrid);
        _biTenantGrid.ScrollBars = ScrollBars.Both;
        _biActivityGrid.ScrollBars = ScrollBars.Both;
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.Company), "Company", fill, 160, 120, wrap: true);
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.TenantCode), "Tenant code", fit, 100, 100);
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.Plan), "Plan", fit, 80, 70);
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.Status), "Status", fit, 80, 70);
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.Subscription), "Subscription", fill, 110, 100, wrap: true);
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.ApplicationSubmitted), "Application submitted", fill, 110, 110, wrap: true);
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.Created), "Tenant created", fill, 100, 100, wrap: true, format: "g");
        AddGridColumn(_biTenantGrid, nameof(BiTenantRow.Activated), "Activated", fill, 100, 100, wrap: true);

        AddGridColumn(_biActivityGrid, nameof(BiActivityRow.OccurredAt), "When", fill, 60, 95, wrap: true, format: "g");
        AddGridColumn(_biActivityGrid, nameof(BiActivityRow.Tenant), "Tenant", fill, 80, 90, wrap: true);
        AddGridColumn(_biActivityGrid, nameof(BiActivityRow.Action), "Activity", fill, 90, 100, wrap: true);
        AddGridColumn(_biActivityGrid, nameof(BiActivityRow.RecordType), "Record type", fit, 100, 100);
        AddGridColumn(_biActivityGrid, nameof(BiActivityRow.Summary), "What happened", fill, 300, 200, wrap: true);
        _biTenantGrid.HandleCreated += (_, _) => ApplyGridMetrics(_biTenantGrid);
        _biActivityGrid.HandleCreated += (_, _) => ApplyGridMetrics(_biActivityGrid);

        _biPanel.Controls.AddRange([.. _biFilterControls, _biState, _biRangeNote,
            _biTotalCard, _biActiveCard, _biPendingCard, _biSubscriptionCard,
            _biOnboarding, _biSubscriptions,
            _biTenantTitle, _biTenantHint, _biTenantGrid,
            _biActivityTitle, _biActivityHint, _biActivityGrid]);
        _content.Controls.Add(_biPanel);
        _biPanel.BringToFront();
        ShowBiState("Choose Platform BI to load the overview.", isError: false);
    }

    private static Label BiLabel(string text, Font font, Color color) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        BackColor = Color.Transparent,
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static void SetBiSectionTitle(Label label, string text)
    {
        label.Text = text;
        label.Font = BiSectionFont;
        label.ForeColor = Palette.TextPrimary.Color;
        label.BackColor = Color.Transparent;
        label.AutoSize = false;
        label.TextAlign = ContentAlignment.MiddleLeft;
    }

    /// <summary>
    /// Lays the page out for the current width: filters wrap, the four cards drop to two per
    /// row, and the two charts stack when the window is narrow. Text heights are measured so
    /// labels wrap instead of being cut off.
    /// </summary>
    private void LayoutBiView()
    {
        if (_biPanel.Width <= 0)
            return;

        _biPanel.SuspendLayout();
        var scroll = _biPanel.AutoScrollPosition;
        // Always leave room for the vertical scroll bar so the page never scrolls sideways.
        var width = _biPanel.Width - SystemInformation.VerticalScrollBarWidth - BiScale(6);
        var gap = BiScale(16);
        var y = scroll.Y;
        var x0 = scroll.X;

        // Filters (caption above each field), wrapping onto more rows if needed.
        var fieldWidths = new[] { 170, 170, 160, 170 };
        var x = 0;
        var rowTop = y;
        for (var i = 0; i < _biFilterControls.Count; i += 2)
        {
            var fieldWidth = BiScale(fieldWidths[i / 2]);
            if (x > 0 && x + fieldWidth > width)
            {
                x = 0;
                rowTop += BiScale(70);
            }

            _biFilterControls[i].SetBounds(x0 + x, rowTop, fieldWidth, BiScale(20));
            _biFilterControls[i + 1].SetBounds(x0 + x, rowTop + BiScale(22), fieldWidth, BiScale(38));
            x += fieldWidth + BiScale(12);
        }

        var stateLeft = x;
        var stateWidth = width - stateLeft;
        if (stateWidth < BiScale(200))
        {
            stateLeft = 0;
            stateWidth = width;
            rowTop += BiScale(70);
            _biState.SetBounds(x0, rowTop, width, MeasureBiText(_biState, width));
            y = _biState.Bottom + BiScale(6);
        }
        else
        {
            var stateHeight = Math.Max(BiScale(38), MeasureBiText(_biState, stateWidth));
            _biState.SetBounds(x0 + stateLeft, rowTop + BiScale(22), stateWidth, stateHeight);
            y = Math.Max(rowTop + BiScale(66), _biState.Bottom + BiScale(6));
        }

        _biRangeNote.SetBounds(x0, y, width, MeasureBiText(_biRangeNote, width));
        y = _biRangeNote.Bottom + BiScale(12);

        // Summary cards: four across, two across when narrow.
        var cards = new Control[] { _biTotalCard, _biActiveCard, _biPendingCard, _biSubscriptionCard };
        var perRow = width >= BiScale(4 * 185 + 3 * 16) ? 4 : 2;
        var cardWidth = (width - gap * (perRow - 1)) / perRow;
        var cardHeight = BiScale(126);
        for (var i = 0; i < cards.Length; i++)
        {
            var column = i % perRow;
            var row = i / perRow;
            cards[i].SetBounds(x0 + column * (cardWidth + gap), y + row * (cardHeight + gap), cardWidth, cardHeight);
        }

        y += (cards.Length / perRow) * (cardHeight + gap);

        // Charts side by side when there is room, stacked otherwise.
        var chartHeight = BiScale(330);
        if (width >= BiScale(820))
        {
            var leftWidth = (int)((width - gap) * 0.58);
            _biOnboarding.SetBounds(x0, y, leftWidth, chartHeight);
            _biSubscriptions.SetBounds(x0 + leftWidth + gap, y, width - leftWidth - gap, chartHeight);
            y += chartHeight + gap * 2;
        }
        else
        {
            _biOnboarding.SetBounds(x0, y, width, chartHeight);
            _biSubscriptions.SetBounds(x0, y + chartHeight + gap, width, BiScale(280));
            y = _biSubscriptions.Bottom + gap * 2;
        }

        y = LayoutBiTable(_biTenantTitle, _biTenantHint, _biTenantGrid, x0, y, width, BiScale(320)) + gap * 2;
        y = LayoutBiTable(_biActivityTitle, _biActivityHint, _biActivityGrid, x0, y, width, BiScale(320));
        _biPanel.AutoScrollMinSize = new Size(0, y - scroll.Y + BiScale(16));
        _biPanel.ResumeLayout(false);
    }

    private int LayoutBiTable(Label title, Label hint, DataGridView grid, int x0, int y, int width, int gridHeight)
    {
        title.SetBounds(x0, y, width, BiScale(26));
        y = title.Bottom + BiScale(2);
        hint.SetBounds(x0, y, width, MeasureBiText(hint, width));
        y = hint.Bottom + BiScale(6);
        grid.SetBounds(x0, y, width, gridHeight);
        return grid.Bottom;
    }

    private static int MeasureBiText(Label label, int width)
    {
        if (string.IsNullOrEmpty(label.Text) || width <= 0)
            return 0;
        return TextRenderer.MeasureText(label.Text, label.Font, new Size(width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
    }

    private void ShowBiState(string text, bool isError)
    {
        _biState.Text = text;
        _biState.ForeColor = isError ? BiErrorColor : Palette.TextSecondary.Color;
        LayoutBiView();
    }

    private async Task ShowBiViewAsync()
    {
        _auditViewActive = false;
        _biViewActive = true;
        _navApplications.Active = false;
        _navAudit.Active = false;
        _navBi.Active = true;
        _search.PlaceholderText = "Search tenants and activity";
        _search.SetSearchText(_biSearchText);
        _title.Text = "Platform BI";
        _subtitle.Text = "Onboarding, subscriptions and platform activity (read-only)";
        _gridCard.Visible = false;
        _auditGridCard.Visible = false;
        _applicationFilter.Visible = false;
        _applicationHint.Visible = false;
        _footerDivider.Visible = false;
        _reject.Visible = false;
        _approve.Visible = false;
        _biPanel.Visible = true;
        _biPanel.BringToFront();
        LayoutBiView();

        if (!_biLoaded)
            await LoadBiAsync();
    }

    /// <summary>Hides the BI page when another page is opened.</summary>
    private void HideBiView()
    {
        _biViewActive = false;
        _navBi.Active = false;
        _biPanel.Visible = false;
    }

    private async Task OnBiFilterChangedAsync()
    {
        if (_biSuppressFilterEvents || !_biViewActive)
            return;
        await LoadBiAsync();
    }

    private async Task LoadBiAsync()
    {
        if (_biFrom.Value is not DateTime from || _biTo.Value is not DateTime to)
        {
            ShowBiState("Choose both a start date and an end date.", isError: true);
            return;
        }

        if (from.Date > to.Date)
        {
            ShowBiState("The start date is after the end date. Choose an earlier From date.", isError: true);
            return;
        }

        // The range covers whole local days: from the start of From to the end of To.
        var fromUtc = from.Date.ToUniversalTime();
        var toUtc = to.Date.AddDays(1).ToUniversalTime();
        var plan = (_biPlan.SelectedItem as PlanChoice)?.Value;
        var status = (_biStatus.SelectedItem as PlanChoice)?.Value;
        var version = ++_biRequestVersion;

        ShowBiState("Loading platform data…", isError: false);
        _refresh.Enabled = false;
        try
        {
            var data = await _biApi.GetAsync(fromUtc, toUtc, plan, status);
            if (version != _biRequestVersion)
                return; // A newer filter change is already loading.

            _biData = data;
            _biLoaded = true;
            UpdatePlanChoices(data.Plans, plan);
            BindBi();
            ShowBiState($"Updated {data.GeneratedAtUtc.ToLocalTime():g}. Read-only; nothing here changes tenant or subscription data.", isError: false);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException
                                              or System.Text.Json.JsonException)
        {
            if (version != _biRequestVersion)
                return;
            ShowBiState($"Could not load platform data: {exception.Message} Check that the ThreadFlow API is running, then choose Refresh.",
                isError: true);
        }
        finally
        {
            if (version == _biRequestVersion)
                _refresh.Enabled = true;
        }
    }

    private void UpdatePlanChoices(IReadOnlyList<string> plans, string? selected)
    {
        _biSuppressFilterEvents = true;
        try
        {
            _biPlan.Items.Clear();
            _biPlan.Items.Add(new PlanChoice(null, "All plans"));
            foreach (var plan in plans)
                _biPlan.Items.Add(new PlanChoice(plan, plan));
            var index = _biPlan.Items.Cast<PlanChoice>().ToList().FindIndex(item => item.Value == selected);
            _biPlan.SelectedIndex = Math.Max(0, index);
        }
        finally
        {
            _biSuppressFilterEvents = false;
        }
    }

    /// <summary>Fills cards, charts and tables from the last response and the search text.</summary>
    private void BindBi()
    {
        if (_biData is not { } data)
            return;

        var fromLocal = data.FromUtc.ToLocalTime().Date;
        var toLocal = data.ToUtc.ToLocalTime().Date.AddDays(-1);
        var range = $"{fromLocal:MMM d, yyyy} to {toLocal:MMM d, yyyy}";
        var planText = (_biPlan.SelectedItem as PlanChoice)?.Value is { } plan
            ? $" · {plan} plan only (for applications, the plan the company requested)"
            : string.Empty;
        _biRangeNote.Text =
            $"Summary cards show current totals for the whole platform. The charts, tenant list and activity cover {range}{planText}.";

        var summary = data.Summary;
        _biTotalCard.Set(summary.TotalTenants, "Tenant records on the platform");
        _biActiveCard.Set(summary.ActiveTenants,
            $"{summary.TotalTenants - summary.ActiveTenants} not yet active (still provisioning)");
        _biPendingCard.Set(summary.PendingApplications,
            summary.ProvisioningApplications > 0
                ? $"Waiting for review · {summary.ProvisioningApplications} approved, still provisioning"
                : "Waiting for review");
        _biSubscriptionCard.Set(summary.ActiveSubscriptions,
            summary.ProvisioningSubscriptions > 0
                ? $"{summary.ProvisioningSubscriptions} still provisioning"
                : "Subscription records with status Active");

        _biOnboarding.SetData(data.Applications, fromLocal, toLocal);
        _biSubscriptions.SetData(data.Subscriptions, data.Plans, data.TenantsWithoutSubscription);

        var query = _biSearchText.Trim();
        var tenantRows = data.Tenants.Select(tenant => new BiTenantRow(
                tenant.CompanyName,
                tenant.TenantCode,
                tenant.Plan,
                tenant.Status,
                tenant.SubscriptionStatus is null ? "No subscription record" : $"{tenant.SubscriptionStatus} ({tenant.SubscriptionPlan})",
                tenant.ApplicationSubmittedAtUtc is { } submitted ? submitted.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : "No application on record",
                tenant.CreatedAtUtc.ToLocalTime(),
                tenant.ActivatedAtUtc is { } activated ? activated.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : "Not activated"))
            .Where(row => query.Length == 0 || MatchesSearch(query, row.Company, row.TenantCode, row.Plan, row.Status, row.Subscription, row.ApplicationSubmitted, row.Created, row.Activated))
            .ToList();
        _biTenantGrid.DataSource = null;
        _biTenantGrid.DataSource = tenantRows;
        SizeColumnsToContent(_biTenantGrid);
        ClearGridSelection(_biTenantGrid);
        var tenantFilterNote = (_biStatus.SelectedItem as PlanChoice)?.Value is { } status ? $" with status {status}" : string.Empty;
        _biTenantHint.Text = tenantRows.Count == 0
            ? query.Length > 0
                ? $"No tenants match \"{query}\"."
                : $"No tenants were created between {range}{tenantFilterNote}. Widen the date range or clear the filters."
            : $"{tenantRows.Count} tenant(s) created between {range}{tenantFilterNote}{(query.Length > 0 ? $", matching \"{query}\"" : string.Empty)}. " +
              "Filtered by the date each tenant record was created.";

        var activityRows = data.Activity.Select(entry => new BiActivityRow(
                entry.OccurredAtUtc.ToLocalTime(),
                entry.Tenant,
                FormatAuditAction(entry.Action),
                entry.EntityType,
                entry.Summary))
            .Where(row => query.Length == 0 || MatchesSearch(query, row.OccurredAt, row.Tenant, row.Action, row.RecordType, row.Summary))
            .ToList();
        _biActivityGrid.DataSource = null;
        _biActivityGrid.DataSource = activityRows;
        SizeColumnsToContent(_biActivityGrid);
        ClearGridSelection(_biActivityGrid);
        var shown = data.Activity.Count < data.ActivityInRange
            ? $"Showing the newest {data.Activity.Count} of {data.ActivityInRange} platform audit events"
            : $"{data.ActivityInRange} platform audit event(s)";
        _biActivityHint.Text = data.ActivityInRange == 0
            ? $"No platform activity was recorded between {range}."
            : activityRows.Count == 0
                ? $"No platform activity matches \"{query}\"."
                : $"{shown} between {range}{(query.Length > 0 ? $" ({activityRows.Count} match \"{query}\")" : string.Empty)}. " +
                  "These are administrative events from the platform audit log (applications, invitations, settings), not a measure of product usage. The plan filter does not apply here.";

        LayoutBiView();
    }

    /// <summary>A summary card: label, large number and a short explanation under it.</summary>
    private sealed class BiStatCard : Control
    {
        private readonly string _label;
        private string _value = "—";
        private string _caption = "Loading…";

        public BiStatCard(string label)
        {
            _label = label;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Palette.BackgroundSecondary.Color;
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = label;
        }

        public void Set(int value, string caption)
        {
            _value = value.ToString("N0", CultureInfo.CurrentCulture);
            _caption = caption;
            AccessibleDescription = $"{_value}. {caption}";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            var pad = (int)Math.Round(14 * scale);
            using (var path = RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), (int)Math.Round(8 * scale)))
            using (var pen = new Pen(BiCardBorderColor))
            {
                g.DrawPath(pen, path);
            }

            var inner = Width - pad * 2;
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, _label, BiCaptionFont, new Rectangle(pad, pad, inner, (int)(20 * scale)),
                Palette.TextSecondary.Color, flags);
            var valueTop = pad + (int)Math.Round(20 * scale);
            var valueHeight = (int)Math.Round(38 * scale);
            TextRenderer.DrawText(g, _value, BiCardValueFont, new Rectangle(pad, valueTop, inner, valueHeight),
                Palette.TextPrimary.Color, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            var captionTop = valueTop + valueHeight;
            TextRenderer.DrawText(g, _caption, BiSmallFont, new Rectangle(pad, captionTop, inner, Height - captionTop - 4),
                Palette.TextSecondary.Color, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Applications per month, by the two dates each application keeps: when it was submitted and
    /// when it was reviewed. No status history is stored, so past status changes are not drawn.
    /// </summary>
    private sealed class OnboardingChart : Control
    {
        private readonly List<(DateTime Month, int Submitted, int Reviewed)> _months = [];
        private string _empty = "Loading…";
        private int _submittedTotal;
        private int _reviewedTotal;

        public OnboardingChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Palette.BackgroundSecondary.Color;
            AccessibleRole = AccessibleRole.Chart;
            AccessibleName = "Applications submitted and reviewed per month";
        }

        public void SetData(IReadOnlyList<PlatformBiApplicationPointDto> applications, DateTime fromLocal, DateTime toLocal)
        {
            _months.Clear();
            var first = new DateTime(fromLocal.Year, fromLocal.Month, 1);
            var last = new DateTime(toLocal.Year, toLocal.Month, 1);
            var submitted = applications
                .Select(item => item.SubmittedAtUtc.ToLocalTime())
                .Where(date => date.Date >= fromLocal && date.Date <= toLocal)
                .GroupBy(date => new DateTime(date.Year, date.Month, 1))
                .ToDictionary(group => group.Key, group => group.Count());
            var reviewed = applications
                .Where(item => item.ReviewedAtUtc is not null)
                .Select(item => item.ReviewedAtUtc!.Value.ToLocalTime())
                .Where(date => date.Date >= fromLocal && date.Date <= toLocal)
                .GroupBy(date => new DateTime(date.Year, date.Month, 1))
                .ToDictionary(group => group.Key, group => group.Count());
            for (var month = first; month <= last; month = month.AddMonths(1))
                _months.Add((month, submitted.GetValueOrDefault(month), reviewed.GetValueOrDefault(month)));

            _submittedTotal = submitted.Values.Sum();
            _reviewedTotal = reviewed.Values.Sum();
            _empty = _submittedTotal + _reviewedTotal == 0
                ? $"No applications were submitted or reviewed between {fromLocal:MMM d, yyyy} and {toLocal:MMM d, yyyy}."
                : string.Empty;
            AccessibleDescription = $"{_submittedTotal} submitted and {_reviewedTotal} reviewed in the selected range.";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            int S(float value) => (int)Math.Round(value * scale);
            var pad = S(16);
            using (var path = RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), S(8)))
            using (var border = new Pen(BiCardBorderColor))
            {
                g.DrawPath(border, path);
            }

            var inner = Width - pad * 2;
            TextRenderer.DrawText(g, "Onboarding: applications per month", BiSectionFont,
                new Rectangle(pad, pad, inner, S(24)), Palette.TextPrimary.Color, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            const string note = "Counted by the date each application was submitted and the date it was reviewed (approved or rejected). " +
                                "Past status changes are not stored, so they are not shown.";
            var noteFlags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
            var noteHeight = TextRenderer.MeasureText(note, BiSmallFont, new Size(inner, int.MaxValue), noteFlags).Height;
            TextRenderer.DrawText(g, note, BiSmallFont, new Rectangle(pad, pad + S(26), inner, noteHeight),
                Palette.TextSecondary.Color, noteFlags);
            var top = pad + S(30) + noteHeight;

            // Legend with totals.
            var legendX = pad;
            DrawLegend(g, ref legendX, top, Palette.Primary.Color, $"Submitted ({_submittedTotal})", scale);
            DrawLegend(g, ref legendX, top, BiReviewedColor, $"Reviewed ({_reviewedTotal})", scale);
            top += S(26);

            var plot = new Rectangle(pad + S(34), top + S(6), inner - S(34), Height - top - S(6) - pad - S(22));
            if (_empty.Length > 0 || _months.Count == 0 || plot.Width < S(60) || plot.Height < S(40))
            {
                TextRenderer.DrawText(g, _empty.Length > 0 ? _empty : "Make the window larger to see the chart.", SubtitleFont,
                    new Rectangle(pad, top, inner, Height - top - pad), Palette.TextSecondary.Color,
                    TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            // Whole-number axis: applications.
            var max = Math.Max(1, _months.Max(item => Math.Max(item.Submitted, item.Reviewed)));
            var step = max <= 5 ? 1 : (int)Math.Ceiling(max / 5.0);
            var axisMax = (int)Math.Ceiling(max / (double)step) * step;
            using var gridPen = new Pen(TableLineColor);
            for (var value = 0; value <= axisMax; value += step)
            {
                var y = plot.Bottom - (int)Math.Round(plot.Height * value / (double)axisMax);
                g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                TextRenderer.DrawText(g, value.ToString(CultureInfo.CurrentCulture), BiSmallFont,
                    new Rectangle(pad, y - S(8), S(28), S(16)), Palette.TextSecondary.Color,
                    TextFormatFlags.NoPrefix | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }

            var slot = plot.Width / (float)_months.Count;
            var barWidth = Math.Max(1f, Math.Min(S(18), slot * 0.34f));
            var labelEvery = Math.Max(1, (int)Math.Ceiling(S(52) / slot));
            using var submittedBrush = new SolidBrush(Palette.Primary.Color);
            using var reviewedBrush = new SolidBrush(BiReviewedColor);
            for (var i = 0; i < _months.Count; i++)
            {
                var (month, submitted, reviewed) = _months[i];
                var center = plot.Left + slot * i + slot / 2;
                DrawBar(g, submittedBrush, center - barWidth - 1, barWidth, submitted, axisMax, plot);
                DrawBar(g, reviewedBrush, center + 1, barWidth, reviewed, axisMax, plot);

                if (i % labelEvery == 0)
                {
                    var label = month.ToString(_months.Count > 12 || month.Month == 1 || i == 0 ? "MMM yy" : "MMM", CultureInfo.CurrentCulture);
                    TextRenderer.DrawText(g, label, BiSmallFont,
                        new Rectangle((int)(center - S(30)), plot.Bottom + S(4), S(60), S(18)), Palette.TextSecondary.Color,
                        TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter);
                }
            }
        }

        private static void DrawBar(Graphics g, Brush brush, float left, float width, int value, int axisMax, Rectangle plot)
        {
            if (value <= 0)
                return;
            var height = plot.Height * value / (float)axisMax;
            g.FillRectangle(brush, left, plot.Bottom - height, width, height);
        }
    }

    /// <summary>Subscription records per plan, split by subscription status.</summary>
    private sealed class SubscriptionChart : Control
    {
        private List<(string Plan, List<(string Status, int Count)> Parts)> _plans = [];
        private int _withoutSubscription;
        private string _empty = "Loading…";

        public SubscriptionChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Palette.BackgroundSecondary.Color;
            AccessibleRole = AccessibleRole.Chart;
            AccessibleName = "Subscriptions by plan and status";
        }

        public void SetData(IReadOnlyList<PlatformBiSubscriptionGroupDto> groups, IReadOnlyList<string> plans, int withoutSubscription)
        {
            var planOrder = plans.Concat(groups.Select(group => group.PlanCode)).Distinct().ToList();
            _plans = planOrder
                .Select(plan => (plan, groups.Where(group => group.PlanCode == plan)
                    .OrderBy(group => StatusOrder(group.Status)).ThenBy(group => group.Status)
                    .Select(group => (group.Status, group.Count)).ToList()))
                .Where(item => item.Item2.Count > 0)
                .ToList();
            _withoutSubscription = withoutSubscription;
            _empty = _plans.Count == 0 ? "No subscription records match the selected plan." : string.Empty;
            AccessibleDescription = string.Join("; ", _plans.Select(plan =>
                $"{plan.Plan}: {string.Join(", ", plan.Parts.Select(part => $"{part.Count} {part.Status}"))}"));
            Invalidate();
        }

        private static int StatusOrder(string status) => status switch { "Active" => 0, "Provisioning" => 1, _ => 2 };

        private static Color StatusColor(string status) => status switch
        {
            "Active" => Palette.Primary.Color,
            "Provisioning" => BiProvisioningColor,
            _ => BiOtherStatusColor
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            int S(float value) => (int)Math.Round(value * scale);
            var pad = S(16);
            using (var path = RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), S(8)))
            using (var border = new Pen(BiCardBorderColor))
            {
                g.DrawPath(border, path);
            }

            var inner = Width - pad * 2;
            TextRenderer.DrawText(g, "Subscriptions by plan", BiSectionFont,
                new Rectangle(pad, pad, inner, S(24)), Palette.TextPrimary.Color, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            const string note = "Number of subscription records for each plan, split by status. Current totals, not limited by the date range.";
            var noteFlags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
            var noteHeight = TextRenderer.MeasureText(note, BiSmallFont, new Size(inner, int.MaxValue), noteFlags).Height;
            TextRenderer.DrawText(g, note, BiSmallFont, new Rectangle(pad, pad + S(26), inner, noteHeight), Palette.TextSecondary.Color, noteFlags);
            var top = pad + S(30) + noteHeight;

            var footer = _withoutSubscription > 0
                ? $"{_withoutSubscription} tenant(s) have no subscription record, so they are not counted here."
                : string.Empty;
            var footerHeight = footer.Length == 0 ? 0 : TextRenderer.MeasureText(footer, BiSmallFont, new Size(inner, int.MaxValue), noteFlags).Height;

            if (_empty.Length > 0)
            {
                TextRenderer.DrawText(g, _empty, SubtitleFont, new Rectangle(pad, top, inner, Height - top - pad - footerHeight),
                    Palette.TextSecondary.Color, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else
            {
                // Legend for the statuses that appear.
                var legendX = pad;
                foreach (var status in _plans.SelectMany(plan => plan.Parts.Select(part => part.Status)).Distinct().OrderBy(StatusOrder))
                    DrawLegend(g, ref legendX, top, StatusColor(status), status, scale);
                top += S(30);

                var labelWidth = Math.Min(S(90), inner / 3);
                var countWidth = S(40);
                var barArea = inner - labelWidth - countWidth;
                var max = Math.Max(1, _plans.Max(plan => plan.Parts.Sum(part => part.Count)));
                var available = Height - top - pad - footerHeight - S(8);
                var rowHeight = Math.Min(S(44), Math.Max(S(22), available / Math.Max(1, _plans.Count)));
                foreach (var (plan, parts) in _plans)
                {
                    TextRenderer.DrawText(g, plan, SubtitleFont, new Rectangle(pad, top, labelWidth, rowHeight),
                        Palette.TextPrimary.Color, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    var x = (float)(pad + labelWidth);
                    var barHeight = rowHeight * 0.55f;
                    var barTop = top + (rowHeight - barHeight) / 2;
                    foreach (var (status, count) in parts)
                    {
                        var width = barArea * count / (float)max;
                        using var brush = new SolidBrush(StatusColor(status));
                        g.FillRectangle(brush, x, barTop, width, barHeight);
                        x += width;
                    }

                    var total = parts.Sum(part => part.Count);
                    TextRenderer.DrawText(g, total.ToString("N0", CultureInfo.CurrentCulture), BiCaptionFont,
                        new Rectangle((int)x + S(6), top, countWidth + S(20), rowHeight), Palette.TextPrimary.Color,
                        TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
                    top += rowHeight;
                }
            }

            if (footer.Length > 0)
            {
                TextRenderer.DrawText(g, footer, BiSmallFont, new Rectangle(pad, Height - pad - footerHeight, inner, footerHeight),
                    Palette.TextSecondary.Color, noteFlags);
            }
        }
    }

    private static void DrawLegend(Graphics g, ref int x, int top, Color color, string text, float scale)
    {
        var swatch = (int)Math.Round(10 * scale);
        using (var brush = new SolidBrush(color))
            g.FillRectangle(brush, x, top + (int)Math.Round(5 * scale), swatch, swatch);
        x += swatch + (int)Math.Round(6 * scale);
        var width = TextRenderer.MeasureText(text, BiSmallFont, Size.Empty, TextFormatFlags.NoPrefix).Width;
        TextRenderer.DrawText(g, text, BiSmallFont, new Point(x, top + (int)Math.Round(2 * scale)), Palette.TextPrimary.Color,
            TextFormatFlags.NoPrefix);
        x += width + (int)Math.Round(16 * scale);
    }
}
