namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    sealed record InfoRow(string Icon, string Title, string Text, Color? Tint = null);

    // A painted card that explains things: an optional heading and intro, then rows with an icon, a title and a text.
    sealed class InfoList : Control
    {
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        static int Edge => S(16);
        static int IconSize => S(24);
        static int TextLeft => S(40);
        static int Gap => S(14);
        readonly MainForm owner;
        readonly Font headingFont = LauncherFont.Create(12, FontStyle.Bold), titleFont = LauncherFont.Create(10, FontStyle.Bold), textFont = LauncherFont.Create(9.5f);
        readonly string heading, intro;
        InfoRow[] rows;
        internal int Columns = 1;

        public InfoList(MainForm owner, InfoRow[] rows, string heading = "", string intro = "")
        {
            this.owner = owner; this.rows = rows; this.heading = heading; this.intro = intro;
            TabStop = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.StaticText;
            Describe();
        }

        internal void SetRows(InfoRow[] value) { rows = value; Describe(); Invalidate(); }

        void Describe()
        {
            AccessibleName = heading.Length > 0 ? heading : rows.FirstOrDefault()?.Title;
            AccessibleDescription = string.Join("\n", rows.Select(row => $"{row.Title}: {row.Text}").Prepend(intro).Where(line => line.Length > 0));
        }

        internal int MeasureHeight(int width) => Render(null, width);

        protected override void OnPaint(PaintEventArgs e)
        {
            var face = MixColors(owner.Surface, owner.SurfaceAlt, .48);
            e.Graphics.Clear(face);
            PaintCardEdge(e.Graphics, ClientRectangle, face);
            Render(e.Graphics, Width);
        }

        // Without graphics this only measures, so the size and the painting can never disagree.
        int Render(Graphics? graphics, int width)
        {
            int Text(string text, Font font, Color color, int x, int y, int available)
            {
                available = Math.Max(20, available);
                int height = TextRenderer.MeasureText(text, font, new Size(available, int.MaxValue), Wrap).Height;
                if (graphics != null) TextRenderer.DrawText(graphics, text, font, new Rectangle(x, y, available, height), color, Wrap);
                return height;
            }
            int top = Edge, inner = width - Edge * 2;
            if (heading.Length > 0) top += Text(heading, headingFont, owner.TextColor, Edge, top, inner) + S(6);
            if (intro.Length > 0) top += Text(intro, textFont, owner.Muted, Edge, top, inner) + Gap;
            int columnWidth = (inner - (Columns - 1) * Gap) / Columns;
            for (int first = 0; first < rows.Length; first += Columns)
            {
                int tallest = 0;
                for (int i = first; i < Math.Min(rows.Length, first + Columns); i++)
                {
                    var row = rows[i];
                    int x = Edge + (i - first) * (columnWidth + Gap), text = x + TextLeft, available = columnWidth - TextLeft;
                    if (graphics != null) SoftIcons.Draw(graphics, row.Icon, new RectangleF(x + 2, top + S(3), IconSize, IconSize), row.Tint ?? LightGreen, true);
                    int height = Text(row.Title, titleFont, owner.TextColor, text, top, available) + 2;
                    height += Text(row.Text, textFont, owner.Muted, text, top + height, available);
                    tallest = Math.Max(tallest, Math.Max(height, IconSize + S(4)));
                }
                top += tallest + Gap;
            }
            return top - Gap + Edge;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { headingFont.Dispose(); titleFont.Dispose(); textFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
