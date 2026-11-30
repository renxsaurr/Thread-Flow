using System.ComponentModel;
using System.Drawing.Drawing2D;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

public sealed partial class TenantOwnerManagerForm
{
    /// <summary>
    /// Approve or reject one operational or sale-change request. The note is required for both
    /// decisions so the audit trail always explains why the request was decided that way.
    /// </summary>
    private sealed class ApprovalDecisionDialog : Form
    {
        private const int DialogWidth = 560;

        private readonly TextBox _note = new()
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical
        };

        public ApprovalDecisionDialog(string reference, string message)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();

            const int inner = DialogWidth - DialogChrome.Pad * 2;
            var messageHeight = Math.Min(
                220,
                DialogChrome.MeasureWrappedHeight(message, DialogChrome.SubtitleFont, inner - 8));
            var noteTop = DialogChrome.HeaderHeight + 18 + messageHeight + 26;
            var buttonTop = noteTop + 96 + 22;
            ClientSize = new Size(
                DialogWidth,
                buttonTop + DialogChrome.ButtonHeight + DialogChrome.Pad);

            Text = "Review approval";
            Controls.Add(DialogChrome.CreateHeader(
                this,
                $"Review {reference}",
                "Approving applies the change through the existing workflow; rejecting changes nothing.",
                DialogWidth));

            var messageLabel = new Label
            {
                Text = message,
                Font = DialogChrome.SubtitleFont,
                ForeColor = DialogChrome.MutedColor,
                BackColor = Color.Transparent,
                AutoSize = false,
                TextAlign = ContentAlignment.TopLeft,
                Location = new Point(DialogChrome.Pad, DialogChrome.HeaderHeight + 18),
                Size = new Size(inner, messageHeight)
            };

            var noteLabel = new Label
            {
                Text = "Decision note (required)",
                Font = new Font("Segoe UI Semibold", 9F),
                ForeColor = DialogChrome.TitleColor,
                BackColor = Color.Transparent,
                Location = new Point(DialogChrome.Pad, noteTop - 22),
                Size = new Size(inner, 18)
            };

