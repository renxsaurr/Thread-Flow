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
                "Approving applies the change; rejecting changes nothing.",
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

    /// <summary>
    /// The source records behind one branch row of the business performance comparison. The page
    /// builds and styles the table, so the drill-down uses the workspace's own grid look.
    /// </summary>
    private sealed class CompanyRecordsDialog : Form
    {
        private const int DialogWidth = 980;
        private const int DialogHeight = 560;

        public CompanyRecordsDialog(string subtitle, DataGridView grid)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();

            const int inner = DialogWidth - DialogChrome.Pad * 2;
            var gridTop = DialogChrome.HeaderHeight + 16;
            var buttonTop = DialogHeight - DialogChrome.Pad - DialogChrome.ButtonHeight;

            ClientSize = new Size(DialogWidth, DialogHeight);
            Text = "Branch records";

            Controls.Add(DialogChrome.CreateHeader(
                this,
                "Source records",
                subtitle,
                DialogWidth));

            grid.Location = new Point(DialogChrome.Pad, gridTop);
            grid.Size = new Size(inner, Math.Max(120, buttonTop - gridTop - 16));
            grid.Anchor =
                AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(grid);

            var close = new DialogButton("Close", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 110, buttonTop),
                Size = new Size(110, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(close);
            CancelButton = close;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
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
        private readonly bool _supportsBranches;

        public RetentionActionDialog(
            RetentionActionDto? existing,
            string suggestedInsight,
            IReadOnlyList<RetentionCustomerDto> customers,
            IReadOnlyList<OwnerBranchOption> branches,
            bool supportsBranches,
            bool ownerCanEdit,
            Guid? defaultBranchId = null)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();
            _supportsBranches = supportsBranches;

            const int left = DialogChrome.Pad;
            const int inner = DialogWidth - DialogChrome.Pad * 2;
            const int footerTopPadding = 16;
            const int footerHeight = DialogChrome.ButtonHeight + 24 + footerTopPadding;

            Text = existing is null ? "New retention action" : "Edit retention action";

            Controls.Add(DialogChrome.CreateHeader(
                this,
                existing is null ? "New retention action" : $"Edit {existing.Name}",
                "Built from a CRM insight. Follow-ups are recorded, not sent.",
                DialogWidth));

            // Everything between the header and the footer scrolls, so the card can never grow
            // past the screen and the Cancel/Save actions always stay in reach.
            var body = new Panel
            {
                BackColor = Color.White,
                Location = new Point(0, DialogChrome.HeaderHeight),
                AutoScroll = true
            };

            var y = 8;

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

            body.Controls.AddRange(MakeField("Action name", _name, new Point(left, y),
                supportsBranches ? 356 : inner));
            if (supportsBranches)
            {
                body.Controls.AddRange(MakeField("Scope", _scope, new Point(left + 376, y), 130));
                body.Controls.AddRange(MakeField("Branch", _branch, new Point(left + 526, y), 186));
            }
            y += 82;

            body.Controls.AddRange(MakeField("Target segment", _segment, new Point(left, y), 400));
            body.Controls.AddRange(MakeField("Responsible person or team", _responsible,
                new Point(left + 420, y), 292));
            y += 82;

            body.Controls.AddRange(MakeField("Target customers (optional description)", _targetDescription,
                new Point(left, y), inner));
            y += 82;

            body.Controls.AddRange(MakeField("Source insight / reason", _source, new Point(left, y), 326, 74));
            body.Controls.AddRange(MakeField("Planned action", _planned, new Point(left + 346, y), 326, 74));
            y += 104;

            body.Controls.AddRange(MakeField("Start date", _start, new Point(left, y), 220));
            body.Controls.AddRange(MakeField("Due date", _due, new Point(left + 240, y), 220));
            y += 82;

            _customers.CheckOnClick = true;
            _customers.Font = new Font("Segoe UI", 9F);
            _customers.BorderStyle = BorderStyle.None;
            _customers.BackColor = Color.White;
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
                Size = new Size(inner, 120)
            };
            customerFrame.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(208, 213, 221));
                e.Graphics.DrawRectangle(pen, 0, 0, customerFrame.Width - 1, customerFrame.Height - 1);
            };
            _customers.SetBounds(8, 6, inner - 16, 106);
            customerFrame.Controls.Add(_customers);
            body.Controls.AddRange([customerLabel, customerFrame]);
            y += 20 + 120 + 12;

            body.Controls.AddRange(MakeField("Outcome notes (optional)", _outcome,
                new Point(left, y), inner, 90));
            y += 22 + 90;
            // Use a real trailing child control so the AutoScroll panel preserves a clear gap
            // below Outcome notes when the user scrolls to the bottom of the dialog.
            body.Controls.Add(new Panel
            {
                BackColor = Color.Transparent,
                Location = new Point(left, y),
                Size = new Size(1, 48)
            });
            y += 48;

            var contentHeight = y;
            var owner = Form.ActiveForm;
            var workingArea = owner is null
                ? Screen.PrimaryScreen!.WorkingArea
                : Screen.FromControl(owner).WorkingArea;
            // Screen.WorkingArea is reported in device pixels, while the dialog's hand-built
            // layout values are 96-DPI logical pixels and are scaled by WinForms afterward.
            // Convert the usable screen height before calculating the scroll viewport, or at
            // 125%/150% DPI the form itself grows beyond the taskbar and hides its footer.
            var dpi = owner?.DeviceDpi ?? DeviceDpi;
            var scale = Math.Max(1.0, dpi / 96.0);
            var available = Math.Max(
                80,
                (int)Math.Floor(workingArea.Height / scale) - 64 - DialogChrome.HeaderHeight - footerHeight);
            body.Size = new Size(DialogWidth, Math.Min(contentHeight, available));
            body.AutoScrollMinSize = new Size(0, contentHeight);
            ClientSize = new Size(
                DialogWidth, DialogChrome.HeaderHeight + body.Size.Height + footerHeight);

            Controls.Add(body);
            Controls.Add(DialogChrome.CreateDivider(
                DialogWidth, DialogChrome.HeaderHeight + body.Size.Height));

            var buttonTop = ClientSize.Height - DialogChrome.Pad - DialogChrome.ButtonHeight;
            var save = new DialogButton(existing is null ? "Create action" : "Save changes", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 140, buttonTop),
                Size = new Size(140, DialogChrome.ButtonHeight)
            };
            save.Click += (_, _) => Save();

            var cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(save.Left - 12 - 100, buttonTop),
                Size = new Size(100, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange([cancel, save]);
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
                _scope.SelectedIndex = supportsBranches && existing.Scope == "Branch" ? 1 : 0;
                if (supportsBranches)
                    SelectOwnerBranch(_branch, existing.BranchId);
                _start.Value = existing.StartDateUtc.Date;
                _due.Value = existing.DueDateUtc.Date;
            }
            else
            {
                _source.Text = suggestedInsight;
                _start.Value = DateTime.Today;
                _due.Value = DateTime.Today.AddDays(14);
                if (supportsBranches && defaultBranchId is { } branchId)
                {
                    _scope.SelectedIndex = 1;
                    SelectOwnerBranch(_branch, branchId);
                }
            }

            if (!ownerCanEdit)
                save.Enabled = false;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            body.ScrollControlIntoView(_name);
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

            var scope = _supportsBranches && _scope.SelectedIndex == 1 ? "Branch" : "Company";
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
                $"Current: {currentStatus}. Changes are recorded in the audit history.",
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
        private readonly bool _branchPromotionsEnabled;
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
            bool branchPromotionsEnabled,
            IReadOnlyList<OwnerBranchOption> branches,
            IReadOnlyList<PromotionProductDto> products,
            Func<SavePromotionDto, Task<string?>> saveAsync)
        {
            _saveAsync = saveAsync;
            _branchPromotionsEnabled = branchPromotionsEnabled;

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

            if (_branchPromotionsEnabled)
            {
                fields.AddRange(MakeField("Promotion name", _name, new Point(left, y), 400));
                fields.AddRange(MakeField("Scope", _scope, new Point(left + 420, y), 130));
                fields.AddRange(MakeField("Branch", _branch, new Point(left + 566, y), 166));
            }
            else
            {
                fields.AddRange(MakeField("Promotion name", _name, new Point(left, y), inner));
            }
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
                _branchPromotionsEnabled
                    ? "A company or branch selling-price promotion. Catalog prices stay in Inventory/Purchasing."
                    : "A company-wide selling-price promotion. Catalog prices stay in Inventory/Purchasing.",
                DialogWidth));
            Controls.AddRange([.. fields, _error, _cancel, _save]);

            AcceptButton = _save;
            CancelButton = _cancel;

            if (existing is not null)
            {
                _name.Text = existing.Name;
                _notes.Text = existing.Description;
                if (_branchPromotionsEnabled)
                {
                    _scope.SelectedIndex = existing.Scope == "Branch" ? 1 : 0;
                    SelectOwnerBranch(_branch, existing.BranchId);
                }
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

            var scope = _branchPromotionsEnabled && _scope.SelectedIndex == 1 ? "Branch" : "Company";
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
    /// The top-right view switch. It follows the same segmented control pattern as the Sales
    /// workspace: one outlined field, one blue selection, click or arrow keys to change it.
    /// </summary>
    private sealed class InsightsViewSwitch : Control
    {
        private readonly List<string> _items = ["Insights", "Charts"];
        private int _selectedIndex;
        private int _hoverIndex = -1;

        public InsightsViewSwitch()
        {
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.RadioButton;
            Font = PrimaryButtonFont;

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }

        public event EventHandler? SelectedIndexChanged;

        public void SetItems(params string[] items)
        {
            if (items.Length == 0)
                return;

            _items.Clear();
            _items.AddRange(items);
            Invalidate();
        }

        [DefaultValue(0)]
        public int SelectedIndex
        {
            get => _selectedIndex;
            set
            {
                if (value < 0 || value >= _items.Count || value == _selectedIndex)
                    return;

                _selectedIndex = value;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private Rectangle InnerBounds()
        {
            var inset = (int)Math.Round(3 * DeviceDpi / 96f);
            return Rectangle.Inflate(new Rectangle(0, 0, Width - 1, Height - 1), -inset, -inset);
        }

        private Rectangle SegmentBounds(int index)
        {
            var inner = InnerBounds();
            var width = inner.Width / _items.Count;
            var left = inner.Left + index * width;
            var right = index == _items.Count - 1 ? inner.Right : left + width;
            return new Rectangle(left, inner.Top, right - left, inner.Height);
        }

        private int SegmentAt(Point point) => Enumerable.Range(0, _items.Count)
            .FirstOrDefault(index => SegmentBounds(index).Contains(point), -1);

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var hover = SegmentAt(e.Location);
            if (hover != _hoverIndex)
            {
                _hoverIndex = hover;
                Invalidate();
            }

            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left)
            {
                var index = SegmentAt(e.Location);
                if (index >= 0)
                    SelectedIndex = index;
            }

            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Left or Keys.Right)
            {
                var next = Math.Clamp(_selectedIndex + (e.KeyCode == Keys.Right ? 1 : -1),
                    0, _items.Count - 1);
                SelectedIndex = next;
                e.Handled = true;
            }

            base.OnKeyDown(e);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var scale = DeviceDpi / 96f;
            var radius = Math.Max(2, (int)Math.Round(8 * scale));
            using (var path = RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), radius))
            using (var fill = new SolidBrush(Palette.BackgroundSecondary.Color))
            using (var pen = new Pen(
                       Focused && ShowFocusCues ? Palette.Primary.Color : BrandTints.powderBlue.Color,
                       1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

            for (var i = 0; i < _items.Count; i++)
            {
                var segment = SegmentBounds(i);
                var selected = i == _selectedIndex;
                if (selected || i == _hoverIndex)
                {
                    using var path = RoundedRectangle(segment, Math.Max(2, radius - 2));
                    using var fill = new SolidBrush(selected
                        ? Palette.Primary.Color
                        : Color.FromArgb(236, 242, 252));
                    g.FillPath(fill, path);
                }

                TextRenderer.DrawText(
                    g, _items[i],
                    selected ? PrimaryButtonFont : SecondaryButtonFont,
                    segment,
                    selected ? Color.White : Palette.TextPrimary.Color,
                    flags);
            }
        }
    }

    /// <summary>
    /// CRM graph control. It draws several chart styles with GDI+ and opens the underlying records
    /// when a chart is selected.
    /// </summary>
    /// <summary>White-backed scrollbar painted over the themed native scrollbar gutter.</summary>
    private sealed class ChartsScrollGutter : Control
    {
        private int _viewportHeight;
        private int _contentHeight;
        private int _scrollOffset;
        private bool _dragging;
        private int _dragStartY;
        private int _dragStartOffset;

        public ChartsScrollGutter()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.ScrollBar;
        }

        public event EventHandler<int>? ScrollRequested;

        public void UpdateScrollMetrics(int viewportHeight, int contentHeight, int offset)
        {
            _viewportHeight = Math.Max(0, viewportHeight);
            _contentHeight = Math.Max(0, contentHeight);
            _scrollOffset = Math.Clamp(offset, 0, Math.Max(0, _contentHeight - _viewportHeight));
            AccessibleName = _contentHeight > _viewportHeight
                ? "Charts vertical scrollbar"
                : "Charts scrollbar";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            if (_contentHeight <= _viewportHeight || Height <= 0)
                return;

            var scale = DeviceDpi / 96f;
            var thumbHeight = Math.Clamp(
                (int)Math.Round((double)Height * _viewportHeight / _contentHeight),
                (int)Math.Round(34 * scale),
                Height);
            var maxOffset = Math.Max(1, _contentHeight - _viewportHeight);
            var travel = Math.Max(0, Height - thumbHeight);
            var thumbTop = (int)Math.Round((double)travel * _scrollOffset / maxOffset);
            var thumbWidth = Math.Max(5, (int)Math.Round(7 * scale));
            var thumb = new Rectangle((Width - thumbWidth) / 2, thumbTop, thumbWidth, thumbHeight);

            using var brush = new SolidBrush(Color.FromArgb(151, 177, 235));
            using var path = RoundedRectangle(
                new RectangleF(thumb.X, thumb.Y, thumb.Width, thumb.Height), thumbWidth / 2f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPath(brush, path);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _contentHeight <= _viewportHeight)
                return;

            var thumb = GetThumbBounds();
            if (thumb.Contains(e.Location))
            {
                _dragging = true;
                _dragStartY = e.Y;
                _dragStartOffset = _scrollOffset;
                Capture = true;
                Cursor = Cursors.SizeNS;
                return;
            }

            var amount = Math.Max(1, _viewportHeight - 48);
            RequestScroll(_scrollOffset + (e.Y < thumb.Top ? -amount : amount));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging)
                return;

            var thumb = GetThumbBounds();
            var travel = Math.Max(1, Height - thumb.Height);
            var maxOffset = Math.Max(1, _contentHeight - _viewportHeight);
            var nextTop = Math.Clamp(thumb.Top + e.Y - _dragStartY, 0, travel);
            RequestScroll(_dragStartOffset + (int)Math.Round((double)nextTop / travel * maxOffset));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            Capture = false;
            Cursor = Cursors.Hand;
        }

        private Rectangle GetThumbBounds()
        {
            if (_contentHeight <= _viewportHeight || Height <= 0)
                return Rectangle.Empty;

            var scale = DeviceDpi / 96f;
            var thumbHeight = Math.Clamp(
                (int)Math.Round((double)Height * _viewportHeight / _contentHeight),
                (int)Math.Round(34 * scale),
                Height);
            var travel = Math.Max(0, Height - thumbHeight);
            var maxOffset = Math.Max(1, _contentHeight - _viewportHeight);
            var top = (int)Math.Round((double)travel * _scrollOffset / maxOffset);
            var thumbWidth = Math.Max(5, (int)Math.Round(7 * scale));
            return new Rectangle((Width - thumbWidth) / 2, top, thumbWidth, thumbHeight);
        }

        private void RequestScroll(int offset) =>
            ScrollRequested?.Invoke(this,
                Math.Clamp(offset, 0, Math.Max(0, _contentHeight - _viewportHeight)));
    }

    private sealed class BiChartControl : Control
    {
        private static readonly Color SecondaryBarColor = Color.FromArgb(129, 158, 240);

        private CrmChartDto? _chart;
        private bool _selected;

        public BiChartControl()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            Cursor = Cursors.Hand;
            TabStop = true;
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
                AccessibleName = value is null ? "CRM graph" : $"CRM graph: {value.Title}";
                Invalidate();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value)
                    return;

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

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter && _chart is not null)
            {
                ChartSelected?.Invoke(this, _chart.Key);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            var scale = DeviceDpi / 96f;
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = RoundedRectangle(bounds, 8f * scale))
            using (var fill = new SolidBrush(Palette.BackgroundSecondary.Color))
            using (var pen = new Pen(
                       _selected ? Palette.Primary.Color : BrandTints.powderBlue.Color,
                       _selected ? 2f : 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            var pad = (int)Math.Round(24 * scale);
            var textWidth = Math.Max(1, Width - pad * 2);

            using var titleFont = new Font("Segoe UI Semibold", 13F);
            using var bodyFont = new Font("Segoe UI", 10F);
            using var groupFont = new Font("Segoe UI Semibold", 10F);
            using var tickFont = new Font("Segoe UI", 10F);
            using var valueFont = new Font("Segoe UI Semibold", 11F);
            using var tinyFont = new Font("Segoe UI", 9.5F);

            if (_chart is null)
            {
                DrawCentered(g, "Load insights to see this graph.", bodyFont, pad);
                return;
            }

            var titleHeight = MeasureHeight(_chart.Title, titleFont, textWidth, 2);
            TextRenderer.DrawText(
                g, _chart.Title, titleFont,
                new Rectangle(pad, pad, textWidth, titleHeight),
                Palette.TextPrimary.Color,
                TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var y = pad + titleHeight + (int)Math.Round(6 * scale);

            if (!string.IsNullOrWhiteSpace(_chart.Subtitle))
            {
                var subtitleHeight = MeasureHeight(_chart.Subtitle, tinyFont, textWidth, 2);
                TextRenderer.DrawText(
                    g, _chart.Subtitle, tinyFont,
                    new Rectangle(pad, y, textWidth, subtitleHeight),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                y += subtitleHeight + (int)Math.Round(8 * scale);
            }

            var chartKind = _chart.Key switch
            {
                "new-customers" => "line",
                "first-time" => "donut",
                "loyalty-points" => "stacked-columns",
                "interactions" => "grouped-columns",
                _ => _chart.Kind
            };
            var points = string.Equals(_chart.Key, "interactions", StringComparison.OrdinalIgnoreCase)
                ? _chart.Points.Select(point => point with
                    { Primary = Math.Max(0m, point.Primary - point.Secondary) }).ToList()
                : _chart.Points;
            if (points.Count == 0)
            {
                DrawCentered(g, "No records in this period.", bodyFont, pad);
                return;
            }

            var twoSeries = string.Equals(chartKind, "stacked-columns", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(chartKind, "grouped-columns", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(_chart.SecondaryLabel) &&
                 !string.Equals(chartKind, "distribution", StringComparison.OrdinalIgnoreCase));
            // Only a real two-series comparison gets a legend; a single series is named in the title.
            if (twoSeries)
            {
                var swatch = (int)Math.Round(10 * scale);
                var gap = (int)Math.Round(24 * scale);
                var x = pad;
                foreach (var item in new (Color Color, string Label)[]
                         {
                             (Palette.Primary.Color,
                                 _chart.Key == "interactions" ? "Open" : _chart.PrimaryLabel),
                             (SecondaryBarColor, _chart.SecondaryLabel)
                         })
                {
                    using (var brush = new SolidBrush(item.Color))
                        g.FillRectangle(brush, x, y + 3, swatch, swatch);
                    var labelWidth = Math.Max(80, textWidth / 3 - swatch - 8);
                    TextRenderer.DrawText(
                        g, item.Label, tinyFont,
                        new Rectangle(x + swatch + 8, y, labelWidth, Math.Max(tinyFont.Height + 4, swatch + 8)),
                        Palette.TextSecondary.Color,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                        TextFormatFlags.EndEllipsis);
                    x += swatch + 8 + labelWidth + gap;
                }

                y += Math.Max(tinyFont.Height + 4, swatch) + (int)Math.Round(16 * scale);
            }

            var plot = new Rectangle(
                pad, y + (int)Math.Round(6 * scale), textWidth,
                Math.Max((int)Math.Round(48 * scale), Height - y - pad - (int)Math.Round(12 * scale)));
            var format = _chart.ValueFormat;

            if (string.Equals(chartKind, "distribution", StringComparison.OrdinalIgnoreCase))
            {
                DrawDistribution(g, plot, points, groupFont, tickFont, valueFont, tinyFont, scale);
            }
            else if (string.Equals(chartKind, "line", StringComparison.OrdinalIgnoreCase))
            {
                DrawLineSeries(g, plot, points, tickFont, valueFont, tinyFont, format, scale);
            }
            else if (string.Equals(chartKind, "donut", StringComparison.OrdinalIgnoreCase))
            {
                DrawDonut(g, plot, points, tickFont, valueFont, tinyFont, format, scale);
            }
            else if (string.Equals(chartKind, "stacked-columns", StringComparison.OrdinalIgnoreCase))
            {
                DrawStackedColumns(g, plot, points, tickFont, tinyFont, format, scale);
            }
            else if (string.Equals(chartKind, "grouped-columns", StringComparison.OrdinalIgnoreCase))
            {
                DrawCategories(g, plot, points, true, tickFont, valueFont, tinyFont, format, scale);
            }
            else if (string.Equals(chartKind, "time", StringComparison.OrdinalIgnoreCase))
            {
                DrawTimeSeries(g, plot, points, twoSeries, tickFont, valueFont, format, scale);
            }
            else
            {
                DrawCategories(g, plot, points, twoSeries, tickFont, valueFont, tinyFont, format, scale);
            }
        }

        private static void DrawLineSeries(
            Graphics g,
            Rectangle plot,
            IReadOnlyList<CrmSeriesPointDto> points,
            Font tickFont,
            Font valueFont,
            Font tinyFont,
            string format,
            float scale)
        {
            var max = points.Max(point => Math.Max(0m, point.Primary));
            if (max <= 0)
            {
                TextRenderer.DrawText(g, "No customer profiles in this period.", tickFont, plot,
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            var axisWidth = (int)Math.Round(42 * scale);
            var dateHeight = tickFont.Height + (int)Math.Round(5 * scale);
            var plotArea = Rectangle.FromLTRB(
                plot.Left + axisWidth, plot.Top + valueFont.Height + (int)Math.Round(8 * scale),
                plot.Right, plot.Bottom - dateHeight - (int)Math.Round(8 * scale));
            if (plotArea.Width <= 0 || plotArea.Height <= 0)
                return;

            using var gridPen = new Pen(Color.FromArgb(231, 235, 243));
            using var linePen = new Pen(Palette.Primary.Color, Math.Max(2f, 2.5f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            var maxLabel = FormatValue(max, format);
            var midLabel = FormatValue(max / 2m, format);
            foreach (var fraction in new[] { 0f, 0.5f, 1f })
            {
                var y = plotArea.Bottom - plotArea.Height * fraction;
                g.DrawLine(gridPen, plotArea.Left, y, plotArea.Right, y);
                var value = fraction switch
                {
                    0f => "0",
                    0.5f => midLabel,
                    _ => maxLabel
                };
                TextRenderer.DrawText(g, value, tinyFont,
                    new Rectangle(plot.Left, (int)y - tinyFont.Height / 2, axisWidth - 6, tinyFont.Height + 2),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }

            var coordinates = new PointF[points.Count];
            for (var i = 0; i < points.Count; i++)
            {
                var x = points.Count == 1
                    ? plotArea.Left + plotArea.Width / 2f
                    : plotArea.Left + plotArea.Width * i / (points.Count - 1f);
                var y = plotArea.Bottom - plotArea.Height * (float)(points[i].Primary / max);
                coordinates[i] = new PointF(x, y);
            }

            if (coordinates.Length > 1)
                g.DrawLines(linePen, coordinates);

            var markerSize = Math.Max(5f, 7f * scale);
            using var markerBrush = new SolidBrush(Palette.Primary.Color);
            using var markerOutline = new Pen(Color.White, Math.Max(1f, scale));
            foreach (var point in coordinates)
            {
                var marker = new RectangleF(point.X - markerSize / 2, point.Y - markerSize / 2,
                    markerSize, markerSize);
                g.FillEllipse(markerBrush, marker);
                g.DrawEllipse(markerOutline, marker);
            }

            var minLabelWidth = 86f * scale;
            var every = Math.Max(1, (int)Math.Ceiling(points.Count /
                Math.Max(2.0, plotArea.Width / minLabelWidth)));
            for (var i = 0; i < points.Count; i += every)
            {
                var labelWidth = (int)Math.Min(plotArea.Width,
                    Math.Max(64 * scale, plotArea.Width /
                        (float)Math.Max(1, (points.Count - 1) / every + 1)));
                var x = (int)coordinates[i].X;
                var labelLeft = Math.Clamp(x - labelWidth / 2, plotArea.Left, plotArea.Right - labelWidth);
                TextRenderer.DrawText(g, points[i].Label, tickFont,
                    new Rectangle(labelLeft, plotArea.Bottom + (int)Math.Round(6 * scale),
                        labelWidth, dateHeight),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        private static void DrawDonut(
            Graphics g,
            Rectangle plot,
            IReadOnlyList<CrmSeriesPointDto> points,
            Font tickFont,
            Font valueFont,
            Font tinyFont,
            string format,
            float scale)
        {
            var positivePoints = points.Where(point => point.Primary > 0).ToList();
            var total = positivePoints.Sum(point => point.Primary);
            var diameter = Math.Min(plot.Height - (int)Math.Round(8 * scale),
                (int)(plot.Width * 0.48f));
            diameter = Math.Max((int)Math.Round(90 * scale), diameter);
            diameter = Math.Min(diameter, plot.Height);
            var donut = new Rectangle(plot.Left + (int)Math.Round(8 * scale),
                plot.Top + Math.Max(0, (plot.Height - diameter) / 2), diameter, diameter);
            var colors = new[] { Palette.Primary.Color, SecondaryBarColor, BrandTints.iceBlue.Color,
                BrandTints.powderBlue.Color };

            if (total > 0)
            {
                var startAngle = -90f;
                for (var i = 0; i < points.Count; i++)
                {
                    if (points[i].Primary <= 0)
                        continue;
                    var sweep = (float)(360d * (double)(points[i].Primary / total));
                    using var brush = new SolidBrush(colors[i % colors.Length]);
                    g.FillPie(brush, donut, startAngle, sweep);
                    startAngle += sweep;
                }

                var holeInset = (int)(diameter * 0.31f);
                var hole = Rectangle.Inflate(donut, -holeInset, -holeInset);
                using var holeBrush = new SolidBrush(Color.White);
                g.FillEllipse(holeBrush, hole);
                var centerValue = new Rectangle(hole.Left, hole.Top + hole.Height / 2 - valueFont.Height,
                    hole.Width, valueFont.Height + 2);
                TextRenderer.DrawText(g, FormatValue(total, format), valueFont, centerValue,
                    Palette.TextPrimary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                var centerCaption = new Rectangle(hole.Left, centerValue.Bottom, hole.Width,
                    tinyFont.Height + 2);
                TextRenderer.DrawText(g, "customers", tinyFont, centerCaption,
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
            else
            {
                using var emptyPen = new Pen(Color.FromArgb(230, 235, 244),
                    Math.Max(12f, diameter * 0.22f));
                var inset = (int)(emptyPen.Width / 2);
                g.DrawEllipse(emptyPen, Rectangle.Inflate(donut, -inset, -inset));
            }

            var legendX = donut.Right + (int)Math.Round(24 * scale);
            var legendWidth = Math.Max(1, plot.Right - legendX);
            var rowHeight = Math.Max(tickFont.Height + tinyFont.Height + (int)Math.Round(14 * scale),
                plot.Height / Math.Max(1, points.Count));
            var legendY = plot.Top + Math.Max(0, (plot.Height - rowHeight * points.Count) / 2);
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                var swatch = (int)Math.Round(10 * scale);
                using (var brush = new SolidBrush(colors[i % colors.Length]))
                    g.FillRectangle(brush, legendX, legendY + (int)Math.Round(4 * scale), swatch, swatch);

                var labelRect = new Rectangle(legendX + swatch + (int)Math.Round(10 * scale),
                    legendY, Math.Max(1, legendWidth - swatch - (int)Math.Round(10 * scale)),
                    tickFont.Height + 3);
                TextRenderer.DrawText(g, point.Label, tickFont, labelRect,
                    Palette.TextPrimary.Color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                var details = $"{FormatValue(point.Primary, format)}  ·  {point.Annotation}".TrimEnd(' ', '·');
                TextRenderer.DrawText(g, details, tinyFont,
                    new Rectangle(labelRect.Left, labelRect.Bottom + (int)Math.Round(2 * scale),
                        labelRect.Width, tinyFont.Height + 3),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                legendY += rowHeight;
            }
        }

        private static void DrawStackedColumns(
            Graphics g,
            Rectangle plot,
            IReadOnlyList<CrmSeriesPointDto> points,
            Font tickFont,
            Font tinyFont,
            string format,
            float scale)
        {
            var max = points.Max(point => Math.Max(0m, point.Primary + point.Secondary));
            if (max <= 0)
            {
                TextRenderer.DrawText(g, "No loyalty point activity in this period.", tickFont, plot,
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            var axisWidth = (int)Math.Round(46 * scale);
            var dateHeight = tickFont.Height + (int)Math.Round(5 * scale);
            var plotArea = Rectangle.FromLTRB(plot.Left + axisWidth,
                plot.Top + (int)Math.Round(4 * scale), plot.Right,
                plot.Bottom - dateHeight - (int)Math.Round(8 * scale));
            if (plotArea.Width <= 0 || plotArea.Height <= 0)
                return;

            using var gridPen = new Pen(Color.FromArgb(231, 235, 243));
            foreach (var fraction in new[] { 0f, 0.5f, 1f })
            {
                var y = plotArea.Bottom - plotArea.Height * fraction;
                g.DrawLine(gridPen, plotArea.Left, y, plotArea.Right, y);
                var tickValue = max * (decimal)fraction;
                var tickLabel = format == "points" ? tickValue.ToString("N0") : FormatValue(tickValue, format);
                TextRenderer.DrawText(g, tickLabel, tinyFont,
                    new Rectangle(plot.Left, (int)y - tinyFont.Height / 2,
                        axisWidth - 5, tinyFont.Height + 2),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }

            var slot = (float)plotArea.Width / points.Count;
            var barWidth = Math.Clamp(slot * 0.58f, 4f * scale, 28f * scale);
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                var center = plotArea.Left + slot * (i + 0.5f);
                var primaryHeight = (float)(plotArea.Height * (double)(point.Primary / max));
                var secondaryHeight = (float)(plotArea.Height * (double)(point.Secondary / max));
                var x = center - barWidth / 2;
                if (primaryHeight > 0)
                {
                    using var primaryBrush = new SolidBrush(Palette.Primary.Color);
                    g.FillRectangle(primaryBrush,
                        new RectangleF(x, plotArea.Bottom - primaryHeight, barWidth, primaryHeight));
                }
                if (secondaryHeight > 0)
                {
                    using var secondaryBrush = new SolidBrush(SecondaryBarColor);
                    g.FillRectangle(secondaryBrush,
                        new RectangleF(x, plotArea.Bottom - primaryHeight - secondaryHeight,
                            barWidth, secondaryHeight));
                }
            }

            var minLabelWidth = 84f * scale;
            var every = Math.Max(1, (int)Math.Ceiling(points.Count /
                Math.Max(2.0, plotArea.Width / minLabelWidth)));
            for (var i = 0; i < points.Count; i += every)
            {
                var labelWidth = (int)Math.Min(plotArea.Width,
                    Math.Max(58 * scale, slot * every));
                var center = (int)(plotArea.Left + slot * (i + 0.5f));
                var labelLeft = Math.Clamp(center - labelWidth / 2, plotArea.Left, plotArea.Right - labelWidth);
                TextRenderer.DrawText(g, points[i].Label, tickFont,
                    new Rectangle(labelLeft, plotArea.Bottom + (int)Math.Round(6 * scale),
                        labelWidth, dateHeight),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        /// <summary>
        /// A dated series: one column per day or month, a y-maximum marker and only every so many
        /// date labels, so a long range never turns into a wall of overlapping dates.
        /// </summary>
        private static void DrawTimeSeries(
            Graphics g,
            Rectangle plot,
            IReadOnlyList<CrmSeriesPointDto> points,
            bool twoSeries,
            Font tickFont,
            Font valueFont,
            string format,
            float scale)
        {
            var max = points.Max(point => Math.Max(point.Primary, twoSeries ? point.Secondary : 0m));
            if (max <= 0)
            {
                TextRenderer.DrawText(
                    g, "No records in this period.", tickFont, plot,
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            // Reserve measured text space both above and below the bars, including at high DPI.
            var labelHeight = tickFont.Height + (int)Math.Round(5 * scale);
            var dateGap = (int)Math.Round(5 * scale);
            var peakHeight = valueFont.Height + (int)Math.Round(3 * scale);
            var peakGap = peakHeight + (int)Math.Round(8 * scale);
            var baseline = plot.Bottom - labelHeight - dateGap;
            var barArea = Math.Max((int)Math.Round(40 * scale), baseline - plot.Top - peakGap);
            baseline = Math.Min(baseline, plot.Top + peakGap + barArea);
            var slot = (float)plot.Width / points.Count;
            var barWidth = Math.Clamp(slot * (twoSeries ? 0.32f : 0.62f), 3f, 44f);

            using (var grid = new Pen(Color.FromArgb(233, 236, 243)))
            {
                g.DrawLine(grid, plot.Left, baseline, plot.Right, baseline);
                var half = baseline - barArea / 2f;
                g.DrawLine(grid, plot.Left, half, plot.Right, half);
            }

            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                var center = plot.Left + slot * (i + 0.5f);
                DrawColumn(
                    g, center - (twoSeries ? barWidth + 2 : barWidth / 2), barWidth, barArea,
                    baseline, point.Primary, max, Palette.Primary.Color);
                if (twoSeries)
                    DrawColumn(
                        g, center + 2, barWidth, barArea, baseline, point.Secondary, max,
                        SecondaryBarColor);
            }

            TextRenderer.DrawText(
                g, $"Peak {FormatValue(max, format)}",
                valueFont,
                new Rectangle(plot.Left, plot.Top, plot.Width, peakHeight),
                Palette.TextSecondary.Color,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // A readable date every N columns; long ranges never become a wall of overlapping text.
            var minLabelWidth = 86f * scale;
            var every = Math.Max(1, (int)Math.Ceiling(points.Count / Math.Max(2.0, plot.Width / minLabelWidth)));
            for (var i = 0; i < points.Count; i += every)
            {
                var slotWidth = (int)Math.Min(plot.Width,
                    Math.Max(64 * scale, slot * Math.Max(1, every)));
                var center = (int)(plot.Left + slot * (i + 0.5f));
                var labelLeft = Math.Clamp(center - slotWidth / 2, plot.Left, plot.Right - slotWidth);
                TextRenderer.DrawText(
                    g, points[i].Label, tickFont,
                    new Rectangle(labelLeft, baseline + dateGap, slotWidth, labelHeight),
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);
            }
        }

        private static void DrawColumn(
            Graphics g,
            float left,
            float width,
            int barArea,
            int baseline,
            decimal value,
            decimal max,
            Color color)
        {
            if (value <= 0)
                return;

            var height = (float)Math.Max(1.5, barArea * (double)value / (double)max);
            using var brush = new SolidBrush(color);
            using var bar = RoundedRectangle(
                new RectangleF(left, baseline - height, Math.Max(1.5f, width), height), 2.5f);
            g.FillPath(brush, bar);
        }

        /// <summary>
        /// A category comparison: a short set of named bars, each labelled with its own value and
        /// an optional quiet caption, plus a legend when there are two series.
        /// </summary>
        private static void DrawCategories(
            Graphics g,
            Rectangle plot,
            IReadOnlyList<CrmSeriesPointDto> points,
            bool twoSeries,
            Font tickFont,
            Font valueFont,
            Font tinyFont,
            string format,
            float scale)
        {
            var max = points.Max(point => Math.Max(point.Primary, twoSeries ? point.Secondary : 0m));
            if (max <= 0)
            {
                TextRenderer.DrawText(
                    g, "No records in this period.", tickFont, plot,
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            // Reserve enough room for value labels above bars and category/caption text below.
            var valueHeight = valueFont.Height + (int)Math.Round(4 * scale);
            var valueGap = valueHeight + (int)Math.Round(8 * scale);
            var tickHeight = tickFont.Height + (int)Math.Round(3 * scale);
            var annotationHeight = tinyFont.Height + (int)Math.Round(2 * scale);
            var labelGap = (int)Math.Round(2 * scale);
            var labelHeight = tickHeight + labelGap + annotationHeight;
            var bottomGap = (int)Math.Round(8 * scale);
            var baseline = plot.Bottom - labelHeight - bottomGap;
            var barArea = Math.Max((int)Math.Round(50 * scale), baseline - plot.Top - valueGap);
            baseline = Math.Min(baseline, plot.Top + valueGap + barArea);
            var slot = (float)plot.Width / points.Count;
            var barWidth = Math.Clamp(slot * (twoSeries ? 0.26f : 0.42f), 12f, 90f);

            using (var grid = new Pen(Color.FromArgb(233, 236, 243)))
            {
                g.DrawLine(grid, plot.Left, baseline, plot.Right, baseline);
                g.DrawLine(grid, plot.Left, plot.Top + valueGap + barArea / 2f,
                    plot.Right, plot.Top + valueGap + barArea / 2f);
            }

            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                var center = plot.Left + slot * (i + 0.5f);
                var primaryLeft = twoSeries ? center - barWidth - 4 : center - barWidth / 2;
                // Even a zero category gets a small baseline mark so it is visibly zero, not missing.
                var primaryHeight = (float)Math.Max(2,
                    barArea * (double)Math.Max(0, point.Primary) / (double)max);
                using (var brush = new SolidBrush(Palette.Primary.Color))
                    g.FillRectangle(brush, primaryLeft, baseline - primaryHeight, barWidth, primaryHeight);

                TextRenderer.DrawText(
                    g, FormatValue(point.Primary, format), valueFont,
                    new Rectangle((int)(primaryLeft - 10),
                        Math.Max(plot.Top, (int)(baseline - primaryHeight - valueHeight)),
                        (int)barWidth + 20, valueHeight),
                    Palette.TextPrimary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                if (twoSeries)
                {
                    var secondaryLeft = center + 4;
                    var secondaryHeight = (float)Math.Max(2,
                        barArea * (double)Math.Max(0, point.Secondary) / (double)max);
                    using (var brush = new SolidBrush(SecondaryBarColor))
                        g.FillRectangle(brush, secondaryLeft, baseline - secondaryHeight,
                            barWidth, secondaryHeight);
                    TextRenderer.DrawText(
                        g, FormatValue(point.Secondary, format), valueFont,
                        new Rectangle((int)(secondaryLeft - 10),
                            Math.Max(plot.Top, (int)(baseline - secondaryHeight - valueHeight)),
                            (int)barWidth + 20, valueHeight),
                        Palette.TextPrimary.Color,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }

                var labelWidth = (int)Math.Max(60, slot - 12);
                TextRenderer.DrawText(
                    g, point.Label, tickFont,
                    new Rectangle((int)(center - labelWidth / 2f), baseline + bottomGap,
                        labelWidth, tickHeight),
                    Palette.TextPrimary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);
                if (!string.IsNullOrWhiteSpace(point.Annotation))
                {
                    TextRenderer.DrawText(
                        g, point.Annotation, tinyFont,
                        new Rectangle((int)(center - labelWidth / 2f),
                            baseline + bottomGap + tickHeight + labelGap, labelWidth, annotationHeight),
                        Palette.TextSecondary.Color,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                        TextFormatFlags.EndEllipsis);
                }
            }
        }

        /// <summary>
        /// A horizontal distribution: one row per bucket, a label on the left, a light track with a
        /// blue bar, and the count on the right. A single-group chart has no redundant heading; a
        /// chart with several groups keeps each one clearly separated. Nothing is paired across
        /// groups, because purchase frequency and recency are not matching categories.
        /// </summary>
        private static void DrawDistribution(
            Graphics g,
            Rectangle plot,
            IReadOnlyList<CrmSeriesPointDto> points,
            Font groupFont,
            Font tickFont,
            Font valueFont,
            Font tinyFont,
            float scale)
        {
            var groups = points
                .GroupBy(point => string.IsNullOrWhiteSpace(point.Group) ? "Customers" : point.Group)
                .ToList();
            var max = points.Max(point => Math.Max(0m, point.Primary));
            if (max <= 0)
                max = 1;

            var singleGroup = groups.Count == 1;
            var groupGap = singleGroup ? 0 : (int)Math.Round(18 * scale);
            var headingHeight = singleGroup ? 0 : groupFont.Height + (int)Math.Round(6 * scale);
            var groupHeight = (plot.Height - groupGap * (groups.Count - 1)) / Math.Max(1, groups.Count);
            var labelWidth = Math.Clamp((int)(plot.Width * 0.32), (int)Math.Round(140 * scale), (int)Math.Round(250 * scale));
            var valueWidth = (int)Math.Round(64 * scale);
            var barLeft = plot.Left + labelWidth + (int)Math.Round(14 * scale);
            var barWidth = Math.Max((int)Math.Round(40 * scale), plot.Width - labelWidth - valueWidth - (int)Math.Round(22 * scale));
            var hasAnnotations = points.Any(point => !string.IsNullOrWhiteSpace(point.Annotation));
            var y = plot.Top;

            using var trackBrush = new SolidBrush(Color.FromArgb(237, 240, 247));
            foreach (var group in groups)
            {
                if (!singleGroup)
                {
                    TextRenderer.DrawText(
                        g, group.Key, groupFont, new Rectangle(plot.Left, y, plot.Width, headingHeight),
                        Palette.TextPrimary.Color,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    y += headingHeight + 2;
                }

                var rows = group.ToList();
                var available = groupHeight - headingHeight - (int)Math.Round(2 * scale);
                var minimumRowHeight = hasAnnotations
                    ? tickFont.Height + tinyFont.Height + (int)Math.Round(8 * scale)
                    : tickFont.Height + (int)Math.Round(8 * scale);
                var preferredMaximum = (int)Math.Round((hasAnnotations ? 56 : 40) * scale);
                var rowHeight = Math.Max(minimumRowHeight,
                    Math.Min(available / Math.Max(1, rows.Count), preferredMaximum));
                y += Math.Max(0, (available - rowHeight * rows.Count) / 2);

                foreach (var point in rows)
                {
                    var barHeight = Math.Max(6, (int)Math.Round(10 * scale));
                    float barTop;
                    if (hasAnnotations && rowHeight >= minimumRowHeight &&
                        !string.IsNullOrWhiteSpace(point.Annotation))
                    {
                        var textLineGap = (int)Math.Round(2 * scale);
                        var annotationTop = y + tickFont.Height + textLineGap;
                        TextRenderer.DrawText(
                            g, point.Label, tickFont,
                            new Rectangle(plot.Left, y, labelWidth - 12, tickFont.Height + 2),
                            Palette.TextPrimary.Color,
                            TextFormatFlags.Left | TextFormatFlags.Top |
                            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                            TextFormatFlags.EndEllipsis);
                        TextRenderer.DrawText(
                            g, point.Annotation, tinyFont,
                            new Rectangle(plot.Left, annotationTop, labelWidth - 12, tinyFont.Height + 2),
                            Palette.TextSecondary.Color,
                            TextFormatFlags.Left | TextFormatFlags.Top |
                            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                            TextFormatFlags.EndEllipsis);
                        barTop = y + (rowHeight - barHeight) / 2f;
                    }
                    else
                    {
                        TextRenderer.DrawText(
                            g, point.Label, tickFont,
                            new Rectangle(plot.Left, y, labelWidth - 12, rowHeight),
                            Palette.TextSecondary.Color,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                            TextFormatFlags.EndEllipsis);
                        barTop = y + (rowHeight - barHeight) / 2f;
                    }

                    using (var track = RoundedRectangle(
                               new RectangleF(barLeft, barTop, barWidth, barHeight), barHeight / 2f))
                        g.FillPath(trackBrush, track);

                    if (point.Primary > 0)
                    {
                        var width = Math.Max(
                            3f, (float)(barWidth * (double)point.Primary / (double)max));
                        using var brush = new SolidBrush(Palette.Primary.Color);
                        using var bar = RoundedRectangle(
                            new RectangleF(barLeft, barTop, width, barHeight), barHeight / 2f);
                        g.FillPath(brush, bar);
                    }

                    TextRenderer.DrawText(
                        g, FormatValue(point.Primary, "count"), valueFont,
                        new Rectangle(plot.Right - valueWidth, y, valueWidth, rowHeight),
                        Palette.TextPrimary.Color,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    y += rowHeight;
                }

                y += groupGap;
            }
        }

        private void DrawCentered(Graphics g, string text, Font font, int pad)
        {
            TextRenderer.DrawText(
                g, text, font,
                new Rectangle(pad, pad, Math.Max(1, Width - pad * 2), Math.Max(1, Height - pad * 2)),
                Palette.TextSecondary.Color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        private static int MeasureHeight(string text, Font font, int width, int maxLines)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;

            var measured = TextRenderer.MeasureText(
                text, font, new Size(Math.Max(20, width), 400),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            return Math.Min(measured.Height + 2, font.Height * maxLines + 4);
        }

        private static string FormatValue(decimal value, string format) => format switch
        {
            "money" => value.ToString("C0", TenantCurrencyFormatter.Culture),
            "points" => value.ToString("N0") + " pts",
            _ => value.ToString("N0")
        };
    }

    /// <summary>
    /// The records behind one KPI card or graph. The grid is built by the page with its usual
    /// ThreadFlow styling. Loading, empty and error states reuse the same header and Close footer,
    /// and the dialog shrinks to the working area so the footer is always reachable.
    /// </summary>
    private sealed class InsightRecordsDialog : Form
    {
        private const int DialogWidth = 1040;
        private const int DialogHeight = 600;
        private readonly Label _retentionActionStatus = new();

        public InsightRecordsDialog(
            string title,
            string subtitle,
            DataGridView grid,
            string? noticeMessage,
            Func<IWin32Window, Task>? createRetentionAction,
            bool canCreateRetentionAction)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();

            var working = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            var scale = DeviceDpi / 96f;
            var availableWidth = Math.Max(480, (int)Math.Round(working.Width / scale) - 32);
            var availableHeight = Math.Max(360, (int)Math.Round(working.Height / scale) - 32);
            var width = Math.Min(DialogWidth, availableWidth);
            var height = Math.Min(DialogHeight, availableHeight);

            var inner = width - DialogChrome.Pad * 2;
            var gridTop = DialogChrome.HeaderHeight + 16;
            var buttonTop = height - DialogChrome.Pad - DialogChrome.ButtonHeight;
            var closeLeft = width - DialogChrome.Pad - 110 -
                (createRetentionAction is null ? 0 : 190 + 12);

            ClientSize = new Size(width, height);
            Text = title;

            Controls.Add(DialogChrome.CreateHeader(this, title, subtitle, width));

            grid.Location = new Point(DialogChrome.Pad, gridTop);
            grid.Size = new Size(inner, Math.Max(120, buttonTop - gridTop - 16));
            grid.Anchor =
                AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(grid);

            if (noticeMessage is not null)
            {
                grid.Visible = false;
                var notice = new Label
                {
                    Text = noticeMessage,
                    Font = DialogChrome.SubtitleFont,
                    ForeColor = DialogChrome.MutedColor,
                    BackColor = Color.White,
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = grid.Location,
                    Size = grid.Size,
                    Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                        AnchorStyles.Left | AnchorStyles.Right
                };
                Controls.Add(notice);
                notice.BringToFront();
            }

            var create = createRetentionAction is null
                ? null
                : new DialogButton("Create retention action", primary: true)
                {
                    Location = new Point(width - DialogChrome.Pad - 190, buttonTop),
                    Size = new Size(190, DialogChrome.ButtonHeight),
                    Enabled = canCreateRetentionAction
                };
            if (create is not null)
            {
                create.Click += async (_, _) => await createRetentionAction!(this);
                Controls.Add(create);

                _retentionActionStatus.Font = DialogChrome.SubtitleFont;
                _retentionActionStatus.ForeColor = DialogChrome.MutedColor;
                _retentionActionStatus.BackColor = Color.White;
                _retentionActionStatus.TextAlign = ContentAlignment.MiddleLeft;
                _retentionActionStatus.Location = new Point(DialogChrome.Pad, buttonTop);
                _retentionActionStatus.Size = new Size(
                    Math.Max(0, closeLeft - DialogChrome.Pad - 12),
                    DialogChrome.ButtonHeight);
                _retentionActionStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                Controls.Add(_retentionActionStatus);
            }

            var close = new DialogButton("Close", primary: create is null)
            {
                Location = new Point(closeLeft, buttonTop),
                Size = new Size(110, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(close);
            CancelButton = close;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
        }

        public void RetentionActionSaved() =>
            _retentionActionStatus.Text = "Retention action saved to the Retention page.";
    }
}
