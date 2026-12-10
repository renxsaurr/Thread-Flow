using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ThreadFlow.WinForms;

/// <summary>
/// The window chrome shared by every role workspace: borderless blue header bar with a centered
/// search field, round account button and its card, the branch badge, the sidebar rows and the
/// bordered stat cards. It is the same code the Inventory / Purchasing, Sales and
/// Owner / Manager workspaces use, so the Branch Manager workspace matches them exactly.
/// </summary>
public sealed partial class BranchManagerForm
{
    private const int CsDropShadow = 0x00020000;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmcpRound = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        // Keep the corners from being larger than the shape itself.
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

    private static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
    {
        radius = Math.Max(1f, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f));

        var diameter = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>
    /// A panel that lets mouse hit-testing fall through at the window edges, so the borderless
    /// form underneath can offer its resize handles even though panels cover its whole surface.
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

    private enum CaptionGlyph
    {
        Minimize,
        Maximize,
        Restore,
        Close
    }

    /// <summary>
    /// White minimize / maximize / close button for the blue header bar. Hover shows a soft
    /// highlight; the close button turns red like a standard Windows title bar.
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
    /// signed-in email. A soft light ring shows while the mouse is over it or its card is open.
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

        [DefaultValue(false)]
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
    /// The account card that drops down from the header avatar: a colourful banner, a big avatar
    /// with the first letter of the email, the role in an oval and the email underneath.
    /// It closes when the person clicks anywhere else or presses Esc.
    /// </summary>
    private sealed class ProfilePopup : Form
    {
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

