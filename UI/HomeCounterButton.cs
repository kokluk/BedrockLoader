namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    static int CountCinnabarResourcePacks(string directory)
    {
        try
        {
            if (!Directory.Exists(directory)) return 0;
            return Directory.EnumerateFileSystemEntries(directory).Count(path =>
                Directory.Exists(path) ? File.Exists(Path.Combine(path, "manifest.json")) :
                File.Exists(path) && (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(path).Equals(".mcpack", StringComparison.OrdinalIgnoreCase)));
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }

    sealed class HomeCounterButton : AnimatedRoundButton
    {
        readonly MainForm owner;
        readonly string count, title, symbol;
        readonly Action? activate;
        readonly System.Windows.Forms.Timer navigation = new() { Interval = 150 };
        readonly Font countFont = new("Segoe UI", 20, FontStyle.Bold);
        readonly Font titleFont = new("Segoe UI", 9);

        public HomeCounterButton(MainForm owner, int value, string title, string symbol, Action? activate)
        {
            this.owner = owner;
            count = value.ToString();
            this.title = title;
            this.symbol = symbol;
            this.activate = activate;
            AccessibleName = $"{title}: {count}";
            TabStop = activate != null;
            if (activate == null) Cursor = Cursors.Default;
            navigation.Tick += (_, _) =>
            {
                navigation.Stop();
                if (Visible && FindForm() == owner && owner.currentPage == "Home") activate?.Invoke();
            };
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (activate == null) return;
            if (ReducedMotion) activate();
            else navigation.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            var state = g.Save();
            ApplyContentMotion(g);
            Color accent = LightGreen;
            var icon = new RectangleF(Width - S(48), (Height - S(28)) / 2f, S(28), S(28));
            ApplyIconMotion(g, icon);
            SoftIcons.Draw(g, symbol, icon, accent, true);
            g.Restore(state);

            int width = Math.Max(0, Width - S(68));
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, count, countFont, new Rectangle(S(16), Math.Max(2, Height / 2 - S(34)), width, S(38)), ForeColor, flags);
            TextRenderer.DrawText(g, title, titleFont, new Rectangle(S(16), Height / 2 + S(5), width, S(21)), owner.Muted, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                navigation.Dispose();
                countFont.Dispose();
                titleFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
