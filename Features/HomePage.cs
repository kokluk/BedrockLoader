using System.Drawing.Drawing2D;
using System.Net;
using System.Net.Http;

namespace KoklukBedrockModloader;

// The Play tab: key art, the dock with the PLAY button, popular CurseForge packs and library totals.
public sealed partial class MainForm
{
    static int DockHeight => S(84);
    HeroPanel? homeHero;
    (bool Cinnabar, int Mods, int Packs, int Extra)? libraryCounts;
    readonly Dictionary<string, (DateTime Read, IReadOnlyList<CursePack> Packs)> popularPacks = [];
    readonly Dictionary<int, Bitmap> popularCovers = [];
    string popularKind = "addons";
    int? curseStartCategory;

    void BuildHomePage()
    {
        var home = new Panel { Tag = "page", Margin = Padding.Empty };
        var scroller = new ThemedScrollPanel(this, home) { Dock = DockStyle.Fill, Tag = "page", Margin = Padding.Empty };
        var hero = new HeroPanel(this, HomeGreeting(DateTime.Now)) { Tag = "page", Margin = Padding.Empty };
        homeHero = hero;

        var launch = new PlayButton { Size = new Size(S(236), S(58)) };
        launch.Click += (_, _) => { if (cinnabarMode) _ = LaunchCinnabarAsync(); else LaunchGame(); };
        cinnabarLaunchButton = launch;
        minecraftLaunchButton = cinnabarMode ? null : launch;
        var version = BuildVersionDock();
        var side = BuildSideDock();
        var logs = new DockButton { AccessibleName = T("Logs", "Kayıtlar"), DrawIcon = (g, area) =>
        {
            using var font = new Font("Consolas", Ui.F(12), FontStyle.Bold);
            TextRenderer.DrawText(g, ">_", font, area, TextColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        } };
        logs.Click += (_, _) => ShowPage("Logs");
        var folders = new DockButton { AccessibleName = T("Open the folder of the selected version", "Seçili sürümün klasörünü aç"), DrawIcon = LauncherArt.DrawFolder };
        folders.Click += (_, _) => OpenSelectedFolder();
        folders.Visible = !cinnabarMode;
        var tips = new ToolTip();
        tips.SetToolTip(logs, logs.AccessibleName);
        tips.SetToolTip(folders, folders.AccessibleName);
        home.Disposed += (_, _) => tips.Dispose();

        var closeActions = new FlowLayoutPanel { Size = new Size(S(236), S(34)), WrapContents = false, Tag = "page", Visible = false, Margin = Padding.Empty };
        var closeGame = MakeButton(T("Close normally", "Normal kapat"), () => CloseSelectedGame(force: false), 115);
        var forceCloseGame = MakeButton(T("Force close", "Zorla kapat"), () => CloseSelectedGame(force: true), 115);
        forceCloseGame.Tag = "danger";
        foreach (var button in new[] { closeGame, forceCloseGame })
        {
            button.Height = S(32); button.Font = LauncherFont.Create(9);
            button.Margin = button == closeGame ? new Padding(0, 0, S(6), 0) : Padding.Empty;
        }
        closeActions.Controls.AddRange([closeGame, forceCloseGame]);
        closeActions.VisibleChanged += (_, _) => { hero.HideStatus = closeActions.Visible; hero.Invalidate(); };
        hero.Controls.AddRange([launch, version, folders, side, logs, closeActions]);

        var shelf = new PopularShelf(this) { Tag = "page", Margin = Padding.Empty };
        var libraryTitle = WrappedText(T("Your library", "Kütüphanen"), 12, true);
        libraryTitle.Dock = DockStyle.None;
        var counts = BuildLibraryCounts();
        home.Controls.AddRange([hero, shelf, libraryTitle, counts]);

        void Arrange()
        {
            int width = home.ClientSize.Width;
            if (width < S(200)) return;
            // The art fills the window down to the dock, with a glimpse of the packs below it. It is never taller than the whole picture.
            int art = Math.Clamp(scroller.ClientSize.Height - DockHeight - S(54), S(190), Math.Max(S(190), width * 9 / 16));
            hero.ArtHeight = art;
            hero.SetBounds(0, 0, width, art + DockHeight);
            // Narrow windows give the side boxes more room; the logs stay reachable from the rail.
            bool narrow = width < S(700);
            launch.Width = narrow ? S(180) : S(236);
            logs.Visible = !narrow;
            launch.Location = new Point((width - launch.Width) / 2, art - S(28));
            closeActions.Location = new Point((width - closeActions.Width) / 2, launch.Bottom + S(8));
            int free = launch.Left - S(32), boxHeight = S(50), top = art + (DockHeight - boxHeight) / 2;
            int folderWidth = cinnabarMode ? 0 : S(narrow ? 48 : 54);
            version.SetBounds(S(16), top, Math.Min(S(206), free - folderWidth), boxHeight);
            folders.SetBounds(version.Right + folderWidth - S(narrow ? 42 : 46), top, S(narrow ? 42 : 46), boxHeight);
            logs.SetBounds(width - S(16) - S(46), top, S(46), boxHeight);
            int sideWidth = Math.Min(S(190), narrow ? free : free - S(54)), sideRight = narrow ? width - S(16) : logs.Left - S(8);
            side.SetBounds(sideRight - sideWidth, top, sideWidth, boxHeight);
            shelf.SetBounds(S(20), hero.Bottom + S(18), width - S(40), shelf.MeasureHeight(width - S(40)));
            libraryTitle.SetBounds(S(20), shelf.Bottom + S(16), width - S(40), S(26));
            counts.SetBounds(S(20), libraryTitle.Bottom + S(6), width - S(40), S(78));
            int height = counts.Bottom + S(20);
            if (home.Height != height) home.Height = height;
        }
        home.Resize += (_, _) => Arrange();
        scroller.Resize += (_, _) => Arrange();
        shelf.LayoutChanged = Arrange;

        Action refreshCloseActions = WatchHomeGame(home, closeActions);
        contentHost.Controls.Add(scroller);
        Arrange();
        if (cinnabarMode) RefreshCinnabarButton();
        else RefreshMinecraftButton(launch);
        refreshCloseActions();
        shelf.Start();
        if (cinnabarMode) _ = CheckCinnabarUpdateAsync(interactive: false);
        _ = RefreshWhenArtIsReady();

        async Task RefreshWhenArtIsReady()
        {
            await Task.WhenAll(LauncherArt.LoadAsync(settings.ContentPath), cinnabarMode ? CinnabarArt.LoadAsync(AnyCinnabar) : Task.CompletedTask);
            if (home.IsDisposed) return;
            RefreshHomeVersion(version);
            hero.Invalidate(true);
        }
    }

    DockButton BuildVersionDock()
    {
        // Minecraft has one version to show, so its box is only a label. Cinnabar still lets you choose a channel.
        var button = new DockButton { Name = "version", Chevron = cinnabarMode, IsLabel = !cinnabarMode, TabStop = cinnabarMode, AccessibleName = cinnabarMode ? T("Version menu", "Sürüm menüsü") : T("Version", "Sürüm") };
        RefreshHomeVersion(button);
        if (!cinnabarMode) return button;
        var menu = new SelectorMenu();
        button.Disposed += (_, _) => menu.Dispose();
        AttachMenu(button, menu, DockButton.Face, CinnabarEntries);
        return button;

        IEnumerable<MenuEntry> CinnabarEntries()
        {
            yield return new(T("Stable", "Kararlı"), null, () => SelectCinnabarChannel(false), !settings.CinnabarNightly, T("Tested release", "Denenmiş sürüm"), DrawCinnabar);
            yield return new(T("Nightly", "Gecelik"), null, () => SelectCinnabarChannel(true), settings.CinnabarNightly, T("Newest build", "En yeni derleme"), DrawCinnabar);
        }
    }

    static void DrawCinnabar(Graphics g, Rectangle area) =>
        LauncherArt.DrawBlock(g, area, Color.FromArgb(226, 92, 70), Color.FromArgb(164, 48, 38), Color.FromArgb(124, 34, 28));

    static void DrawPreview(Graphics g, Rectangle area) =>
        LauncherArt.DrawBlock(g, area, Color.FromArgb(238, 190, 78), Color.FromArgb(150, 108, 44), Color.FromArgb(118, 82, 34));

    void OpenSelectedFolder() => OpenDataFolder(MainGameData.LiveFolder + (CurrentEdition == "Preview" ? " Preview" : ""));

    void RefreshHomeVersion(DockButton button)
    {
        if (cinnabarMode)
        {
            button.Stripe = Color.FromArgb(214, 78, 58);
            button.DrawIcon = DrawCinnabar;
            button.Text = settings.CinnabarNightly ? T("Nightly", "Gecelik") : T("Stable", "Kararlı");
            button.Caption = CinnabarChannelDescription();
        }
        else
        {
            bool preview = CurrentEdition == "Preview";
            bool installed = preview ? MinecraftInstallation.HasPreview() : MinecraftInstallation.IsInstalled(settings.ContentPath);
            button.Stripe = preview ? Color.FromArgb(227, 168, 50) : PlayGreen;
            button.DrawIcon = preview ? DrawPreview : LauncherArt.DrawGrass;
            button.Text = preview ? T("Latest preview", "Son önizleme") : (MinecraftInstallation.InstalledVersion() is { } version ? LauncherArt.DisplayVersion(version) : LauncherArt.GameVersion) ?? T("Latest release", "Son sürüm");
            button.Caption = installed ? preview ? "Bedrock Preview" : T("Bedrock release", "Bedrock sürümü") : T("Not installed", "Kurulu değil");
        }
        button.Invalidate();
    }

    DockButton BuildSideDock()
    {
        DockButton button;
        if (cinnabarMode)
        {
            button = new DockButton { Text = T("Updates", "Güncelleme"), Caption = T("Check now", "Şimdi denetle"),
                DrawIcon = (g, area) => SoftIcons.Draw(g, "update", Rectangle.Inflate(area, -2, -2), TextColor, true) };
            button.Click += (_, _) => _ = CheckCinnabarUpdateAsync();
        }
        else
        {
            button = new DockButton { Text = "Modloader", Caption = T("Install", "Kur"), Enabled = !installingModloader,
                DrawIcon = (g, area) => SoftIcons.Draw(g, "Mods", Rectangle.Inflate(area, -2, -2), TextColor, true) };
            button.Click += (_, _) => InstallModloader();
            installModloaderButton = button;
        }
        button.AccessibleName = $"{button.Text}: {button.Caption}";
        return button;
    }

    TableLayoutPanel BuildLibraryCounts()
    {
        var counts = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Tag = "page", Margin = Padding.Empty };
        counts.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        void Counter(int value, string title, string symbol, Action? activate)
        {
            int column = counts.Controls.Count;
            counts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            counts.Controls.Add(new HomeCounterButton(this, value, title, symbol, activate)
            {
                Dock = DockStyle.Fill, Margin = new Padding(column == 0 ? 0 : S(5), 0, column == 2 ? 0 : S(5), 0)
            }, column, 0);
        }
        // A new window size does not change what is on the disk.
        string root = CinnabarDataRoot(), packs = Path.Combine(root, "resource-packs/global");
        if (!rescaling || libraryCounts is not { } known || known.Cinnabar != cinnabarMode)
            libraryCounts = known = cinnabarMode
                ? (true, ListCinnabarMods(Path.Combine(root, "mods")).Count(), CountCinnabarResourcePacks(packs), ListCinnabarShaders(Path.Combine(root, "shaderpacks")).Count())
                : (false, Directory.Exists(modsFolder) ? Directory.EnumerateFiles(modsFolder, "*.dll", SearchOption.AllDirectories).Count() : 0,
                    CountFolders(Path.Combine(comMojangRoot, "resource_packs")), CountFolders(Path.Combine(comMojangRoot, "behavior_packs")));
        if (!cinnabarMode)
        {
            Counter(known.Mods, T("Mods", "Modlar"), "Mods", () => ShowPage("Mods"));
            Counter(known.Packs, T("Resource packs", "Kaynak paketleri"), "Addons", () => ShowPage("Addons"));
            Counter(known.Extra, T("Behavior packs", "Davranış paketleri"), "behavior", () => ShowPage("Addons"));
            return counts;
        }
        Counter(known.Mods, T("Mods", "Modlar"), "Mods", () => ShowPage("CinnabarMods"));
        Counter(known.Packs, T("Resource packs", "Kaynak paketleri"), "Addons", Directory.Exists(packs) ? () => OpenPath(packs) : null);
        Counter(known.Extra, T("Shaders", "Shaderlar"), "sun", () => ShowPage("Mods"));
        return counts;
    }

