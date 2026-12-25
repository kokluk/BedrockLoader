using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    class AnimatedRoundButton : Button
    {
        readonly System.Windows.Forms.Timer motionTimer = new() { Interval = 15 };
        System.Windows.Forms.Timer? mouseOutlineTimer;
        bool pointerFocus, pointerOutline, pointerDown;
        long lastFrame;
        bool hovered, pressed;
        double hoverAmount, pressAmount, focusAmount, pulse = 1;
        double compression, compressionVelocity;
        Color paintedBackground;
        static readonly bool reducedMotion = ReadReducedMotion();
        internal static bool AnimationsEnabled { get; set; } = true;
        internal static bool AdvancedAnimationsEnabled { get; set; } = true;
        internal static bool ReducedMotion => reducedMotion || !AnimationsEnabled;
        PointF shinePoint;
        float shineStrength;

        internal void SetProximityShine(Point point, bool active)
        {
            float dx = point.X - Math.Clamp(point.X, 0, Width);
            float dy = point.Y - Math.Clamp(point.Y, 0, Height);
            float strength = active && Visible && Enabled ? Math.Max(0, 1 - MathF.Sqrt(dx * dx + dy * dy) / 48) : 0;
            if (strength == 0 && shineStrength == 0 || strength == shineStrength && shinePoint == point) return;
            shineStrength = strength;
            shinePoint = point;
            Invalidate();
        }
        double revealAmount = 1;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public double RevealAmount { get => revealAmount; set { revealAmount = Math.Clamp(value, 0, 1); Invalidate(); } }
        double revealExpansion = 1;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public double RevealExpansion { get => revealExpansion; set { revealExpansion = Math.Clamp(value, 0, 1.08); Invalidate(); } }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool HasRevealAnimation { get; set; }
        double revealTextAmount = 1;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public double RevealTextAmount { get => revealTextAmount; set { revealTextAmount = Math.Clamp(value, 0, 1); Invalidate(); } }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int CornerRadius { get; set; } = S(18);
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Color FocusBorderColor { get; set; } = Color.Empty;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string? LeadingIcon { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool MonochromeIcon { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Outline { get; set; }
        // While its list is open, a box stays pressed in and its arrow points up.
        bool held;
        double openAmount;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Held { get => held; set { if (held == value) return; held = value; Animate(); } }
        protected double OpenAmount => openAmount;
        protected double HoverAmount => hoverAmount;
        protected double FocusAmount => focusAmount;
        protected int PressDepth => PressShift;
        protected double PressAmount => pressAmount;
        protected Color Pressed(Color face) => Blend(face, Color.Black, .22 * pressAmount);
        protected virtual ClickSound Sound => ClickSound.Button;
        // A quick click still shows the whole press, like the buttons in the game.
        static readonly long MinimumPress = Stopwatch.Frequency * 90 / 1000;
        long pressedAt, holdUntil;

        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint flags);

        static bool ReadReducedMotion()
        {
            int enabled = 1;
            return SystemParametersInfo(0x1042, 0, ref enabled, 0) && enabled == 0;
        }

        public AnimatedRoundButton()
        {
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            paintedBackground = BackColor;
            motionTimer.Tick += (_, _) => AdvanceFrame();
        }

        protected void Animate()
        {
            if (!IsHandleCreated || Parent == null || IsDisposed) return;
            if (!motionTimer.Enabled) { lastFrame = Stopwatch.GetTimestamp(); motionTimer.Start(); }
            Invalidate();
        }

        protected static double Approach(double current, double target, double factor)
        {
            double next = current + (target - current) * factor;
            return Math.Abs(next - target) < 0.002 ? target : next;
        }

        protected static Color Blend(Color current, Color target, double factor) => Color.FromArgb(
            Channel(current.A, target.A, factor), Channel(current.R, target.R, factor),
            Channel(current.G, target.G, factor), Channel(current.B, target.B, factor));

        static int Channel(int current, int target, double factor)
        {
            double next = current + (target - current) * factor;
            return Math.Abs(next - target) < 1 ? target : (int)Math.Round(next);
        }

        protected virtual bool AdvanceExtraMotion(double factor) => false;

        void AdvanceFrame()
        {
            if (IsDisposed || !Visible || Parent == null) { motionTimer.Stop(); return; }
            long now = Stopwatch.GetTimestamp();
            double dt = Math.Clamp((now - lastFrame) / (double)Stopwatch.Frequency, 0, 0.05);
            lastFrame = now;
            bool instant = ReducedMotion;
            bool holding = now < holdUntil, down = (pressed || holding || held) && Enabled;
            double smooth = instant ? 1 : 1 - Math.Exp(-dt * 22);
            openAmount = Approach(openAmount, held ? 1 : 0, smooth);
            hoverAmount = Approach(hoverAmount, hovered && Enabled ? 1 : 0, smooth);
            pressAmount = Approach(pressAmount, down ? 1 : 0, instant ? 1 : 1 - Math.Exp(-dt * 45));
            double focusTarget = Focused && Enabled && (!pointerFocus || pointerOutline) ? 1 : 0;
            focusAmount = Approach(focusAmount, focusTarget, smooth);
            paintedBackground = Blend(paintedBackground, BackColor, smooth);
            pulse = instant ? 1 : Math.Min(1, pulse + dt / 0.28);
            // A damped spring gives a small rebound without changing layout bounds.
            double target = down && !instant ? 1 : 0;
            if (instant) { compression = 0; compressionVelocity = 0; }
            else
            {
                int steps = Math.Max(1, (int)Math.Ceiling(dt / 0.008));
                double step = dt / steps;
                for (int i = 0; i < steps; i++)
                {
                    compressionVelocity += ((target - compression) * 1100 - compressionVelocity * 40) * step;
                    compression += compressionVelocity * step;
                }
                if (Math.Abs(compression - target) < 0.002 && Math.Abs(compressionVelocity) < 0.025)
                { compression = target; compressionVelocity = 0; }
            }
            bool extra = AdvanceExtraMotion(smooth);
            Invalidate();
            if (!extra && !holding && openAmount == (held ? 1 : 0) && hoverAmount == (hovered && Enabled ? 1 : 0) && pressAmount == (down ? 1 : 0)
                && focusAmount == focusTarget && compression == target && compressionVelocity == 0
                && paintedBackground.ToArgb() == BackColor.ToArgb() && pulse == 1)
                motionTimer.Stop();
        }

        protected void BeginPulse() { pulse = ReducedMotion ? 1 : 0; Animate(); }
        protected override void OnClick(EventArgs e) { PlayClick(Sound); base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { hovered = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pointerDown = pointerFocus = pointerOutline = pressed = true;
                pressedAt = Stopwatch.GetTimestamp(); holdUntil = 0;
                mouseOutlineTimer?.Stop();
                if (!ReducedMotion) compressionVelocity = Math.Min(18, compressionVelocity + 9);
                BeginPulse();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (pressed) holdUntil = pressedAt + MinimumPress;
            if (e.Button == MouseButtons.Left) ReleasePointerOutline();
            pressed = false; Animate(); base.OnMouseUp(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) { pressed = false; ReleasePointerOutline(); }
            Animate();
            base.OnMouseCaptureChanged(e);
        }

        void ReleasePointerOutline()
        {
            if (!pointerDown) return;
            pointerDown = false;
            if (mouseOutlineTimer == null)
            {
                mouseOutlineTimer = new System.Windows.Forms.Timer { Interval = 2000 };
                mouseOutlineTimer.Tick += (_, _) =>
                {
                    mouseOutlineTimer.Stop();
                    pointerOutline = false;
                    Animate();
                };
            }
            mouseOutlineTimer.Start();
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            pointerFocus = false;
            Animate();
            if (e.KeyCode == Keys.Space && !pressed) { pressed = true; BeginPulse(); }
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) pressed = false; Animate(); base.OnKeyUp(e); }
        protected override void OnGotFocus(EventArgs e) { Animate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e)
        {
            pointerDown = pointerFocus = pointerOutline = pressed = false;
            mouseOutlineTimer?.Stop();
            Animate();
            base.OnLostFocus(e);
        }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { pressed = false; hovered = false; holdUntil = 0; } Animate(); base.OnEnabledChanged(e); }
        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            if (!IsHandleCreated) paintedBackground = BackColor;
            else Animate();
        }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); if (Parent == null) motionTimer?.Stop(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { motionTimer.Dispose(); mouseOutlineTimer?.Dispose(); }
            base.Dispose(disposing);
        }

        // Height of the darker edge below the face. The button sinks into it while pressed.
        int Skirt => this is MaterialColorButton ? 0 : Height >= S(44) ? S(4) : S(3);
        int PressShift => (int)Math.Round(Math.Clamp(ReducedMotion ? pressAmount : compression, 0, 1) * Skirt);
        protected float FaceOffset => PressShift - Skirt / 2f;

        protected void ApplyContentMotion(Graphics graphics) => graphics.TranslateTransform(0, FaceOffset);
        protected void ApplyIconMotion(Graphics graphics, RectangleF bounds)
        {
            if (ReducedMotion || !AdvancedAnimationsEnabled) return;
            float x = bounds.X + bounds.Width / 2, y = bounds.Y + bounds.Height / 2;
            float bounce = pulse < 1 ? (float)(Math.Sin(pulse * Math.PI * 2) * (1 - pulse)) : 0;
            graphics.TranslateTransform(x, y - (float)hoverAmount * 1.2f);
            graphics.RotateTransform(bounce * 15);
            float scale = 1 + (float)hoverAmount * .07f + bounce * .13f;
            graphics.ScaleTransform(scale, scale);
            graphics.TranslateTransform(-x, -y);
        }

        // The square bevelled surface shared by every control of the launcher.
        internal static void PaintBevel(Graphics graphics, Rectangle bounds, Color face, int skirt)
        {
            if (bounds.Width < 4 || bounds.Height < 4) return;
            var state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.None;
            graphics.PixelOffsetMode = PixelOffsetMode.None;
            void Fill(Color color, int x, int y, int width, int height)
            {
                using var brush = new SolidBrush(color);
                graphics.FillRectangle(brush, x, y, width, height);
            }
            int left = bounds.X + 1, top = bounds.Y + 1, inner = bounds.Width - 2, faceHeight = bounds.Height - 2 - skirt;
            Fill(Color.FromArgb(10, 10, 10), bounds.X, bounds.Y, bounds.Width, bounds.Height);
            Fill(face, left, top, inner, faceHeight);
            var side = Blend(face, Color.White, .09);
            Fill(side, left, top, 1, faceHeight);
            Fill(side, left + inner - 1, top, 1, faceHeight);
            Fill(Blend(face, Color.White, .20), left, top, inner, bounds.Height >= S(44) ? 2 : 1);
            if (skirt > 0) Fill(Blend(face, Color.Black, .45), left, top + faceHeight, inner, skirt);
            graphics.Restore(state);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var backdrop = Parent?.BackColor ?? SystemColors.Control;
            g.Clear(backdrop);
            if (revealAmount <= 0.005) return;
            int shift = PressShift, skirt = Skirt;
            int shapeWidth = Math.Min(Width, (int)Math.Round(Width * (0.90 + 0.10 * Math.Min(1, revealExpansion))));
            int shapeHeight = Math.Min(Height, (int)Math.Round(Height * (0.60 + 0.40 * Math.Min(1, revealExpansion))));
            var shape = new Rectangle((Width - shapeWidth) / 2, (Height - shapeHeight) / 2 + shift, shapeWidth, shapeHeight - shift);
            var face = Blend(paintedBackground, Blend(paintedBackground, Color.White, .10), hoverAmount);
            face = Blend(face, Blend(paintedBackground, Color.Black, .22), pressAmount);
            if (!Enabled && !HasRevealAnimation) face = Blend(face, backdrop, .55);
            face = Blend(backdrop, face, revealAmount);
            PaintBevel(g, shape, face, skirt - shift);
            if (shineStrength > 0 && Enabled && shape.Width > S(4) && shape.Height > skirt + S(4))
            {
                const float radius = 105;
                using var glow = new GraphicsPath();
                glow.AddEllipse(shinePoint.X - radius, shinePoint.Y - radius, radius * 2, radius * 2);
                using var highlight = new PathGradientBrush(glow)
                {
                    CenterColor = Color.FromArgb((int)(34 * shineStrength * (1 - .8 * pressAmount)), Color.White),
                    SurroundColors = [Color.FromArgb(0, Color.White)]
                };
                var clip = g.Save();
                g.SetClip(new Rectangle(shape.X + 1, shape.Y + 1, shape.Width - 2, shape.Height - 2 - (skirt - shift)));
                g.FillPath(highlight, glow);
                g.Restore(clip);
            }
            if (Outline || focusAmount > 0)
            {
                int opacity = Math.Max(Outline ? 60 : 0, (int)(225 * focusAmount));
                using var pen = new Pen(Color.FromArgb(opacity, focusAmount > 0 ? Color.White : FocusBorderColor.IsEmpty ? ForeColor : FocusBorderColor));
                g.DrawRectangle(pen, shape.X + 1, shape.Y + 1, shape.Width - 3, Math.Max(1, shape.Height - 3 - (skirt - shift)));
            }
            var textRect = new Rectangle(0, shape.Y, Width, Math.Max(1, shape.Height - (skirt - shift)));
            if (this is SymbolButton && Text.Length > 0) textRect.Width = Math.Max(0, Width - Ui.S(34));
            if (this is SoftSelector) { textRect.X += S(14); textRect.Width -= S(52); }
            else if (LeadingIcon != null)
            {
                int size = Height >= S(48) ? S(24) : S(18);
                int textWidth = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                int x = Math.Max(S(10), (Width - textWidth - size - S(8)) / 2);
                var iconState = g.Save(); ApplyContentMotion(g);
                var bounds = new RectangleF(x, (Height - size) / 2f, size, size);
                ApplyIconMotion(g, bounds);
                SoftIcons.Draw(g, LeadingIcon, bounds, Enabled ? ForeColor : Blend(face, ForeColor, .45), !MonochromeIcon);
                g.Restore(iconState);
                textRect.X = x + size + S(8); textRect.Width = Math.Max(0, Width - textRect.X - S(10));
            }
            // Text stays on the fixed pixel grid, so ClearType does not shimmer while the button moves.
            double textVisibility = HasRevealAnimation ? revealTextAmount : revealAmount;
            var textColor = Blend(face,
                Enabled || HasRevealAnimation ? ForeColor : Blend(face, ForeColor, 0.45),
                textVisibility);
            if (textVisibility > 0.005)
                TextRenderer.DrawText(g, Text, Font, textRect, textColor,
                    (this is SoftSelector || LeadingIcon != null ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter)
                    | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
}