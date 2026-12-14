using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// A finance card: the shared header, a body that scrolls when the screen is short, an error
/// line and a footer whose buttons always stay visible. Sizes are written at 96 DPI and the
/// card never grows past the working area of the screen it opens on.
/// </summary>
internal abstract class FinanceCardDialog : Form
{
    protected const int FieldHeight = 38;
    private const int CaptionHeight = 20;
    private const int RowGap = 14;

    private readonly string _title;
    private readonly string _subtitle;
    private readonly List<DialogButton> _buttons = [];
    private readonly float _scale;
    private readonly Rectangle _workingArea;
    private int _y;

    protected readonly Panel Body = new() { BackColor = DialogChrome.SurfaceColor, AutoScroll = true };
    protected readonly Label ErrorLabel = new();
    protected readonly int CardWidth;

    /// <summary>Usable width inside the body, leaving room for a vertical scroll bar.</summary>
    protected readonly int ContentWidth;

    /// <summary>The caption of the field added last, for cards that relabel a field.</summary>
    protected Label? LastCaption { get; private set; }

    protected FinanceCardDialog(string title, string subtitle, int preferredWidth)
    {
        _title = title;
        _subtitle = subtitle;
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        _scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        _workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var maxWidth = Math.Max(340, (int)((_workingArea.Width - 48) / _scale));
        CardWidth = Math.Min(preferredWidth, maxWidth);
        ContentWidth = CardWidth - DialogChrome.Pad * 2 - 24;
    }

    protected Label AddNote(string text, Color? color = null)
    {
        var label = PayrollUi.Muted(text);
        if (color is Color value)
            label.ForeColor = value;
        var height = DialogChrome.MeasureWrappedHeight(text, label.Font, ContentWidth) + 4;
        label.Location = new Point(0, _y);
        label.Size = new Size(ContentWidth, height);
        Body.Controls.Add(label);
        _y += height + RowGap;
        return label;
    }

    protected Label AddCaption(string text)
    {
        var caption = PayrollUi.Caption(text);
        caption.Location = new Point(0, _y);
        caption.Size = new Size(ContentWidth, CaptionHeight);
        Body.Controls.Add(caption);
        _y += CaptionHeight + 2;
        return caption;
    }

    /// <summary>A captioned input in a rounded frame, full width or in a row of columns.</summary>
    protected CardField AddField(string caption, Control input, int height = FieldHeight)
    {
        LastCaption = AddCaption(caption);
        var field = new CardField(input, height) { Location = new Point(0, _y), Size = new Size(ContentWidth, height) };
        Body.Controls.Add(field);
        _y += height + RowGap;
        return field;
    }

    /// <summary>Two captioned inputs side by side, or stacked when the card is narrow.</summary>
    protected void AddFieldPair(string leftCaption, Control left, string rightCaption, Control right)
    {
        const int gap = 16;
        if (ContentWidth < 420)
        {
            AddField(leftCaption, left);
            AddField(rightCaption, right);
            return;
        }

        var half = (ContentWidth - gap) / 2;
        var leftLabel = PayrollUi.Caption(leftCaption);
        leftLabel.Location = new Point(0, _y);
        leftLabel.Size = new Size(half, CaptionHeight);
        var rightLabel = PayrollUi.Caption(rightCaption);
        rightLabel.Location = new Point(half + gap, _y);
        rightLabel.Size = new Size(half, CaptionHeight);
        var top = _y + CaptionHeight + 2;
        var leftField = new CardField(left) { Location = new Point(0, top), Size = new Size(half, FieldHeight) };
        var rightField = new CardField(right) { Location = new Point(half + gap, top), Size = new Size(half, FieldHeight) };
        Body.Controls.AddRange([leftLabel, rightLabel, leftField, rightField]);
        _y = top + FieldHeight + RowGap;
    }

    protected void AddBlock(Control control, int height)
    {
        control.Location = new Point(0, _y);
        control.Size = new Size(ContentWidth, height);
        Body.Controls.Add(control);
        _y += height + RowGap;
    }