    [System.ComponentModel.DesignerCategory("")]
    sealed class HeroPanel : Panel
    {
        readonly MainForm owner;
        string greeting;
        int greetingHour = DateTime.Now.Hour;
        readonly System.Windows.Forms.Timer splashMotion = new() { Interval = 30 };
        Bitmap? splash;
        (bool Font, float Pixel) splashKey;
        PointF splashCentre;
        Rectangle splashArea;
        internal int ArtHeight = S(260);
        internal bool HideStatus;

        public HeroPanel(MainForm owner, string greeting)
        {
            this.owner = owner; this.greeting = greeting;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            owner.status.TextChanged += StatusChanged;
            splashMotion.Tick += (_, _) =>
            {
                // A window left open says good evening when the evening comes.
                if (Visible && DateTime.Now.Hour != greetingHour)
                {
                    greetingHour = DateTime.Now.Hour;
                    this.greeting = owner.HomeGreeting(DateTime.Now);
                    splash?.Dispose(); splash = null;
                    Invalidate();
                }
                if (Visible && !ReducedMotion && !splashArea.IsEmpty && owner.WindowState != FormWindowState.Minimized) Invalidate(splashArea);
            };
            splashMotion.Start();
        }
        static bool ReducedMotion => AnimatedRoundButton.ReducedMotion;

