using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Drawing2D;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms.Theme;

/// <summary>
/// A drop-down list that paints itself flat, with a thin chevron, matching every workspace.
/// It is still a ComboBox: Items, SelectedItem and SelectedIndex work as usual.
/// </summary>
internal sealed class SelectBox : ComboBox
{
    private static readonly Pallets Palette = new();

    internal SelectBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        Cursor = Cursors.Hand;

        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Comfortable row height in the open list.
        ItemHeight = (int)Math.Round(26 * DeviceDpi / 96f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var scale = DeviceDpi / 96f;
        var chevronArea = (int)Math.Round(26 * scale);

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            new Rectangle(0, 0, Math.Max(1, Width - chevronArea), Height),
            ForeColor,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis);

        var cx = Width - chevronArea / 2f - 2f * scale;
        var cy = Height / 2f;
        using var pen = new Pen(Palette.TextSecondary.Color, Math.Max(1f, 1.4f * scale))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(pen, [
            new PointF(cx - 4f * scale, cy - 2f * scale),
            new PointF(cx, cy + 2f * scale),
            new PointF(cx + 4f * scale, cy - 2f * scale)
        ]);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;

        var highlighted = (e.State & DrawItemState.Selected) != 0;
        using (var fill = new SolidBrush(highlighted ? BrandTints.iceBlue.Color : Palette.BackgroundSecondary.Color))
        {
            e.Graphics.FillRectangle(fill, e.Bounds);
        }

        var textBounds = Rectangle.Inflate(e.Bounds, -(int)Math.Round(10 * DeviceDpi / 96f), 0);
        TextRenderer.DrawText(
            e.Graphics,
            GetItemText(Items[e.Index]),
            Font,
            textBounds,
            Palette.TextPrimary.Color,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis);
    }

    private static readonly Tints BrandTints = new();
}

/// <summary>
/// A field that suggests existing values but also accepts the company's own wording: the typed
/// text is the value, and the themed list only offers the known options. Department and
/// employment type use it so a new name is never refused, while the box still reads like every
/// other drop-down in the app.
/// </summary>
internal sealed class TextChoiceBox : Control
{
    private const int ChevronArea = 26;

    private static readonly Pallets Palette = new();

    private readonly TextBox _input = new();
    private readonly List<string> _items = [];
    private ChoicePopup? _popup;
    private bool _hoverChevron;

    internal TextChoiceBox()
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
        Font = new Font("Segoe UI", 10F);
        TabStop = false;
        Cursor = Cursors.IBeam;
        AccessibleRole = AccessibleRole.ComboBox;
        Size = new Size(240, 30);

