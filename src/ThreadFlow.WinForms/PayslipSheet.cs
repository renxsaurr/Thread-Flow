using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;
using ThreadFlow.WinForms.Theme.Colors;
using MessageBox = ThreadFlow.WinForms.Theme.AppMessageBox;

namespace ThreadFlow.WinForms;

/// <summary>The saved results of one payroll run, ready to print as payslips.</summary>
internal sealed record PayslipSource(
    PayrollRunRowDto Run,
    IReadOnlyList<PayrollRunEmployeeDto> Employees,
    string CompanyName);

/// <summary>
/// Draws payslips six to a sheet: two columns by three rows, separated by dashed cut lines.
/// Every measure is in hundredths of an inch, the unit a printer page uses, so the preview and
/// the printer share one renderer and the sheet shown is the sheet that comes out.
/// </summary>
internal static class PayslipSheet
{
    internal const int Columns = 2;
    internal const int Rows = 3;
    internal const int SlipsPerSheet = Columns * Rows;

    /// <summary>Long bond paper, 8.5 × 13 inches, in hundredths of an inch.</summary>
    internal const int LongBondWidth = 850;
    internal const int LongBondHeight = 1300;

    /// <summary>The margin kept around the sheet, unless the printer needs a wider one.</summary>
    internal const int PreferredMargin = 40;

    private const int Gutter = 30;
    private const int SlipPadding = 14;
    private const int MinimumScaleStep = 12; // 1.00, 0.95 … 0.45
    private const float ScaleStep = 0.05f;

    private static readonly Pallets Palette = new();
    private static readonly Color Ink = Color.FromArgb(17, 24, 39);
    private static readonly Color Muted = Color.FromArgb(92, 99, 112);
    private static readonly Color RuleColor = Color.FromArgb(203, 210, 222);
    private static readonly Color CutColor = Color.FromArgb(140, 148, 160);
    private static readonly Color NetBand = Color.FromArgb(236, 241, 252);

    internal static int SheetCount(int slips) => Math.Max(1, (slips + SlipsPerSheet - 1) / SlipsPerSheet);

    internal static bool IsLongBond(PaperSize paper) =>
        Math.Abs(paper.Width - LongBondWidth) <= 5 && Math.Abs(paper.Height - LongBondHeight) <= 5;

    internal static PaperSize LongBondPaper() =>
        new("Long bond", LongBondWidth, LongBondHeight);

    /// <summary>
    /// Margins for a page: the preferred margin, widened where the printer cannot print that
    /// close to the edge, so no slip falls outside the printable area.
    /// </summary>
    internal static Margins MarginsFor(PageSettings? settings, PaperSize paper)
    {
        int left = PreferredMargin, top = PreferredMargin, right = PreferredMargin, bottom = PreferredMargin;
        if (settings is not null)
        {
            try
            {
                var area = settings.PrintableArea;
                left = Math.Max(left, (int)Math.Ceiling(area.Left) + 5);
                top = Math.Max(top, (int)Math.Ceiling(area.Top) + 5);
                right = Math.Max(right, (int)Math.Ceiling(paper.Width - area.Right) + 5);
                bottom = Math.Max(bottom, (int)Math.Ceiling(paper.Height - area.Bottom) + 5);
            }
            catch (Exception)
            {
                // No printer to ask: the preferred margin stands.
            }
        }

        return new Margins(left, right, top, bottom);
    }

    /// <summary>The sheet minus its margins, in hundredths of an inch from the paper's corner.</summary>
    internal static Rectangle ContentBounds(PaperSize paper, Margins margins) => new(
        margins.Left,
        margins.Top,
        Math.Max(1, paper.Width - margins.Left - margins.Right),
        Math.Max(1, paper.Height - margins.Top - margins.Bottom));

    internal static void PrepareGraphics(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
    }

    /// <summary>
    /// Draws one sheet. Slots past the last employee stay blank. Returns false if any slip
    /// needed more room than its section, even at the smallest type.
    /// </summary>
    internal static bool DrawSheet(Graphics graphics, Rectangle bounds, PayslipSource source, int sheetIndex)
    {
        var slipWidth = (bounds.Width - Gutter * (Columns - 1)) / Columns;
        var slipHeight = (bounds.Height - Gutter * (Rows - 1)) / Rows;

        DrawCutLines(graphics, bounds, slipWidth, slipHeight);

        var allFit = true;
        for (var slot = 0; slot < SlipsPerSheet; slot++)
        {
            var index = sheetIndex * SlipsPerSheet + slot;
            if (index >= source.Employees.Count)
                break;

            var slip = new Rectangle(
                bounds.Left + slot % Columns * (slipWidth + Gutter),
                bounds.Top + slot / Columns * (slipHeight + Gutter),
                slipWidth,
                slipHeight);
            allFit &= DrawSlip(graphics, slip, source, source.Employees[index]);
        }

        return allFit;
    }

