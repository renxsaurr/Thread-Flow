using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ThreadFlow.WinForms.Theme.Colors;

namespace ThreadFlow.WinForms;

/// <summary>
/// Chrome shared by the Customer Service workspace, copied from the Inventory/Purchasing workspace so
/// every page looks and behaves the same: icon navigation, a header search box, the account card under
/// the avatar and card dialogs with a scrolling body.
/// </summary>
public sealed partial class CustomerServiceForm
{
    private static readonly Color AvatarFillColor = Color.FromArgb(30, 64, 175);
    private static readonly Color ProfileRolePillColor = Color.FromArgb(107, 114, 128);
    private static readonly Font SearchFont = new("Segoe UI", 10F);
    private static readonly Font AvatarFont = new("Segoe UI Semibold", 11F);
    private static readonly Font ProfileInitialFont = new("Segoe UI Semibold", 24F);
    private static readonly Font ProfileRoleFont = new("Segoe UI Semibold", 8F);
    private static readonly Font ProfileEmailFont = new("Segoe UI", 11F);

    private static Color Lighten(Color color, float amount) => Color.FromArgb(
        color.R + (int)((255 - color.R) * amount),
        color.G + (int)((255 - color.G) * amount),
        color.B + (int)((255 - color.B) * amount));

    private enum NavIcon
    {
        Customers,
        Interactions,
        Loyalty,
        Retention,
        LogOut
    }

    private enum CaptionGlyph
    {
        Minimize,
        Maximize,
        Restore,
        Close
    }

    /// <summary>
    /// A sidebar row with a line icon and the inset pale-blue selection bar used by every workspace.
    /// </summary>
    private sealed class SidebarNavButton : Button
    {
        private readonly NavIcon _icon;
        private bool _active;
        private bool _hover;