        _input.BorderStyle = BorderStyle.None;
        _input.TabStop = true;
        _input.Font = Font;
        _input.BackColor = BackColor;
        _input.ForeColor = Palette.TextPrimary.Color;
        _input.AutoSize = false;
        _input.KeyDown += InputKeyDown;
        _input.GotFocus += (_, _) => OnEnter(EventArgs.Empty);
        _input.LostFocus += (_, _) => OnLeave(EventArgs.Empty);
        Controls.Add(_input);
    }

    /// <summary>The suggestions offered in the list; typing a different value stays valid.</summary>
    internal IReadOnlyList<string> Items => _items;

    [AllowNull]
    public override string Text
    {
        get => _input.Text;
        set => _input.Text = value ?? string.Empty;
    }

    internal void SetItems(IEnumerable<string> items)
    {
        _items.Clear();
        foreach (var item in items)
        {
            var value = item?.Trim() ?? string.Empty;
            if (value.Length > 0 && !_items.Contains(value, StringComparer.OrdinalIgnoreCase))
                _items.Add(value);
        }

        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);

        // Typing belongs in the text part, even when the frame around the field was clicked.
        _input.Focus();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);

        var scale = DeviceDpi / 96f;
        var right = Math.Max(10, Width - (int)Math.Round(ChevronArea * scale));
        var lineHeight = (int)Math.Ceiling(Font.GetHeight(DeviceDpi));
        var height = Math.Min(Height, lineHeight + (int)Math.Round(6 * scale));
        var top = Math.Max(0, (Height - height) / 2);

        _input.SetBounds(0, top, right, height);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var over = e.X >= Width - (int)Math.Round(ChevronArea * DeviceDpi / 96f);
        if (over != _hoverChevron)
        {
            _hoverChevron = over;
            Invalidate();
        }

        Cursor = over ? Cursors.Hand : Cursors.IBeam;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverChevron = false;
        Cursor = Cursors.IBeam;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;

        if (e.X >= Width - (int)Math.Round(ChevronArea * DeviceDpi / 96f))
            ToggleChoices();
        else
            _input.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var scale = DeviceDpi / 96f;
        var cx = Width - (int)Math.Round(12 * scale);
        var cy = Height / 2f;
        using var pen = new Pen(
            _hoverChevron ? Palette.Primary.Color : Palette.TextSecondary.Color,
            Math.Max(1f, 1.4f * scale))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(pen, [
            new PointF(cx - 4f * scale, cy - 2f * scale),
            new PointF(cx, cy + 2f * scale),
            new PointF(cx + 4f * scale, cy - 2f * scale)
        ]);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _popup?.Close();

        base.Dispose(disposing);
    }

    private void InputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Down or Keys.F4 || (e.Alt && e.KeyCode == Keys.Down))
        {
            ToggleChoices();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void ToggleChoices()
    {
        if (_popup is { Visible: true })
        {
            _popup.Close();
            return;
        }

        var owner = FindForm();
        if (owner is null || _items.Count == 0)
        {
            _input.Focus();
            return;
        }

        var popup = new ChoicePopup(_items, Text);
        popup.Chosen += value =>
        {
            _input.Text = value;
            _input.SelectionStart = _input.TextLength;
            Invalidate();
        };
        popup.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_popup, popup))
                _popup = null;

            if (!IsDisposed)
                _input.Focus();
        };

        _popup = popup;
        popup.Show(owner);
        popup.PlaceBelow(this, Width);
        popup.Activate();
    }
}

/// <summary>
/// The popup list under a <see cref="TextChoiceBox"/>. It is its own top-level window, so a
/// scrolled body, a footer or the card's edge can never clip it.
/// </summary>
internal sealed class ChoicePopup : Form
{
    private const int RowHeight = 28;
    private const int MaxRows = 8;

    private static readonly Pallets Palette = new();

    private readonly ListBox _list;
    private bool _activated;

    public event Action<string>? Chosen;

    public ChoicePopup(IReadOnlyList<string> items, string? current)
    {
        BackColor = Color.White;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        DoubleBuffered = true;
        Padding = new Padding(1);

        _list = new ListBox
        {
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = RowHeight,
            IntegralHeight = false,
            Font = new Font("Segoe UI", 10F),
            BackColor = Color.White,
            ForeColor = Palette.TextPrimary.Color,
            Dock = DockStyle.Fill
        };
        _list.Items.AddRange(items.Cast<object>().ToArray());

        var values = items.ToList();
        var selected = current is null
            ? -1
            : values.FindIndex(item => string.Equals(item, current, StringComparison.OrdinalIgnoreCase));
        if (selected < 0 && current is not null)
        {
            var typed = current.Trim();
            selected = typed.Length == 0
                ? -1
                : values.FindIndex(item => item.StartsWith(typed, StringComparison.OrdinalIgnoreCase));
        }

        if (selected >= 0)
            _list.SelectedIndex = selected;

        _list.DrawItem += PaintItem;
        _list.MouseMove += (_, e) =>
        {
            var index = _list.IndexFromPoint(e.Location);
            if (index >= 0 && index != _list.SelectedIndex)
                _list.SelectedIndex = index;
        };
        _list.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
                return;

            var index = _list.IndexFromPoint(e.Location);
            if (index >= 0)
                Choose(index);
        };
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _list.SelectedIndex >= 0)
            {
                Choose(_list.SelectedIndex);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
            }
        };

        Controls.Add(_list);

        ClientSize = new Size(
            240,
            Math.Min(items.Count, MaxRows) * RowHeight + Padding.Vertical);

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
    public void PlaceBelow(Control anchor, int width)
    {
        Width = Math.Max(200, width);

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
        if (_activated)
            Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var border = new Pen(BrandTints.powderBlue.Color, 1f);
        e.Graphics.DrawRectangle(
            border,
            0,
            0,
            Math.Max(0, ClientSize.Width - 1),
            Math.Max(0, ClientSize.Height - 1));
    }

    private void Choose(int index)
    {
        if (_list.Items[index] is string value)
            Chosen?.Invoke(value);

        Close();
    }

    private void PaintItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;

        var highlighted = (e.State & DrawItemState.Selected) != 0;
        using (var fill = new SolidBrush(highlighted ? BrandTints.iceBlue.Color : Color.White))
            e.Graphics.FillRectangle(fill, e.Bounds);

        var textBounds = Rectangle.Inflate(e.Bounds, -(int)Math.Round(10 * DeviceDpi / 96f), 0);
        TextRenderer.DrawText(
            e.Graphics,
            _list.Items[e.Index]?.ToString() ?? string.Empty,
            _list.Font,
            textBounds,
            Palette.TextPrimary.Color,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis);
    }

    private static readonly Tints BrandTints = new();
}

