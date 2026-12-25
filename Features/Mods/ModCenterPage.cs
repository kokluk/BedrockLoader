using System.Globalization;
using System.Net.Http;

namespace KoklukBedrockModloader;

// The Mod Center: every mod of the repository in a grid. Several can be ticked and up to four are downloaded at once.
public sealed partial class MainForm
{
    enum CatalogState { Waiting, Downloading, Done, Failed }
    sealed class CatalogJob { internal CatalogState State; internal int Percent; internal string Message = ""; internal bool Busy => State is CatalogState.Waiting or CatalogState.Downloading; }

    internal const int ParallelModDownloads = 4;
    readonly SemaphoreSlim catalogSlots = new(ParallelModDownloads);
    readonly Dictionary<string, CatalogJob> catalogJobs = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<CatalogMod> catalogMods = [];
    DateTime catalogReadAt;
    Action? catalogChanged;
    bool installingCatalogMod => catalogJobs.Values.Any(job => job.Busy);

    void BuildModCatalogPage()
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool fetching = false;
        string problem = "";
        var root = new Panel { Dock = DockStyle.Fill, Tag = "page", Margin = Padding.Empty };
        var grid = new Panel { Tag = "page", Margin = Padding.Empty };
        var scroller = new ThemedScrollPanel(this, grid) { Tag = "page", Margin = Padding.Empty };
        var search = MakeTextBox();
        search.PlaceholderText = search.AccessibleName = T("Search mods", "Mod ara");
        var field = WrapPopupInput(search);
        var message = WrappedText("", 10);
        message.Dock = DockStyle.None; message.AutoEllipsis = true;
        CatalogCard[] cards = [];
        AnimatedRoundButton refresh = null!, install = null!;
        refresh = MakeButton(T("Refresh", "Yenile"), () => _ = LoadAsync(), 100);
        install = MakeButton("", () => _ = InstallSelectedAsync(), 190, "download");
        install.Tag = "primary";
        root.Controls.AddRange([field, refresh, install, message, scroller]);
        bool Current() => !IsDisposed && !root.IsDisposed && currentPage == "Catalog";

