using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Globalization;
using System.Text;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

internal sealed record FinanceReportColumn(string Header, bool AlignRight, float Weight);

/// <summary>One printed row: the text as shown on screen, and the raw values for export.</summary>
internal sealed record FinanceReportRow(IReadOnlyList<string> Cells, IReadOnlyList<string> Raw, bool Bold);

/// <summary>A finance report ready to print or export: exactly the rows the table shows.</summary>
internal sealed record FinanceReport(
    string Title,
    IReadOnlyList<string> Lines,
    IReadOnlyList<FinanceReportColumn> Columns,
    IReadOnlyList<FinanceReportRow> Rows,
    IReadOnlyList<string> Notes)
{
    /// <summary>Takes the visible columns and rows of a table, in the order the user sees them.</summary>
    internal static FinanceReport FromGrid(
        DataGridView grid, string title, IReadOnlyList<string> lines, Func<object?, bool> isBold, IReadOnlyList<string> notes)
    {
        var columns = grid.Columns.Cast<DataGridViewColumn>()
            .Where(column => column.Visible)
            .OrderBy(column => column.DisplayIndex)
            .ToList();
        var reportColumns = columns.Select(column => new FinanceReportColumn(
                column.HeaderText,
                column.DefaultCellStyle.Alignment is DataGridViewContentAlignment.MiddleRight,
                Math.Max(40, column.Width)))
            .ToList();
        var rows = new List<FinanceReportRow>();
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (!row.Visible)
                continue;
            var cells = columns.Select(column => row.Cells[column.Index].FormattedValue?.ToString() ?? string.Empty).ToList();
            var raw = columns.Select(column => row.Cells[column.Index].Value switch
            {
                decimal amount => amount.ToString("0.00", CultureInfo.InvariantCulture),
                DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                null => string.Empty,
                var value => row.Cells[column.Index].FormattedValue?.ToString() ?? value.ToString() ?? string.Empty
            }).ToList();
            rows.Add(new FinanceReportRow(cells, raw, isBold(row.DataBoundItem)));
        }

        return new FinanceReport(title, lines, reportColumns, rows, notes);
    }

    /// <summary>Writes the report as UTF-8 CSV that spreadsheets open directly. Amounts are plain numbers.</summary>
    internal void ExportCsv(IWin32Window owner, string fileName)
    {
        using var save = new SaveFileDialog
        {
            Title = "Export to CSV",
            Filter = "CSV file (*.csv)|*.csv",
            FileName = string.Concat(fileName.Split(Path.GetInvalidFileNameChars())) + ".csv",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (save.ShowDialog(owner) != DialogResult.OK)
            return;

        var csv = new StringBuilder();
        csv.AppendLine(Csv([Title]));
        foreach (var line in Lines)
            csv.AppendLine(Csv([line]));
        csv.AppendLine(Csv([$"Amounts in {TenantCurrencyFormatter.CurrencyCode}"]));
        csv.AppendLine();
        csv.AppendLine(Csv(Columns.Select(column => column.Header)));
        foreach (var row in Rows)
            csv.AppendLine(Csv(row.Raw));
        if (Notes.Count > 0)
        {
            csv.AppendLine();
            csv.AppendLine(Csv(["Notes"]));
            foreach (var note in Notes)
                csv.AppendLine(Csv([note]));
        }

        try
        {
            File.WriteAllText(save.FileName, csv.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            MessageBox.Show(owner, $"Saved {Path.GetFileName(save.FileName)}.", "Export complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(owner,
                $"The file could not be saved: {exception.Message} Choose another folder or close the file if it is open in another program.",
                "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string Csv(IEnumerable<string> cells) =>
        string.Join(",", cells.Select(cell =>
            cell.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell));
}

/// <summary>
/// Lays a <see cref="FinanceReport"/> out on pages. Units are hundredths of an inch, the same
/// for the on-screen preview and the printer, so the preview shows the printed pages.
/// </summary>
internal sealed class FinanceReportLayout : IDisposable
{
    private const float CellPadX = 6f;
    private const float CellPadY = 4f;

    private readonly FinanceReport _report;

    // Type is sized in hundredths of an inch (world units), so the supersampled preview and the
    // printer draw it at the same physical size.
    private static float Pt(float points) => points * 100f / 72f;

    private readonly Font _title = new("Segoe UI Semibold", Pt(14f), GraphicsUnit.World);
    private readonly Font _line = new("Segoe UI", Pt(9f), GraphicsUnit.World);
    private readonly Font _header = new("Segoe UI Semibold", Pt(8.5f), GraphicsUnit.World);
    private readonly Font _cell = new("Segoe UI", Pt(8.5f), GraphicsUnit.World);
    private readonly Font _bold = new("Segoe UI Semibold", Pt(8.5f), GraphicsUnit.World);
    private readonly Font _footer = new("Segoe UI", Pt(7.5f), GraphicsUnit.World);
    private readonly StringFormat _wrapLeft = new() { Trimming = StringTrimming.None };
    private readonly StringFormat _wrapRight = new() { Alignment = StringAlignment.Far, Trimming = StringTrimming.None };

    private enum Kind { Title, Line, Row, NotesHeading, Note }

    private sealed record Item(Kind Kind, int Index);

    private readonly List<Item> _items = [];
    private List<List<Item>> _pages = [];
    private float[] _widths = [];

    internal FinanceReportLayout(FinanceReport report)
    {
        _report = report;
        _items.Add(new Item(Kind.Title, 0));
        for (var i = 0; i < report.Lines.Count; i++)
            _items.Add(new Item(Kind.Line, i));
        for (var i = 0; i < report.Rows.Count; i++)
            _items.Add(new Item(Kind.Row, i));
        if (report.Notes.Count > 0)
        {
            _items.Add(new Item(Kind.NotesHeading, 0));
            for (var i = 0; i < report.Notes.Count; i++)
                _items.Add(new Item(Kind.Note, i));
        }
    }

    internal int PageCount => Math.Max(1, _pages.Count);

    internal static void Prepare(Graphics graphics)
    {
        graphics.PageUnit = GraphicsUnit.Display;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    /// <summary>Splits the report into pages for this content area. Call before drawing.</summary>
    internal void Paginate(Graphics graphics, RectangleF bounds)
    {
        var total = _report.Columns.Sum(column => column.Weight);
        _widths = _report.Columns.Select(column => bounds.Width * column.Weight / Math.Max(1f, total)).ToArray();
        var available = bounds.Height - FooterHeight(graphics);

        _pages = [[]];
        var y = 0f;
        var headerOnPage = false;
        foreach (var item in _items)
        {
            var height = Height(graphics, item, bounds.Width);
            var extra = item.Kind == Kind.Row && !headerOnPage ? HeaderHeight(graphics) : 0f;
            if (_pages[^1].Count > 0 && y + extra + height > available)
            {
                _pages.Add([]);
                y = 0f;
                headerOnPage = false;
                extra = item.Kind == Kind.Row ? HeaderHeight(graphics) : 0f;
            }

            if (item.Kind == Kind.Row)
                headerOnPage = true;
            y += extra + height;
            _pages[^1].Add(item);
        }
    }

    internal void DrawPage(Graphics graphics, RectangleF bounds, int pageIndex)
    {
        if (pageIndex < 0 || pageIndex >= _pages.Count)
            return;

        var y = bounds.Top;
        var headerDrawn = false;
        using var ink = new SolidBrush(Color.FromArgb(17, 24, 39));
        using var muted = new SolidBrush(Color.FromArgb(92, 99, 112));
        using var rule = new Pen(Color.FromArgb(203, 210, 222), 1f);
        using var strongRule = new Pen(Color.FromArgb(120, 128, 140), 1.2f);

        foreach (var item in _pages[pageIndex])
        {
            switch (item.Kind)
            {
                case Kind.Title:
                    graphics.DrawString(_report.Title, _title, ink, new RectangleF(bounds.Left, y, bounds.Width, 1000), _wrapLeft);
                    y += Height(graphics, item, bounds.Width);
                    break;
                case Kind.Line:
                    graphics.DrawString(_report.Lines[item.Index], _line, muted, new RectangleF(bounds.Left, y, bounds.Width, 1000), _wrapLeft);
                    y += Height(graphics, item, bounds.Width);
                    break;
                case Kind.NotesHeading:
                    y += 8f;
                    graphics.DrawString("Notes", _bold, ink, bounds.Left, y);
                    y += Height(graphics, item, bounds.Width) - 8f;
                    break;
                case Kind.Note:
                    graphics.DrawString("• " + _report.Notes[item.Index], _cell, ink,
                        new RectangleF(bounds.Left, y, bounds.Width, 1000), _wrapLeft);
                    y += Height(graphics, item, bounds.Width);
                    break;
                case Kind.Row:
                    if (!headerDrawn)
                    {
                        y += 6f;
                        var x = bounds.Left;
                        var headerHeight = HeaderHeight(graphics) - 6f;
                        for (var c = 0; c < _widths.Length; c++)
                        {
                            graphics.DrawString(_report.Columns[c].Header, _header, ink,
                                new RectangleF(x + CellPadX, y + CellPadY, _widths[c] - CellPadX * 2, headerHeight),
                                _report.Columns[c].AlignRight ? _wrapRight : _wrapLeft);
                            x += _widths[c];
                        }

                        y += headerHeight;
                        graphics.DrawLine(strongRule, bounds.Left, y, bounds.Right, y);
                        headerDrawn = true;
                    }

                    var row = _report.Rows[item.Index];
                    var rowHeight = Height(graphics, item, bounds.Width);
                    var cx = bounds.Left;
                    for (var c = 0; c < _widths.Length; c++)
                    {
                        graphics.DrawString(row.Cells[c], row.Bold ? _bold : _cell, ink,
                            new RectangleF(cx + CellPadX, y + CellPadY, _widths[c] - CellPadX * 2, rowHeight),
                            _report.Columns[c].AlignRight ? _wrapRight : _wrapLeft);
                        cx += _widths[c];
                    }

                    y += rowHeight;
                    graphics.DrawLine(row.Bold ? strongRule : rule, bounds.Left, y, bounds.Right, y);
                    break;
            }
        }

        var footer = $"{_report.Title} · Page {pageIndex + 1} of {PageCount} · Printed {DateTime.Now:MMM d, yyyy h:mm tt}";
        graphics.DrawString(footer, _footer, muted, bounds.Left, bounds.Bottom - FooterHeight(graphics) + 6f);
    }

    private float FooterHeight(Graphics graphics) => graphics.MeasureString("Ag", _footer).Height + 10f;

    private float HeaderHeight(Graphics graphics)
    {
        var tallest = 0f;
        for (var c = 0; c < _widths.Length; c++)
            tallest = Math.Max(tallest, graphics.MeasureString(_report.Columns[c].Header, _header,
                (int)Math.Max(10, _widths[c] - CellPadX * 2), _wrapLeft).Height);
        return tallest + CellPadY * 2 + 6f;
    }

    private float Height(Graphics graphics, Item item, float width) => item.Kind switch
    {
        Kind.Title => graphics.MeasureString(_report.Title, _title, (int)width, _wrapLeft).Height + 4f,
        Kind.Line => graphics.MeasureString(_report.Lines[item.Index], _line, (int)width, _wrapLeft).Height + 1f,
        Kind.NotesHeading => graphics.MeasureString("Notes", _bold).Height + 12f,
        Kind.Note => graphics.MeasureString("• " + _report.Notes[item.Index], _cell, (int)width, _wrapLeft).Height + 3f,
        _ => RowHeight(graphics, _report.Rows[item.Index])
    };

    private float RowHeight(Graphics graphics, FinanceReportRow row)
    {
        var tallest = 0f;
        for (var c = 0; c < _widths.Length; c++)
            tallest = Math.Max(tallest, graphics.MeasureString(row.Cells[c], row.Bold ? _bold : _cell,
                (int)Math.Max(10, _widths[c] - CellPadX * 2), _wrapLeft).Height);
        return tallest + CellPadY * 2;
    }

    public void Dispose()
    {
        _title.Dispose();
        _line.Dispose();
        _header.Dispose();
        _cell.Dispose();
        _bold.Dispose();
        _footer.Dispose();
        _wrapLeft.Dispose();
        _wrapRight.Dispose();
    }
}

/// <summary>
/// Shows the printed pages before printing: choose printer, paper and orientation, page
/// through the report, then print. Nothing is printed until Print is pressed.
/// </summary>
internal sealed class FinanceReportPreviewDialog : Form
{
    private const int PreferredWidth = 900;
    private const float SuperSample = 2f;
    private const int Margin100 = 50;
    private static readonly Color PreviewSurface = Color.FromArgb(236, 240, 247);
    private static readonly Color ErrorColor = Color.FromArgb(185, 28, 28);

    private readonly FinanceReport _report;
    private readonly ComboBox _printer = new SelectBox();
    private readonly ComboBox _paper = new SelectBox();
    private readonly ComboBox _orientation = new SelectBox();
    private readonly Label _notice = new();
    private readonly Panel _pageHost;
    private readonly PageView _page = new();
    private readonly Label _pageLabel = new();
    private readonly DialogButton _previous = new("Previous", primary: false);
    private readonly DialogButton _next = new("Next", primary: false);
    private readonly DialogButton _print = new("Print", primary: true);
    private readonly bool _hasPrinter;
    private PrinterSettings? _printerSettings;
    private int _pageIndex;
    private int _pageCount = 1;

    internal FinanceReportPreviewDialog(FinanceReport report)
    {
        _report = report;
        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        var pad = DialogChrome.Pad;
        var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var maxWidth = Math.Max(420, (int)((workArea.Width - 48) / scale));
        var maxHeight = Math.Max(460, (int)((workArea.Height - 48) / scale));
        var width = Math.Min(PreferredWidth, maxWidth);
        var innerWidth = width - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 12;

        var columns = innerWidth >= 640 ? 3 : 1;
        var fieldWidth = columns == 3 ? (innerWidth - 32) / 3 : innerWidth;
        var fieldsHeight = columns == 3 ? 60 : 60 * 3 + 16 * 2;
        var noticeTop = bodyTop + fieldsHeight + 6;
        var previewTop = noticeTop + 26;
        var fixedBelow = 12 + 30 + 12 + 20 + DialogChrome.ButtonHeight + pad;
        var previewHeight = Math.Max(200, Math.Min(620, maxHeight - previewTop - fixedBelow));
        var pagerTop = previewTop + previewHeight + 12;
        var dividerTop = pagerTop + 30 + 12;
        var buttonTop = dividerTop + 20;
        ClientSize = new Size(width, buttonTop + DialogChrome.ButtonHeight + pad);

        var header = DialogChrome.CreateHeader(this, "Preview and print", report.Title, width);
        var controls = new List<Control> { header };
        var fields = new (string Caption, ComboBox Box)[] { ("Printer", _printer), ("Paper", _paper), ("Orientation", _orientation) };
        for (var i = 0; i < fields.Length; i++)
        {
            var x = columns == 3 ? pad + i * (fieldWidth + 16) : pad;
            var y = columns == 3 ? bodyTop : bodyTop + i * 76;
            var caption = PayrollUi.Caption(fields[i].Caption);
            caption.Location = new Point(x, y);
            caption.Size = new Size(fieldWidth, 20);
            controls.Add(caption);
            controls.Add(new CardField(fields[i].Box) { Location = new Point(x, y + 22), Size = new Size(fieldWidth, 38) });
        }

        _notice.Font = new Font("Segoe UI", 9F);
        _notice.AutoSize = false;
        _notice.AutoEllipsis = true;
        _notice.Location = new Point(pad, noticeTop);
        _notice.Size = new Size(innerWidth, 20);

        _pageHost = new Panel
        {
            Location = new Point(pad, previewTop),
            Size = new Size(innerWidth, previewHeight),
            BackColor = PreviewSurface,
            AutoScroll = true
        };
        _page.Location = new Point(8, 8);
        _pageHost.Controls.Add(_page);

        _pageLabel.Font = DialogChrome.SubtitleFont;
        _pageLabel.ForeColor = DialogChrome.MutedColor;
        _pageLabel.AutoSize = false;
        _pageLabel.TextAlign = ContentAlignment.MiddleLeft;
        _pageLabel.Location = new Point(pad, pagerTop);
        _pageLabel.Size = new Size(130, 30);
        _previous.Size = new Size(96, 30);
        _previous.Location = new Point(pad + 134, pagerTop);
        _previous.Click += (_, _) => ShowPage(_pageIndex - 1);
        _next.Size = new Size(96, 30);
        _next.Location = new Point(pad + 134 + 104, pagerTop);
        _next.Click += (_, _) => ShowPage(_pageIndex + 1);

        _print.Location = new Point(width - pad - _print.Width, buttonTop);
        _print.Click += (_, _) => Print();
        var cancel = new DialogButton("Close", primary: false) { DialogResult = DialogResult.Cancel };
        cancel.Location = new Point(_print.Left - 12 - cancel.Width, buttonTop);

        controls.AddRange([_notice, _pageHost, _pageLabel, _previous, _next, DialogChrome.CreateDivider(width, dividerTop), cancel, _print]);
        Controls.AddRange([.. controls]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        CancelButton = cancel;
        ResumeLayout(false);
        PerformLayout();

        _orientation.Items.AddRange(["Portrait", "Landscape"]);
        _orientation.SelectedIndex = report.Columns.Count > 6 ? 1 : 0;
        _hasPrinter = LoadPrinters();
        _printer.SelectedIndexChanged += (_, _) => LoadPapers();
        _paper.SelectedIndexChanged += (_, _) => Relayout();
        _orientation.SelectedIndexChanged += (_, _) => Relayout();
        _pageHost.Resize += (_, _) => SizePage();
        LoadPapers();
    }

    private PaperSize SelectedPaper => (_paper.SelectedItem as PaperOption)?.Paper ?? new PaperSize("Letter", 850, 1100);
    private bool Landscape => _orientation.SelectedIndex == 1;
    private Size PageSize => Landscape
        ? new Size(SelectedPaper.Height, SelectedPaper.Width)
        : new Size(SelectedPaper.Width, SelectedPaper.Height);

    private bool LoadPrinters()
    {
        var installed = new List<string>();
        try
        {
            foreach (string name in PrinterSettings.InstalledPrinters)
                installed.Add(name);
        }
        catch (Exception)
        {
            // The print spooler is not available; the report can still be previewed and exported.
        }

        if (installed.Count == 0)
        {
            _printer.Items.Add("No printer installed");
            _printer.SelectedIndex = 0;
            _printer.Enabled = false;
            return false;
        }

        _printer.Items.AddRange([.. installed]);
        var preferred = new PrinterSettings().PrinterName;
        var index = installed.FindIndex(name => string.Equals(name, preferred, StringComparison.OrdinalIgnoreCase));
        _printer.SelectedIndex = index >= 0 ? index : 0;
        return true;
    }

    private void LoadPapers()
    {
        _paper.Items.Clear();
        _printerSettings = null;
        if (!_hasPrinter || _printer.SelectedItem is not string printerName)
        {
            _paper.Items.Add(new PaperOption(new PaperSize("Letter", 850, 1100)));
            _paper.Items.Add(new PaperOption(new PaperSize("A4", 827, 1169)));
            _paper.SelectedIndex = 0;
            _print.Enabled = false;
            SetNotice("No printer is configured on this computer. You can preview the report, or export it to CSV.", ErrorColor);
            return;
        }

        var settings = new PrinterSettings { PrinterName = printerName };
        if (!settings.IsValid)
        {
            _paper.Items.Add(new PaperOption(new PaperSize("Letter", 850, 1100)));
            _paper.SelectedIndex = 0;
            _print.Enabled = false;
            SetNotice($"The printer \"{printerName}\" is not available. Choose another printer.", ErrorColor);
            return;
        }

        _printerSettings = settings;
        foreach (PaperSize paper in settings.PaperSizes)
            if (paper.Width > 0 && paper.Height > 0)
                _paper.Items.Add(new PaperOption(paper));
        if (_paper.Items.Count == 0)
            _paper.Items.Add(new PaperOption(new PaperSize("Letter", 850, 1100)));

        var defaultPaper = settings.DefaultPageSettings.PaperSize;
        var options = _paper.Items.Cast<PaperOption>().ToList();
        var index = options.FindIndex(option => option.Paper.Kind == defaultPaper.Kind && option.Paper.Width == defaultPaper.Width);
        _print.Enabled = true;
        SetNotice($"Printing to \"{printerName}\".", DialogChrome.MutedColor);
        _paper.SelectedIndex = index >= 0 ? index : 0;
    }

    private void SetNotice(string text, Color color)
    {
        _notice.Text = text;
        _notice.ForeColor = color;
    }

    private RectangleF ContentBounds()
    {
        var size = PageSize;
        return new RectangleF(Margin100, Margin100, size.Width - Margin100 * 2, size.Height - Margin100 * 2);
    }

    private void Relayout()
    {
        using var layout = new FinanceReportLayout(_report);
        using var probe = new Bitmap(1, 1);
        probe.SetResolution(100f, 100f);
        using var graphics = Graphics.FromImage(probe);
        FinanceReportLayout.Prepare(graphics);
        layout.Paginate(graphics, ContentBounds());
        _pageCount = layout.PageCount;
        SizePage();
        ShowPage(Math.Min(_pageIndex, _pageCount - 1));
    }

    private void SizePage()
    {
        var size = PageSize;
        var available = Math.Max(120, _pageHost.ClientSize.Width - 16 - SystemInformation.VerticalScrollBarWidth);
        _page.Size = new Size(available, Math.Max(1, (int)Math.Round(available * size.Height / (float)Math.Max(1, size.Width))));
    }

    private void ShowPage(int index)
    {
        _pageIndex = Math.Clamp(index, 0, _pageCount - 1);
        _pageLabel.Text = _pageCount == 1 ? "1 page" : $"Page {_pageIndex + 1} of {_pageCount}";
        _previous.Enabled = _pageIndex > 0;
        _next.Enabled = _pageIndex < _pageCount - 1;

        var size = PageSize;
        var bitmap = new Bitmap(Math.Max(1, (int)(size.Width * SuperSample)), Math.Max(1, (int)(size.Height * SuperSample)));
        bitmap.SetResolution(100f * SuperSample, 100f * SuperSample);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var layout = new FinanceReportLayout(_report))
        {
            graphics.Clear(Color.White);
            FinanceReportLayout.Prepare(graphics);
            graphics.ScaleTransform(SuperSample, SuperSample);
            layout.Paginate(graphics, ContentBounds());
            layout.DrawPage(graphics, ContentBounds(), _pageIndex);
        }

        _page.ShowPage(bitmap);
        _pageHost.AutoScrollPosition = Point.Empty;
    }

    private void Print()
    {
        if (_printerSettings is null)
            return;

        try
        {
            using var layout = new FinanceReportLayout(_report);
            using var document = new PrintDocument { DocumentName = _report.Title };
            document.PrinterSettings.PrinterName = _printerSettings.PrinterName;
            if (!document.PrinterSettings.IsValid)
            {
                SetNotice($"The printer \"{_printerSettings.PrinterName}\" is not available. Choose another printer.", ErrorColor);
                return;
            }

            document.DefaultPageSettings.PaperSize = SelectedPaper;
            document.DefaultPageSettings.Landscape = Landscape;
            var page = 0;
            document.BeginPrint += (_, _) => page = 0;
            document.PrintPage += (_, e) =>
            {
                if (e.Graphics is null)
                {
                    e.Cancel = true;
                    return;
                }

                // Measure from the paper edge, as in the preview.
                e.Graphics.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);
                FinanceReportLayout.Prepare(e.Graphics);
                var bounds = ContentBounds();
                if (page == 0)
                    layout.Paginate(e.Graphics, bounds);
                layout.DrawPage(e.Graphics, bounds, page);
                page++;
                e.HasMorePages = page < layout.PageCount;
            };

            document.Print();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "The report was not printed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private sealed record PaperOption(PaperSize Paper)
    {
        public override string ToString()
        {
            var size = $"{Paper.Width / 100f:0.##} × {Paper.Height / 100f:0.##} in";
            return string.IsNullOrWhiteSpace(Paper.PaperName) ? size : $"{Paper.PaperName} ({size})";
        }
    }

    private sealed class PageView : Control
    {
        private Bitmap? _bitmap;

        internal PageView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        internal void ShowPage(Bitmap bitmap)
        {
            var previous = _bitmap;
            _bitmap = bitmap;
            previous?.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (_bitmap is null)
                e.Graphics.Clear(BackColor);
            else
                e.Graphics.DrawImage(_bitmap, new Rectangle(Point.Empty, ClientSize));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _bitmap?.Dispose();
                _bitmap = null;
            }

            base.Dispose(disposing);
        }
    }
}