/// <summary>
/// The app's date input: a comfortable line of text with a calendar glyph that opens the themed
/// month calendar. It sits inside the same rounded frame as the text fields, keeps keyboard use
/// (Space, Enter, Down open it; Delete clears an optional date) and scales with the display DPI.
/// </summary>
internal sealed class DateField : Control
{
    private static readonly Pallets Palette = new();

    private DateTime? _value;
    private DateTime? _maxDate;
    private CalendarPopup? _popup;
    private Rectangle _clearBounds;
    private bool _hover;

    internal DateField()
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
        Font = new Font("Segoe UI", 10F);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        Size = new Size(240, 30);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DateTime? Value
    {
        get => _value;
        set
        {
            // A date outside the allowed range is pulled to the nearest allowed day, so a value
            // set by code or picked in the calendar can never sit before the limit.
            if (value is DateTime picked && MinDate is DateTime min && picked.Date < min.Date)
                value = min.Date;
            if (value is DateTime maximumCandidate && MaxDate is DateTime max && maximumCandidate.Date > max.Date)
                value = max.Date;

            if (_value == value?.Date)
                return;

            _value = value?.Date;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>An optional date shows a small × and can be cleared with Delete or Backspace.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool AllowClear { get; set; }

    /// <summary>The earliest day this field accepts. The calendar greys out anything earlier.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DateTime? MinDate { get; set; }

    /// <summary>The latest day this field accepts. The calendar greys out anything later.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DateTime? MaxDate
    {
        get => _maxDate;
        set
        {
            _maxDate = value?.Date;
            if (_value is DateTime selected && _maxDate is DateTime max && selected.Date > max)
                Value = max;
        }
    }

    internal bool IsActive => Focused || _popup is { Visible: true };

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string EmptyText { get; set; } = "Not set";

    internal event EventHandler? ValueChanged;
    internal event EventHandler? ActiveStateChanged;

    /// <summary>
    /// The width this field needs so the whole formatted date and the calendar glyph fit. A
    /// filter strip uses it instead of a guessed width, which is what clipped the year at larger
    /// display scaling.
    /// </summary>
    internal int PreferredWidth
    {
        get
        {
            var scale = DeviceDpi / 96f;
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            var sample = TextRenderer.MeasureText(
                "Wed, 30 Dec 2026",
                Font,
                new Size(int.MaxValue, int.MaxValue),
                flags).Width;
            // Text padding, the calendar glyph and its tail, and the clear button when allowed.
            var chrome = (int)Math.Round((16 + 8 + 8 + 16) * scale);
            var clear = AllowClear ? (int)Math.Round(26 * scale) : 0;
            return sample + chrome + clear;
        }
    }

    public override Size GetPreferredSize(Size proposedSize) =>
        new(PreferredWidth, Math.Max(Height, Size.Height));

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

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        ActiveStateChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        ActiveStateChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;

        if (!_clearBounds.IsEmpty && _clearBounds.Contains(e.Location))
        {
            Value = null;
            return;
        }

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
        else if (AllowClear && e.KeyCode is Keys.Delete or Keys.Back)
        {
            Value = null;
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

        var popup = new CalendarPopup(_value, AllowClear, MinDate, MaxDate);
        popup.DayChosen += date =>
        {
            Value = date;
            popup.Close();
        };
        popup.Cleared += () =>
        {
            Value = null;
            popup.Close();
        };
        popup.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_popup, popup))
                _popup = null;

            if (!IsDisposed)
                Focus();
            ActiveStateChanged?.Invoke(this, EventArgs.Empty);
        };