    /// <summary>True when every slip of the run fits its section without shrinking past the minimum.</summary>
    internal static bool AllSlipsFit(Graphics graphics, Rectangle bounds, PayslipSource source)
    {
        var slipWidth = (bounds.Width - Gutter * (Columns - 1)) / Columns;
        var slipHeight = (bounds.Height - Gutter * (Rows - 1)) / Rows;
        var inner = Inner(new Rectangle(0, 0, slipWidth, slipHeight));
        return source.Employees.All(employee => FitScale(graphics, inner, source, employee).Fits);
    }

    private static RectangleF Inner(Rectangle slip) => new(
        slip.Left + SlipPadding,
        slip.Top + SlipPadding,
        Math.Max(1, slip.Width - SlipPadding * 2),
        Math.Max(1, slip.Height - SlipPadding * 2));

    private static void DrawCutLines(Graphics graphics, Rectangle bounds, int slipWidth, int slipHeight)
    {
        using var pen = new Pen(CutColor, 1.2f) { DashPattern = [6f, 4f] };
        using var scissorsFont = new Font("Segoe UI Symbol", 11f, FontStyle.Regular, GraphicsUnit.World);
        using var scissorsBrush = new SolidBrush(CutColor);
        using var paper = new SolidBrush(Color.White);

        // One vertical cut down the middle and a horizontal cut between each row.
        for (var column = 1; column < Columns; column++)
        {
            var x = bounds.Left + column * (slipWidth + Gutter) - Gutter / 2f;
            graphics.DrawLine(pen, x, bounds.Top, x, bounds.Bottom);
        }

        for (var row = 1; row < Rows; row++)
        {
            var y = bounds.Top + row * (slipHeight + Gutter) - Gutter / 2f;
            graphics.DrawLine(pen, bounds.Left, y, bounds.Right, y);

            var mark = new RectangleF(bounds.Left, y - 7, 16, 14);
            graphics.FillRectangle(paper, mark);
            graphics.DrawString("✂", scissorsFont, scissorsBrush, mark.Left, mark.Top - 2);
        }
    }

    private static bool DrawSlip(Graphics graphics, Rectangle slip, PayslipSource source, PayrollRunEmployeeDto employee)
    {
        using (var border = new Pen(RuleColor, 1f))
            graphics.DrawRectangle(border, slip);

        var inner = Inner(slip);
        var (scale, fits) = FitScale(graphics, inner, source, employee);

        var state = graphics.Save();
        graphics.SetClip(slip);
        using (var fonts = new SlipFonts(scale))
            Compose(graphics, inner, source, employee, fonts, draw: true);
        graphics.Restore(state);
        return fits;
    }

    /// <summary>
    /// The largest type size at which the slip fits its section. Long names and components
    /// wrap; when the wrapped text is taller than the section the type steps down instead.
    /// </summary>
    private static (float Scale, bool Fits) FitScale(
        Graphics graphics, RectangleF inner, PayslipSource source, PayrollRunEmployeeDto employee)
    {
        for (var step = 0; step <= MinimumScaleStep; step++)
        {
            var scale = 1f - step * ScaleStep;
            using var fonts = new SlipFonts(scale);
            if (Compose(graphics, inner, source, employee, fonts, draw: false) <= inner.Height)
                return (scale, true);
        }

        return (1f - MinimumScaleStep * ScaleStep, false);
    }

