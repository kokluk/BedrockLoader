using System.Drawing.Drawing2D;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    const string RepositoryPage = "https://github.com/kokluk/Bedrockloader";

    // Puts blocks below each other in a scrolling page. Every block tells its own height for a width.
    void BuildStackedPage(params (Control Block, Func<int, int> Height)[] blocks)
    {
        var page = new Panel { Tag = "page", Margin = Padding.Empty };
        page.Controls.AddRange([.. blocks.Select(item => item.Block)]);
        void Arrange()
        {
            int width = page.ClientSize.Width, top = 0;
            if (width < S(200)) return;
            foreach (var (block, height) in blocks)
            {
                block.SetBounds(0, top, width, height(width));
                top = block.Bottom + S(12);
            }
            if (page.Height != top - S(12)) page.Height = top - S(12);
        }
        page.Resize += (_, _) => Arrange();
        contentHost.Controls.Add(new ThemedScrollPanel(this, page) { Dock = DockStyle.Fill, Tag = "page" });
        Arrange();
    }

    // Large buttons side by side, or in two columns when the window is narrow.
    (Control Block, Func<int, int> Height) MakeTiles(params (string Title, string Detail, string Icon, Action Run)[] items)
    {
        var host = new Panel { Tag = "page", Margin = Padding.Empty };
        foreach (var item in items)
        {
            var tile = new WizardCard { Text = item.Title, Detail = item.Detail, AccessibleName = $"{item.Title}: {item.Detail}",
                DrawIcon = (g, area) => SoftIcons.Draw(g, item.Icon, Rectangle.Inflate(area, -S(4), -S(4)), LightGreen, true) };
            tile.Click += (_, _) => item.Run();
            host.Controls.Add(tile);
        }
        int Columns(int width) => width >= S(920) ? items.Length : 2;
        host.Resize += (_, _) =>
        {
            int columns = Columns(host.Width), gap = S(10), width = (host.Width - (columns - 1) * gap) / columns;
            for (int i = 0; i < host.Controls.Count; i++)
                host.Controls[i].SetBounds(i % columns * (width + gap), i / columns * (S(64) + gap), width, S(64));
        };
        return (host, width => (items.Length + Columns(width) - 1) / Columns(width) * (S(64) + S(10)) - S(10));
    }

    static (Control Block, Func<int, int> Height) InColumns(InfoList list) => (list, width =>
    {
        list.Columns = width >= S(760) ? 2 : 1;
        return list.MeasureHeight(width);
    });

    void BuildAboutPage()
    {
        var banner = new WizardBanner(this) { ShowMark = true };
        banner.Show("BEDROCKLOADER", T("One place to play Minecraft Bedrock and manage your packs.", "Minecraft Bedrock’u oynamak ve paketlerini yönetmek için tek yer."),
            T($"VERSION {DisplayVersion}", $"SÜRÜM {DisplayVersion}"));
        var tiles = MakeTiles(
            (T("What's new", "Yenilikler"), T("Changes and updates", "Değişiklikler ve güncelleme"), "update", () => ShowPage("Updates")),
            (T("Source code", "Kaynak kodu"), T("Open on GitHub", "GitHub’da aç"), "github", () => OpenUrl(RepositoryPage)),
            (T("Report a bug", "Hata bildir"), T("Tell what went wrong", "Neyin bozulduğunu yaz"), "question", () => OpenUrl(RepositoryPage + "/issues/new")),
            (T("Suggest an idea", "Öneri gönder"), T("Tell what is missing", "Neyin eksik olduğunu yaz"), "external", () => OpenUrl(RepositoryPage + "/issues/new?title=Feature%20request%3A%20")));
        var features = new InfoList(this,
        [
            new("play", T("Play", "Oyna"), T("Starts Minecraft, Minecraft Preview or Cinnabar.", "Minecraft’ı, Minecraft Preview’i ya da Cinnabar’ı başlatır.")),
            new("layers", "Preview", T("Installs beside your main game and keeps its own worlds.", "Ana oyununun yanına kurulur, dünyaları ayrı durur.")),
            new("Addons", T("Packs, skins and worlds", "Paketler, skinler ve dünyalar"), T("Install them from a file or from CurseForge, export or delete them.", "Dosyadan veya CurseForge’dan kur, dışa aktar ya da sil.")),
            new("Servers", T("Servers", "Sunucular"), T("Keep your servers with their latency and join with one click.", "Sunucularını gecikmeleriyle birlikte sakla, tek tıkla gir.")),
            new("discord", "Discord", T("Shows on your profile whether you are in a world, on a server or on a Realm. You choose what is shared.", "Dünyada mı, sunucuda mı, Realm’de mi olduğunu profilinde gösterir. Neyin paylaşılacağını sen seçersin.")),
            new("backup", T("Backups", "Yedekler"), T("Save settings, worlds and packs to one file and restore them later.", "Ayarlarını, dünyalarını ve paketlerini tek dosyada sakla, sonra geri yükle."))
        ], T("What can you do here?", "Burada neler yapabilirsin?"));
        var facts = new InfoList(this,
        [
            new("About", T("Not an official product", "Resmî bir ürün değil"), T("BedrockLoader is not connected to Mojang or Microsoft. Minecraft is a trademark of Microsoft.", "BedrockLoader’ın Mojang veya Microsoft ile bağlantısı yoktur. Minecraft, Microsoft’un ticari markasıdır.")),
            new("display", T("Pictures", "Görseller"), T("The Minecraft and Cinnabar pictures come from the games installed on this PC. They are not part of the launcher.", "Minecraft ve Cinnabar görselleri bu bilgisayarda kurulu oyunlardan okunur. Launcher ile birlikte dağıtılmazlar.")),
            new("skin-pack", T("Your data", "Verilerin"), T("Your settings, worlds and packs stay on this PC.", "Ayarların, dünyaların ve paketlerin bu bilgisayarda kalır."))
        ], T("Good to know", "Bilmen gerekenler"));
        BuildStackedPage((banner, _ => S(164)), tiles, InColumns(features), InColumns(facts));
        AddPageHeading(T("About", "Hakkında"), T("What BedrockLoader is and where to reach the project.", "BedrockLoader nedir ve projeye nereden ulaşırsın."));
    }

    // The state of the launcher's own updates: an icon, a sentence, the buttons and the progress of a download.
    [System.ComponentModel.DesignerCategory("")]
    sealed class UpdateCard : Panel
    {
        readonly Font titleFont = LauncherFont.Create(14, FontStyle.Bold), textFont = LauncherFont.Create(10);
        string title = "", detail = "", icon = "update";
        Color tile = PlayGreen;
        int percent = -1;
        internal readonly List<AnimatedRoundButton> Buttons = [];

        public UpdateCard()
        {
            Tag = "card"; Margin = Padding.Empty;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal void Show(string title, string detail, string icon, Color tile, int percent)
        {
            if ((this.title, this.detail, this.icon, this.tile, this.percent) == (title, detail, icon, tile, percent)) return;
            (this.title, this.detail, this.icon, this.tile, this.percent) = (title, detail, icon, tile, percent);
            AccessibleName = $"{title}. {detail}";
            Invalidate();
        }

        internal void Arrange()
        {
            int left = S(18);
            foreach (var button in Buttons.Where(button => button.Visible || !IsHandleCreated))
            {
                button.Location = new Point(left, Height - S(18) - button.Height);
                left += button.Width + S(8);
            }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Buttons != null) Arrange(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            PaintCardEdge(g, ClientRectangle, BackColor);
            var box = new Rectangle(S(18), S(18), S(60), S(62));
            AnimatedRoundButton.PaintBevel(g, box, tile, S(4));
            SoftIcons.Draw(g, icon, new RectangleF(box.X + S(14), box.Y + S(13), S(32), S(32)), Color.White, true);
            int left = box.Right + S(16), width = Width - left - S(18);
            TextRenderer.DrawText(g, title, titleFont, new Rectangle(left, S(16), width, S(28)), ForeColor,
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, detail, textFont, new Rectangle(left, S(46), width, S(42)), MixColors(BackColor, ForeColor, .72),
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (percent < 0) return;
            using var track = new SolidBrush(Color.FromArgb(16, 16, 16));
            using var fill = new SolidBrush(LightGreen);
            g.FillRectangle(track, 1, Height - S(7), Width - 2, S(6));
            g.FillRectangle(fill, 1, Height - S(7), (Width - 2) * Math.Clamp(percent, 0, 100) / 100, S(6));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { titleFont.Dispose(); textFont.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // Turns the text of a release ("**Title**" and "- change" lines) into one block for each title.
    internal static IReadOnlyList<(string Title, IReadOnlyList<string> Changes)> SplitNotes(string notes)
    {
        var result = new List<(string Title, IReadOnlyList<string> Changes)>();
        var changes = new List<string>();
        string title = "";
        void Finish()
        {
            if (title.Length > 0 || changes.Count > 0) result.Add((title, changes.ToArray()));
            title = ""; changes.Clear();
        }
        foreach (string raw in notes.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("<!--", StringComparison.Ordinal)) continue;
            bool change = line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith('•');
            string text = System.Text.RegularExpressions.Regex.Replace(line, @"\[([^\]]+)\]\([^)]*\)", "$1").Replace("**", "").Replace("`", "").TrimStart('#', '-', '*', '•', ' ');
            if (text.Length == 0) continue;
            if (change) changes.Add(text);
            else { Finish(); title = text; }
        }
        Finish();
        return result;
    }

    InfoList MakeNotes(string heading, string notes)
    {
        var parts = SplitNotes(notes);
        var rows = parts.Select(part => new InfoRow("check-mark", part.Title.Length > 0 ? part.Title : T("Changes", "Değişiklikler"),
            string.Join("\n", part.Changes.Select(change => part.Changes.Count > 1 ? "•  " + change : change)))).ToArray();
        return new(this, rows, heading, rows.Length == 0 ? T("There are no notes for this version.", "Bu sürüm için not yok.") : "");
    }
}