        void StatusChanged(object? sender, EventArgs e) => Invalidate(new Rectangle(0, ArtHeight, Width, DockHeight));

        internal void PaintBehind(Graphics graphics, Rectangle child)
        {
            var state = graphics.Save();
            graphics.TranslateTransform(-child.X, -child.Y);
            PaintScene(graphics);
            graphics.Restore(state);
        }

        void PaintScene(Graphics g)
        {
            g.Clear(Color.FromArgb(24, 24, 24));
            if (Width < S(10) || ArtHeight < S(10)) return;
            bool cinnabar = owner.cinnabarMode && CinnabarArt.Hero != null;
            g.DrawImageUnscaled(LauncherArt.Scene(cinnabar ? CinnabarArt.Hero : LauncherArt.Hero, Width, ArtHeight, cinnabar ? .7f : .92f), 0, 0);
            using var line = new Pen(Color.FromArgb(9, 9, 9));
            g.DrawLine(line, 0, ArtHeight, Width, ArtHeight);
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            PaintScene(g);
            PaintLogo(g);
            int left = (Width - S(236)) / 2, below = ArtHeight + S(30);
            if (owner.cinnabarMode && owner.cinnabarPercent >= 0)
            {
                using var track = new SolidBrush(Color.FromArgb(10, 10, 10));
                using var fill = new SolidBrush(LightGreen);
                g.FillRectangle(track, left, below + S(4), S(236), S(6));
                g.FillRectangle(fill, left + 1, below + S(5), S(234) * Math.Clamp(owner.cinnabarPercent, 0, 100) / 100, S(4));
            }
            if (!HideStatus)
                TextRenderer.DrawText(g, owner.status.Text, owner.status.Font, new Rectangle(left - S(20), below + S(14), S(276), S(32)), owner.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void PaintLogo(Graphics g)
        {
            var logo = owner.CurrentEdition switch { "Release" => LauncherArt.Logo, "Preview" => LauncherArt.PreviewLogo ?? LauncherArt.Logo, _ => CinnabarArt.Logo };
            float width = Math.Clamp(Math.Min(Width * .40f, ArtHeight * .95f), 230 * Ui.Scale, 520 * Ui.Scale), height = logo == null ? width * .17f : width * logo.Height / logo.Width;
            var area = new RectangleF((Width - width) / 2, Math.Max(S(18), (ArtHeight - S(28) - height) * .12f), width, height);
            if (logo != null)
            {
                var state = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(logo, area);
                g.Restore(state);
            }
            else
            {
                using var title = LauncherArt.PixelFont(height * .72f);
                DrawPixelText(g, owner.cinnabarMode ? "CINNABAR" : "MINECRAFT", title, area, Color.White, 5);
            }
            PaintSplash(g, area);
        }

        // Tilted over the end of the logo and swinging towards the player and back twice a second, like on the game's title screen.
        void PaintSplash(Graphics g, RectangleF logo)
        {
            float pixel = Math.Clamp(logo.Width / 205, 1.6f * Ui.Scale, 2.6f * Ui.Scale) * Math.Clamp(30f / (greeting.Length + 8), .7f, 1.5f);
            var key = (LauncherArt.Text != null, pixel);
            if (splash == null || splashKey != key) { splash?.Dispose(); splash = LauncherArt.DrawSplash(greeting, pixel); splashKey = key; }
            const double tilt = 20 * Math.PI / 180;
            int across = (int)(splash.Width * Math.Cos(tilt) + splash.Height * Math.Sin(tilt)) + S(8), up = (int)(splash.Width * Math.Sin(tilt) + splash.Height * Math.Cos(tilt)) + S(8);
            splashCentre = new PointF(Math.Min(logo.Right - logo.Width * .04f, Width - S(8) - across / 2f), Math.Max(up / 2f + 2, logo.Bottom + S(2)));
            splashArea = new Rectangle((int)splashCentre.X - across / 2, (int)splashCentre.Y - up / 2, across, up);
            double seconds = Environment.TickCount64 % 1000 / 1000d;
            float scale = ReducedMotion ? 1 : (float)(1 - .075 * Math.Abs(Math.Sin(seconds * Math.PI * 2)));
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TranslateTransform(splashCentre.X, splashCentre.Y);
            g.RotateTransform(-20);
            g.ScaleTransform(scale, scale);
            g.DrawImage(splash, -splash.Width / 2f, -splash.Height / 2f, splash.Width, splash.Height);
            g.Restore(state);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { owner.status.TextChanged -= StatusChanged; splashMotion.Dispose(); splash?.Dispose(); }
            base.Dispose(disposing);
        }
    }

    sealed class PopularShelf : Panel
    {
        readonly MainForm owner;
        readonly CancellationTokenSource lifetime;
        readonly Label title, message;
        readonly ShelfButton all;
        readonly List<ShelfButton> chips = [];
        readonly List<PackCard> cards = [];
        readonly AnimatedRoundButton connect;
        int request;
        bool offerConnect;
        internal Action? LayoutChanged;

        public PopularShelf(MainForm owner)
        {
            this.owner = owner;
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(owner.updatesLifetime.Token);
            title = owner.WrappedText(owner.T("Popular packs", "Popüler paketler"), 12, true);
            message = owner.WrappedText("", 10);
            title.Dock = message.Dock = DockStyle.None;
            all = new ShelfButton { Text = owner.T("See all", "Tümünü gör") + "  →", Plain = true };
            all.Click += (_, _) => OpenAll();
            connect = owner.MakeButton(owner.T("Add API key", "API anahtarı ekle"), () => { if (owner.ConfigureCurseKey()) _ = LoadAsync(); }, 160);
            connect.Visible = false;
            foreach (var (kind, text) in owner.cinnabarMode
                ? new[] { ("shaders", owner.T("Shaders", "Shaderlar")) }
                : [("addons", owner.T("Add-ons", "Eklentiler")), ("maps", owner.T("Maps", "Haritalar")), ("textures", owner.T("Texture packs", "Doku paketleri"))])
            {
                var chip = new ShelfButton { Text = text, Tag = kind };
                chip.Click += (_, _) => { if (Kind == kind) return; owner.popularKind = kind; _ = LoadAsync(); };
                chips.Add(chip);
            }
            Controls.AddRange([title, message, all, connect, .. chips]);
        }

        string Kind => owner.cinnabarMode ? "shaders" : owner.popularKind;
        int Columns(int width) => width >= S(660) ? 3 : 2;

        internal void Start() => _ = LoadAsync();

        internal int MeasureHeight(int width)
        {
            if (cards.Count == 0) return S(82) + (offerConnect ? S(46) : 0);
            int columns = Columns(width);
            return S(44) + (cards.Count + columns - 1) / columns * (CardHeight(width) + S(12)) - S(12);
        }

        int CardHeight(int width) => (width - (Columns(width) - 1) * S(12)) / Columns(width) / 2 + S(60);

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (chips != null) Arrange(); }

        void Arrange()
        {
            if (all == null || cards == null) return;
            int width = ClientSize.Width;
            title.SetBounds(0, 2, Math.Min(TextRenderer.MeasureText(title.Text, title.Font).Width + S(4), width), S(28));
            all.SetBounds(width - all.IdealWidth, 0, all.IdealWidth, S(30));
            int left = Math.Max(TextRenderer.MeasureText(title.Text, title.Font).Width + S(14), 0);
            foreach (var chip in chips)
            {
                chip.SetBounds(left, 0, chip.IdealWidth, S(30));
                left += chip.Width + S(6);
            }
            all.Visible = left <= all.Left;
            message.SetBounds(0, S(44), width, S(36));
            connect.Location = new Point(0, S(84));
            if (cards.Count == 0) return;
            int columns = Columns(width), cardWidth = (width - (columns - 1) * S(12)) / columns, cardHeight = CardHeight(width);
            for (int i = 0; i < cards.Count; i++)
                cards[i].SetBounds(i % columns * (cardWidth + S(12)), S(44) + i / columns * (cardHeight + S(12)), cardWidth, cardHeight);
        }

        void OpenAll()
        {
            if (Kind == "addons") owner.curseStartCategory = CurseForgeApi.Behaviors;
            owner.ShowPage(Kind switch { "maps" => "CurseWorlds", "shaders" => "CurseShaders", _ => "CurseForge" });
        }

        void ShowMessage(string text, bool offerKey = false)
        {
            foreach (var card in cards) card.Dispose();
            cards.Clear();
            message.Text = text;
            message.Visible = true;
            connect.Visible = offerConnect = offerKey;
            LayoutChanged?.Invoke();
            Arrange();
        }

        async Task LoadAsync()
        {
            int current = ++request;
            string kind = Kind;
            foreach (var chip in chips) chip.IsActive = Equals(chip.Tag, kind);
            bool Stale() => IsDisposed || current != request;
            try
            {
                if (!owner.popularPacks.TryGetValue(kind, out var cached) || DateTime.UtcNow - cached.Read > TimeSpan.FromMinutes(30))
                {
                    string key = owner.ReadCurseKey();
                    if (key.Length == 0)
                    {
                        ShowMessage(owner.T("Add your CurseForge API key to see popular packs here.", "Popüler paketleri burada görmek için CurseForge API anahtarını ekle."), offerKey: true);
                        return;
                    }
                    ShowMessage(owner.T("Loading popular packs…", "Popüler paketler yükleniyor…"));
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(30));
                    int category = kind switch
                    {
                        "addons" => CurseForgeApi.Behaviors,
                        "textures" => CurseForgeApi.Resources,
                        "shaders" => CurseForgeApi.Shaders,
                        _ => (await CurseForgeApi.WorldCategoriesAsync(CurseHttp, key, timeout.Token)).ClassId
                    };
                    var page = await CurseForgeApi.SearchAsync(CurseHttp, key, category, "", 0, timeout.Token, shaders: kind == "shaders", pageSize: 6);
                    cached = (DateTime.UtcNow, page.Packs);
                    if (page.Packs.Count > 0) owner.popularPacks[kind] = cached;
                }
                if (Stale()) return;
                if (cached.Packs.Count == 0) { ShowMessage(owner.T("No packs to show right now.", "Şu an gösterilecek paket yok.")); return; }
                ShowPacks(kind, cached.Packs);
            }
            catch (OperationCanceledException) { if (!Stale()) ShowMessage(Unreachable()); }
            catch (HttpRequestException ex)
            {
                if (Stale()) return;
                bool denied = ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
                ShowMessage(denied ? owner.T("CurseForge did not accept the API key.", "CurseForge API anahtarını kabul etmedi.") : Unreachable(), offerKey: denied);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
            { if (!Stale()) ShowMessage(Unreachable()); }
        }

        string Unreachable() => owner.T("CurseForge could not be reached. Popular packs will appear here when you are online.",
            "CurseForge’a ulaşılamadı. İnternet bağlantısı gelince popüler paketler burada görünür.");

        void ShowPacks(string kind, IReadOnlyList<CursePack> packs)
        {
            SuspendLayout();
            foreach (var card in cards) card.Dispose();
            cards.Clear();
            message.Visible = connect.Visible = offerConnect = false;
            bool world = kind == "maps", shaders = kind == "shaders";
            foreach (var pack in packs)
            {
                var card = owner.MakePackCard(pack);
                card.Click += (_, _) => owner.ShowCurseDetail(pack, () => owner.InstallCursePack(pack, lifetime.Token, world, shaders), lifetime.Token);
                cards.Add(card);
                Controls.Add(card);
                _ = LoadCoverAsync(card, pack);
            }
            ResumeLayout(false);
            LayoutChanged?.Invoke();
            Arrange();
        }

        async Task LoadCoverAsync(PackCard card, CursePack pack)
        {
            if (!owner.popularCovers.TryGetValue(pack.Id, out var cover))
            {
                cover = await DownloadCoverAsync(pack, lifetime.Token);
                if (cover == null) return;
                if (owner.IsDisposed || !owner.popularCovers.TryAdd(pack.Id, cover)) { cover.Dispose(); return; }
            }
            if (!card.IsDisposed) { card.Cover = cover; card.Invalidate(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !lifetime.IsCancellationRequested) lifetime.Cancel();
            base.Dispose(disposing);
        }
    }

    PackCard MakePackCard(CursePack pack)
    {
        string downloads = pack.Downloads.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo(english ? "en-US" : "tr-TR"));
        return new PackCard { Text = pack.Name, Detail = $"{downloads} {T("downloads", "indirme")}  •  {pack.Authors}", AccessibleName = pack.Name };
    }