    /// <summary>Lays the slip out top to bottom and returns the height it used.</summary>
    private static float Compose(
        Graphics graphics,
        RectangleF area,
        PayslipSource source,
        PayrollRunEmployeeDto employee,
        SlipFonts fonts,
        bool draw)
    {
        var run = source.Run;
        var writer = new SlipWriter(graphics, area.Left, area.Width, area.Top, draw);

        // Company, branch and run.
        writer.Text(source.CompanyName, fonts.Company, Ink);
        writer.Text($"Branch: {Display(employee.BranchName)}", fonts.Small, Muted);
        writer.Space(fonts.Gap);
        writer.Pair("PAYSLIP", fonts.Title, Palette.Primary.Color, $"Run {run.Number}", fonts.Small, Muted);
        writer.Rule(RuleColor, 1f, fonts.Gap);

        // Who it belongs to.
        writer.Text(Display(employee.EmployeeName), fonts.Name, Ink);
        var identity = $"Employee no. {Display(employee.EmployeeNumber)}" +
            (string.IsNullOrWhiteSpace(employee.JobTitle) ? string.Empty : $" · {employee.JobTitle}");
        writer.Text(identity, fonts.Small, Muted);
        writer.Space(fonts.Gap);

        // Period and attendance used.
        writer.Detail("Pay period", $"{run.PeriodStart:MMM d, yyyy} – {run.PeriodEnd:MMM d, yyyy}", fonts);
        writer.Detail("Pay date", $"{run.PayDate:MMM d, yyyy}", fonts);
        writer.Detail("Pay basis", PayBasisText(employee), fonts);
        writer.Detail("Attendance", AttendanceText(employee), fonts);

        // Payment details only once they have actually been recorded on the run.
        if (run.PaidDate is DateTime paid)
            writer.Detail("Paid on", $"{paid:MMM d, yyyy}", fonts);
        if (!string.IsNullOrWhiteSpace(run.PaymentMethod) && run.PaidDate is not null)
            writer.Detail("Method", run.PaymentMethod, fonts);
        if (!string.IsNullOrWhiteSpace(run.PaymentReference) && run.PaidDate is not null)
            writer.Detail("Reference", run.PaymentReference, fonts);

        writer.Space(fonts.Gap);

        // Earnings, then deductions, each with its total.
        Section(writer, fonts, "EARNINGS", employee.Items.Where(item => item.Kind == "Earning"), "No earnings");
        writer.Rule(RuleColor, 0.8f, fonts.Gap / 2);
        writer.Pair("Gross pay", fonts.Strong, Ink, PayrollUi.Money(employee.GrossPay), fonts.Strong, Ink);
        writer.Space(fonts.Gap);

        Section(writer, fonts, "DEDUCTIONS", employee.Items.Where(item => item.Kind == "Deduction"), "No deductions");
        writer.Rule(RuleColor, 0.8f, fonts.Gap / 2);
        writer.Pair("Total deductions", fonts.Strong, Ink, PayrollUi.Money(employee.Deductions), fonts.Strong, Ink);
        writer.Space(fonts.Gap);

        writer.Band("NET PAY", fonts.Title, PayrollUi.Money(employee.NetPay), fonts.Net, NetBand, Ink, fonts.Gap);

        return writer.Y - area.Top;
    }

    private static void Section(
        SlipWriter writer, SlipFonts fonts, string title, IEnumerable<PayrollRunItemDto> items, string empty)
    {
        writer.Text(title, fonts.Caption, Muted);
        var any = false;
        foreach (var item in items)
        {
            any = true;
            writer.Pair(Display(item.Name), fonts.Body, Ink, PayrollUi.Money(item.Amount), fonts.Body, Ink);
        }

        if (!any)
            writer.Text(empty, fonts.Body, Muted);
    }

    private static string PayBasisText(PayrollRunEmployeeDto employee)
    {
        var label = Display(employee.PayBasisLabel);
        return employee.PayRate is decimal rate ? $"{label} · {PayrollUi.Money(rate)}" : label;
    }

    private static string AttendanceText(PayrollRunEmployeeDto employee)
    {
        var parts = new List<string>();
        if (string.Equals(employee.PayBasis, "hourly", StringComparison.OrdinalIgnoreCase))
            parts.Add($"{employee.HoursWorked:0.##} hour(s) worked");
        else
            parts.Add($"{employee.DaysWorked} day(s) worked");

        if (employee.LeaveDays > 0)
            parts.Add($"{employee.LeaveDays} leave day(s)");
        if (employee.AbsentDays > 0)
            parts.Add($"{employee.AbsentDays} absent day(s)");
        if (employee.OvertimeHours > 0)
            parts.Add($"{employee.OvertimeHours:0.##} overtime hour(s)");
        return string.Join(" · ", parts);
    }

    private static string Display(string? text) => string.IsNullOrWhiteSpace(text) ? "—" : text.Trim();

