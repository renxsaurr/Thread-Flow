using System.Drawing.Drawing2D;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms.Theme;

/// <summary>
/// The eye icon at the right end of a password field. Clicking it shows the typed password and
/// clicking again hides it. It never takes the focus, so the cursor stays in the password box
/// and Tab still goes straight from the password to the next field or button.
/// </summary>
internal sealed class PasswordToggle : Control
{
    /// <summary>Room the field frame keeps free on the right for the icon, at 96 DPI.</summary>
    public const int ReservedWidth = 42;

    private static readonly Pallets Palette = new();

    private readonly TextBox _password;
    private readonly ToolTip _toolTip = new();
    private bool _hover;

    public PasswordToggle(TextBox password, Color background)
    {
        _password = password;

        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        // Without double-click handling, two quick clicks count as two toggles.
        SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false);

        BackColor = background;
        Cursor = Cursors.Hand;
        TabStop = false;
        AccessibleRole = AccessibleRole.PushButton;
        UpdateDescription();
    }

    private bool IsHidden => _password.UseSystemPasswordChar;

    /// <summary>Places the icon inside the right end of its field frame.</summary>
    public void PlaceIn(int frameWidth, int frameHeight)
    {
        var inset = Scaled(4);
        var width = Scaled(ReservedWidth) - inset * 2;
        SetBounds(frameWidth - inset - width, inset, width, Math.Max(1, frameHeight - inset * 2));
    }

    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        // PlaceIn already works in real pixels, so the form's own DPI scaling must not be added
        // on top of it. The frame is scaled before its children, so its size is final here.
        if (Parent is { } frame)
            PlaceIn(frame.Width, frame.Height);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);

        // Switching the mask rebuilds the native text box, so put the cursor back afterwards.
        var start = _password.SelectionStart;
        var length = _password.SelectionLength;
        _password.UseSystemPasswordChar = !_password.UseSystemPasswordChar;
        _password.Focus();
        _password.Select(start, length);

        UpdateDescription();
        Invalidate();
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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // The icon is drawn on an 18 x 18 grid centred in the control.
        var unit = DeviceDpi / 96f;
        g.TranslateTransform(Width / 2f, Height / 2f);
        g.ScaleTransform(unit, unit);

        var color = _hover ? Palette.Primary.Color : Palette.TextSecondary.Color;
        using var pen = new Pen(color, 1.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        using var eye = new GraphicsPath();
        eye.AddBezier(-8f, 0f, -5f, -6.6f, 5f, -6.6f, 8f, 0f);
        eye.AddBezier(8f, 0f, 5f, 6.6f, -5f, 6.6f, -8f, 0f);
        eye.CloseFigure();
        g.DrawPath(pen, eye);
        g.DrawEllipse(pen, -2.4f, -2.4f, 4.8f, 4.8f);

        // The icon shows what a click does: an open eye reveals, a crossed-out eye hides.
        if (!IsHidden)
        {
            using var gap = new Pen(BackColor, 4.5f);
            g.DrawLine(gap, -6.5f, -6.5f, 6.5f, 6.5f);
            g.DrawLine(pen, -6.5f, -6.5f, 6.5f, 6.5f);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _toolTip.Dispose();

        base.Dispose(disposing);
    }

    private void UpdateDescription()
    {
        var text = IsHidden ? "Show password" : "Hide password";
        AccessibleName = text;
        _toolTip.SetToolTip(this, text);
    }

    private int Scaled(int value) => (int)Math.Round(value * DeviceDpi / 96f);
}
