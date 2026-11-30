using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace ThreadFlow.WinForms;

/// <summary>
/// The date inputs on the Branch performance filter bar. The rounded box and the month calendar
/// that opens from it are the same ones the New purchase order dialog uses, so a date reads the
/// same everywhere in the workspace; a reporting range may reach back into the past, so unlike the
/// delivery date every past day stays selectable.
/// </summary>
public sealed partial class BranchManagerForm
{
    /// <summary>
    /// The date input: a rounded box that reads like every other field, shows the chosen day and
    /// opens the themed month calendar.
    /// </summary>
    private sealed class DateField : Control
    {
        private DateTime _value = DateTime.Today;
        private CalendarPopup? _popup;
        private bool _hover;

        public DateField()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable |
                ControlStyles.StandardClick,
                true);

            BackColor = Palette.BackgroundSecondary.Color;
            Font = FieldFont;
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(240, 30);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public DateTime Value
        {
            get => _value;
            set
            {
                _value = value.Date;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;

            Focus();
            ToggleCalendar();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter or Keys.Down)
            {
                ToggleCalendar();
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _popup?.Close();

            base.Dispose(disposing);
        }

        private void ToggleCalendar()
        {
            if (_popup is { Visible: true })
            {
                _popup.Close();
                return;
            }

            var owner = FindForm();
            if (owner is null)
                return;

            var popup = new CalendarPopup(_value);
            popup.DayChosen += date =>
            {
                Value = date;
                popup.Close();
            };
            popup.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_popup, popup))
                    _popup = null;