    /// <summary>Type for one slip. Sizes are points converted to hundredths of an inch.</summary>
    private sealed class SlipFonts : IDisposable
    {
        internal SlipFonts(float scale)
        {
            Company = Make(9.5f, FontStyle.Bold);
            Name = Make(9.5f, FontStyle.Bold);
            Title = Make(8f, FontStyle.Bold);
            Net = Make(11f, FontStyle.Bold);
            Strong = Make(7.5f, FontStyle.Bold);
            Body = Make(7.5f, FontStyle.Regular);
            Small = Make(7f, FontStyle.Regular);
            Caption = Make(6.5f, FontStyle.Bold);
            Gap = 5f * scale;

            Font Make(float points, FontStyle style) =>
                new("Segoe UI", points * scale * 100f / 72f, style, GraphicsUnit.World);
        }

        internal Font Company { get; }
        internal Font Name { get; }
        internal Font Title { get; }
        internal Font Net { get; }
        internal Font Strong { get; }
        internal Font Body { get; }
        internal Font Small { get; }
        internal Font Caption { get; }
        internal float Gap { get; }

        public void Dispose()
        {
            foreach (var font in new[] { Company, Name, Title, Net, Strong, Body, Small, Caption })
                font.Dispose();
        }
    }

    /// <summary>
    /// Writes a slip line by line. The same calls measure (draw = false) and draw, so the
    /// height used to choose the type size is exactly the height that gets drawn.
    /// </summary>
    private sealed class SlipWriter(Graphics graphics, float left, float width, float top, bool draw)
    {
        private static readonly StringFormat Wrap = new(StringFormatFlags.NoClip)
        {
            Trimming = StringTrimming.None,
            HotkeyPrefix = HotkeyPrefix.None
        };

        private static readonly StringFormat SingleLine = new(StringFormatFlags.NoWrap | StringFormatFlags.NoClip)
        {
            Trimming = StringTrimming.None,
            HotkeyPrefix = HotkeyPrefix.None
        };

        internal float Y { get; private set; } = top;

        internal void Space(float height) => Y += height;

        internal void Text(string text, Font font, Color color) =>
            Y += Draw(text, font, color, left, Y, width);

        internal void Rule(Color color, float thickness, float space)
        {
            Y += space / 2;
            if (draw)
            {
                using var pen = new Pen(color, thickness);
                graphics.DrawLine(pen, left, Y, left + width, Y);
            }

            Y += space / 2 + thickness;
        }

        /// <summary>A label and its value: the label keeps a fixed share and the value wraps.</summary>
        internal void Detail(string label, string value, SlipFonts fonts)
        {
            var labelWidth = width * 0.3f;
            var valueLeft = left + labelWidth + 4;
            var valueWidth = Math.Max(1, width - labelWidth - 4);
            var used = Math.Max(
                Draw(label, fonts.Small, Muted, left, Y, labelWidth),
                Draw(value, fonts.Body, Ink, valueLeft, Y, valueWidth));
            Y += used + 1;
        }

        /// <summary>
        /// Text on the left and an amount on the right. The text wraps in the room the amount
        /// leaves; when the amount is too wide to share the line it moves below.
        /// </summary>
        internal void Pair(string text, Font textFont, Color textColor, string amount, Font amountFont, Color amountColor)
        {
            var amountSize = graphics.MeasureString(amount, amountFont, PointF.Empty, SingleLine);
            var amountWidth = (float)Math.Ceiling(amountSize.Width) + 2;
            var textWidth = width - amountWidth - 8;

            if (textWidth < width * 0.4f)
            {
                Y += Draw(text, textFont, textColor, left, Y, width);
                DrawAmount(amount, amountFont, amountColor, amountWidth, amountSize.Height);
                Y += amountSize.Height + 1;
                return;
            }

            var textHeight = Draw(text, textFont, textColor, left, Y, textWidth);
            DrawAmount(amount, amountFont, amountColor, amountWidth, amountSize.Height);
            Y += Math.Max(textHeight, amountSize.Height) + 1;
        }