    /// <summary>Footer buttons, added right to left: the first one is right-most.</summary>
    protected DialogButton AddButton(string text, bool primary, EventHandler? onClick = null, DialogResult result = DialogResult.None)
    {
        var button = new DialogButton(text, primary) { DialogResult = result };
        if (onClick is not null)
            button.Click += onClick;
        _buttons.Add(button);
        return button;
    }

    protected void Finish()
    {
        var pad = DialogChrome.Pad;
        var bodyTop = DialogChrome.HeaderHeight + 16;
        var maxHeight = Math.Max(300, (int)((_workingArea.Height - 48) / _scale));
        var contentHeight = Math.Max(_y, 1);

        // Buttons wrap onto a second row when they do not fit side by side.
        var rows = new List<List<DialogButton>> { new() };
        var rowWidth = 0;
        var available = CardWidth - pad * 2;
        foreach (var button in _buttons)
        {
            var width = Math.Max(110, DialogChrome.MeasureButtonWidth(button.Text));
            button.Size = new Size(width, DialogChrome.ButtonHeight);
            if (rows[^1].Count > 0 && rowWidth + 12 + width > available)
            {
                rows.Add([]);
                rowWidth = 0;
            }

            rowWidth += (rows[^1].Count > 0 ? 12 : 0) + width;
            rows[^1].Add(button);
        }

        var footerHeight = 18 + 10 + rows.Count * DialogChrome.ButtonHeight + (rows.Count - 1) * 10 + pad;
        var height = Math.Min(bodyTop + contentHeight + 12 + footerHeight, maxHeight);
        ClientSize = new Size(CardWidth, height);

        var dividerTop = height - footerHeight;
        Body.Location = new Point(pad, bodyTop);
        Body.Size = new Size(CardWidth - pad * 2, Math.Max(40, dividerTop - 8 - bodyTop));
        Body.AutoScrollMinSize = new Size(0, contentHeight);

        ErrorLabel.Font = DialogChrome.SubtitleFont;
        ErrorLabel.ForeColor = Color.FromArgb(185, 28, 28);
        ErrorLabel.AutoEllipsis = true;
        ErrorLabel.Location = new Point(pad, dividerTop + 4);
        ErrorLabel.Size = new Size(CardWidth - pad * 2, 20);
        var errorTip = new ToolTip();
        ErrorLabel.TextChanged += (_, _) => errorTip.SetToolTip(ErrorLabel, ErrorLabel.Text);
        Disposed += (_, _) => errorTip.Dispose();

        var top = dividerTop + 28;
        foreach (var row in rows)
        {
            var right = CardWidth - pad;
            foreach (var button in row)
            {
                button.Location = new Point(right - button.Width, top);
                right -= button.Width + 12;
            }

            top += DialogChrome.ButtonHeight + 10;
        }

        Controls.Add(DialogChrome.CreateHeader(this, _title, _subtitle, CardWidth));
        Controls.Add(Body);
        Controls.Add(ErrorLabel);
        Controls.AddRange([.. _buttons]);
        Controls.Add(DialogChrome.CreateDivider(CardWidth, dividerTop));

        var cancel = _buttons.FirstOrDefault(button => button.DialogResult == DialogResult.Cancel);
        if (cancel is not null)
            CancelButton = cancel;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Runs a server call with the buttons disabled; returns false and shows the error if it fails.</summary>
    protected async Task<bool> TryAsync(Func<Task> action)
    {
        ErrorLabel.Text = string.Empty;
        foreach (var button in _buttons)
            button.Enabled = false;
        try
        {
            await action();
            return true;
        }
        catch (Exception exception)
        {
            if (!IsDisposed)
                ErrorLabel.Text = exception.Message;
            return false;
        }
        finally
        {
            if (!IsDisposed)
                foreach (var button in _buttons)
                    button.Enabled = true;
        }
    }

    protected static DataGridView MakeGrid() => PayrollUi.Grid();

    protected static bool TryParseAmount(string text, out decimal amount)
    {
        var cleaned = text.Trim().Replace(TenantCurrencyFormatter.Symbol, string.Empty).Trim();
        return decimal.TryParse(cleaned, System.Globalization.NumberStyles.Number, TenantCurrencyFormatter.Culture, out amount) ||
               decimal.TryParse(cleaned, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out amount);
    }
}

/// <summary>Plain-language problems, each with the place to fix it. Rows wrap; nothing is cut off.</summary>
internal sealed class FinanceIssuesDialog : FinanceCardDialog
{
    internal FinanceIssuesDialog(string title, string subtitle, IReadOnlyList<FinanceIssueDto> issues, bool showBranch)
        : base(title, subtitle, 900)
    {
        if (issues.Count == 0)
        {
            AddNote("Nothing needs attention.");
        }
        else
        {
            var grid = MakeGrid();
            PayrollUi.AddColumn(grid, nameof(FinanceIssueDto.Severity), "Level", 60, 70);
            PayrollUi.AddColumn(grid, nameof(FinanceIssueDto.Source), "Source", 70, 90);
            PayrollUi.AddColumn(grid, nameof(FinanceIssueDto.Reference), "Transaction", 110, 120, wrap: true);
            if (showBranch)
                PayrollUi.AddColumn(grid, nameof(FinanceIssueDto.BranchName), "Branch", 80, 90, wrap: true);
            PayrollUi.AddColumn(grid, nameof(FinanceIssueDto.Message), "What is wrong", 240, 200, wrap: true);
            PayrollUi.AddColumn(grid, nameof(FinanceIssueDto.WhereToFix), "Where to fix it", 180, 160, wrap: true);
            grid.DataSource = issues.ToList();
            AddBlock(grid, 380);
        }

        AddButton("Close", primary: true, result: DialogResult.Cancel);
        Finish();
    }

