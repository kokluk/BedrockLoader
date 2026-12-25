using System.Drawing.Drawing2D;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    sealed class SymbolButton : AnimatedRoundButton
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string Symbol { get; set; } = "settings";
        double spin;
        public void Spin()
        {
            if (ReducedMotion) return;
            spin = 0.001;
            Animate();
        }
        protected override bool AdvanceExtraMotion(double factor)
        {
            if (spin == 0) return false;
            spin = Approach(spin, 1, factor * 0.55);
            if (spin == 1) spin = 0;
            return spin != 0;
        }
        bool showUpdateBadge;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool ShowUpdateBadge { get => showUpdateBadge; set { showUpdateBadge = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; var iconState = g.Save();
            ApplyContentMotion(g);
            float size = Symbol == "trash" ? Math.Min(Width, Height) * .52f : S(22) + (float)HoverAmount;
            float center = Text.Length == 0 ? Width / 2f : Width - S(21);
            if (spin != 0)
            {
                g.TranslateTransform(center, Height / 2f);
                g.RotateTransform((float)(spin * 360));
                g.TranslateTransform(-center, -Height / 2f);
            }
            string key = Symbol == "maximize" && FindForm()?.WindowState == FormWindowState.Maximized ? "restore" : Symbol;
            var bounds = new RectangleF(center - size / 2, (Height - size) / 2, size, size);
            ApplyIconMotion(g, bounds);
            SoftIcons.Draw(g, key, bounds, ForeColor, true);
            g.Restore(iconState);
            if (ShowUpdateBadge)
            {
                using var badge = new SolidBrush(Color.FromArgb(196, 48, 48)); g.FillRectangle(badge, 0, 0, S(16), S(16));
                using var font = LauncherFont.Create(8, FontStyle.Bold);
                TextRenderer.DrawText(g, "1", font, new Rectangle(0, 0, S(16), S(16)), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    sealed class HeadingGlyph : Control
    {
        readonly MainForm owner;
        readonly string symbol;
        readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
        readonly System.Diagnostics.Stopwatch clock = new();

        public HeadingGlyph(MainForm owner, string symbol)
        {
            this.owner = owner;
            this.symbol = symbol;
            Location = new Point(1, 1);
            Size = new Size(S(26), S(26));
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            timer.Tick += (_, _) =>
            {
                if (clock.ElapsedMilliseconds >= 220 || !Visible) timer.Stop();
                Invalidate();
            };
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !AnimatedRoundButton.ReducedMotion && AnimatedRoundButton.AdvancedAnimationsEnabled)
            { clock.Restart(); timer.Start(); }
            else timer.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? owner.Surface);
            float amount = timer.Enabled ? 1 - Math.Clamp(clock.ElapsedMilliseconds / 220f, 0, 1) : 0;
            float size = 23 - 5 * amount;
            SoftIcons.Draw(e.Graphics, symbol, new RectangleF((Width - size) / 2, (Height - size) / 2 + 2 * amount, size, size), owner.Accent, true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Stop();
            base.Dispose(disposing);
            if (disposing) timer.Dispose();
        }
    }

    sealed class SoftStatusLabel : Label
    {
        Color iconColor = Color.LightGray;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Color IconColor { get => iconColor; set { iconColor = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (Width < S(60) || Height < S(10)) return;
            SoftIcons.Draw(e.Graphics, "status", new RectangleF(S(18), (Height - S(15)) / 2f, S(15), S(15)), IconColor, true);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(S(40), 0, Width - S(52), Height), ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