        _popup = popup;
        ActiveStateChanged?.Invoke(this, EventArgs.Empty);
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
        var glyphSize = (int)Math.Round(16 * scale);
        var clearSize = (int)Math.Round(18 * scale);
        var tail = (int)Math.Round(8 * scale);

        var glyphBounds = new Rectangle(
            Width - tail - glyphSize,
            (Height - glyphSize) / 2,
            glyphSize,
            glyphSize);

        _clearBounds = AllowClear && _value is not null
            ? new Rectangle(
                glyphBounds.Left - tail - clearSize,
                (Height - clearSize) / 2,
                clearSize,
                clearSize)
            : Rectangle.Empty;

        var textRight = (_clearBounds.IsEmpty ? glyphBounds.Left : _clearBounds.Left) - tail;
        var textBounds = new Rectangle(0, 0, Math.Max(10, textRight), Height);
        var text = _value is DateTime date ? date.ToString("ddd, d MMM yyyy") : EmptyText;

        TextRenderer.DrawText(
            g,
            text,
            Font,
            textBounds,
            _value is null ? Palette.TextSecondary.Color : Palette.TextPrimary.Color,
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

        if (!_clearBounds.IsEmpty)
        {
            using var clearPen = new Pen(
                _hover ? Palette.TextPrimary.Color : Palette.TextSecondary.Color,
                MathF.Max(1f, 1.3f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            var inset = _clearBounds.Width / 4f;
            g.DrawLine(clearPen,
                _clearBounds.Left + inset, _clearBounds.Top + inset,
                _clearBounds.Right - inset, _clearBounds.Bottom - inset);
            g.DrawLine(clearPen,
                _clearBounds.Right - inset, _clearBounds.Top + inset,
                _clearBounds.Left + inset, _clearBounds.Bottom - inset);
        }
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        radius = Math.Max(1, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2));

        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// The month calendar that drops out of a <see cref="DateField"/>: Monday-first grid, ‹ › month
/// steps, today ringed, the chosen day filled, and Today (plus Clear date for optional fields) in
/// the footer. Dates outside the field's allowed range are disabled.
/// </summary>
internal sealed class CalendarPopup : Form
{
    private const int Pad = 12;
    private const int CellWidth = 38;
    private const int CellHeight = 30;
    private const int HeaderHeight = 40;
    private const int WeekdayHeight = 22;
    private const int FooterHeight = 54;
    private const int Columns = 7;
    private const int Rows = 6;

    private static readonly Pallets Palette = new();
    private static readonly Tints BrandTints = new();
    private static readonly Color LineColor = Color.FromArgb(208, 213, 221);

    private static readonly string[] WeekdayLabels = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];
    private static readonly Font MonthFont = new("Segoe UI Semibold", 10F);
    private static readonly Font WeekdayFont = new("Segoe UI Semibold", 7.5F);
    private static readonly Font DayFont = new("Segoe UI", 9F);
    private static readonly Font DayBoldFont = new("Segoe UI Semibold", 9F);
    private static readonly Font LinkFont = new("Segoe UI Semibold", 9F);

    private readonly DateTime? _selected;
    private readonly bool _allowClear;
    private readonly DateTime? _minDate;
    private readonly DateTime? _maxDate;

    private DateTime _month;
    private int _hoverIndex = -1;
    private bool _activated;

    private Rectangle _todayBounds;
    private Rectangle _clearBounds;
    private Rectangle _previousBounds;
    private Rectangle _nextBounds;

    public event Action<DateTime>? DayChosen;
    public event Action? Cleared;

    public CalendarPopup(DateTime? selected, bool allowClear, DateTime? minDate = null, DateTime? maxDate = null)
    {
        _selected = selected?.Date;
        _allowClear = allowClear;
        _minDate = minDate?.Date;
        _maxDate = maxDate?.Date;

        var anchor = _selected ?? DateTime.Today;
        _month = new DateTime(anchor.Year, anchor.Month, 1);

        ThreadFlowTheme.Apply(this);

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

    /// <summary>Days outside the allowed range are shown but cannot be chosen.</summary>
    private bool IsDisabled(DateTime date) =>
        (_minDate is DateTime min && date.Date < min) ||
        (_maxDate is DateTime max && date.Date > max);

    private bool CanGoBack => _month > new DateTime(1900, 1, 1);
    private bool CanGoForward =>
        !(_month.Year == DateTime.MaxValue.Year && _month.Month == DateTime.MaxValue.Month);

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
        if (_maxDate is DateTime max && date.Date > max)
            return;

        // Today, and a day chosen before the allowed range, settle on its earliest day.
        if (_minDate is DateTime min && date.Date < min)
            date = min;

        DayChosen?.Invoke(date.Date);
        Close();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var index = DayIndexAt(e.Location);
        if (index >= 0 && IsDisabled(FirstCell.AddDays(index)))
            index = -1;

        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Invalidate();
        }

        var overAction = _previousBounds.Contains(e.Location) ||
            _nextBounds.Contains(e.Location) ||
            _todayBounds.Contains(e.Location) ||
            (!_clearBounds.IsEmpty && _clearBounds.Contains(e.Location));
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

        if (!_clearBounds.IsEmpty && _clearBounds.Contains(e.Location))
        {
            Cleared?.Invoke();
            return;
        }

        if (_todayBounds.Contains(e.Location))
        {
            Choose(DateTime.Today);
            return;
        }

        var index = DayIndexAt(e.Location);
        if (index >= 0 && !IsDisabled(FirstCell.AddDays(index)))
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
        _previousBounds = new Rectangle(
            _nextBounds.Left - step - (int)Math.Round(8 * scale), stepTop, step, step);

        TextRenderer.DrawText(
            g,
            _month.ToString("MMMM yyyy"),
            MonthFont,
            new Rectangle(pad, pad, _previousBounds.Left - pad, headerHeight),
            Palette.TextPrimary.Color,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix);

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
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine);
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
            var disabled = IsDisabled(date);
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
            else if (today && !disabled)
            {
                using var ring = new Pen(Palette.Primary.Color, 1f);
                g.DrawEllipse(ring, circle);
            }

            var color = selected ? Palette.BackgroundSecondary.Color
                : disabled ? LineColor
                : inMonth ? Palette.TextPrimary.Color
                : Palette.TextSecondary.Color;
            TextRenderer.DrawText(
                g,
                date.Day.ToString(),
                today && !selected ? DayBoldFont : DayFont,
                cell,
                color,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine);
        }