        /// <summary>A shaded band that holds the net pay, the figure the slip exists for.</summary>
        internal void Band(string label, Font labelFont, string amount, Font amountFont, Color fill, Color color, float padding)
        {
            var bandTop = Y;
            var amountSize = graphics.MeasureString(amount, amountFont, PointF.Empty, SingleLine);
            var labelSize = graphics.MeasureString(label, labelFont, PointF.Empty, SingleLine);
            var inner = width - padding * 2;
            var stacked = labelSize.Width + amountSize.Width + 8 > inner;
            var height = (stacked ? labelSize.Height + amountSize.Height : Math.Max(labelSize.Height, amountSize.Height))
                + padding * 2;

            if (draw)
            {
                using var brush = new SolidBrush(fill);
                graphics.FillRectangle(brush, left, bandTop, width, height);
                using var textBrush = new SolidBrush(color);
                var labelTop = stacked
                    ? bandTop + padding
                    : bandTop + padding + (Math.Max(labelSize.Height, amountSize.Height) - labelSize.Height) / 2;
                graphics.DrawString(label, labelFont, textBrush, left + padding, labelTop, SingleLine);
                var amountTop = stacked ? labelTop + labelSize.Height : bandTop + padding;
                graphics.DrawString(amount, amountFont, textBrush,
                    left + width - padding - amountSize.Width, amountTop, SingleLine);
            }

            Y += height;
        }

        private void DrawAmount(string amount, Font font, Color color, float amountWidth, float height)
        {
            if (!draw)
                return;

            using var brush = new SolidBrush(color);
            using var format = (StringFormat)SingleLine.Clone();
            format.Alignment = StringAlignment.Far;
            graphics.DrawString(amount, font, brush, new RectangleF(left + width - amountWidth, Y, amountWidth, height), format);
        }

        private float Draw(string text, Font font, Color color, float x, float y, float boxWidth)
        {
            var size = graphics.MeasureString(text, font, new SizeF(boxWidth, float.MaxValue), Wrap);
            var height = (float)Math.Ceiling(size.Height);
            if (draw)
            {
                using var brush = new SolidBrush(color);
                graphics.DrawString(text, font, brush, new RectangleF(x, y, boxWidth, height + 1), Wrap);
            }

            return height;
        }
    }
}

/// <summary>
/// The payslips of one run as they will come out of the printer, sheet by sheet. Nothing is
/// recorded here: closing returns to where it was opened, and printing only prints.
/// </summary>
internal sealed class PayslipPreviewDialog : Form
{
    private const int PreferredWidth = 900;
    private const int PreferredPreviewHeight = 620;
    private const int MinimumPreviewHeight = 220;
    private const int FieldGap = 16;
    private const int NoticeHeight = 40;
    private const float SuperSample = 2f;
    private static readonly Color PreviewSurface = Color.FromArgb(236, 240, 247);
    private static readonly Color WarningColor = Color.FromArgb(146, 90, 12);
    private static readonly Color ErrorColor = Color.FromArgb(185, 28, 28);

    private readonly PayslipSource _source;
    private readonly int _sheets;
    private readonly ComboBox _printer = new SelectBox();
    private readonly ComboBox _paper = new SelectBox();
    private readonly Label _notice = new();
    private readonly Panel _paperHost;
    private readonly SheetView _sheet = new();
    private readonly Label _pageLabel = new();
    private readonly DialogButton _previous = new("Previous", primary: false);
    private readonly DialogButton _next = new("Next", primary: false);
    private readonly DialogButton _print = new("Print payslips", primary: true);
    private readonly bool _hasPrinter;
    private PrinterSettings? _printerSettings;
    private int _pageIndex;