        void ArrangeRoot()
        {
            int width = root.ClientSize.Width;
            install.SetBounds(width - S(190), 0, S(190), S(36));
            refresh.SetBounds(install.Left - S(8) - S(100), 0, S(100), S(36));
            field.SetBounds(0, 0, Math.Max(S(80), Math.Min(S(360), refresh.Left - S(8))), S(36));
            message.SetBounds(0, S(44), width, S(22));
            scroller.SetBounds(0, S(72), width, Math.Max(0, root.ClientSize.Height - S(72)));
        }
        void ArrangeGrid()
        {
            int width = grid.ClientSize.Width, gap = S(12), columns = Math.Clamp((width + gap) / S(262), 1, 4);
            if (width < S(120)) return;
            int size = (width - (columns - 1) * gap) / columns, shown = 0;
            foreach (var card in cards.Where(card => card.Matches))
            {
                card.SetBounds(shown % columns * (size + gap), shown / columns * (S(222) + gap), size, S(222));
                shown++;
            }
            int height = Math.Max(1, (shown + columns - 1) / columns * (S(222) + gap));
            if (grid.Height != height) grid.Height = height;
        }
        void ShowState()
        {
            if (!Current()) return;
            foreach (var card in cards) card.ShowState();
            int running = catalogJobs.Values.Count(job => job.Busy), ready = cards.Count(card => selected.Contains(card.Mod.FileName) && !card.Busy);
            install.Enabled = ready > 0;
            install.Text = ready > 0 ? T($"Install selected ({ready})", $"Seçilenleri kur ({ready})") : T("Install selected", "Seçilenleri kur");
            refresh.Enabled = !fetching && running == 0;
            message.Text = fetching && cards.Length == 0 ? T("Loading mods from GitHub…", "Modlar GitHub’dan yükleniyor…")
                : running > 0 ? T($"{running} mods are being installed.", $"{running} mod kuruluyor.")
                : problem.Length > 0 ? problem
                : cards.Length == 0 ? T("No mods have been published yet.", "Henüz mod yayımlanmamış.")
                : cards.All(card => !card.Matches) ? T("No mod matches the search.", "Aramayla eşleşen mod yok.")
                : T($"{cards.Length} mods. Tick the ones you want; up to {ParallelModDownloads} are downloaded at once.",
                    $"{cards.Length} mod var. İstediklerini işaretle, aynı anda en fazla {ParallelModDownloads} mod indirilir.");
        }
        void Filter()
        {
            string words = search.Text.Trim();
            var compare = CultureInfo.GetCultureInfo(english ? "en-US" : "tr-TR").CompareInfo;
            foreach (var card in cards)
            {
                card.Matches = words.Length == 0 || new[] { card.Mod.Name, card.Mod.Developer, card.Mod.Description }.Any(text => compare.IndexOf(text, words, CompareOptions.IgnoreCase) >= 0);
                card.Visible = card.Matches;
            }
            ArrangeGrid();
            ShowState();
        }
        void Render()
        {
            grid.SuspendLayout();
            foreach (var card in cards) card.Dispose();
            cards = catalogMods.Select(mod => new CatalogCard(this, mod, selected, () => ShowState())).ToArray();
            grid.Controls.AddRange(cards);
            RecolorTree(grid);
            grid.ResumeLayout(false);
            Filter();
        }
        async Task LoadAsync()
        {
            if (fetching) return;
            fetching = true; problem = "";
            ShowState();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(updatesLifetime.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                var loaded = await ModCatalog.FetchAsync(Http, timeout.Token);
                catalogMods = loaded; catalogReadAt = DateTime.UtcNow;
                if (Current()) Render();
            }
            catch (OperationCanceledException) { problem = T("Loading took too long. Try Refresh.", "Yükleme çok uzun sürdü. Yenile ile tekrar dene."); }
            catch (Exception ex)
            {
                problem = T("The mod repository could not be read. Try Refresh.", "Mod deposu okunamadı. Yenile ile tekrar dene.");
                if (!IsDisposed) LogAction($"Mod catalog loading failed: {ex.Message}", $"Mod kataloğu yüklenemedi: {ex.Message}");
            }
            finally { fetching = false; ShowState(); }
        }
        async Task InstallSelectedAsync()
        {
            var chosen = cards.Where(card => selected.Contains(card.Mod.FileName) && !card.Busy).Select(card => card.Chosen).ToArray();
            await InstallCatalogModsAsync(chosen);
            foreach (var mod in chosen) if (catalogJobs.GetValueOrDefault(mod.FileName)?.State == CatalogState.Done) selected.Remove(mod.FileName);
            ShowState();
        }