        // Footer: divider, Today, and (for optional dates) Clear date.
        var gridBottom = GridTop + Rows * CellPixelsHigh;
        using (var divider = new Pen(LineColor, 1f))
            g.DrawLine(
                divider,
                pad,
                gridBottom + (int)Math.Round(6 * scale),
                ClientSize.Width - pad,
                gridBottom + (int)Math.Round(6 * scale));

        var footerHeight = (int)Math.Round(30 * scale);
        var footerTop = gridBottom + (int)Math.Round(10 * scale);
        _todayBounds = PaintLink(g, "Today", pad, footerTop, footerHeight, rightAlign: false);
        _clearBounds = _allowClear
            ? PaintLink(g, "Clear date", ClientSize.Width - pad, footerTop, footerHeight, rightAlign: true)
            : Rectangle.Empty;
    }

    private Rectangle PaintLink(Graphics g, string text, int x, int top, int height, bool rightAlign)
    {
        var size = TextRenderer.MeasureText(
            g,
            text,
            LinkFont,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var left = rightAlign ? x - size.Width : x;
        var bounds = new Rectangle(left, top, size.Width, Math.Max(height, size.Height));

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
        using var pen = new Pen(enabled ? Palette.TextSecondary.Color : LineColor, MathF.Max(1f, 1.4f * scale))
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