    internal PayslipPreviewDialog(PayslipSource source)
    {
        _source = source;
        _sheets = PayslipSheet.SheetCount(source.Employees.Count);

        ThreadFlowTheme.Apply(this);
        DialogChrome.Prepare(this);
        SuspendLayout();

        // Keep the card on screen: on a short display the sheet area gives up its height first.
        var pad = DialogChrome.Pad;
        var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var maxWidth = Math.Max(420, (int)((workArea.Width - 48) / scale));
        var maxHeight = Math.Max(460, (int)((workArea.Height - 48) / scale));
        var width = Math.Min(PreferredWidth, maxWidth);
        var innerWidth = width - pad * 2;
        var bodyTop = DialogChrome.HeaderHeight + 12;

        var twoColumns = innerWidth >= 520;
        var fieldWidth = twoColumns ? (innerWidth - FieldGap) / 2 : innerWidth;
        var fieldsHeight = twoColumns ? 60 : 60 + 16 + 60;
        var noticeTop = bodyTop + fieldsHeight + 8;
        var previewTop = noticeTop + NoticeHeight + 8;
        var fixedBelow = 12 + 30 + 12 + 20 + DialogChrome.ButtonHeight + pad;
        var previewHeight = Math.Max(
            MinimumPreviewHeight, Math.Min(PreferredPreviewHeight, maxHeight - previewTop - fixedBelow));
        var pagerTop = previewTop + previewHeight + 12;
        var dividerTop = pagerTop + 30 + 12;
        var buttonTop = dividerTop + 20;

        var run = source.Run;
        Text = $"Payslips · {run.Number}";
        ClientSize = new Size(width, buttonTop + DialogChrome.ButtonHeight + pad);

        var header = DialogChrome.CreateHeader(
            this,
            "Preview payslips",
            $"{run.Number} · {run.PeriodStart:MMM d} – {run.PeriodEnd:MMM d, yyyy} · " +
            $"{source.Employees.Count} employee(s) on {_sheets} sheet(s), six slips per sheet",
            width);

        var printerCaption = PayrollUi.Caption("Printer");
        printerCaption.Location = new Point(pad, bodyTop);
        printerCaption.Size = new Size(fieldWidth, 20);
        var printerField = new CardField(_printer) { Location = new Point(pad, bodyTop + 22), Size = new Size(fieldWidth, 38) };

        var paperX = twoColumns ? pad + fieldWidth + FieldGap : pad;
        var paperY = twoColumns ? bodyTop : bodyTop + 76;
        var paperCaption = PayrollUi.Caption("Paper (portrait)");
        paperCaption.Location = new Point(paperX, paperY);
        paperCaption.Size = new Size(fieldWidth, 20);
        var paperField = new CardField(_paper) { Location = new Point(paperX, paperY + 22), Size = new Size(fieldWidth, 38) };

        _notice.Font = new Font("Segoe UI", 9F);
        _notice.BackColor = Color.Transparent;
        _notice.AutoSize = false;
        _notice.AutoEllipsis = false;
        _notice.TextAlign = ContentAlignment.TopLeft;
        _notice.Location = new Point(pad, noticeTop);
        _notice.Size = new Size(innerWidth, NoticeHeight);

        _paperHost = new Panel
        {
            Location = new Point(pad, previewTop),
            Size = new Size(innerWidth, previewHeight),
            BackColor = PreviewSurface,
            AutoScroll = true
        };
        _sheet.Location = new Point(8, 8);
        _paperHost.Controls.Add(_sheet);

        _pageLabel.Font = DialogChrome.SubtitleFont;
        _pageLabel.ForeColor = DialogChrome.MutedColor;
        _pageLabel.BackColor = Color.Transparent;
        _pageLabel.AutoSize = false;
        _pageLabel.TextAlign = ContentAlignment.MiddleLeft;
        _pageLabel.Location = new Point(pad, pagerTop);
        _pageLabel.Size = new Size(130, 30);

        _previous.Size = new Size(96, 30);
        _previous.Location = new Point(pad + 134, pagerTop);
        _previous.Click += (_, _) => ShowPage(_pageIndex - 1);
        _next.Size = new Size(96, 30);
        _next.Location = new Point(pad + 134 + 96 + 8, pagerTop);
        _next.Click += (_, _) => ShowPage(_pageIndex + 1);

        _print.Location = new Point(width - pad - _print.Width, buttonTop);
        _print.Click += (_, _) => Print();
        var cancel = new DialogButton("Cancel", primary: false) { DialogResult = DialogResult.Cancel };
        cancel.Location = new Point(_print.Left - 12 - cancel.Width, buttonTop);

        Controls.AddRange([
            header, printerCaption, printerField, paperCaption, paperField, _notice, _paperHost,
            _pageLabel, _previous, _next, DialogChrome.CreateDivider(width, dividerTop), cancel, _print
        ]);

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        CancelButton = cancel;

        ResumeLayout(false);
        PerformLayout();

        _hasPrinter = LoadPrinters();
        _printer.SelectedIndexChanged += (_, _) => LoadPapers();
        _paper.SelectedIndexChanged += (_, _) => PaperChanged();
        _paperHost.Resize += (_, _) => SizeSheet();
        LoadPapers();
    }

    private PaperSize SelectedPaper =>
        (_paper.SelectedItem as PaperOption)?.Paper ?? PayslipSheet.LongBondPaper();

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
            // The print spooler is not available; the sheets can still be reviewed.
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