        public SidebarNavButton(string text, NavIcon icon)
        {
            Text = text;
            _icon = icon;
            Font = NavFont;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Active
        {
            get => _active;
            set
            {
                _active = value;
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

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            var parentBack = Parent?.BackColor ?? BackColor;
            g.Clear(parentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var scale = DeviceDpi / 96f;
            var inset = (int)Math.Round(NavInset * scale);

            var barBounds = new Rectangle(inset, 0, Math.Max(1, Width - inset * 2), Height);
            var fillColor = _active
                ? SidebarActiveColor
                : _hover ? SidebarHoverColor : parentBack;
            using (var fill = new SolidBrush(fillColor))
            {
                g.FillRectangle(fill, barBounds);
            }

            var iconSize = (int)Math.Round(18 * scale);
            var iconBounds = new Rectangle(
                inset + (int)Math.Round(16 * scale),
                (Height - iconSize) / 2,
                iconSize,
                iconSize);
            DrawIcon(g, _icon, iconBounds, NavIconColor, scale);

            var textX = inset + (int)Math.Round(48 * scale);
            var textBounds = new Rectangle(
                textX,
                0,
                Math.Max(10, Width - textX - (int)Math.Round(16 * scale)),
                Height);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textBounds,
                Color.Black,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);

            if (Focused && ShowFocusCues)
            {
                using var focusPen = new Pen(Color.FromArgb(120, Palette.Primary.Color), 1f);
                g.DrawRectangle(focusPen, inset + 2, 2, Width - inset * 2 - 5, Height - 5);
            }
        }

        private static void DrawIcon(Graphics g, NavIcon icon, Rectangle bounds, Color color, float scale)
        {
            using var pen = new Pen(color, Math.Max(1f, 1.25f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            switch (icon)
            {
                case NavIcon.Customers:
                    {
                        // A person: head and shoulders.
                        var u = bounds.Width / 18f;
                        var x0 = bounds.X;
                        var y0 = bounds.Y;
                        g.DrawEllipse(pen, x0 + 6.2f * u, y0 + 2.2f * u, 5.6f * u, 5.6f * u);
                        g.DrawArc(pen, x0 + 3.2f * u, y0 + 9.4f * u, 11.6f * u, 9.4f * u, 200, 140);
                        break;
                    }

                case NavIcon.Interactions:
                    {
                        // A speech bubble with two short lines.
                        var u = bounds.Width / 18f;
                        var x0 = bounds.X;
                        var y0 = bounds.Y;
                        g.DrawRectangle(pen, x0 + 2.5f * u, y0 + 2.5f * u, 13f * u, 10f * u);
                        g.DrawLines(pen, [
                            new PointF(x0 + 6f * u, y0 + 12.5f * u),
                            new PointF(x0 + 6f * u, y0 + 15.5f * u),
                            new PointF(x0 + 9.5f * u, y0 + 12.5f * u)
                        ]);
                        g.DrawLine(pen, x0 + 5.5f * u, y0 + 6.2f * u, x0 + 12.5f * u, y0 + 6.2f * u);
                        g.DrawLine(pen, x0 + 5.5f * u, y0 + 9.2f * u, x0 + 10f * u, y0 + 9.2f * u);
                        break;
                    }

                case NavIcon.Loyalty:
                    {
                        // A five-point star for points and rewards.
                        var u = bounds.Width / 18f;
                        var x0 = bounds.X;
                        var y0 = bounds.Y;
                        var centreX = x0 + 9f * u;
                        var centreY = y0 + 9.4f * u;
                        var outer = 7.4f * u;
                        var inner = 3.2f * u;
                        var points = new PointF[10];
                        for (var i = 0; i < points.Length; i++)
                        {
                            var radius = i % 2 == 0 ? outer : inner;
                            var angle = -Math.PI / 2 + i * Math.PI / 5;
                            points[i] = new PointF(
                                centreX + (float)(Math.Cos(angle) * radius),
                                centreY + (float)(Math.Sin(angle) * radius));
                        }

                        g.DrawPolygon(pen, points);
                        break;
                    }

                case NavIcon.Retention:
                    {
                        // A bullseye with an arrow: a follow-up that is being worked.
                        var centreX = bounds.X + bounds.Width / 2f;
                        var centreY = bounds.Y + bounds.Height / 2f;
                        g.DrawEllipse(pen, bounds.X + 1.5f * scale, bounds.Y + 1.5f * scale,
                            bounds.Width - 3f * scale, bounds.Height - 3f * scale);
                        g.DrawEllipse(pen, bounds.X + 5.5f * scale, bounds.Y + 5.5f * scale,
                            bounds.Width - 11f * scale, bounds.Height - 11f * scale);
                        g.DrawLine(pen, centreX + 1f * scale, centreY - 1f * scale,
                            bounds.Right - 1f * scale, bounds.Y + 1f * scale);
                        break;
                    }

                case NavIcon.LogOut:
                    {
                        // Open door bracket with an arrow leaving it.
                        var left = bounds.X + (int)Math.Round(1 * scale);
                        var top = bounds.Y + (int)Math.Round(1 * scale);
                        var bottom = bounds.Bottom - (int)Math.Round(1 * scale);
                        var doorRight = bounds.X + (int)Math.Round(10 * scale);

                        g.DrawLines(pen, [
                            new Point(doorRight, top),
                            new Point(left, top),
                            new Point(left, bottom),
                            new Point(doorRight, bottom)
                        ]);

                        var midY = bounds.Y + bounds.Height / 2;
                        var arrowStart = bounds.X + (int)Math.Round(6 * scale);
                        var arrowEnd = bounds.Right - (int)Math.Round(1 * scale);
                        g.DrawLine(pen, arrowStart, midY, arrowEnd, midY);

                        var head = (int)Math.Round(3.5f * scale);
                        g.DrawLine(pen, arrowEnd - head, midY - head, arrowEnd, midY);
                        g.DrawLine(pen, arrowEnd - head, midY + head, arrowEnd, midY);
                        break;
                    }
            }
        }
    }

    /// <summary>
    /// A panel that lets mouse hit-testing fall through at the window edges, so the borderless
    /// form underneath can offer its resize handles.
    /// </summary>
    private sealed class ResizeEdgePanel : Panel
    {
        private const int WmNcHitTest = 0x84;
        private const int HtTransparent = -1;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmNcHitTest && FindForm() is { WindowState: FormWindowState.Normal } form)
            {
                var screenPoint = new Point(
                    (short)(m.LParam.ToInt64() & 0xFFFF),
                    (short)((m.LParam.ToInt64() >> 16) & 0xFFFF));
                var point = form.PointToClient(screenPoint);
                var grip = (int)Math.Round(6 * form.DeviceDpi / 96f);

                if (point.X < grip || point.X >= form.ClientSize.Width - grip ||
                    point.Y < grip || point.Y >= form.ClientSize.Height - grip)
                {
                    m.Result = HtTransparent;
                    return;
                }
            }

            base.WndProc(ref m);
        }
    }

    /// <summary>
    /// White minimize / maximize / close button for the blue header bar, with the red close hover.
    /// </summary>
    private sealed class CaptionButton : Control
    {
        private CaptionGlyph _glyph;
        private bool _hover;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color GlyphColor { get; set; } = Color.White;

        public CaptionButton(CaptionGlyph glyph)
        {
            _glyph = glyph;
            TabStop = false;
            Cursor = Cursors.Default;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = glyph.ToString();

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.StandardClick,
                true);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public CaptionGlyph Glyph
        {
            get => _glyph;
            set
            {
                _glyph = value;
                AccessibleName = value.ToString();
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (_hover)
            {
                var hoverColor = _glyph == CaptionGlyph.Close
                    ? Color.FromArgb(232, 17, 35)
                    : Color.FromArgb(46, Color.White);
                using var hoverBrush = new SolidBrush(hoverColor);
                g.FillRectangle(hoverBrush, ClientRectangle);
            }

            var scale = DeviceDpi / 96f;
            var glyphColor = _hover && _glyph == CaptionGlyph.Close ? Color.White : GlyphColor;
            using var pen = new Pen(glyphColor, Math.Max(1f, 1.2f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            var half = 5f * scale;
            var cx = Width / 2f;
            var cy = Height / 2f;

            switch (_glyph)
            {
                case CaptionGlyph.Minimize:
                    g.DrawLine(pen, cx - half, cy, cx + half, cy);
                    break;

                case CaptionGlyph.Maximize:
                    g.DrawRectangle(pen, cx - half, cy - half, half * 2, half * 2);
                    break;

                case CaptionGlyph.Restore:
                    {
                        var offset = 2.5f * scale;
                        g.DrawRectangle(pen, cx - half, cy - half + offset, half * 2 - offset, half * 2 - offset);
                        g.DrawLines(pen, [
                            new PointF(cx - half + offset, cy - half + offset),
                            new PointF(cx - half + offset, cy - half),
                            new PointF(cx + half, cy - half),
                            new PointF(cx + half, cy + half - offset),
                            new PointF(cx + half - offset, cy + half - offset)
                        ]);
                        break;
                    }

                case CaptionGlyph.Close:
                    g.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
                    g.DrawLine(pen, cx - half, cy + half, cx + half, cy - half);
                    break;
            }
        }
    }

    /// <summary>
    /// Round account button for the blue header bar: a dark circle with the first letter of the
    /// signed-in email and a soft light ring while it is hovered or its card is open.
    /// </summary>
    private sealed class AvatarButton : Control
    {
        private bool _hover;
        private bool _open;

        public AvatarButton()
        {
            TabStop = false;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "Account";

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.StandardClick,
                true);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Open
        {
            get => _open;
            set
            {
                if (_open == value)
                    return;

                _open = value;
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var scale = DeviceDpi / 96f;
            var diameter = Math.Min(Width, Height) - 1;
            var outer = new Rectangle((Width - diameter) / 2, (Height - diameter) / 2, diameter, diameter);

            if (_open || _hover)
            {
                using var halo = new SolidBrush(Color.FromArgb(_open ? 70 : 40, Color.White));
                g.FillEllipse(halo, outer);
            }

            var inset = (int)Math.Round(4 * scale);
            var inner = Rectangle.Inflate(outer, -inset, -inset);
            using (var fill = new SolidBrush(AvatarFillColor))
            {
                g.FillEllipse(fill, inner);
            }

            TextRenderer.DrawText(
                g,
                Text,
                AvatarFont,
                inner,
                Color.White,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// The account card that drops down from the header avatar: a colourful banner, a big avatar,
    /// the role in an oval and the email underneath. Closes on click-away or Esc.
    /// </summary>
    private sealed class ProfilePopup : Form
    {
        private const int CsDropShadow = 0x00020000;

        private readonly string _initial;
        private readonly string _email;
        private readonly string _role;
        private readonly float _scale;

        public ProfilePopup(string initial, string email, string role, float scale)
        {
            _initial = initial;
            _email = email;
            _role = role;
            _scale = scale;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = Palette.BackgroundSecondary.Color;
            DoubleBuffered = true;

            var emailWidth = TextRenderer.MeasureText(email, ProfileEmailFont).Width;
            var width = Math.Clamp(emailWidth + Px(72), Px(280), Px(460));
            ClientSize = new Size(width, Px(196));
        }

        private int Px(float designUnits) => (int)Math.Round(designUnits * _scale);

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ClassStyle |= CsDropShadow;
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            if (Environment.OSVersion.Version.Build >= 22000)
            {
                var preference = 2; // DWMWCP_ROUND
                _ = DwmSetWindowAttribute(Handle, 33, ref preference, sizeof(int));
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Palette.BackgroundSecondary.Color);

            const TextFormatFlags centered =
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix;

            var bannerHeight = Px(68);
            PaintBanner(g, new Rectangle(0, 0, ClientSize.Width, bannerHeight));

            var avatarSize = Px(72);
            var avatar = new Rectangle(
                (ClientSize.Width - avatarSize) / 2,
                bannerHeight - avatarSize / 2,
                avatarSize,
                avatarSize);
            using (var fill = new SolidBrush(Palette.Primary.Color))
            {
                g.FillEllipse(fill, avatar);
            }

            TextRenderer.DrawText(g, _initial, ProfileInitialFont, avatar, Color.White, centered);

            var roleTextWidth = TextRenderer.MeasureText(
                _role,
                ProfileRoleFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            var pillWidth = roleTextWidth + Px(20);
            var pillHeight = Px(22);
            var pill = new Rectangle(
                (ClientSize.Width - pillWidth) / 2,
                avatar.Bottom + Px(14),
                pillWidth,
                pillHeight);
            using (var path = RoundedRectangle(pill, pill.Height / 2))
            using (var fill = new SolidBrush(ProfileRolePillColor))
            {
                g.FillPath(fill, path);
            }

            TextRenderer.DrawText(g, _role, ProfileRoleFont, pill, Color.White, centered);

            var emailBounds = new Rectangle(Px(16), pill.Bottom + Px(10), ClientSize.Width - Px(32), Px(26));
            TextRenderer.DrawText(
                g,
                _email,
                ProfileEmailFont,
                emailBounds,
                Palette.TextPrimary.Color,
                centered | TextFormatFlags.EndEllipsis);
        }

        private static void PaintBanner(Graphics g, Rectangle bounds)
        {
            var state = g.Save();
            g.SetClip(bounds);

            using (var sky = new LinearGradientBrush(bounds, Color.White, Color.White, 10f))
            {
                sky.InterpolationColors = new ColorBlend
                {
                    Positions = [0f, 0.28f, 0.5f, 0.75f, 1f],
                    Colors =
                    [
                        Color.FromArgb(235, 125, 25),
                        Color.FromArgb(252, 215, 120),
                        Color.FromArgb(52, 170, 235),
                        Color.FromArgb(96, 72, 232),
                        Color.FromArgb(126, 34, 200)
                    ]
                };
                g.FillRectangle(sky, bounds);
            }

            using (var cyan = new SolidBrush(Color.FromArgb(190, 20, 170, 232)))
            {
                g.FillEllipse(
                    cyan,
                    bounds.Left - bounds.Width * 0.12f,
                    bounds.Top + bounds.Height * 0.45f,
                    bounds.Width * 0.5f,
                    bounds.Height * 1.1f);
            }

            using (var violet = new SolidBrush(Color.FromArgb(150, 150, 40, 210)))
            {
                g.FillEllipse(
                    violet,
                    bounds.Left + bounds.Width * 0.62f,
                    bounds.Top - bounds.Height * 0.4f,
                    bounds.Width * 0.5f,
                    bounds.Height * 1.2f);
            }

            using (var swoosh = new GraphicsPath())
            {
                swoosh.AddBezier(
                    bounds.Left, bounds.Bottom - bounds.Height * 0.1f,
                    bounds.Left + bounds.Width * 0.30f, bounds.Top - bounds.Height * 0.05f,
                    bounds.Left + bounds.Width * 0.60f, bounds.Bottom + bounds.Height * 0.15f,
                    bounds.Right, bounds.Top + bounds.Height * 0.30f);
                swoosh.AddLine(bounds.Right, bounds.Top + bounds.Height * 0.30f, bounds.Right, bounds.Bottom);
                swoosh.AddLine(bounds.Right, bounds.Bottom, bounds.Left, bounds.Bottom);
                swoosh.CloseFigure();

                using var wash = new SolidBrush(Color.FromArgb(48, Color.White));
                g.FillPath(wash, swoosh);
            }

            g.Restore(state);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);
    }

    /// <summary>
    /// Read-only branch badge for the page header: a rounded outline holding a small grey "BRANCH"
    /// label, a thin divider and the branch name. Its right edge stays put as the name changes.
    /// </summary>
    private sealed class BranchBadge : Control
    {
        private static readonly Font CaptionFont = new("Segoe UI", 8.5F);
        private static readonly Font NameFont = new("Segoe UI Semibold", 11F);

        private string? _branchName;

        public BranchBadge()
        {
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = "Branch";

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string? BranchName
        {
            get => _branchName;
            set
            {
                _branchName = value;
                AccessibleName = string.IsNullOrWhiteSpace(value) ? "Branch" : $"Branch: {value}";
                FitToText();
                Invalidate();
            }
        }

        private string DisplayName => string.IsNullOrWhiteSpace(_branchName) ? "No branch available" : _branchName;

        private const TextFormatFlags MeasureFlags =
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        private void FitToText()
        {
            var scale = DeviceDpi / 96f;
            var width = Px(18, scale) * 2 + Px(12, scale) * 2 + 1
                + TextRenderer.MeasureText("BRANCH", CaptionFont, new Size(int.MaxValue, int.MaxValue), MeasureFlags).Width
                + TextRenderer.MeasureText(DisplayName, NameFont, new Size(int.MaxValue, int.MaxValue), MeasureFlags).Width;

            SetBounds(Right - width, Top, width, Height);
        }

        private static int Px(float designUnits, float scale) => (int)Math.Round(designUnits * scale);

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            FitToText();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var scale = DeviceDpi / 96f;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = RoundedRectangle(bounds, bounds.Height / 2))
            using (var fill = new SolidBrush(Palette.BackgroundSecondary.Color))
            using (var border = new Pen(BrandTints.powderBlue.Color, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            var padding = Px(18, scale);
            var gap = Px(12, scale);
            var captionWidth = TextRenderer.MeasureText(
                "BRANCH", CaptionFont, new Size(int.MaxValue, int.MaxValue), MeasureFlags).Width;

            const TextFormatFlags flags =
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.NoPadding;

            var captionBounds = new Rectangle(padding, 0, captionWidth, Height);
            TextRenderer.DrawText(g, "BRANCH", CaptionFont, captionBounds, Palette.TextSecondary.Color, flags);

            var dividerX = captionBounds.Right + gap;
            var dividerInset = Height / 4;
            using (var divider = new Pen(BrandTints.powderBlue.Color, 1f))
            {
                g.DrawLine(divider, dividerX, dividerInset, dividerX, Height - dividerInset - 1);
            }

            var nameBounds = new Rectangle(
                dividerX + 1 + gap, 0, Math.Max(1, Width - (dividerX + 1 + gap) - padding), Height);
            TextRenderer.DrawText(
                g, DisplayName, NameFont, nameBounds, Palette.TextPrimary.Color, flags | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Search field for the blue header bar: magnifier icon, white text, a "Ctrl+K" badge while empty
    /// and a clear (x) button once something is typed.
    /// </summary>
    private sealed class HeaderSearchBox : Control
    {
        private readonly TextBox _input = new();
        private readonly Label _hint = new();
        private bool _silent;
        private bool _clearHover;

        public HeaderSearchBox(string placeholder)
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Cursor = Cursors.IBeam;

            _input.BorderStyle = BorderStyle.None;
            _input.AutoSize = false;
            _input.Font = SearchFont;
            _input.ForeColor = Color.White;
            _input.BackColor = SearchFillColor;
            _input.MaxLength = 100;
            _input.AccessibleName = "Search";
            _input.TextChanged += (_, _) =>
            {
                UpdateHint();
                Invalidate();
                if (!_silent)
                    SearchChanged?.Invoke(this, EventArgs.Empty);
            };
            _input.GotFocus += (_, _) => { UpdateHint(); Invalidate(); };
            _input.LostFocus += (_, _) => { UpdateHint(); Invalidate(); };
            _input.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape && _input.TextLength > 0)
                {
                    _input.Clear();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };

            _hint.Text = placeholder;
            _hint.Font = SearchFont;
            _hint.ForeColor = Color.FromArgb(214, 227, 252);
            _hint.BackColor = SearchFillColor;
            _hint.AutoSize = false;
            _hint.TextAlign = ContentAlignment.MiddleLeft;
            _hint.Cursor = Cursors.IBeam;
            _hint.Click += (_, _) => _input.Focus();

            Controls.Add(_input);
            Controls.Add(_hint);
            _hint.BringToFront();
        }

        public event EventHandler? SearchChanged;

        public string SearchText => _input.Text;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string PlaceholderText
        {
            get => _hint.Text;
            set => _hint.Text = value;
        }

        /// <summary>Changes the text without raising SearchChanged.</summary>
        public void SetSearchText(string text)
        {
            _silent = true;
            try
            {
                _input.Text = text;
            }
            finally
            {
                _silent = false;
            }
        }

        public void FocusInput()
        {
            _input.Focus();
            _input.SelectAll();
        }

        private void UpdateHint() => _hint.Visible = _input.TextLength == 0 && !_input.Focused;

        private Rectangle ClearBounds()
        {
            var scale = DeviceDpi / 96f;
            var size = (int)Math.Round(22 * scale);
            return new Rectangle(Width - size - (int)Math.Round(10 * scale), (Height - size) / 2, size, size);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);

            var scale = DeviceDpi / 96f;
            var left = (int)Math.Round(40 * scale);
            var rightArea = (int)Math.Round(74 * scale);
            var width = Math.Max(10, Width - left - rightArea);
            var lineHeight = (int)Math.Ceiling(_input.Font.GetHeight(DeviceDpi));
            var inputHeight = lineHeight + (int)Math.Round(10 * scale);
            var inputTop = Height / 2 - lineHeight / 2 - (int)Math.Round(2 * scale);

            _input.SetBounds(left, inputTop, width, inputHeight);
            _hint.SetBounds(left, 0, width, Height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var hover = _input.TextLength > 0 && ClearBounds().Contains(e.Location);
            if (hover != _clearHover)
            {
                _clearHover = hover;
                Cursor = hover ? Cursors.Hand : Cursors.IBeam;
                Invalidate();
            }

            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_clearHover)
            {
                _clearHover = false;
                Cursor = Cursors.IBeam;
                Invalidate();
            }

            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_input.TextLength > 0 && ClearBounds().Contains(e.Location))
                _input.Clear();

            _input.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var scale = DeviceDpi / 96f;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            var radius = (int)Math.Round(6 * scale);

            using (var path = RoundedRectangle(bounds, radius))
            using (var fill = new SolidBrush(SearchFillColor))
            {
                g.FillPath(fill, path);
                if (_input.Focused)
                {
                    using var outline = new Pen(Color.FromArgb(170, Color.White), 1f);
                    g.DrawPath(outline, path);
                }
            }

            // Magnifier icon.
            using (var pen = new Pen(Color.White, Math.Max(1f, 1.4f * scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                var lens = 11f * scale;
                var lensX = 13f * scale;
                var lensY = (Height - lens) / 2f - 1f * scale;
                g.DrawEllipse(pen, lensX, lensY, lens, lens);
                g.DrawLine(pen, lensX + lens * 0.86f, lensY + lens * 0.86f, lensX + lens + 3f * scale, lensY + lens + 3f * scale);
            }

            if (_input.TextLength > 0)
            {
                var clear = ClearBounds();
                if (_clearHover)
                {
                    using var hoverBrush = new SolidBrush(Color.FromArgb(50, Color.White));
                    g.FillEllipse(hoverBrush, clear);
                }

                using var pen = new Pen(Color.White, Math.Max(1f, 1.3f * scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                var inset = 7f * scale;
                g.DrawLine(pen, clear.Left + inset, clear.Top + inset, clear.Right - inset, clear.Bottom - inset);
                g.DrawLine(pen, clear.Left + inset, clear.Bottom - inset, clear.Right - inset, clear.Top + inset);
            }
            else
            {
                var badgeWidth = (int)Math.Round(52 * scale);
                var badgeHeight = (int)Math.Round(22 * scale);
                var badge = new Rectangle(
                    Width - badgeWidth - (int)Math.Round(10 * scale),
                    (Height - badgeHeight) / 2,
                    badgeWidth,
                    badgeHeight);

                using var badgePath = RoundedRectangle(badge, (int)Math.Round(4 * scale));
                using var badgePen = new Pen(Color.FromArgb(200, Color.White), 1f);
                g.DrawPath(badgePen, badgePath);
                TextRenderer.DrawText(
                    g,
                    "Ctrl+K",
                    PillFont,
                    badge,
                    Color.White,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>
    /// A rounded white card dialog: heading and subtitle at the top, the caller's body in the middle
    /// and Cancel / Save in a footer. Save runs the supplied action; if it returns an error message
    /// the dialog stays open and shows it. A body taller than the screen scrolls instead of pushing
    /// the footer off screen.
    /// </summary>
    private sealed class EditorDialog : Form
    {
        private const int DialogWidth = 600;
        private const int ErrorHeight = 44;

        private readonly Func<Task<string?>> _saveAsync;
        private readonly Label _error = new();
        private readonly RoundedButton _save;
        private readonly RoundedButton? _cancel;
        private readonly Panel? _bodyScroll;

        public EditorDialog(
            string title,
            string subtitle,
            string saveText,
            Control body,
            int bodyHeight,
            Func<Task<string?>> saveAsync,
            string? cancelText = "Cancel",
            Action? initializeInputs = null,
            int minimumContentHeight = 0,
            int width = DialogWidth)
        {
            _saveAsync = saveAsync;

            Theme.ThreadFlowTheme.Apply(this);
            DoubleBuffered = true;
            Theme.DialogChrome.Prepare(this);

            SuspendLayout();

            var pad = Theme.DialogChrome.Pad;
            var innerWidth = width - pad * 2;
            var bodyTop = Theme.DialogChrome.HeaderHeight + 20;

            var availableHeight = AvailableClientHeight();
            var fixedHeight = bodyTop + 8 + 8 + ErrorHeight + 8 + ButtonHeight + pad;
            var requestedBodyHeight = bodyHeight;
            if (fixedHeight + bodyHeight > availableHeight)
                bodyHeight = Math.Max(200, availableHeight - fixedHeight);

            // A body whose content can absorb a shorter height (fields docked on top, table filling
            // the rest) simply shrinks. Only content that would be cut off scrolls, because a
            // scrollbar across the whole card reads as a rendering fault, not a control.
            var needsScroll = bodyHeight < requestedBodyHeight && bodyHeight < minimumContentHeight;

            var footerDividerTop = bodyTop + bodyHeight + 8;
            var errorTop = footerDividerTop + 8;
            var buttonTop = errorTop + ErrorHeight + 8;

            Text = title;
            ClientSize = new Size(width, buttonTop + ButtonHeight + pad);

            var header = Theme.DialogChrome.CreateHeader(this, title, subtitle, width);

            Control bodySlot;
            if (needsScroll)
            {
                var scroll = new Panel
                {
                    BackColor = Palette.BackgroundSecondary.Color,
                    Location = new Point(pad, bodyTop),
                    Size = new Size(innerWidth, bodyHeight),
                    AutoScroll = true
                };
                body.Location = Point.Empty;
                body.Size = new Size(
                    innerWidth - SystemInformation.VerticalScrollBarWidth,
                    requestedBodyHeight);
                scroll.Controls.Add(body);
                _bodyScroll = scroll;
                bodySlot = scroll;
            }
            else
            {
                body.Location = new Point(pad, bodyTop);
                body.Size = new Size(innerWidth, bodyHeight);
                bodySlot = body;
            }

            _error.Font = SubtitleFont;
            _error.ForeColor = ErrorTextColor;
            _error.BackColor = Color.Transparent;
            _error.AutoSize = false;
            _error.TextAlign = ContentAlignment.TopLeft;
            _error.Location = new Point(pad, errorTop);
            _error.Size = new Size(innerWidth, ErrorHeight);

            _save = MakePrimaryButton(saveText);
            _save.Size = new Size(150, ButtonHeight);
            _save.Location = new Point(width - pad - 150, buttonTop);
            _save.Click += async (_, _) => await SubmitAsync();

            if (!string.IsNullOrWhiteSpace(cancelText))
            {
                _cancel = MakeSecondaryButton(cancelText);
                _cancel.Size = new Size(110, ButtonHeight);
                _cancel.Location = new Point(_save.Left - 12 - 110, buttonTop);
                _cancel.DialogResult = DialogResult.Cancel;
            }

            var footerDivider = Theme.DialogChrome.CreateDivider(width, footerDividerTop);

            if (_cancel is null)
                Controls.AddRange([header, bodySlot, footerDivider, _error, _save]);
            else
                Controls.AddRange([header, bodySlot, footerDivider, _error, _save, _cancel]);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;

            ResumeLayout(false);
            PerformLayout();

            AcceptButton = _save;
            if (_cancel is not null)
                CancelButton = _cancel;

            Shown += (_, _) =>
            {
                initializeInputs?.Invoke();
                if (FindFirstInput(body) is { } input)
                {
                    input.Focus();
                    if (input is TextBox textBox)
                        textBox.SelectAll();
                }

                if (_bodyScroll is not null)
                {
                    _bodyScroll.AutoScrollPosition = Point.Empty;
                    BeginInvoke(new Action(() =>
                    {
                        if (!IsDisposed && _bodyScroll is { IsDisposed: false })
                            _bodyScroll.AutoScrollPosition = Point.Empty;
                    }));
                }
            };
        }

        private int AvailableClientHeight()
        {
            var workArea = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.WorkingArea;
            var dpi = DeviceDpi > 0 ? DeviceDpi : 96;
            var logical = (int)Math.Round(workArea.Height * 96f / dpi);
            return Math.Max(320, logical - 48);
        }

        private static Control? FindFirstInput(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is TextBox or ComboBox or NumericUpDown)
                    return child;

                if (FindFirstInput(child) is { } found)
                    return found;
            }

            return null;
        }

        private async Task SubmitAsync()
        {
            _error.Text = string.Empty;
            _save.Enabled = false;
            if (_cancel is not null) _cancel.Enabled = false;
            try
            {
                var error = await _saveAsync();
                if (error is null)
                {
                    DialogResult = DialogResult.OK;
                    return;
                }

                _error.Text = error;
            }
            finally
            {
                if (!IsDisposed)
                {
                    _save.Enabled = true;
                    if (_cancel is not null) _cancel.Enabled = true;
                }
            }
        }
    }

    /// <summary>
    /// A drop-down list that paints itself flat, with a thin chevron and the sidebar's pale-blue
    /// highlight for the hovered item. It is still a ComboBox: Items, SelectedItem, Text and
    /// SelectedIndex all work as usual. Put it inside a FieldFrame for the rounded outline.
    /// </summary>
    private sealed class SelectBox : ComboBox
    {
        public SelectBox()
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
            using (var fill = new SolidBrush(highlighted ? SidebarActiveColor : Palette.BackgroundSecondary.Color))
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
    }
}