        root.Resize += (_, _) => ArrangeRoot();
        grid.Resize += (_, _) => ArrangeGrid();
        search.TextChanged += (_, _) => { Filter(); scroller.ScrollToTop(); };
        catalogChanged = ShowState;
        root.Disposed += (_, _) => { if (catalogChanged == ShowState) catalogChanged = null; };
        foreach (string finished in catalogJobs.Where(item => item.Value.State == CatalogState.Done).Select(item => item.Key).ToArray()) catalogJobs.Remove(finished);
        contentHost.Controls.Add(root);
        AddPageHeading(T("Mod Center", "Mod Merkezi"), T("Mods from the BedrockLoader repository on GitHub.", "GitHub’daki BedrockLoader deposundan modlar."));
        var back = MakeButton(T("Installed mods", "Kurulu modlar"), () => ShowPage("Mods"), 126);
        var repository = MakeButton(T("Repository", "Depo"), () => OpenUrl(ModCatalog.Repository), 110, "github");
        var heading = pageHeadingPanel!;
        foreach (var button in new[] { back, repository }) { button.Height = S(32); button.Font = LauncherFont.Create(9); heading.Controls.Add(button); }
        void PlaceButtons()
        {
            back.Location = new Point(Math.Max(0, heading.ClientSize.Width - back.Width), S(3));
            repository.Location = new Point(Math.Max(0, back.Left - S(6) - repository.Width), S(3));
        }
        heading.Resize += (_, _) => PlaceButtons();
        PlaceButtons();
        AddFolderHeadingButton(OpenMods);
        ArrangeRoot();
        Render();
        // Start after ShowPage has completed layout and applied the theme.
        if (catalogMods.Count == 0 || DateTime.UtcNow - catalogReadAt > TimeSpan.FromMinutes(10))
            BeginInvoke(() => { if (Current()) _ = LoadAsync(); });
    }

    async Task InstallCatalogModsAsync(IReadOnlyList<CatalogMod> chosen)
    {
        chosen = chosen.Where(mod => catalogJobs.GetValueOrDefault(mod.FileName) is not { Busy: true }).ToArray();
        if (chosen.Count == 0) return;
        // A file that did not come from the repository may be the player's own build, so it is only replaced after asking.
        var foreign = chosen.Where(mod => File.Exists(Path.Combine(modsFolder, mod.FileName)) && ModCatalog.Identify(mod, Path.Combine(modsFolder, mod.FileName)) == null).Select(mod => mod.FileName).ToArray();
        if (foreign.Length > 0 && ShowThemedPopup(T("Replace existing files?", "Var olan dosyalar değiştirilsin mi?"),
            T("These files in your mods folder differ from the ones in the repository and will be replaced:", "Mod klasöründeki bu dosyalar depodakilerden farklı ve yenisiyle değiştirilecek:") + "\n\n" + string.Join("\n", foreign),
            true, T("Replace", "Değiştir")) != DialogResult.Yes) return;
        await Task.WhenAll(chosen.Select(InstallCatalogModAsync));
        if (IsDisposed) return;
        if (currentPage == "Mods") RefreshMods();
        int done = chosen.Count(mod => catalogJobs.GetValueOrDefault(mod.FileName)?.State == CatalogState.Done);
        UpdateStatus(done == chosen.Count ? T($"{done} mods installed.", $"{done} mod kuruldu.") : T($"{done} of {chosen.Count} mods installed.", $"{chosen.Count} moddan {done} tanesi kuruldu."));
    }

    async Task InstallCatalogModAsync(CatalogMod mod)
    {
        var job = catalogJobs[mod.FileName] = new CatalogJob();
        catalogChanged?.Invoke();
        string? staged = null;
        bool entered = false;
        try
        {
            var closing = updatesLifetime.Token;
            await catalogSlots.WaitAsync(closing);
            entered = true;
            job.State = CatalogState.Downloading;
            catalogChanged?.Invoke();
            string cache = Path.Combine(appDataRoot, "ModDownloads");
            Directory.CreateDirectory(cache);
            staged = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".download");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(closing);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            await ModCatalog.DownloadAsync(Http, mod, staged, timeout.Token, bytes =>
            {
                int percent = (int)(bytes * 100 / mod.Size);
                if (percent < job.Percent + 3 && percent < 100) return;
                job.Percent = percent;
                catalogChanged?.Invoke();
            });
            Directory.CreateDirectory(modsFolder);
            File.Move(staged, Path.Combine(modsFolder, mod.FileName), overwrite: true);
            staged = null;
            job.State = CatalogState.Done;
            LogAction($"Mod installed: {mod.Name} {mod.MinimumVersion}".TrimEnd(), $"Mod kuruldu: {mod.Name} {mod.MinimumVersion}".TrimEnd());
        }
        catch (Exception ex)
        {
            job.State = CatalogState.Failed;
            if (IsDisposed) return;
            job.Message = ex switch
            {
                OperationCanceledException => T("The download took too long.", "İndirme çok uzun sürdü."),
                HttpRequestException => T("The download failed. Check your connection.", "İndirilemedi. Bağlantını kontrol et."),
                IOException or UnauthorizedAccessException => T("The file is in use. Close Minecraft and try again.", "Dosya kullanımda. Minecraft’ı kapatıp tekrar dene."),
                _ => T("The file did not pass verification.", "Dosya doğrulanamadı.")
            };
            LogAction($"Mod installation failed: {mod.Name}: {ex.Message}", $"Mod kurulamadı: {mod.Name}: {ex.Message}");
        }
        finally
        {
            if (staged != null) try { File.Delete(staged); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (entered) catalogSlots.Release();
            if (!IsDisposed) catalogChanged?.Invoke();
        }
    }

    sealed class TickBox : ShellButton
    {
        bool ticked;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Ticked { get => ticked; set { if (ticked == value) return; ticked = value; AccessibleDescription = value ? "✓" : null; Invalidate(); } }
        public TickBox() { AccessibleRole = AccessibleRole.CheckButton; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? FrameColor);
            var face = Ticked ? PlayGreen : Color.FromArgb(30, 29, 28);
            PaintBevel(g, new Rectangle(0, 0, Width, Height), Pressed(Blend(face, Color.White, (Enabled ? HoverAmount : 0) * .12)), 0);
            if (Ticked) SoftIcons.Draw(g, "check-mark", new RectangleF(S(2), S(2), Width - S(4), Height - S(4)), Color.White);
            PaintFocus(g);
        }
    }

    [System.ComponentModel.DesignerCategory("")]
    sealed class CatalogCard : Panel
    {
        const TextFormatFlags Line = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        static Font NameFont => LauncherFont.Shared(11.5f, FontStyle.Bold);
        static Font TextFont => LauncherFont.Shared(9);
        readonly MainForm owner;
        readonly HashSet<string> selected;
        readonly TickBox tick = new();
        readonly SoftSelector? versions;
        readonly AnimatedRoundButton install;
        readonly List<Control> links = [];
        readonly ToolTip tips = new();
        internal readonly CatalogMod Mod;
        internal bool Matches = true;
        bool present;
        string? installed;
        string status = "";
        Color statusColor;
        CatalogState? shownState;
        int percent = -1;

        CatalogJob? Job => owner.catalogJobs.GetValueOrDefault(Mod.FileName);
        internal bool Busy => Job is { Busy: true };
        internal CatalogMod Chosen => versions == null ? Mod : ModCatalog.SelectVariant(Mod, Mod.Variants[versions.SelectedIndex].Version);

        public CatalogCard(MainForm owner, CatalogMod mod, HashSet<string> selected, Action selectionChanged)
        {
            this.owner = owner; Mod = mod; this.selected = selected;
            Tag = "card"; Margin = Padding.Empty; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleName = mod.Name; AccessibleDescription = mod.Description;
            tick.AccessibleName = owner.T($"Select {mod.Name}", $"{mod.Name} modunu seç");
            tick.Ticked = selected.Contains(mod.FileName);
            void Toggle()
            {
                if (Busy) return;
                if (!selected.Remove(mod.FileName)) selected.Add(mod.FileName);
                selectionChanged();
            }
            tick.Click += (_, _) => Toggle();
            Click += (_, _) => Toggle();
            if (mod.Variants.Count > 1)
            {
                versions = new SoftSelector(owner) { Font = LauncherFont.Create(9), CornerRadius = S(10), Tag = "card-button", AccessibleName = owner.T("Minecraft version", "Minecraft sürümü") };
                foreach (var variant in mod.Variants) versions.Items.Add(variant.Version);
                versions.SelectedIndex = Math.Max(0, mod.Variants.ToList().FindIndex(variant => variant.Version == mod.DefaultVariant));
                versions.SelectedIndexChanged += (_, _) => ShowState();
                Controls.Add(versions);
            }
            install = owner.MakeButton("", () => _ = owner.InstallCatalogModsAsync([Chosen]), 120);
            install.Font = LauncherFont.Create(9);
            install.Tag = "primary";
            void Link(Uri? address, string symbol, string name)
            {
                if (address == null) return;
                var button = new SymbolButton { Symbol = symbol, Size = new Size(S(34), S(34)), Tag = "icon", Cursor = Cursors.Hand, AccessibleName = $"{mod.Name}: {name}" };
                tips.SetToolTip(button, name);
                button.Click += (_, _) => owner.OpenUrl(address.AbsoluteUri);
                links.Add(button);
            }
            Link(mod.Source, "github", "GitHub");
            Link(mod.Discord, "discord", "Discord");
            Controls.AddRange([tick, install, .. links]);
            Check();
        }

        void Check()
        {
            string path = Path.Combine(owner.modsFolder, Mod.FileName);
            present = File.Exists(path);
            installed = present ? ModCatalog.Identify(Mod, path) : null;
        }

        internal void ShowState()
        {
            if (IsDisposed) return;
            var job = Job;
            if (job?.State != shownState) { shownState = job?.State; Check(); }
            string choice = Chosen.MinimumVersion;
            bool same = present && installed == choice, outdated = installed != null && Mod.DefaultVariant.Length > 0 && installed != Mod.DefaultVariant;
            (status, statusColor) = job?.State switch
            {
                CatalogState.Waiting => (owner.T("Waiting", "Sırada"), owner.Muted),
                CatalogState.Downloading => (owner.T($"Downloading, {job.Percent}%", $"İndiriliyor, %{job.Percent}"), LightGreen),
                CatalogState.Failed => (job.Message, Color.FromArgb(248, 150, 138)),
                _ when !present => (owner.T("Not installed", "Kurulu değil"), owner.Muted),
                _ when installed == null => (owner.T("Another copy is installed", "Farklı bir kopyası kurulu"), Color.FromArgb(240, 186, 82)),
                _ when outdated => (owner.T($"Installed for {installed}, newest is {Mod.DefaultVariant}", $"{installed} kurulu, en yenisi {Mod.DefaultVariant}"), Color.FromArgb(240, 186, 82)),
                _ => (owner.T($"Installed {installed}", $"Kurulu {installed}").TrimEnd(), LightGreen)
            };
            percent = job is { State: CatalogState.Downloading } ? job.Percent : -1;
            bool busy = Busy;
            install.Enabled = !busy;
            install.Text = busy ? owner.T("Installing", "Kuruluyor") : !present ? owner.T("Install", "Kur") : same ? owner.T("Reinstall", "Yeniden kur") : installed == null ? owner.T("Replace", "Değiştir") : owner.T("Switch version", "Sürümü değiştir");
            string tag = same ? "card-button" : "primary";
            if (!Equals(install.Tag, tag)) { install.Tag = tag; owner.ApplyButtonPalette(install); }
            tick.Ticked = selected.Contains(Mod.FileName);
            tick.Enabled = !busy;
            if (versions != null) versions.Enabled = !busy;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (install == null) return;
            int edge = S(14), bottom = Height - S(14) - S(34), right = Width - edge;
            tick.SetBounds(Width - edge - S(24), edge, S(24), S(24));
            foreach (var link in links) { link.Location = new Point(right - link.Width, bottom); right = link.Left - S(6); }
            install.SetBounds(edge, bottom, Math.Max(S(60), right - edge), S(34));
            versions?.SetBounds(Width - edge - S(106), S(94), S(106), S(30));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            PaintCardEdge(g, ClientRectangle, BackColor);
            int edge = S(14), width = Width - edge * 2;
            var tile = new Rectangle(edge, edge, S(42), S(44));
            AnimatedRoundButton.PaintBevel(g, tile, present ? PlayGreen : Color.FromArgb(76, 73, 71), S(3));
            SoftIcons.Draw(g, "Mods", new RectangleF(tile.X + S(9), tile.Y + S(8), S(24), S(24)), Color.White, true);
            int left = tile.Right + S(12), room = Width - left - edge - S(32);
            TextRenderer.DrawText(g, Mod.Name, NameFont, new Rectangle(left, edge, room, S(24)), owner.TextColor, Line);
            TextRenderer.DrawText(g, Mod.Developer.Length > 0 ? Mod.Developer : owner.T("Unknown developer", "Geliştirici belirtilmemiş"), TextFont, new Rectangle(left, edge + S(23), room, S(20)), owner.Muted, Line);
            string size = Chosen.Size >= 1024 * 1024 ? $"{Chosen.Size / 1048576d:0.#} MB" : $"{Math.Max(1, Chosen.Size / 1024)} KB";
            string requires = versions != null ? $"Minecraft  ·  {size}"
                : Mod.MinimumVersion.Length > 0 ? owner.T($"Minecraft {Mod.MinimumVersion}  ·  {size}", $"Minecraft {Mod.MinimumVersion}  ·  {size}") : size;
            TextRenderer.DrawText(g, requires, TextFont, new Rectangle(edge, S(94), width - (versions == null ? 0 : S(112)), S(30)), owner.Muted, Line);
            TextRenderer.DrawText(g, Mod.Description.Length > 0 ? Mod.Description : owner.T("No description was added.", "Açıklama eklenmemiş."), TextFont, new Rectangle(edge, S(66), width, S(26)), owner.TextColor, Line);
            TextRenderer.DrawText(g, status, TextFont, new Rectangle(edge, S(130), width, S(36)), statusColor, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (percent >= 0)
            {
                using var track = new SolidBrush(Color.FromArgb(16, 16, 16));
                using var fill = new SolidBrush(LightGreen);
                g.FillRectangle(track, edge, S(156), width, S(6));
                g.FillRectangle(fill, edge, S(156), width * Math.Clamp(percent, 0, 100) / 100, S(6));
            }
            if (!selected.Contains(Mod.FileName)) return;
            using var ring = new Pen(LightGreen, 2);
            g.DrawRectangle(ring, 1, 1, Width - 2, Height - 2);
        }

        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
    }
}