    /// <summary>
    /// Lists the chosen printer's paper sizes and picks long bond. When the printer does not
    /// offer it, a nearby size is picked and the notice says so, so the user can choose.
    /// </summary>
    private void LoadPapers()
    {
        _paper.Items.Clear();
        _printerSettings = null;

        if (!_hasPrinter || _printer.SelectedItem is not string printerName)
        {
            _paper.Items.Add(new PaperOption(PayslipSheet.LongBondPaper()));
            _paper.SelectedIndex = 0;
            _paper.Enabled = false;
            _print.Enabled = false;
            SetNotice(
                "No printer is configured on this computer. You can review the payslips on long bond " +
                "(8.5 × 13 in); add a printer in Windows to print them.",
                ErrorColor);
            return;
        }

        var settings = new PrinterSettings { PrinterName = printerName };
        if (!settings.IsValid)
        {
            _paper.Items.Add(new PaperOption(PayslipSheet.LongBondPaper()));
            _paper.SelectedIndex = 0;
            _paper.Enabled = false;
            _print.Enabled = false;
            SetNotice($"The printer \"{printerName}\" is not available. Choose another printer.", ErrorColor);
            return;
        }

        _printerSettings = settings;
        foreach (PaperSize paper in settings.PaperSizes)
        {
            if (paper.Width > 0 && paper.Height > 0)
                _paper.Items.Add(new PaperOption(paper));
        }

        if (_paper.Items.Count == 0)
            _paper.Items.Add(new PaperOption(PayslipSheet.LongBondPaper()));

        var options = _paper.Items.Cast<PaperOption>().ToList();
        var longBond = options.FindIndex(option => PayslipSheet.IsLongBond(option.Paper));
        var fallback = longBond >= 0 ? longBond : FallbackPaper(options);

        _paper.Enabled = true;
        _print.Enabled = true;
        // Changing the selection redraws the sheet through PaperChanged.
        _paper.SelectedIndex = fallback;
    }

    /// <summary>Legal is the closest common size to long bond, then Letter, then A4.</summary>
    private static int FallbackPaper(List<PaperOption> options)
    {
        foreach (var kind in new[] { PaperKind.Legal, PaperKind.Letter, PaperKind.A4 })
        {
            var index = options.FindIndex(option => option.Paper.Kind == kind);
            if (index >= 0)
                return index;
        }

        return 0;
    }

    private void PaperChanged()
    {
        if (_printerSettings is not null)
        {
            var paper = SelectedPaper;
            var printerName = _printerSettings.PrinterName;
            var offersLongBond = _paper.Items.Cast<PaperOption>().Any(option => PayslipSheet.IsLongBond(option.Paper));

            if (PayslipSheet.IsLongBond(paper))
                SetNotice($"Long bond (8.5 × 13 in), portrait, on \"{printerName}\". Cut along the dashed lines.", DialogChrome.MutedColor);
            else if (!offersLongBond)
                SetNotice(
                    $"\"{printerName}\" does not offer long bond (8.5 × 13 in) paper. Choose an available " +
                    "paper size above; the six slips are resized to fit it.",
                    WarningColor);
            else
                SetNotice($"{new PaperOption(paper)}, portrait. Long bond (8.5 × 13 in) is also available.", DialogChrome.MutedColor);
        }

        SizeSheet();
        ShowPage(_pageIndex);
        WarnIfCrowded();
    }

    private void SetNotice(string text, Color color)
    {
        _notice.Text = text;
        _notice.ForeColor = color;
    }

    /// <summary>The sheet at the width of the preview, with the rest reached by scrolling.</summary>
    private void SizeSheet()
    {
        var paper = SelectedPaper;
        var available = Math.Max(120, _paperHost.ClientSize.Width - 16 - SystemInformation.VerticalScrollBarWidth);
        var height = (int)Math.Round(available * paper.Height / (float)Math.Max(1, paper.Width));
        _sheet.Size = new Size(available, Math.Max(1, height));
    }

    private Margins CurrentMargins()
    {
        var paper = SelectedPaper;
        PageSettings? page = null;
        if (_printerSettings is not null)
        {
            page = new PageSettings(_printerSettings) { PaperSize = paper, Landscape = false };
        }

        return PayslipSheet.MarginsFor(page, paper);
    }