            // Wide enough for the whole email, within sensible limits.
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
                var preference = DwmcpRound;
                _ = DwmSetWindowAttribute(Handle, DwmwaWindowCornerPreference, ref preference, sizeof(int));
            }
        }

        // Clicking anywhere outside the card (or switching to another window) closes it.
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

        // Orange, yellow, sky blue and purple washes with a pale swoosh across them.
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
    }

    /// <summary>
    /// Read-only branch badge for the page header: a rounded outline holding a small grey
    /// "BRANCH" label, a thin divider and the branch name. Its right edge stays put when the
    /// name changes (it grows towards the left), so it never drifts into the Refresh button.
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

            // Keep the right edge where it is; the badge grows or shrinks towards the left.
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

    /// <summary>Small dark-blue pill with white text (the role badge in the header bar).</summary>
    private sealed class RolePill : Control
    {
        public RolePill(string text)
        {
            Text = text;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = RoundedRectangle(bounds, bounds.Height / 2))
            using (var fill = new SolidBrush(Color.FromArgb(80, 0, 20, 90)))
            {
                g.FillPath(fill, path);
            }

            TextRenderer.DrawText(
                g,
                Text,
                PillFont,
                bounds,
                Color.White,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// Search field for the blue header bar: magnifier icon, white text, a "Ctrl+K" badge while
    /// empty and a clear (x) button once something is typed.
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

        // The hint hides while the box has focus so the text caret stays visible.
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
    /// A sidebar row with a thin line icon. The active page gets an inset light-blue bar,
    /// matching the navigation style of the other workspaces.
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

        [DefaultValue(false)]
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

            // The highlight is an inset bar (not full width), like Docker Desktop.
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
            // Thin outline icons in the style of Docker Desktop.
            using var pen = new Pen(color, Math.Max(1f, 1.25f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;
            float r = bounds.Width / 2f;

            switch (icon)
            {
                case NavIcon.Overview:
                    {
                        // Four panels: the branch at a glance.
                        var u = bounds.Width / 18f;
                        var x0 = bounds.X;
                        var y0 = bounds.Y;
                        g.DrawRectangle(pen, x0 + 2f * u, y0 + 2f * u, 5.6f * u, 5.6f * u);
                        g.DrawRectangle(pen, x0 + 10.4f * u, y0 + 2f * u, 5.6f * u, 5.6f * u);
                        g.DrawRectangle(pen, x0 + 2f * u, y0 + 10.4f * u, 5.6f * u, 5.6f * u);
                        g.DrawRectangle(pen, x0 + 10.4f * u, y0 + 10.4f * u, 5.6f * u, 5.6f * u);
                        break;
                    }

                case NavIcon.Requests:
                    {
                        // Requisition clipboard: an operation the branch has asked for.
                        var u = bounds.Width / 18f;
                        var x0 = bounds.X;
                        var y0 = bounds.Y;
                        g.DrawRectangle(pen, x0 + 3.5f * u, y0 + 2.5f * u, 11f * u, 14f * u);
                        g.DrawRectangle(pen, x0 + 6.5f * u, y0 + 1f * u, 5f * u, 3f * u);
                        g.DrawLine(pen, x0 + 6f * u, y0 + 7f * u, x0 + 12f * u, y0 + 7f * u);
                        g.DrawLine(pen, x0 + 6f * u, y0 + 10f * u, x0 + 12f * u, y0 + 10f * u);
                        g.DrawLine(pen, x0 + 6f * u, y0 + 13f * u, x0 + 10f * u, y0 + 13f * u);
                        break;
                    }

                case NavIcon.Approvals:
                    {
                        // Receipt with a tick: the cashier change waiting for a decision.
                        var u = bounds.Width / 18f;
                        var x0 = bounds.X;
                        var y0 = bounds.Y;
                        g.DrawRectangle(pen, x0 + 3.5f * u, y0 + 1.5f * u, 11f * u, 15f * u);
                        g.DrawLine(pen, x0 + 6f * u, y0 + 5.5f * u, x0 + 12f * u, y0 + 5.5f * u);
                        g.DrawLine(pen, x0 + 6f * u, y0 + 8.5f * u, x0 + 12f * u, y0 + 8.5f * u);
                        g.DrawLines(pen, [
                            new PointF(x0 + 6f * u, y0 + 12f * u),
                            new PointF(x0 + 7.6f * u, y0 + 13.6f * u),
                            new PointF(x0 + 11.5f * u, y0 + 10.2f * u)
                        ]);
                        break;
                    }

                case NavIcon.Performance:
                    {
                        // Three bars of different heights standing on a baseline.
                        var baseline = bounds.Bottom - 1f * scale;
                        g.DrawLine(pen, bounds.X, baseline, bounds.Right, baseline);

                        var barWidth = bounds.Width * 0.2f;
                        var barHeights = new[] { 0.45f, 0.85f, 0.62f };
                        for (var i = 0; i < barHeights.Length; i++)
                        {
                            var barLeft = bounds.X + bounds.Width * (0.08f + i * 0.3f);
                            var barTop = baseline - (bounds.Height - 2f * scale) * barHeights[i];
                            g.DrawRectangle(pen, barLeft, barTop, barWidth, baseline - barTop);
                        }

                        break;
                    }

                case NavIcon.Inventory:
                    {
                        // A storage box with two visible shelves.
                        var left = bounds.X + 2f * scale;
                        var top = bounds.Y + 2f * scale;
                        var right = bounds.Right - 2f * scale;
                        var bottom = bounds.Bottom - 2f * scale;
                        var middleY = top + (bottom - top) * 0.52f;
                        g.DrawRectangle(pen, left, top, right - left, bottom - top);
                        g.DrawLine(pen, left, middleY, right, middleY);
                        g.DrawLine(pen, left + (right - left) * 0.5f, top,
                            left + (right - left) * 0.5f, middleY);
                        break;
                    }

                case NavIcon.Calendar:
                    {
                        // A timesheet: calendar frame with hangers and a short row mark.
                        var u = bounds.Width / 18f;
                        var x0 = bounds.X;
                        var y0 = bounds.Y;
                        g.DrawRectangle(pen, x0 + 2f * u, y0 + 3.5f * u, 14f * u, 12.5f * u);
                        g.DrawLine(pen, x0 + 2f * u, y0 + 8f * u, x0 + 16f * u, y0 + 8f * u);
                        g.DrawLine(pen, x0 + 6f * u, y0 + 1.5f * u, x0 + 6f * u, y0 + 5f * u);
                        g.DrawLine(pen, x0 + 12f * u, y0 + 1.5f * u, x0 + 12f * u, y0 + 5f * u);
                        g.DrawLine(pen, x0 + 5.5f * u, y0 + 12f * u, x0 + 8.5f * u, y0 + 12f * u);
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
    /// A small card with a caption and one big number, used for the overview and performance
    /// results. Same bordered card the Owner / Manager performance page uses.
    /// </summary>
    private sealed class StatTile : Control
    {
        private const float MinValueFontSize = 13f;

        private string _value = "—";
        private Font? _fittedValueFont;
        private string? _fittedValueText;
        private int _fittedValueWidth;

        private bool _selected;
        private readonly bool _selectable;

        public StatTile(string caption, bool selectable = true)
        {
            _selectable = selectable;
            Caption = caption;
            TabStop = selectable;
            Cursor = selectable ? Cursors.Hand : Cursors.Default;
            AccessibleRole = selectable ? AccessibleRole.PushButton : AccessibleRole.StaticText;
            AccessibleName = $"{caption} metric";

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                (selectable ? ControlStyles.Selectable : (ControlStyles)0),
                true);
        }

        public event EventHandler? SelectedChanged;

        public string Caption { get; }

        /// <summary>Whether this card is the active KPI detail source.</summary>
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
                SelectedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Value
        {
            get => _value;
            set
            {
                _value = value;
                Invalidate();
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (_selectable)
                Selected = true;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_selectable && e.KeyCode is Keys.Space or Keys.Enter)
            {
                Selected = true;
                e.Handled = true;
                e.SuppressKeyPress = true;
            }

            base.OnKeyDown(e);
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
            using (var fill = new SolidBrush(Selected ? BrandTints.iceBlue.Color : Palette.BackgroundSecondary.Color))
            using (var pen = new Pen(Selected ? Palette.Primary.Color : BrandTints.powderBlue.Color,
                Selected ? 2f : 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            if (Focused && ShowFocusCues)
            {
                var focusBounds = new RectangleF(3f * scale, 3f * scale,
                    Math.Max(1f, Width - 6f * scale), Math.Max(1f, Height - 6f * scale));
                using var focusPath = RoundedRectangle(focusBounds, 5f * scale);
                using var focusPen = new Pen(Palette.Primary.Color, 1f);
                g.DrawPath(focusPen, focusPath);
            }

            var padding = (int)Math.Round(16 * scale);
            var innerWidth = Math.Max(1, Width - padding * 2);
            var captionBounds = new Rectangle(
                padding, (int)Math.Round(14 * scale), innerWidth, (int)Math.Round(20 * scale));
            var valueBounds = new Rectangle(
                padding,
                captionBounds.Bottom + (int)Math.Round(4 * scale),
                innerWidth,
                Math.Max(1, Height - captionBounds.Bottom - (int)Math.Round(18 * scale)));

            const TextFormatFlags flags =
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis;

            TextRenderer.DrawText(g, Caption, StatLabelFont, captionBounds, Palette.TextSecondary.Color, flags);
            TextRenderer.DrawText(
                g, Value, GetFittedValueFont(innerWidth), valueBounds, Palette.TextPrimary.Color, flags);
        }

        /// <summary>
        /// Returns the value font, stepping the size down only as far as needed so a long amount
        /// such as "₱19,400.00" fits the card instead of being cut off with an ellipsis.
        /// </summary>
        private Font GetFittedValueFont(int maxWidth)
        {
            if (_fittedValueFont is not null &&
                _fittedValueWidth == maxWidth &&
                string.Equals(_fittedValueText, _value, StringComparison.Ordinal))
            {
                return _fittedValueFont;
            }

            _fittedValueFont?.Dispose();
            _fittedValueWidth = maxWidth;
            _fittedValueText = _value;

            var size = StatValueFont.Size;
            var font = new Font(StatValueFont.FontFamily, size, StatValueFont.Style, GraphicsUnit.Point);
            while (size > MinValueFontSize && MeasureValueWidth(font) > maxWidth)
            {
                font.Dispose();
                size -= 1f;
                font = new Font(StatValueFont.FontFamily, size, StatValueFont.Style, GraphicsUnit.Point);
            }

            _fittedValueFont = font;
            return font;
        }

        private int MeasureValueWidth(Font font) => TextRenderer.MeasureText(
            _value,
            font,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _fittedValueFont?.Dispose();

            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// A rounded field outline for the performance filters, so a date range looks like every
    /// other input in the app.
    /// </summary>
    private sealed class FieldFrame : Panel
    {
        private readonly Control _input;
        private bool _focused;
        private bool _laidOut;

        public FieldFrame(Control input)
        {
            _input = input;

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            BackColor = Palette.BackgroundSecondary.Color;

            input.Font = FieldFont;
            input.BackColor = Palette.BackgroundSecondary.Color;
            input.ForeColor = Palette.TextPrimary.Color;

            if (input is TextBox box)
            {
                box.BorderStyle = BorderStyle.None;

                if (!box.Multiline)
                    box.AutoSize = false;
            }

            Controls.Add(input);

            input.Enter += (_, _) => SetFocused(true);
            input.Leave += (_, _) => SetFocused(false);
            input.SizeChanged += (_, _) => PerformLayout();

            MouseDown += (_, _) => input.Focus();
        }

        private void SetFocused(bool focused)
        {
            _focused = focused;
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);

            if (_laidOut)
                return;

            _laidOut = true;
            try
            {
                var scale = DeviceDpi / 96f;
                var padding = (int)Math.Round(12 * scale);
                var innerWidth = Math.Max(1, Width - padding * 2);

                if (_input is TextBox { Multiline: true })
                {
                    var vertical = (int)Math.Round(10 * scale);
                    _input.SetBounds(padding, vertical, innerWidth, Math.Max(1, Height - vertical * 2));
                }
                else if (_input is TextBox)
                {
                    var lineHeight = (int)Math.Ceiling(_input.Font.GetHeight(DeviceDpi));
                    var boxHeight = lineHeight + (int)Math.Round(10 * scale);
                    var boxTop = Math.Max(0, (Height - lineHeight) / 2);
                    _input.SetBounds(padding, boxTop, innerWidth, Math.Min(boxHeight, Math.Max(1, Height - boxTop)));
                }
                else
                {
                    // Date pickers and drop-downs keep their natural height and sit in the middle.
                    _input.Width = innerWidth;
                    _input.Location = new Point(padding, Math.Max(0, (Height - _input.Height) / 2));
                }
            }
            finally
            {
                _laidOut = false;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            var scale = DeviceDpi / 96f;
            var penWidth = _focused ? Math.Max(2f, MathF.Round(1.5f * scale)) : 1f;
            var borderColor = _focused ? Palette.Primary.Color : BrandTints.powderBlue.Color;

            var half = penWidth / 2f;
            var bounds = new RectangleF(half, half, Width - penWidth, Height - penWidth);
            var radius = Math.Max(1f, 7f * scale - half);

            using var path = RoundedRectangle(bounds, radius);
            using var fill = new SolidBrush(Palette.BackgroundSecondary.Color);
            using var pen = new Pen(borderColor, penWidth);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
    }
}