                if (!IsDisposed)
                    Focus();
            };

            _popup = popup;
            popup.Show(owner);
            popup.PlaceBelow(this);
            popup.Activate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var scale = DeviceDpi / 96f;
            var pad = (int)Math.Round(8 * scale);
            var glyphSize = (int)Math.Round(16 * scale);

            var glyphBounds = new Rectangle(
                Width - pad - glyphSize,
                (Height - glyphSize) / 2,
                glyphSize,
                glyphSize);

            var textRight = glyphBounds.Left - pad;
            var textBounds = new Rectangle(pad, 0, Math.Max(10, textRight - pad), Height);
            var text = _value.ToString("ddd, d MMM yyyy");

            TextRenderer.DrawText(
                g,
                text,
                Font,
                textBounds,
                Palette.TextPrimary.Color,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);

            // Calendar glyph: a rounded page with two rings and a header rule.
            var glyphColor = _hover ? Palette.Primary.Color : Palette.TextSecondary.Color;
            using (var pen = new Pen(glyphColor, MathF.Max(1f, 1.2f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            })
            {
                var body = new Rectangle(
                    glyphBounds.Left,
                    glyphBounds.Top + (int)Math.Round(2 * scale),
                    glyphBounds.Width,
                    glyphBounds.Height - (int)Math.Round(2 * scale));
                using (var path = RoundedRectangle(body, (int)Math.Round(3 * scale)))
                    g.DrawPath(pen, path);

                var ringTop = body.Top - (int)Math.Round(1 * scale);
                var ringBottom = body.Top + (int)Math.Round(4 * scale);
                g.DrawLine(pen, body.Left + body.Width / 3f, ringTop, body.Left + body.Width / 3f, ringBottom);
                g.DrawLine(pen, body.Right - body.Width / 3f, ringTop, body.Right - body.Width / 3f, ringBottom);
                var ruleY = body.Top + body.Height / 3f;
                g.DrawLine(pen, body.Left, ruleY, body.Right, ruleY);
            }
        }
    }

    /// <summary>
    /// The month calendar that drops out of a filter date field: Monday-first grid, ‹ › month steps,
    /// today ringed, the chosen day filled, and Today in the footer.
    /// </summary>
    private sealed class CalendarPopup : Form
    {
        private const int Pad = 12;
        private const int CellWidth = 38;
        private const int CellHeight = 30;
        private const int HeaderHeight = 40;
        private const int WeekdayHeight = 22;
        private const int FooterHeight = 54;
        private const int Columns = 7;
        private const int Rows = 6;

        private static readonly string[] WeekdayLabels = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];
        private static readonly Font MonthFont = new("Segoe UI Semibold", 10F);
        private static readonly Font WeekdayFont = new("Segoe UI Semibold", 7.5F);
        private static readonly Font DayFont = new("Segoe UI", 9F);
        private static readonly Font DayBoldFont = new("Segoe UI Semibold", 9F);
        private static readonly Font LinkFont = new("Segoe UI Semibold", 9F);

        private readonly DateTime _selected;

        private DateTime _month;
        private int _hoverIndex = -1;
        private bool _activated;

        private Rectangle _todayBounds;
        private Rectangle _previousBounds;
        private Rectangle _nextBounds;

        public event Action<DateTime>? DayChosen;

        public CalendarPopup(DateTime selected)
        {
            _selected = selected.Date;
            _month = new DateTime(_selected.Year, _selected.Month, 1);

            Theme.ThreadFlowTheme.Apply(this);

            Text = "Choose a date";
            BackColor = Palette.BackgroundSecondary.Color;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Font = DayFont;
            KeyPreview = true;
            DoubleBuffered = true;
            ClientSize = new Size(
                Pad * 2 + CellWidth * Columns,
                Pad + HeaderHeight + WeekdayHeight + CellHeight * Rows + FooterHeight);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var creation = base.CreateParams;
                creation.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: no taskbar or Alt+Tab entry.
                creation.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return creation;
            }
        }

        /// <summary>Opens under the field, flipping above it when there is no room below.</summary>
        public void PlaceBelow(Control anchor)
        {
            var below = anchor.PointToScreen(new Point(0, anchor.Height + 2));
            var screen = Screen.FromPoint(below).WorkingArea;

            var y = below.Y;
            if (y + Height > screen.Bottom)
            {
                var above = anchor.PointToScreen(Point.Empty);
                y = above.Y - Height - 2;
            }

            var x = Math.Min(below.X, screen.Right - Width);
            Location = new Point(Math.Max(screen.Left, x), Math.Max(screen.Top, y));
        }

        protected override void OnActivated(EventArgs e)
        {
            _activated = true;
            base.OnActivated(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // Only treat this as "the user clicked away" once the calendar actually had focus,
            // so it cannot vanish in the moment it opens.
            if (_activated)
                Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.PageUp)
                ShiftMonth(-1);
            else if (e.KeyCode == Keys.PageDown)
                ShiftMonth(1);

            base.OnKeyDown(e);
        }

        private float DpiScale => DeviceDpi / 96f;
        private int PadPixels => (int)Math.Round(Pad * DpiScale);
        private int CellPixelsWide => (int)Math.Round(CellWidth * DpiScale);
        private int CellPixelsHigh => (int)Math.Round(CellHeight * DpiScale);
        private int GridTop => PadPixels + (int)Math.Round((HeaderHeight + WeekdayHeight) * DpiScale);
        private int GridLeft => PadPixels;

        private DateTime FirstCell => _month.AddDays(-(((int)_month.DayOfWeek + 6) % 7));

        private bool CanGoBack => _month > new DateTime(1900, 1, 1);
        private bool CanGoForward => !(_month.Year == DateTime.MaxValue.Year && _month.Month == DateTime.MaxValue.Month);

        private Rectangle CellBounds(int index) => new(
            GridLeft + index % Columns * CellPixelsWide,
            GridTop + index / Columns * CellPixelsHigh,
            CellPixelsWide,
            CellPixelsHigh);

        private int DayIndexAt(Point point)
        {
            for (var index = 0; index < Rows * Columns; index++)
            {
                if (CellBounds(index).Contains(point))
                    return index;
            }

            return -1;
        }

        private void ShiftMonth(int months)
        {
            if (months < 0 && !CanGoBack)
                return;
            if (months > 0 && !CanGoForward)
                return;

            _month = _month.AddMonths(months);
            _hoverIndex = -1;
            Invalidate();
        }

        private void Choose(DateTime date)
        {
            DayChosen?.Invoke(date.Date);
            Close();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var index = DayIndexAt(e.Location);
            if (index != _hoverIndex)
            {
                _hoverIndex = index;
                Invalidate();
            }

            var overAction = _previousBounds.Contains(e.Location) ||
                _nextBounds.Contains(e.Location) ||
                _todayBounds.Contains(e.Location);
            Cursor = overAction || index >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
                return;

            if (_previousBounds.Contains(e.Location))
            {
                ShiftMonth(-1);
                return;
            }

            if (_nextBounds.Contains(e.Location))
            {
                ShiftMonth(1);
                return;
            }

            if (_todayBounds.Contains(e.Location))
            {
                Choose(DateTime.Today);
                return;
            }

            var index = DayIndexAt(e.Location);
            if (index >= 0)
                Choose(FirstCell.AddDays(index));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var scale = DpiScale;
            var pad = PadPixels;

            using (var border = new Pen(BrandTints.powderBlue.Color, 1f))
                g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

            // Month caption and the ‹ › steps.
            var headerHeight = (int)Math.Round(HeaderHeight * scale);
            var step = (int)Math.Round(26 * scale);
            var stepTop = pad + (headerHeight - step) / 2;
            _nextBounds = new Rectangle(ClientSize.Width - pad - step, stepTop, step, step);
            _previousBounds = new Rectangle(_nextBounds.Left - step - (int)Math.Round(8 * scale), stepTop, step, step);

            TextRenderer.DrawText(
                g,
                _month.ToString("MMMM yyyy"),
                MonthFont,
                new Rectangle(pad, pad, _previousBounds.Left - pad, headerHeight),
                Palette.TextPrimary.Color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            PaintChevron(g, _previousBounds, pointsLeft: true, enabled: CanGoBack);
            PaintChevron(g, _nextBounds, pointsLeft: false, enabled: CanGoForward);

            // Weekday captions.
            var weekdayTop = pad + headerHeight;
            var weekdayHeight = (int)Math.Round(WeekdayHeight * scale);
            for (var column = 0; column < Columns; column++)
            {
                var bounds = new Rectangle(
                    GridLeft + column * CellPixelsWide,
                    weekdayTop,
                    CellPixelsWide,
                    weekdayHeight);
                TextRenderer.DrawText(
                    g,
                    WeekdayLabels[column],
                    WeekdayFont,
                    bounds,
                    Palette.TextSecondary.Color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            // Days.
            var diameter = (int)Math.Round(26 * scale);
            var first = FirstCell;
            for (var index = 0; index < Rows * Columns; index++)
            {
                var date = first.AddDays(index);
                var cell = CellBounds(index);
                var inMonth = date.Month == _month.Month && date.Year == _month.Year;
                var selected = _selected == date.Date;
                var today = date == DateTime.Today;
                var circle = new Rectangle(
                    cell.X + (cell.Width - diameter) / 2,
                    cell.Y + (cell.Height - diameter) / 2,
                    diameter,
                    diameter);

                if (selected)
                {
                    using var fill = new SolidBrush(Palette.Primary.Color);
                    g.FillEllipse(fill, circle);
                }
                else if (index == _hoverIndex)
                {
                    using var fill = new SolidBrush(BrandTints.iceBlue.Color);
                    g.FillEllipse(fill, circle);
                }
                else if (today)
                {
                    using var ring = new Pen(Palette.Primary.Color, 1f);
                    g.DrawEllipse(ring, circle);
                }

                var color = selected ? Palette.BackgroundSecondary.Color
                    : inMonth ? Palette.TextPrimary.Color
                    : Palette.TextSecondary.Color;
                TextRenderer.DrawText(
                    g,
                    date.Day.ToString(),
                    today && !selected ? DayBoldFont : DayFont,
                    cell,
                    color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            // Footer: divider and Today.
            var gridBottom = GridTop + Rows * CellPixelsHigh;
            using (var divider = new Pen(TableHeaderLineColor, 1f))
                g.DrawLine(divider, pad, gridBottom + (int)Math.Round(6 * scale), ClientSize.Width - pad, gridBottom + (int)Math.Round(6 * scale));

            var footerHeight = (int)Math.Round(30 * scale);
            var footerTop = gridBottom + (int)Math.Round(10 * scale);
            _todayBounds = PaintLink(g, "Today", pad, footerTop, footerHeight);
        }

        private Rectangle PaintLink(Graphics g, string text, int x, int top, int height)
        {
            var size = TextRenderer.MeasureText(
                g,
                text,
                LinkFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            var bounds = new Rectangle(x, top, size.Width, Math.Max(height, size.Height));

            TextRenderer.DrawText(
                g,
                text,
                LinkFont,
                bounds,
                Palette.Primary.Color,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.NoClipping);

            return bounds;
        }

        private void PaintChevron(Graphics g, Rectangle bounds, bool pointsLeft, bool enabled)
        {
            var scale = DpiScale;
            using var pen = new Pen(enabled ? Palette.TextSecondary.Color : TableLineColor, MathF.Max(1f, 1.4f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            var cx = bounds.Left + bounds.Width / 2f;
            var cy = bounds.Top + bounds.Height / 2f;
            var half = 3.5f * scale;
            var direction = pointsLeft ? -1f : 1f;

            g.DrawLines(pen, [
                new PointF(cx - direction * half / 2f, cy - half),
                new PointF(cx + direction * half / 2f, cy),
                new PointF(cx - direction * half / 2f, cy + half)
            ]);
        }
    }
}