    private void ShowPage(int index)
    {
        _pageIndex = Math.Clamp(index, 0, _sheets - 1);
        _pageLabel.Text = _sheets == 1 ? "1 sheet" : $"Sheet {_pageIndex + 1} of {_sheets}";
        _previous.Enabled = _pageIndex > 0;
        _next.Enabled = _pageIndex < _sheets - 1;
        _sheet.ShowPage(RenderSheet(_pageIndex));
        _paperHost.AutoScrollPosition = Point.Empty;
    }

    private Bitmap RenderSheet(int sheetIndex)
    {
        var paper = SelectedPaper;
        var bounds = PayslipSheet.ContentBounds(paper, CurrentMargins());

        // Rendered above screen resolution and scaled down by the control, so the small slip
        // type stays sharp on screen.
        var page = new Bitmap(
            Math.Max(1, (int)Math.Round(paper.Width * SuperSample)),
            Math.Max(1, (int)Math.Round(paper.Height * SuperSample)));
        page.SetResolution(100f * SuperSample, 100f * SuperSample);
        using var graphics = Graphics.FromImage(page);
        graphics.ScaleTransform(SuperSample, SuperSample);
        PayslipSheet.PrepareGraphics(graphics);
        graphics.Clear(Color.White);
        PayslipSheet.DrawSheet(graphics, bounds, _source, sheetIndex);
        return page;
    }

    /// <summary>Says so when a slip has more lines than its section can hold at the smallest type.</summary>
    private void WarnIfCrowded()
    {
        using var probe = new Bitmap(1, 1);
        probe.SetResolution(100f, 100f);
        using var graphics = Graphics.FromImage(probe);
        PayslipSheet.PrepareGraphics(graphics);
        var bounds = PayslipSheet.ContentBounds(SelectedPaper, CurrentMargins());
        if (PayslipSheet.AllSlipsFit(graphics, bounds, _source))
            return;

        SetNotice(
            "At least one slip has more lines than its section can hold on this paper, so its end is cut " +
            "off. Choose a larger paper size.",
            ErrorColor);
    }

    private void Print()
    {
        if (_printerSettings is null)
            return;

        var paper = SelectedPaper;
        try
        {
            using var document = new PrintDocument { DocumentName = $"Payslips {_source.Run.Number}" };
            document.PrinterSettings.PrinterName = _printerSettings.PrinterName;
            if (!document.PrinterSettings.IsValid)
            {
                SetNotice($"The printer \"{_printerSettings.PrinterName}\" is not available. Choose another printer.", ErrorColor);
                return;
            }

            document.DefaultPageSettings.PaperSize = paper;
            document.DefaultPageSettings.Landscape = false;
            document.DefaultPageSettings.Margins = PayslipSheet.MarginsFor(document.DefaultPageSettings, paper);

            var sheet = 0;
            document.BeginPrint += (_, _) => sheet = 0;
            document.PrintPage += (_, e) =>
            {
                if (e.Graphics is null)
                {
                    e.Cancel = true;
                    return;
                }

                // The printer's origin is its printable corner; move it to the paper corner so
                // the margins are measured from the edge of the sheet, as in the preview.
                e.Graphics.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);
                PayslipSheet.PrepareGraphics(e.Graphics);
                PayslipSheet.DrawSheet(e.Graphics, e.MarginBounds, _source, sheet);
                sheet++;
                e.HasMorePages = sheet < _sheets;
            };

            document.Print();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "The payslips were not printed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private sealed record PaperOption(PaperSize Paper)
    {
        public override string ToString()
        {
            var size = $"{Paper.Width / 100f:0.##} × {Paper.Height / 100f:0.##} in";
            if (PayslipSheet.IsLongBond(Paper))
                return $"Long bond ({size})";
            return string.IsNullOrWhiteSpace(Paper.PaperName) ? size : $"{Paper.PaperName} ({size})";
        }
    }

    /// <summary>The white sheet itself, drawn from the same renderer the printer uses.</summary>
    private sealed class SheetView : Control
    {
        private Bitmap? _page;

        internal SheetView()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            BackColor = Color.White;
        }

        internal void ShowPage(Bitmap page)
        {
            var previous = _page;
            _page = page;
            previous?.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (_page is null)
            {
                e.Graphics.Clear(BackColor);
                return;
            }

            e.Graphics.DrawImage(_page, new Rectangle(Point.Empty, ClientSize));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _page?.Dispose();
                _page = null;
            }

            base.Dispose(disposing);
        }
    }
}