    // The first photo of the project, or its logo when it has no photos.
    static async Task<Bitmap?> DownloadCoverAsync(CursePack pack, CancellationToken cancel)
    {
        foreach (var address in new[] { pack.Cover, pack.Logo })
        {
            if (address == null) continue;
            try
            {
                var bytes = await CurseForgeApi.LogoAsync(CurseHttp, address, cancel);
                var cover = await Task.Run(() =>
                {
                    using var stream = new MemoryStream(bytes);
                    using var source = Image.FromStream(stream);
                    if (source.Width is 0 or > 4096 || source.Height is 0 or > 4096) return null;
                    float scale = Math.Min(1, 480f / source.Width);
                    return LauncherArt.Resize(source, Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
                });
                if (cover != null) return cover;
            }
            catch { /* Missing artwork never blocks the pack list. */ }
        }
        return null;
    }

    sealed class ShelfButton : ShellButton
    {
        internal bool Plain;
        bool isActive;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool IsActive { get => isActive; set { isActive = value; Invalidate(); } }
        public ShelfButton() => Font = LauncherFont.Create(9);
        protected override ClickSound Sound => ClickSound.Tab;
        internal int IdealWidth => TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + (Plain ? S(12) : S(26));
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? FrameColor);
            int sink = 0;
            var ink = Blend(Color.FromArgb(200, 198, 194), Color.White, IsActive ? 1 : HoverAmount);
            if (!Plain)
            {
                sink = PressDepth;
                var face = IsActive ? PlayGreen : Color.FromArgb(51, 48, 47);
                PaintBevel(g, new Rectangle(0, sink, Width, Height - sink), Pressed(Blend(face, Color.White, HoverAmount * .08)), S(3) - sink);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, sink, Width, Height - (Plain ? 0 : S(4))), ink, Line | TextFormatFlags.HorizontalCenter);
            PaintFocus(g);
        }
    }

    sealed class PackCard : ShellButton
    {
        static Font NameFont => LauncherFont.Shared(10, FontStyle.Bold);
        static Font DetailFont => LauncherFont.Shared(8.5f);
        internal string Detail = "";
        internal Bitmap? Cover;
        internal bool OwnsCover;
        Bitmap? fitted;
        Bitmap? fittedFrom;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var face = Pressed(Blend(Color.FromArgb(43, 42, 41), Color.FromArgb(58, 56, 54), HoverAmount));
            g.Clear(face);
            // The content moves down with the press while the frame stays in place.
            int sink = (int)Math.Round(3 * PressAmount);
            var image = new Rectangle(1, 1, Width - 2, Height - S(60));
            if (Cover is { } cover && image is { Width: > 4, Height: > 4 })
            {
                if (fitted == null || fittedFrom != cover || fitted.Size != image.Size)
                {
                    fitted?.Dispose();
                    fitted = LauncherArt.Cover(cover, image.Width, image.Height);
                    fittedFrom = cover;
                }
                g.DrawImageUnscaled(fitted, image.X, image.Y + sink);
            }
            else
            {
                using var empty = new SolidBrush(Color.FromArgb(34, 33, 32));
                g.FillRectangle(empty, image);
                SoftIcons.Draw(g, "Addons", new RectangleF((Width - S(36)) / 2f, image.Y + (image.Height - S(36)) / 2f, S(36), S(36)), Color.FromArgb(96, 94, 92));
            }
            if (PressAmount > 0)
            {
                using var shade = new SolidBrush(Color.FromArgb((int)(80 * PressAmount), Color.Black));
                g.FillRectangle(shade, 0, 0, Width, image.Bottom + sink);
            }
            TextRenderer.DrawText(g, Text, NameFont, new Rectangle(S(12), Height - S(52) + sink, Width - S(24), S(22)), ForeColor, Line);
            TextRenderer.DrawText(g, Detail, DetailFont, new Rectangle(S(12), Height - S(30) + sink, Width - S(24), S(18)), Color.FromArgb(176, 174, 171), Line);
            PaintCardEdge(g, ClientRectangle, face);
            if (HoverAmount > 0)
            {
                using var outline = new Pen(Color.FromArgb((int)(200 * HoverAmount), Color.White));
                g.DrawRectangle(outline, 0, 0, Width - 1, Height - 1);
            }
            PaintFocus(g);
        }
        protected override void Dispose(bool disposing) { if (disposing) { fitted?.Dispose(); if (OwnsCover) Cover?.Dispose(); } base.Dispose(disposing); }
    }
}