    internal static void Show(IWin32Window owner, string title, string subtitle, IReadOnlyList<FinanceIssueDto> issues, bool showBranch)
    {
        using var dialog = new FinanceIssuesDialog(title, subtitle, issues, showBranch);
        dialog.ShowDialog(owner);
    }
}

/// <summary>Asks why (and, for a reversal, when) before a correction is recorded.</summary>
internal sealed class FinanceReasonDialog : FinanceCardDialog
{
    private readonly TextBox _reason = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly DateField _date = new();

    internal string Reason => _reason.Text.Trim();
    internal DateTime? Date => _date.Value;

    internal FinanceReasonDialog(string title, string subtitle, string actionText, DateTime? defaultDate, string note)
        : base(title, subtitle, 560)
    {
        AddNote(note);
        if (defaultDate is DateTime date)
        {
            _date.Value = date;
            AddField("Reversal date", _date);
        }

        AddField("Reason", _reason, 96);
        AddButton(actionText, primary: true, (_, _) =>
        {
            if (Reason.Length == 0)
            {
                ErrorLabel.Text = "Enter the reason. It is kept with the entry.";
                return;
            }

            if (defaultDate is not null && _date.Value is null)
            {
                ErrorLabel.Text = "Choose the reversal date.";
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        });
        AddButton("Cancel", primary: false, result: DialogResult.Cancel);
        Finish();
    }
}

/// <summary>One entry in full: its source, every line, who recorded and posted it, and its corrections.</summary>
internal sealed class FinanceEntryDialog : FinanceCardDialog
{
    internal bool Changed { get; private set; }