            var noteFrame = new Panel
            {
                BackColor = Color.White,
                Location = new Point(DialogChrome.Pad, noteTop),
                Size = new Size(inner, 90)
            };
            noteFrame.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(208, 213, 221));
                e.Graphics.DrawRectangle(pen, 0, 0, noteFrame.Width - 1, noteFrame.Height - 1);
            };
            _note.BorderStyle = BorderStyle.None;
            _note.Font = new Font("Segoe UI", 10F);
            _note.SetBounds(8, 8, inner - 16, 74);
            noteFrame.Controls.Add(_note);

            var approve = new DialogButton("Approve", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 110, buttonTop),
                Size = new Size(110, DialogChrome.ButtonHeight)
            };
            approve.Click += (_, _) => Decide(true);

            var reject = new DialogButton("Reject", primary: false)
            {
                Location = new Point(approve.Left - 12 - 100, buttonTop),
                Size = new Size(100, DialogChrome.ButtonHeight)
            };
            reject.Click += (_, _) => Decide(false);

            var cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(reject.Left - 12 - 96, buttonTop),
                Size = new Size(96, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange([messageLabel, noteLabel, noteFrame, cancel, reject, approve]);
            CancelButton = cancel;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            _note.Focus();
        }

        public bool Approved { get; private set; }

        public string Note => _note.Text.Trim();

        private void Decide(bool approve)
        {
            if (Note.Length < 3)
            {
                MessageBox.Show(this, "Enter at least a short decision note.", "Decision note");
                return;
            }

            Approved = approve;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>Create or edit a retention plan, including its customer selection.</summary>
    private sealed class RetentionActionDialog : Form
    {
        private const int DialogWidth = 760;

        private readonly TextBox _name = new();
        private readonly TextBox _segment = new();
        private readonly TextBox _targetDescription = new();
        private readonly ComboBox _scope = new SelectBox();
        private readonly ComboBox _branch = new SelectBox();
        private readonly TextBox _source = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
        private readonly TextBox _planned = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
        private readonly DateField _start = new();
        private readonly DateField _due = new();
        private readonly TextBox _responsible = new();
        private readonly TextBox _outcome = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
        private readonly CheckedListBox _customers = new();

        public RetentionActionDialog(
            RetentionActionDto? existing,
            string suggestedInsight,
            IReadOnlyList<RetentionCustomerDto> customers,
            IReadOnlyList<OwnerBranchOption> branches,
            bool ownerCanEdit)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();

            ClientSize = new Size(DialogWidth, 824);
            Text = existing is null ? "New retention action" : "Edit retention action";

            Controls.Add(DialogChrome.CreateHeader(
                this,
                existing is null ? "New retention action" : $"Edit {existing.Name}",
                "A saved plan built from a CRM insight. Follow-ups are recorded, not sent automatically.",
                DialogWidth));

            const int left = DialogChrome.Pad;
            const int inner = DialogWidth - DialogChrome.Pad * 2;
            var y = DialogChrome.HeaderHeight + 16;

            _name.MaxLength = 120;
            _segment.MaxLength = 200;
            _targetDescription.MaxLength = 500;
            _source.MaxLength = 1000;
            _planned.MaxLength = 2000;
            _responsible.MaxLength = 160;
            _outcome.MaxLength = 2000;

            _scope.Items.AddRange(["Company", "Branch"]);
            _scope.SelectedIndex = 0;
            _scope.SelectedIndexChanged += (_, _) =>
                _branch.Enabled = _scope.SelectedIndex == 1;

            _branch.Items.Add(new OwnerBranchOption(null, "Choose a branch"));
            foreach (var branch in branches)
                _branch.Items.Add(branch);
            _branch.SelectedIndex = 0;
            _branch.Enabled = false;

            Controls.AddRange(MakeField("Action name", _name, new Point(left, y), 400));
            Controls.AddRange(MakeField("Scope", _scope, new Point(left + 420, y), 130));
            Controls.AddRange(MakeField("Branch", _branch, new Point(left + 570, y), 142));
            y += 82;

            Controls.AddRange(MakeField("Target segment", _segment, new Point(left, y), 400));
            Controls.AddRange(MakeField("Responsible person or team", _responsible, new Point(left + 420, y), 292));
            y += 82;

            Controls.AddRange(MakeField("Target customers (optional description)", _targetDescription,
                new Point(left, y), inner));
            y += 82;

            Controls.AddRange(MakeField("Source insight / reason", _source, new Point(left, y), 326, 74));
            Controls.AddRange(MakeField("Planned action", _planned, new Point(left + 346, y), 326, 74));
            y += 104;

            Controls.AddRange(MakeField("Start date", _start, new Point(left, y), 220));
            Controls.AddRange(MakeField("Due date", _due, new Point(left + 240, y), 220));
            y += 82;

            _customers.CheckOnClick = true;
            _customers.Font = new Font("Segoe UI", 9F);
            _customers.BorderStyle = BorderStyle.None;
            _customers.BackColor = Color.White;
            _customers.Height = 84;
            var chosenIds = (existing?.CustomerIds ?? []).ToHashSet();
            foreach (var customer in customers)
            {
                _customers.Items.Add(
                    new CustomerChoice(customer),
                    chosenIds.Contains(customer.Id));
            }

            var customerLabel = new Label
            {
                Text = "Specific customers (optional)",
                Font = Font,
                ForeColor = DialogChrome.TitleColor,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(left, y)
            };
            var customerFrame = new Panel
            {
                BackColor = Color.White,
                Location = new Point(left, y + 20),
                Size = new Size(inner, 94)
            };
            customerFrame.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(208, 213, 221));
                e.Graphics.DrawRectangle(pen, 0, 0, customerFrame.Width - 1, customerFrame.Height - 1);
            };
            _customers.SetBounds(8, 6, inner - 16, 80);
            customerFrame.Controls.Add(_customers);
            y += 122;

            Controls.AddRange(MakeField("Outcome notes (optional)", _outcome,
                new Point(left, y), inner, 60));
            y += 84;

            var save = new DialogButton(existing is null ? "Create action" : "Save changes", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 140, y + 8),
                Size = new Size(140, DialogChrome.ButtonHeight)
            };
            save.Click += (_, _) => Save();

            var cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(save.Left - 12 - 100, y + 8),
                Size = new Size(100, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange([customerLabel, customerFrame, cancel, save]);
            CancelButton = cancel;

            if (existing is not null)
            {
                _name.Text = existing.Name;
                _segment.Text = existing.TargetSegment;
                _targetDescription.Text = existing.TargetDescription;
                _source.Text = existing.SourceInsight;
                _planned.Text = existing.PlannedAction;
                _responsible.Text = existing.ResponsibleTeam;
                _outcome.Text = existing.OutcomeNotes;
                _scope.SelectedIndex = existing.Scope == "Branch" ? 1 : 0;
                SelectOwnerBranch(_branch, existing.BranchId);
                _start.Value = existing.StartDateUtc.Date;
                _due.Value = existing.DueDateUtc.Date;
            }
            else
            {
                _source.Text = suggestedInsight;
                _start.Value = DateTime.Today;
                _due.Value = DateTime.Today.AddDays(14);
            }

            if (!ownerCanEdit)
                save.Enabled = false;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            _name.Focus();
        }

        public SaveRetentionActionDto Request { get; private set; } = default!;

        private void Save()
        {
            if (_name.Text.Trim().Length < 3)
            {
                MessageBox.Show(this, "Enter an action name of at least 3 characters.", "Retention action");
                return;
            }

            if (_segment.Text.Trim().Length < 3)
            {
                MessageBox.Show(this, "Describe the target segment.", "Retention action");
                return;
            }

            if (_source.Text.Trim().Length < 3 || _planned.Text.Trim().Length < 3)
            {
                MessageBox.Show(this, "Record the source insight and the planned action.",
                    "Retention action");
                return;
            }

            if (_responsible.Text.Trim().Length < 2)
            {
                MessageBox.Show(this, "Name the responsible person or team.", "Retention action");
                return;
            }

            var scope = _scope.SelectedIndex == 1 ? "Branch" : "Company";
            var branchId = scope == "Branch"
                ? (_branch.SelectedItem as OwnerBranchOption)?.Id
                : null;
            if (scope == "Branch" && branchId is null)
            {
                MessageBox.Show(this, "Choose the branch this action runs at.", "Retention action");
                return;
            }

            if (_due.Value.Date < _start.Value.Date)
            {
                MessageBox.Show(this, "The due date cannot be before the start date.", "Retention action");
                return;
            }

            var customerIds = _customers.CheckedItems
                .OfType<CustomerChoice>()
                .Select(choice => choice.Customer.Id)
                .ToList();

            Request = new SaveRetentionActionDto(
                _name.Text.Trim(),
                _segment.Text.Trim(),
                _targetDescription.Text.Trim(),
                scope,
                branchId,
                customerIds,
                _source.Text.Trim(),
                _planned.Text.Trim(),
                _start.Value.Date,
                _due.Value.Date,
                _responsible.Text.Trim(),
                _outcome.Text.Trim());
            DialogResult = DialogResult.OK;
            Close();
        }

        private sealed record CustomerChoice(RetentionCustomerDto Customer)
        {
            public override string ToString() => string.IsNullOrWhiteSpace(Customer.Email)
                ? Customer.Name
                : $"{Customer.Name} · {Customer.Email}";
        }
    }

    /// <summary>Move a retention plan along its lifecycle with an audit note.</summary>
    private sealed class RetentionStatusDialog : Form
    {
        private const int DialogWidth = 480;

        private readonly ComboBox _status = new SelectBox();
        private readonly TextBox _note = new()
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical
        };

        public RetentionStatusDialog(string currentStatus, bool owner)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();

            ClientSize = new Size(DialogWidth, 372);
            Text = "Change retention status";

            Controls.Add(DialogChrome.CreateHeader(
                this,
                "Change status",
                $"Current status: {currentStatus}. Every change is recorded in the audit history.",
                DialogWidth));

            const int inner = DialogWidth - DialogChrome.Pad * 2;
            var top = DialogChrome.HeaderHeight + 16;

            _status.Items.AddRange(owner
                ? ["In progress", "Completed", "Cancelled"]
                : ["In progress", "Completed"]);
            _status.SelectedIndex = 0;
            Controls.AddRange(MakeField("New status", _status,
                new Point(DialogChrome.Pad, top), inner));
            top += 82;

            var label = new Label
            {
                Text = "Note (required to complete)",
                Font = new Font("Segoe UI Semibold", 9F),
                ForeColor = DialogChrome.TitleColor,
                BackColor = Color.Transparent,
                Location = new Point(DialogChrome.Pad, top),
                Size = new Size(inner, 18)
            };
            var frame = new Panel
            {
                BackColor = Color.White,
                Location = new Point(DialogChrome.Pad, top + 22),
                Size = new Size(inner, 78)
            };
            frame.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(208, 213, 221));
                e.Graphics.DrawRectangle(pen, 0, 0, frame.Width - 1, frame.Height - 1);
            };
            _note.BorderStyle = BorderStyle.None;
            _note.Font = new Font("Segoe UI", 10F);
            _note.SetBounds(8, 8, inner - 16, 62);
            frame.Controls.Add(_note);
            top += 110;

            var save = new DialogButton("Save status", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 120, top),
                Size = new Size(120, DialogChrome.ButtonHeight)
            };
            save.Click += (_, _) => Save();

            var cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(save.Left - 12 - 96, top),
                Size = new Size(96, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange([label, frame, cancel, save]);
            CancelButton = cancel;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
        }

        public string Status => _status.SelectedIndex switch
        {
            1 => "Completed",
            2 => "Cancelled",
            _ => "InProgress"
        };

        public string? Note => _note.Text.Trim().Length == 0 ? null : _note.Text.Trim();

        private void Save()
        {
            if (Status == "Completed" && Note is null)
            {
                MessageBox.Show(this, "Record an outcome note before completing the action.",
                    "Retention status");
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>
    /// Create or edit a company selling-price promotion. Every input lives in this card, so the
    /// promotions page stays one clean list instead of a table with a scattered form under it.
    /// Saving keeps the card open and shows the API's message if the server rejects the values.
    /// </summary>
    private sealed class PromotionDialog : Form
    {
        private const int DialogWidth = 780;

        private readonly Func<SavePromotionDto, Task<string?>> _saveAsync;
        private readonly TextBox _name = new();
        private readonly TextBox _notes = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
        private readonly ComboBox _scope = new SelectBox();
        private readonly ComboBox _branch = new SelectBox();
        private readonly ComboBox _product = new SelectBox();
        private readonly ComboBox _discountType = new SelectBox();
        private readonly TextBox _value = new();
        private readonly ComboBox _eligibility = new SelectBox();
        private readonly ComboBox _state = new SelectBox();
        private readonly DateField _from = new();
        private readonly DateField _to = new();
        private readonly Label _error = new();
        private readonly DialogButton _save;
        private readonly DialogButton _cancel;

        public PromotionDialog(
            PromotionDto? existing,
            IReadOnlyList<OwnerBranchOption> branches,
            IReadOnlyList<PromotionProductDto> products,
            Func<SavePromotionDto, Task<string?>> saveAsync)
        {
            _saveAsync = saveAsync;

            DialogChrome.Prepare(this);
            SuspendLayout();

            const int left = DialogChrome.Pad;
            const int inner = DialogWidth - DialogChrome.Pad * 2;

            _name.MaxLength = 120;
            _notes.MaxLength = 500;
            _value.MaxLength = 16;

            _scope.Items.AddRange(["Company", "Branch"]);
            _scope.SelectedIndex = 0;
            _scope.SelectedIndexChanged += (_, _) =>
                _branch.Enabled = _scope.SelectedIndex == 1;

            _branch.Items.Add(new OwnerBranchOption(null, "Choose a branch"));
            foreach (var branch in branches)
                _branch.Items.Add(branch);
            _branch.SelectedIndex = 0;
            _branch.Enabled = false;

            _product.Items.Add(new PromotionProductOption(null, "Whole catalog"));
            foreach (var product in products)
                _product.Items.Add(new PromotionProductOption(
                    product.Id, $"{product.Sku} · {product.Name}"));
            _product.SelectedIndex = 0;

            _discountType.Items.AddRange(["Percent", "Amount"]);
            _discountType.SelectedIndex = 0;
            _eligibility.Items.AddRange(["All customers", "Loyalty members"]);
            _eligibility.SelectedIndex = 0;
            _state.Items.AddRange(["Active", "Inactive"]);
            _state.SelectedIndex = 0;

            var fields = new List<Control>();
            var y = DialogChrome.HeaderHeight + 16;

            fields.AddRange(MakeField("Promotion name", _name, new Point(left, y), 400));
            fields.AddRange(MakeField("Scope", _scope, new Point(left + 420, y), 130));
            fields.AddRange(MakeField("Branch", _branch, new Point(left + 566, y), 166));
            y += 82;

            fields.AddRange(MakeField("Applies to", _product, new Point(left, y), 400));
            fields.AddRange(MakeField("Discount type", _discountType, new Point(left + 420, y), 130));
            fields.AddRange(MakeField("Value", _value, new Point(left + 566, y), 166));
            y += 82;

            fields.AddRange(MakeField("Effective from", _from, new Point(left, y), 220));
            fields.AddRange(MakeField("Effective to", _to, new Point(left + 240, y), 220));
            fields.AddRange(MakeField("Status", _state, new Point(left + 480, y), 170));
            y += 82;

            fields.AddRange(MakeField("Eligibility", _eligibility, new Point(left, y), 350));
            y += 82;

            fields.AddRange(MakeField("Notes (optional)", _notes, new Point(left, y), inner, 64));
            y += 94;

            var errorTop = y + 2;
            var buttonTop = errorTop + 32 + 8;
            ClientSize = new Size(
                DialogWidth, buttonTop + DialogChrome.ButtonHeight + DialogChrome.Pad);

            _error.Font = DialogChrome.SubtitleFont;
            _error.ForeColor = Color.FromArgb(185, 28, 28);
            _error.BackColor = Color.Transparent;
            _error.AutoSize = false;
            _error.TextAlign = ContentAlignment.TopLeft;
            _error.Location = new Point(left, errorTop);
            _error.Size = new Size(inner, 32);

            _save = new DialogButton(existing is null ? "Create promotion" : "Save changes", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 160, buttonTop),
                Size = new Size(160, DialogChrome.ButtonHeight)
            };
            _save.Click += async (_, _) => await SubmitAsync();

            _cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(_save.Left - 12 - 100, buttonTop),
                Size = new Size(100, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Text = existing is null ? "New promotion" : "Edit promotion";
            Controls.Add(DialogChrome.CreateHeader(
                this,
                existing is null ? "New promotion" : $"Edit {existing.Name}",
                "A company or branch selling-price promotion. Catalog prices stay in Inventory/Purchasing.",
                DialogWidth));
            Controls.AddRange([.. fields, _error, _cancel, _save]);

            AcceptButton = _save;
            CancelButton = _cancel;

            if (existing is not null)
            {
                _name.Text = existing.Name;
                _notes.Text = existing.Description;
                _scope.SelectedIndex = existing.Scope == "Branch" ? 1 : 0;
                SelectOwnerBranch(_branch, existing.BranchId);
                SelectProduct(existing.ProductId);
                _discountType.SelectedIndex = existing.DiscountType == "Amount" ? 1 : 0;
                _value.Text = existing.DiscountValue.ToString("0.##");
                _eligibility.SelectedIndex = existing.Eligibility == "LoyaltyMembers" ? 1 : 0;
                _state.SelectedIndex = existing.IsActive ? 0 : 1;
                _from.Value = existing.EffectiveFromUtc.ToLocalTime().Date;
                _to.Value = existing.EffectiveToUtc.ToLocalTime().Date;
            }
            else
            {
                _from.Value = DateTime.Today;
                _to.Value = DateTime.Today.AddDays(14);
            }

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            _name.Focus();
        }

        private void SelectProduct(Guid? productId)
        {
            for (var i = 0; i < _product.Items.Count; i++)
            {
                if (_product.Items[i] is PromotionProductOption option && option.Id == productId)
                {
                    _product.SelectedIndex = i;
                    return;
                }
            }

            _product.SelectedIndex = 0;
        }

        private async Task SubmitAsync()
        {
            _error.Text = string.Empty;

            var name = _name.Text.Trim();
            if (name.Length < 3)
            {
                _error.Text = "Enter a promotion name of at least 3 characters.";
                _name.Focus();
                return;
            }

            if (!decimal.TryParse(_value.Text.Trim(), out var discount) || discount <= 0)
            {
                _error.Text = "Enter a discount value greater than zero.";
                _value.Focus();
                return;
            }

            var scope = _scope.SelectedIndex == 1 ? "Branch" : "Company";
            var branchId = scope == "Branch"
                ? (_branch.SelectedItem as OwnerBranchOption)?.Id
                : null;
            if (scope == "Branch" && branchId is null)
            {
                _error.Text = "Choose the branch this promotion applies to.";
                _branch.Focus();
                return;
            }

            var discountType = _discountType.SelectedIndex == 1 ? "Amount" : "Percent";
            if (discountType == "Percent" && discount > 100)
            {
                _error.Text = "A percentage discount cannot exceed 100.";
                _value.Focus();
                return;
            }

            if (_to.Value.Date < _from.Value.Date)
            {
                _error.Text = "The end date cannot be before the start date.";
                return;
            }

            var request = new SavePromotionDto(
                name,
                _notes.Text.Trim(),
                scope,
                branchId,
                (_product.SelectedItem as PromotionProductOption)?.Id,
                discountType,
                discount,
                _eligibility.SelectedIndex == 1 ? "LoyaltyMembers" : "AllCustomers",
                DateTime.SpecifyKind(_from.Value.Date, DateTimeKind.Local).ToUniversalTime(),
                DateTime.SpecifyKind(_to.Value.Date.AddDays(1).AddSeconds(-1), DateTimeKind.Local)
                    .ToUniversalTime(),
                _state.SelectedIndex == 0);

            _save.Enabled = false;
            _cancel.Enabled = false;
            try
            {
                var error = await _saveAsync(request);
                if (error is null)
                {
                    DialogResult = DialogResult.OK;
                    Close();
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
    /// One CRM graph: a titled mini bar chart with a primary and a secondary series. Clicking it
    /// selects the graph, which fills the underlying records table.
    /// </summary>
    private sealed class InsightChart : Control
    {
        private CrmChartDto? _chart;
        private bool _selected;

        public InsightChart()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public event EventHandler<string>? ChartSelected;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public CrmChartDto? Chart
        {
            get => _chart;
            set
            {
                _chart = value;
                AccessibleName = value?.Title ?? "CRM graph";
                Invalidate();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Selected
        {
            get => _selected;
            set
            {
                _selected = value;
                Invalidate();
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (_chart is not null)
                ChartSelected?.Invoke(this, _chart.Key);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            var scale = DeviceDpi / 96f;
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = RoundedRectangle(bounds, 7f * scale))
            using (var fill = new SolidBrush(Palette.BackgroundSecondary.Color))
            using (var pen = new Pen(_selected ? Palette.Primary.Color : BrandTints.powderBlue.Color,
                       _selected ? 2f : 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            var pad = (int)Math.Round(10 * scale);
            var textWidth = Width - pad * 2;

            if (_chart is null)
            {
                TextRenderer.DrawText(
                    g,
                    "No graph data yet",
                    Font,
                    new Rectangle(pad, pad, textWidth, Height - pad * 2),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            var titleFont = new Font("Segoe UI Semibold", 9F);
            var smallFont = new Font("Segoe UI", 7.5F);
            try
            {
                TextRenderer.DrawText(
                    g, _chart.Title, titleFont,
                    new Rectangle(pad, pad, textWidth, 18),
                    Palette.TextPrimary.Color,
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);

                TextRenderer.DrawText(
                    g, _chart.Subtitle, smallFont,
                    new Rectangle(pad, pad + 18, textWidth, 16),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);

                var points = _chart.Points;
                if (points.Count == 0)
                {
                    TextRenderer.DrawText(
                        g, "No records in this period", smallFont,
                        new Rectangle(pad, 48, textWidth, 30),
                        Palette.TextSecondary.Color,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                    return;
                }

                var max = points.Max(point => Math.Max(point.Primary, point.Secondary));
                if (max <= 0)
                    max = 1;

                var top = pad + 40;
                var available = Math.Max(20, Height - top - pad - 4);
                var rowHeight = Math.Max(12, available / Math.Max(1, points.Count));
                var labelWidth = (int)Math.Round(textWidth * 0.36);
                var barLeft = pad + labelWidth + 4;
                var barWidth = Math.Max(6, Width - barLeft - pad);

                for (var i = 0; i < points.Count; i++)
                {
                    var point = points[i];
                    var rowTop = top + i * rowHeight;
                    TextRenderer.DrawText(
                        g, point.Label, smallFont,
                        new Rectangle(pad, rowTop, labelWidth, rowHeight),
                        Palette.TextPrimary.Color,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                        TextFormatFlags.EndEllipsis);

                    var primaryWidth = (int)Math.Round(
                        barWidth * (double)Math.Max(0, point.Primary) / (double)max);
                    var barHeight = Math.Max(3, (int)Math.Round(rowHeight * 0.52));
                    var barTop = rowTop + (rowHeight - barHeight) / 2;
                    using (var fill = new SolidBrush(Palette.Primary.Color))
                        g.FillRectangle(fill, barLeft, barTop, primaryWidth, barHeight);

                    if (point.Secondary > 0)
                    {
                        var secondaryWidth = (int)Math.Round(
                            barWidth * (double)point.Secondary / (double)max);
                        using var marker = new Pen(Color.FromArgb(120, 30, 64, 175), 1.5f);
                        g.DrawLine(marker, barLeft + secondaryWidth, barTop - 1,
                            barLeft + secondaryWidth, barTop + barHeight + 1);
                    }
                }
            }
            finally
            {
                titleFont.Dispose();
                smallFont.Dispose();
            }
        }
    }
}
