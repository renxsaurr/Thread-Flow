using System.ComponentModel;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;

using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

/// <summary>
/// The follow-up side of the retention workflow. Plans are created by the Tenant Owner/Manager;
/// Customer Service sees the ones that cover its branch, records progress and writes the outcome.
/// Nothing here sends a message or grants a reward automatically.
/// </summary>
public sealed partial class CustomerServiceForm
{
    private readonly Panel _retentionPage = new();
    private readonly DataGridView _retentionGrid = new();
    private readonly Label _retentionHint = new();
    private readonly RoundedButton _recordOutcome = MakePrimaryButton("Record outcome");
    private readonly RoundedButton _startRetention = MakeSecondaryButton("Start action");
    private readonly RoundedButton _completeRetention = MakeSecondaryButton("Complete");
    private readonly OwnerWorkspaceApiClient _retentionApi = new();

    private List<RetentionActionDto> _retentionActions = [];

    private sealed record RetentionRow(
        Guid Id,
        string Name,
        string Segment,
        string Scope,
        string Responsible,
        DateTime Due,
        string Status,
        string Outcome);

    private void BuildRetentionPage()
    {
        StyleGrid(_retentionGrid);
        AddGridColumn(_retentionGrid, nameof(RetentionRow.Name), "Action", 200, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionRow.Segment), "Segment", 160, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionRow.Scope), "Scope", 120, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionRow.Responsible), "Responsible", 140, wrap: true);
        AddGridColumn(_retentionGrid, nameof(RetentionRow.Due), "Due", 100, format: "d MMM yyyy");
        AddGridColumn(_retentionGrid, nameof(RetentionRow.Status), "Status", 100);
        AddGridColumn(_retentionGrid, nameof(RetentionRow.Outcome), "Outcome", 260, wrap: true);

        _retentionGrid.SelectionChanged += (_, _) => UpdateRetentionActions();
        _retentionGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
                ShowOutcomeDialog();
        };

        _recordOutcome.Size = new Size(150, ButtonHeight);
        _startRetention.Size = new Size(120, ButtonHeight);
        _completeRetention.Size = new Size(110, ButtonHeight);

        _recordOutcome.Enabled = false;
        _startRetention.Enabled = false;
        _completeRetention.Enabled = false;

        _recordOutcome.Click += (_, _) => ShowOutcomeDialog();
        _startRetention.Click += async (_, _) => await StartSelectedRetentionAsync();
        _completeRetention.Click += async (_, _) => await CompleteSelectedRetentionAsync();

        _retentionHint.Text = "Retention actions assigned to your branch appear here.";
        AddPage(_retentionPage, _retentionGrid,
            MakeFooter(_retentionHint, _recordOutcome, _startRetention, _completeRetention));
    }

    private async Task RefreshRetentionAsync()
    {
        try
        {
            _retentionActions = await _retentionApi.GetRetentionActionsAsync();
            _retentionGrid.DataSource = _retentionActions
                .Select(action => new RetentionRow(
                    action.Id,
                    action.Name,
                    action.TargetSegment,
                    action.Scope == "Branch" ? action.BranchName ?? "Branch" : "Company-wide",
                    action.ResponsibleTeam,
                    action.DueDateUtc,
                    action.Status,
                    string.IsNullOrWhiteSpace(action.OutcomeNotes) ? "—" : action.OutcomeNotes))
                .ToList();
            SizeColumnsToContent(_retentionGrid);
            UpdateRetentionActions();

            _retentionHint.Text = _retentionActions.Count == 0
                ? "No retention actions cover your branch yet."
                : $"{_retentionActions.Count} action(s). Record progress and outcomes here; " +
                  "plans are created by the Tenant Owner/Manager.";
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException)
        {
            _retentionHint.Text = "Could not load retention actions.";
        }
    }

    private RetentionActionDto? CurrentRetention()
    {
        if (_retentionGrid.CurrentRow?.DataBoundItem is not RetentionRow row)
            return null;
        return _retentionActions.FirstOrDefault(action => action.Id == row.Id);
    }

    private void UpdateRetentionActions()
    {
        var selected = CurrentRetention();
        var open = selected is not null && selected.Status is "Planned" or "InProgress";
        _recordOutcome.Enabled = open;
        _completeRetention.Enabled = open;
        _startRetention.Enabled = selected?.Status == "Planned";
    }

    private async Task StartSelectedRetentionAsync()
    {
        var action = CurrentRetention();
        if (action is null)
            return;

        _startRetention.Enabled = false;
        try
        {
            await _retentionApi.ChangeRetentionStatusAsync(
                action.Id, "InProgress", "Follow-ups started by Customer Service.");
            await RefreshRetentionAsync();
            _retentionHint.Text = $"{action.Name} is now in progress.";
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(this, exception.Message, "Could not start the action",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UpdateRetentionActions();
        }
    }

    private async Task CompleteSelectedRetentionAsync()
    {
        var action = CurrentRetention();
        if (action is null)
            return;

        using var dialog = new RetentionFollowUpDialog(
            "Complete retention action",
            action.Name,
            "Record what happened. The note is kept in the action's audit history.",
            requireNote: true);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            await _retentionApi.ChangeRetentionStatusAsync(
                action.Id, "Completed", dialog.Note);
            await RefreshRetentionAsync();
            _retentionHint.Text = $"{action.Name} is complete.";
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(this, exception.Message, "Could not complete the action",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowOutcomeDialog()
    {
        var action = CurrentRetention();
        if (action is null)
            return;

        using var dialog = new RetentionFollowUpDialog(
            "Record retention outcome",
            action.Name,
            "Save an interim outcome without closing the plan.",
            requireNote: true);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        _ = SaveOutcomeAsync(action, dialog.Note);
    }

    private async Task SaveOutcomeAsync(RetentionActionDto action, string note)
    {
        try
        {
            await _retentionApi.RecordRetentionOutcomeAsync(action.Id, note);
            await RefreshRetentionAsync();
            _retentionHint.Text = $"Outcome recorded for {action.Name}.";
        }
        catch (HttpRequestException exception)
        {
            MessageBox.Show(this, exception.Message, "Could not record the outcome",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>A short note dialog shared by "record outcome" and "complete".</summary>
    private sealed class RetentionFollowUpDialog : Form
    {
        private const int DialogWidth = 520;

        private readonly TextBox _note = new()
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical
        };

        public RetentionFollowUpDialog(
            string title,
            string actionName,
            string subtitle,
            bool requireNote)
        {
            DialogChrome.Prepare(this);
            SuspendLayout();

            ClientSize = new Size(DialogWidth, 344);
            Text = title;
            Controls.Add(DialogChrome.CreateHeader(this, title, subtitle, DialogWidth));

            const int inner = DialogWidth - DialogChrome.Pad * 2;
            var top = DialogChrome.HeaderHeight + 16;

            var actionLabel = new Label
            {
                Text = actionName,
                Font = new Font("Segoe UI Semibold", 10F),
                ForeColor = DialogChrome.TitleColor,
                BackColor = Color.Transparent,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(DialogChrome.Pad, top),
                Size = new Size(inner, 24)
            };
            top += 32;

            var label = new Label
            {
                Text = requireNote ? "Note (required)" : "Note (optional)",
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
                Size = new Size(inner, 96)
            };
            frame.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(208, 213, 221));
                e.Graphics.DrawRectangle(pen, 0, 0, frame.Width - 1, frame.Height - 1);
            };
            _note.BorderStyle = BorderStyle.None;
            _note.Font = new Font("Segoe UI", 10F);
            _note.SetBounds(8, 8, inner - 16, 80);
            frame.Controls.Add(_note);
            top += 128;

            var save = new DialogButton("Save", primary: true)
            {
                Location = new Point(DialogWidth - DialogChrome.Pad - 110, top),
                Size = new Size(110, DialogChrome.ButtonHeight)
            };
            save.Click += (_, _) =>
            {
                if (requireNote && Note.Length < 3)
                {
                    MessageBox.Show(this, "Enter at least a short note.", "Retention note");
                    return;
                }

                DialogResult = DialogResult.OK;
                Close();
            };

            var cancel = new DialogButton("Cancel", primary: false)
            {
                Location = new Point(save.Left - 12 - 96, top),
                Size = new Size(96, DialogChrome.ButtonHeight),
                DialogResult = DialogResult.Cancel
            };

            Controls.AddRange([actionLabel, label, frame, cancel, save]);
            CancelButton = cancel;
            AcceptButton = save;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
            _note.Focus();
        }

        public string Note => _note.Text.Trim();
    }
}