    internal FinanceEntryDialog(FinanceApiClient api, JournalEntryDetailDto detail, bool canEdit, bool showBranch)
        : base($"Entry {detail.Entry.Number}", detail.Entry.Description, 820)
    {
        var entry = detail.Entry;
        var facts = new List<string>
        {
            $"Date: {entry.EntryDate:MMM d, yyyy}",
            $"Status: {entry.StatusLabel}",
            $"Source: {entry.SourceModule} · {SourceTypeLabel(entry.SourceType)}" +
                (entry.SourceReference.Length > 0 ? $" · {entry.SourceReference}" : string.Empty)
        };
        if (showBranch)
            facts.Add($"Branch: {entry.BranchName}");
        facts.Add($"Recorded by {detail.CreatedBy} on {detail.CreatedAtUtc.ToLocalTime():MMM d, yyyy h:mm tt}");
        if (detail.PostedAtUtc is DateTime posted)
            facts.Add($"Posted by {detail.PostedBy} on {posted.ToLocalTime():MMM d, yyyy h:mm tt}");
        if (entry.ReversalNumber.Length > 0)
            facts.Add($"Reversed by entry {entry.ReversalNumber}");
        if (entry.ReversalOfNumber.Length > 0)
            facts.Add($"Reverses entry {entry.ReversalOfNumber}");
        if (detail.Note.Length > 0)
            facts.Add($"Note: {detail.Note}");
        AddNote(string.Join(Environment.NewLine, facts), DialogChrome.TitleColor);

        if (!entry.IsBalanced)
            AddNote("This entry's debits and credits do not balance.", Color.FromArgb(185, 28, 28));

        var grid = MakeGrid();
        PayrollUi.AddColumn(grid, nameof(JournalLineDto.AccountCode), "Code", 50, 60);
        PayrollUi.AddColumn(grid, nameof(JournalLineDto.AccountName), "Account", 160, 150, wrap: true);
        PayrollUi.AddColumn(grid, nameof(JournalLineDto.Debit), "Debit", 80, 100, "C2", alignRight: true);
        PayrollUi.AddColumn(grid, nameof(JournalLineDto.Credit), "Credit", 80, 100, "C2", alignRight: true);
        PayrollUi.AddColumn(grid, nameof(JournalLineDto.Memo), "Memo", 160, 140, wrap: true);
        grid.CellFormatting += (_, e) =>
        {
            // A zero on the other side of a line reads as noise; leave it blank.
            if (e.Value is decimal amount && amount == 0)
            {
                e.Value = string.Empty;
                e.FormattingApplied = true;
            }
        };
        grid.DataSource = detail.Lines;
        AddBlock(grid, Math.Min(300, 44 + detail.Lines.Count * 40));
        AddNote($"Debits {TenantCurrencyFormatter.Format(detail.Lines.Sum(line => line.Debit))} · " +
                $"Credits {TenantCurrencyFormatter.Format(detail.Lines.Sum(line => line.Credit))}");

        AddButton("Close", primary: !canEdit, result: DialogResult.Cancel);
        if (canEdit && entry.Status == "Posted" && entry.ReversalNumber.Length == 0 && entry.ReversalOfNumber.Length == 0)
        {
            AddButton("Reverse entry", primary: true, async (_, _) =>
            {
                using var reason = new FinanceReasonDialog("Reverse entry",
                    $"Records an equal and opposite entry for {entry.Number}.", "Reverse", DateTime.Today,
                    "The original entry stays in the books and is marked as reversed. Record a corrected entry afterwards if one is needed.");
                if (reason.ShowDialog(this) != DialogResult.OK)
                    return;
                if (await TryAsync(() => api.ReverseAsync(entry.Id, reason.Date!.Value, reason.Reason)))
                {
                    Changed = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            });
        }

        if (canEdit && entry.Status == "PendingReview")
        {
            AddButton("Discard", primary: false, async (_, _) =>
            {
                var generated = entry.SourceModule != "Manual";
                using var reason = new FinanceReasonDialog("Discard pending entry",
                    $"Withdraws {entry.Number} before it reaches the books.", "Discard", null,
                    generated
                        ? "The source transaction is not changed. The next time transactions are brought in, the entry is rebuilt from it with the current account mappings."
                        : "The entry is kept as Discarded with your reason, so the record stays complete.");
                if (reason.ShowDialog(this) != DialogResult.OK)
                    return;
                if (await TryAsync(() => api.DiscardAsync(entry.Id, reason.Reason)))
                {
                    Changed = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            });
        }

        Finish();
    }

    internal static string SourceTypeLabel(string type) => type switch
    {
        "Sale" => "Completed sale",
        "SaleVoid" => "Voided sale",
        "SaleReturn" => "Refund",
        "PurchaseOrder" => "Purchase order received",
        "MaterialPurchaseOrder" => "Material order received",
        "PayrollAccrual" => "Payroll run finalized",
        "PayrollPayment" => "Payroll payment",
        "OperatingExpense" => "Operating expense",
        "Adjustment" => "Adjustment",
        _ => type
    };
}

/// <summary>Records an operating expense or an adjustment. Amounts are typed in, never assumed.</summary>
internal sealed class FinanceManualEntryDialog : FinanceCardDialog
{
    private readonly ComboBox _kind = new SelectBox();
    private readonly DateField _date = new();
    private readonly TextBox _amount = new();
    private readonly ComboBox _debit = new SelectBox();
    private readonly ComboBox _credit = new SelectBox();
    private readonly TextBox _description = new();
    private readonly TextBox _reference = new();
    private readonly CheckBox _postNow = new()
    {
        Text = "Post now (otherwise it waits for review)",
        AutoSize = false,
        Font = new Font("Segoe UI", 9.5F),
        BackColor = DialogChrome.SurfaceColor
    };

    private readonly IReadOnlyList<FinanceAccountDto> _accounts;
    private readonly Label _debitCaption;
    private readonly Label _creditCaption;

    internal FinanceManualEntryDialog(FinanceApiClient api, IReadOnlyList<FinanceAccountDto> accounts, Guid? branchId, string branchName)
        : base("Record expense or adjustment", "Recorded entries link to your reference and can be reversed, never edited.", 640)
    {
        _accounts = accounts.Where(account => account.IsActive).ToList();
        _kind.Items.AddRange(["Operating expense", "Adjustment"]);
        _date.Value = DateTime.Today;

        AddFieldPair("Type", _kind, "Date", _date);
        if (branchName.Length > 0)
            AddNote($"Branch: {branchName}");
        AddField(TenantCurrencyFormatter.FieldLabel("Amount"), _amount);
        AddField("Expense account", _debit);
        _debitCaption = LastCaption!;
        AddField("Paid from (cash) or owed to (liability)", _credit);
        _creditCaption = LastCaption!;
        AddField("Description", _description);
        AddField("Reference (receipt, invoice or bill no.)", _reference);
        AddBlock(_postNow, 28);

        _kind.SelectedIndexChanged += (_, _) => LoadAccounts();
        _kind.SelectedIndex = 0;

        AddButton("Record", primary: true, async (_, _) =>
        {
            if (_date.Value is not DateTime date)
            {
                ErrorLabel.Text = "Choose the entry date.";
                return;
            }

            if (!TryParseAmount(_amount.Text, out var amount) || amount <= 0)
            {
                ErrorLabel.Text = "Enter the amount as a number greater than zero.";
                return;
            }

            if (_debit.SelectedItem is not FinanceAccountDto debit || _credit.SelectedItem is not FinanceAccountDto credit)
            {
                ErrorLabel.Text = "Choose both accounts.";
                return;
            }

            var command = new RecordManualEntryDto(
                _kind.SelectedIndex == 0 ? "Expense" : "Adjustment", date, debit.Id, credit.Id, amount,
                _description.Text.Trim(), _reference.Text.Trim(), branchId, _postNow.Checked);
            if (await TryAsync(() => api.RecordManualAsync(command)))
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        });
        AddButton("Cancel", primary: false, result: DialogResult.Cancel);
        Finish();
    }

    private void LoadAccounts()
    {
        var expense = _kind.SelectedIndex == 0;
        _debitCaption.Text = expense ? "Expense account" : "Debit account";
        _creditCaption.Text = expense ? "Paid from (cash) or owed to (liability)" : "Credit account";
        _debit.Items.Clear();
        _credit.Items.Clear();
        foreach (var account in _accounts.Where(account => !expense || account.Type == "Expense"))
            _debit.Items.Add(account);
        foreach (var account in _accounts.Where(account => !expense || account.IsCash || account.Type == "Liability"))
            _credit.Items.Add(account);
        if (_credit.Items.Count > 0)
            _credit.SelectedItem = _credit.Items.Cast<FinanceAccountDto>().FirstOrDefault(account => account.IsCash) ?? _credit.Items[0];
        if (_debit.Items.Count == 0)
            ErrorLabel.Text = "There are no active accounts of this kind yet. The Tenant Admin adds them in Company Settings > Finance setup.";
        else
            ErrorLabel.Text = string.Empty;
    }
}

/// <summary>Sets one month's budget for an account. A change keeps the earlier amount as history.</summary>
internal sealed class FinanceBudgetDialog : FinanceCardDialog
{
    private readonly TextBox _amount = new();
    private readonly TextBox _note = new() { Multiline = true, ScrollBars = ScrollBars.Vertical };

    internal FinanceBudgetDialog(FinanceApiClient api, BudgetRowDto row, int year, int month, Guid? branchId, bool showBranch)
        : base("Set budget", $"{row.AccountCode} {row.AccountName} · {new DateTime(year, month, 1):MMMM yyyy}", 560)
    {
        var lines = new List<string>
        {
            $"Posted actual so far: {TenantCurrencyFormatter.Format(row.Actual)}",
            row.Budget is decimal budget
                ? $"Current budget: {TenantCurrencyFormatter.Format(budget)} (revision {row.Revision})"
                : "No budget is set for this month yet."
        };
        if (showBranch)
            lines.Insert(0, $"Branch: {row.BranchName}");
        AddNote(string.Join(Environment.NewLine, lines), DialogChrome.TitleColor);

        if (row.Budget is decimal current)
            _amount.Text = current.ToString("0.00", TenantCurrencyFormatter.Culture);
        AddField(TenantCurrencyFormatter.FieldLabel("Budget amount"), _amount);
        AddField(row.Budget is null ? "Note (optional)" : "Reason for the revision", _note, 76);

        AddButton("Save budget", primary: true, async (_, _) =>
        {
            if (!TryParseAmount(_amount.Text, out var amount) || amount < 0)
            {
                ErrorLabel.Text = "Enter the budget as a number of zero or more.";
                return;
            }

            var command = new SaveBudgetDto(year, month, row.AccountId, branchId ?? row.BranchId, amount, _note.Text.Trim());
            if (await TryAsync(() => api.SaveBudgetAsync(command)))
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        });
        AddButton("Cancel", primary: false, result: DialogResult.Cancel);
        Finish();
    }
}

/// <summary>Every revision of a month's budget, newest first. Revisions are never deleted.</summary>
internal sealed class FinanceBudgetHistoryDialog : FinanceCardDialog
{
    internal FinanceBudgetHistoryDialog(BudgetRowDto row, int year, int month, IReadOnlyList<BudgetRevisionDto> revisions)
        : base("Budget history", $"{row.AccountCode} {row.AccountName} · {new DateTime(year, month, 1):MMMM yyyy}", 720)
    {
        if (revisions.Count == 0)
        {
            AddNote("No budget has been set for this month.");
        }
        else
        {
            var grid = MakeGrid();
            PayrollUi.AddColumn(grid, nameof(BudgetRevisionDto.Revision), "Revision", 50, 70, alignRight: true);
            PayrollUi.AddColumn(grid, nameof(BudgetRevisionDto.Amount), "Amount", 90, 110, "C2", alignRight: true);
            PayrollUi.AddColumn(grid, "State", "State", 60, 80);
            PayrollUi.AddColumn(grid, nameof(BudgetRevisionDto.Note), "Note", 160, 140, wrap: true);
            PayrollUi.AddColumn(grid, nameof(BudgetRevisionDto.CreatedBy), "Set by", 120, 120, wrap: true);
            PayrollUi.AddColumn(grid, "When", "When", 100, 120);
            grid.DataSource = revisions.Select(item => new
            {
                item.Revision,
                item.Amount,
                State = item.IsCurrent ? "Current" : "Earlier",
                item.Note,
                item.CreatedBy,
                When = item.CreatedAtUtc.ToLocalTime().ToString("MMM d, yyyy h:mm tt")
            }).ToList();
            AddBlock(grid, Math.Min(340, 44 + revisions.Count * 40));
        }

        AddButton("Close", primary: true, result: DialogResult.Cancel);
        Finish();
    }
}
