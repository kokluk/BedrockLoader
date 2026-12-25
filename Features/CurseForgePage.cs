using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    static readonly HttpClient CurseHttp = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(60) };
    int curseGeneration;
    TableLayoutPanel? curseRoot;
    bool installingCursePack;
    string CurseKeyPath => Path.Combine(appDataRoot, "curseforge-key.dat");

    string ReadCurseKey()
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(CurseKeyPath), null, DataProtectionScope.CurrentUser)); }
        catch { }
        using var embedded = typeof(MainForm).Assembly.GetManifestResourceStream("BedrockLoader.CurseForgeKey");
        return embedded is null ? "" : new StreamReader(embedded).ReadToEnd().Trim();
    }

    void SaveCurseKey(string key)
    {
        Directory.CreateDirectory(appDataRoot);
        File.WriteAllBytes(CurseKeyPath, ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser));
    }

    bool ConfigureCurseKey()
    {
        using var popup = new RoundedPopupForm(Accent)
        {
            Text = "CurseForge API Key", FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, BackColor = Surface,
            ClientSize = new Size(Math.Min(S(520), ClientSize.Width - S(48)), S(260)), Font = Font
        };
        var card = new RoundedPanel { Dock = DockStyle.Fill, BackColor = Surface, CornerRadius = S(24), Padding = new Padding(S(22)) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Surface };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(42))); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(60)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(42)));
        var title = WrappedText("CurseForge API Key", 16, true); title.Dock = DockStyle.Fill;
        var header = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = Padding.Empty };
        header.Controls.Add(title);
        var help = WrappedText(T("Enter your CurseForge API key. It is stored encrypted for your Windows account.", "CurseForge API anahtarını gir. Anahtar, Windows hesabın için şifrelenerek saklanır.")); help.Dock = DockStyle.Fill;
        var key = MakeTextBox(); key.UseSystemPasswordChar = true; key.Dock = DockStyle.Top; key.AccessibleName = "CurseForge API key";
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var cancel = MakeButton(T("Cancel", "Vazgeç"), () => popup.DialogResult = DialogResult.Cancel); cancel.Dock = DockStyle.Fill;
        var save = MakeButton(T("Save", "Kaydet"), () => { }); save.Tag = "primary"; save.Dock = DockStyle.Fill;
        ApplyButtonPalette(cancel); ApplyButtonPalette(save);
        save.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(key.Text)) return;
            save.Enabled = false;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                await CurseForgeApi.ProbeAsync(CurseHttp, key.Text.Trim(), timeout.Token);
                if (popup.IsDisposed) return;
                SaveCurseKey(key.Text); popup.DialogResult = DialogResult.OK;
            }
            catch { if (!popup.IsDisposed) help.Text = T("Connection failed. Check the API key and try again.", "Bağlantı kurulamadı. API anahtarını kontrol edip tekrar dene."); }
            finally { if (!save.IsDisposed) save.Enabled = true; }
        };
        actions.Controls.Add(cancel, 0, 0); actions.Controls.Add(save, 1, 0);
        layout.Controls.Add(header, 0, 0); layout.Controls.Add(help, 0, 1); layout.Controls.Add(key, 0, 2); layout.Controls.Add(actions, 0, 3);
        card.Controls.Add(layout); popup.Controls.Add(card); popup.CancelButton = cancel; popup.AcceptButton = save;
        return popup.ShowDialog(this) == DialogResult.OK;
    }

    readonly Dictionary<int, (int Id, string Name)[]> curseCategories = [];

    void BuildCurseForgePage(bool worlds = false, bool shaders = false, bool skins = false)
    {
        int generation = ++curseGeneration;
        bool packs = !worlds && !shaders && !skins;
        var lifetime = CancellationTokenSource.CreateLinkedTokenSource(updatesLifetime.Token);
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Tag = "page", Margin = Padding.Empty };
        curseRoot = page;
        page.Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40))); page.RowStyles.Add(new RowStyle(SizeType.Absolute, S(48)));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); page.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));
        bool Current() => !IsDisposed && !page.IsDisposed && generation == curseGeneration && currentPage == (skins ? "CurseSkins" : shaders ? "CurseShaders" : worlds ? "CurseWorlds" : "CurseForge");
        int category = skins ? CurseForgeApi.Skins : shaders ? CurseForgeApi.Shaders : worlds ? 0 : curseStartCategory ?? CurseForgeApi.Resources;
        int offset = 0, requestGeneration = 0, filter = skins ? CurseForgeApi.SkinPacks : 0, shownCategories = 0;
        bool hasNext = false;
        curseStartCategory = null;

        // First row: back, then the categories. They scroll sideways when they do not fit.
        var categoryRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Tag = "page", Margin = Padding.Empty };
        categoryRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        categoryRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(122))); categoryRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var back = MakeButton(skins ? T("Back to skins", "Skinlere dön") : shaders ? T("Back to shaders", "Shaderlara dön") : worlds ? T("Back to worlds", "Dünyalara dön") : T("Back to packs", "Packlere dön"), () => ShowPage(skins ? "Skins" : shaders ? "Mods" : worlds ? "Worlds" : "Addons"));
        back.Dock = DockStyle.Top; back.Height = S(32); back.Margin = new Padding(0, 0, S(8), 0); back.Font = LauncherFont.Create(9);
        var filters = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Tag = "page", Margin = Padding.Empty };
        var filterWindow = new Panel { Dock = DockStyle.Fill, Tag = "page", Margin = Padding.Empty };
        var slider = new SideSlider(this, filters) { AccessibleName = T("Scroll the categories", "Kategorileri kaydır") };
        filterWindow.Controls.Add(filters); filterWindow.Controls.Add(slider);
        filterWindow.MouseWheel += (_, e) => { slider.MoveBy(-e.Delta); if (e is HandledMouseEventArgs handled) handled.Handled = true; };
        filterWindow.Resize += (_, _) => FitCategories();
        filters.SizeChanged += (_, _) => FitCategories();
        categoryRow.Controls.Add(back, 0, 0); categoryRow.Controls.Add(filterWindow, 1, 0);
        void FitCategories()
        {
            slider.SetBounds(0, S(37), filterWindow.ClientSize.Width, S(12));
            slider.Visible = slider.Needed;
            int height = slider.Needed ? S(57) : S(40);
            if (page.RowStyles[0].Height != height) page.RowStyles[0].Height = height;
            slider.MoveBy(0);
        }

        // Second row: texture packs or add-ons, then the search.
        var searchRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Tag = "page", Margin = Padding.Empty };
        searchRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var resources = new ShelfButton { Text = T("Texture packs", "Doku paketleri") };
        var behaviors = new ShelfButton { Text = T("Add-ons", "Eklentiler") };
        resources.SetBounds(0, 0, resources.IdealWidth, S(34));
        behaviors.SetBounds(resources.Width + S(6), 0, behaviors.IdealWidth, S(34));
        var kinds = new Panel { Dock = DockStyle.Fill, Tag = "page", Margin = Padding.Empty };
        if (packs) kinds.Controls.AddRange([resources, behaviors]);
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, packs ? behaviors.Right + S(10) : 0));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(78))); searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(90)));
        var searchHost = new RoundedPanel { Dock = DockStyle.Fill, CornerRadius = S(16), Tag = "card", Padding = new Padding(S(12), S(8), S(12), S(4)), Margin = new Padding(0, 0, S(6), S(14)) };
        var search = MakeTextBox(); search.BorderStyle = BorderStyle.None; search.Dock = DockStyle.Fill; search.PlaceholderText = T("Search packs…", "Paket ara…"); search.AccessibleName = T("Search CurseForge packs", "CurseForge paketlerinde ara");
        searchHost.Controls.Add(search);
        var find = MakeButton(T("Search", "Ara"), () => { }); find.Dock = DockStyle.Fill; find.Margin = new Padding(0, 0, S(6), S(14));
        var connect = MakeButton("API Key", () => { }); connect.Dock = DockStyle.Fill; connect.Margin = new Padding(0, 0, 0, S(14)); connect.Font = LauncherFont.Create(9);
        searchRow.Controls.Add(kinds, 0, 0); searchRow.Controls.Add(searchHost, 1, 0); searchRow.Controls.Add(find, 2, 0); searchRow.Controls.Add(connect, 3, 0);

        // Three cards in each row: the photo on top, the name, downloads and author below.
        const int columns = 3;
        int gap = S(12);
        var cards = new List<PackCard>();
        var grid = new Panel { Tag = "page", Margin = Padding.Empty };
        var message = WrappedText("", 11); message.Dock = DockStyle.None;
        grid.Controls.Add(message);
        var scroller = new ThemedScrollPanel(this, grid) { Dock = DockStyle.Fill, Tag = "page", Margin = Padding.Empty };
        void ArrangeCards()
        {
            int width = grid.ClientSize.Width, cardWidth = (width - (columns - 1) * gap) / columns, cardHeight = cardWidth / 2 + S(60);
            message.SetBounds(0, S(8), width, S(60));
            if (cardWidth < S(40)) return;
            for (int i = 0; i < cards.Count; i++)
                cards[i].SetBounds(i % columns * (cardWidth + gap), i / columns * (cardHeight + gap), cardWidth, cardHeight);
            int height = cards.Count == 0 ? S(70) : (cards.Count + columns - 1) / columns * (cardHeight + gap) - gap;
            if (grid.Height != height) grid.Height = height;
        }
        grid.Resize += (_, _) => ArrangeCards();
        void ClearCards()
        {
            foreach (var card in cards) card.Dispose();
            cards.Clear();
        }
        void ShowMessage(string text)
        {
            ClearCards();
            message.Text = text;
            message.Visible = true;
            scroller.ScrollToTop();
            ArrangeCards();
        }

        var navigation = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Tag = "page", Margin = Padding.Empty, Padding = new Padding(0, S(8), 0, 0) };
        navigation.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(100))); navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(100)));
        var previous = MakeButton(T("Previous", "Önceki"), () => { }); var next = MakeButton(T("Next", "Sonraki"), () => { });
        previous.Dock = next.Dock = DockStyle.Fill; previous.Margin = next.Margin = Padding.Empty;
        var position = WrappedText("", 9); position.Dock = DockStyle.Fill; position.TextAlign = ContentAlignment.MiddleCenter;
        navigation.Controls.Add(previous, 0, 0); navigation.Controls.Add(position, 1, 0); navigation.Controls.Add(next, 2, 0);

        void ShowCategories()
        {
            if (skins || shownCategories == category || !curseCategories.TryGetValue(category, out var items)) return;
            shownCategories = category;
            filters.SuspendLayout();
            foreach (Control chip in filters.Controls.Cast<Control>().ToArray()) chip.Dispose();
            foreach (var item in items.Prepend((Id: 0, Name: "All")))
            {
                var chip = new ShelfButton { Text = CurseCategoryName(item.Name), Tag = item.Id, Height = S(32), Margin = new Padding(0, 0, S(6), 0) };
                chip.Width = chip.IdealWidth;
                chip.Click += async (_, _) => { if (filter == item.Id) return; filter = item.Id; offset = 0; await Load(); };
                chip.Enter += (_, _) =>
                {
                    int start = filters.Left + chip.Left, end = start + chip.Width;
                    if (start < 0) slider.MoveBy(start);
                    else if (end > filterWindow.ClientSize.Width) slider.MoveBy(end - filterWindow.ClientSize.Width);
                };
                filters.Controls.Add(chip);
            }
            filters.Left = 0;
            filters.ResumeLayout(true);
            FitCategories();
        }

        async Task Load()
        {
            int request = ++requestGeneration;
            hasNext = false;
            resources.IsActive = category == CurseForgeApi.Resources; behaviors.IsActive = category == CurseForgeApi.Behaviors;
            foreach (var chip in filters.Controls.OfType<ShelfButton>()) chip.IsActive = Equals(chip.Tag, filter);
            find.Enabled = previous.Enabled = next.Enabled = false;
            position.Text = "";
            ShowMessage(T("Loading CurseForge packs…", "CurseForge paketleri yükleniyor…"));
            bool Stale() => !Current() || request != requestGeneration;
            try
            {
                string key = ReadCurseKey();
                if (key.Length == 0) { ShowMessage(T("Add a CurseForge key with API Key.", "CurseForge anahtarını API Key düğmesinden ekle.")); return; }
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); timeout.CancelAfter(TimeSpan.FromSeconds(30));
                if (worlds && category == 0)
                {
                    var maps = await CurseForgeApi.WorldCategoriesAsync(CurseHttp, key, timeout.Token);
                    if (Stale()) return;
                    curseCategories[category = maps.ClassId] = maps.Categories;
                }
                var searching = CurseForgeApi.SearchAsync(CurseHttp, key, category, search.Text, offset, timeout.Token, filter, shaders);
                var naming = skins || curseCategories.ContainsKey(category) ? null : CurseForgeApi.CategoriesAsync(CurseHttp, key, category, timeout.Token, shaders);
                if (naming != null)
                {
                    int requested = category;
                    // The packs matter more than their categories, so a failure here only leaves the row empty.
                    try { curseCategories[requested] = await naming; }
                    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { }
                }
                if (!Stale())
                {
                    ShowCategories();
                    foreach (var chip in filters.Controls.OfType<ShelfButton>()) chip.IsActive = Equals(chip.Tag, filter);
                }
                var result = await searching;
                if (Stale()) return;
                if (result.Packs.Count == 0) ShowMessage(T("No matching packs found.", "Eşleşen paket bulunamadı."));
                else
                {
                    hasNext = result.HasNext;
                    grid.SuspendLayout();
                    ClearCards();
                    message.Visible = false;
                    foreach (var pack in result.Packs)
                    {
                        var card = MakePackCard(pack);
                        card.Click += (_, _) => ShowCurseDetail(pack, () => InstallCursePack(pack, lifetime.Token, worlds, shaders, skins), lifetime.Token);
                        cards.Add(card);
                    }
                    ArrangeCards();
                    grid.Controls.AddRange([.. cards]);
                    grid.ResumeLayout(false);
                    foreach (var (card, pack) in cards.Zip(result.Packs)) _ = LoadCardCoverAsync(card, pack, lifetime.Token);
                }
                position.Text = T($"Page {offset / CurseForgeApi.PageSize + 1}", $"Sayfa {offset / CurseForgeApi.PageSize + 1}");
            }
            catch (OperationCanceledException) { if (!Stale()) ShowMessage(T("Loading canceled or timed out. Try Search again.", "Yükleme zaman aşımına uğradı. Ara ile tekrar dene.")); }
            catch (HttpRequestException ex) { if (!Stale()) ShowMessage(ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? T("API access denied. Check your API Key.", "API erişimi reddedildi. API Key düğmesinden anahtarını kontrol et.") : T("CurseForge could not be reached. Try again.", "CurseForge’a ulaşılamadı. Tekrar dene.")); }
            catch { if (!Stale()) ShowMessage(T("The pack list could not be loaded.", "Paket listesi yüklenemedi.")); }
            finally { if (!Stale()) { find.Enabled = true; previous.Enabled = offset > 0; next.Enabled = hasNext && offset + CurseForgeApi.PageSize * 2 <= CurseForgeApi.LastResult; } }
        }
        async Task SelectKind(int kind)
        {
            if (category == kind) return;
            category = kind; offset = filter = 0;
            ShowCategories();
            await Load();
        }
        resources.Click += async (_, _) => await SelectKind(CurseForgeApi.Resources);
        behaviors.Click += async (_, _) => await SelectKind(CurseForgeApi.Behaviors);
        find.Click += async (_, _) => { offset = 0; await Load(); };
        search.KeyDown += async (_, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; offset = 0; await Load(); };
        connect.Click += async (_, _) => { if (ConfigureCurseKey()) { offset = 0; await Load(); } };
        previous.Click += async (_, _) => { offset = Math.Max(0, offset - CurseForgeApi.PageSize); await Load(); };
        next.Click += async (_, _) => { if (!hasNext) return; offset += CurseForgeApi.PageSize; await Load(); };
        page.Controls.Add(categoryRow, 0, 0); page.Controls.Add(searchRow, 0, 1); page.Controls.Add(scroller, 0, 2); page.Controls.Add(navigation, 0, 3); contentHost.Controls.Add(page);
        AddPageHeading("CurseForge", skins ? T("Discover Bedrock skin packs.", "Bedrock skin paketlerini keşfet.") : shaders ? T("Java shader packs for Cinnabar.", "Cinnabar için Java shader paketleri.") : worlds ? T("Discover Bedrock worlds.", "Bedrock dünyalarını keşfet.") : T("Select a pack to see its photos and install it.", "Fotoğraflarını görmek ve kurmak için bir pakete tıkla."));
        if (worlds && pageHeadingPanel is { } heading)
        {
            var website = MakeButton(T("Open website", "Web sitesini aç"),
                () => OpenUrl("https://www.curseforge.com/minecraft-bedrock/search?class=maps&page=1&pageSize=20"), 154, "external");
            website.Height = S(32);
            void PlaceWebsite() => website.Location = new Point(Math.Max(0, heading.ClientSize.Width - website.Width), S(3));
            heading.Controls.Add(website);
            heading.Resize += (_, _) => PlaceWebsite();
            PlaceWebsite();
        }
        ShowCategories();
        BeginInvoke(new Action(async () => { if (Current()) await Load(); }));
    }

    // CurseForge only has English category names; the common ones are shown in the launcher's language.
    string CurseCategoryName(string name) => english ? name : name.ToLowerInvariant() switch
    {
        "all" => "Tümü", "adventure" => "Macera", "animated" => "Animasyonlu", "cosmetic" => "Kozmetik", "creation" => "Yapı",
        "fantasy" => "Fantastik", "food" => "Yemek", "horror" => "Korku", "magic" => "Büyü", "medieval" => "Orta Çağ",
        "miscellaneous" => "Diğer", "photo realistic" => "Foto gerçekçi", "puzzle" => "Bulmaca", "realistic" => "Gerçekçi",
        "roleplay" => "Rol yapma", "simplistic" => "Sade", "survival" => "Hayatta kalma", "technology" => "Teknoloji",
        "traditional" => "Geleneksel", "utility" => "Yardımcı", "vehicles" => "Taşıtlar", "weapons" => "Silahlar",
        _ => name
    };

    void DisposeCursePage() { CloseCurseDetail(); curseRoot?.Dispose(); curseRoot = null; }

    async Task LoadCardCoverAsync(PackCard card, CursePack pack, CancellationToken cancel)
    {
        if (popularCovers.TryGetValue(pack.Id, out var shared)) { card.Cover = shared; card.Invalidate(); return; }
        var cover = await DownloadCoverAsync(pack, cancel);
        if (cover == null) return;
        if (card.IsDisposed) { cover.Dispose(); return; }
        card.Cover = cover; card.OwnsCover = true;
        card.Invalidate();
    }

    async Task InstallCursePack(CursePack pack, CancellationToken pageCancel, bool world = false, bool shaders = false, bool skins = false)
    {
        if (installingCursePack) return;
        installingCursePack = true;
        string? staged = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(pageCancel, updatesLifetime.Token); timeout.CancelAfter(TimeSpan.FromMinutes(5));
            UpdateStatus(T("Checking pack files…", "Paket dosyaları kontrol ediliyor…"));
            var file = await CurseForgeApi.LatestFileAsync(CurseHttp, ReadCurseKey(), pack, timeout.Token, world, shaders, skins);
            if (file == null)
            {
                ShowThemedPopup("CurseForge", T("This pack has no available download for third-party launchers. You can visit its CurseForge page.", "Bu paket için harici yükleyicilere açık indirme bulunmuyor. CurseForge sayfasını ziyaret edebilirsin.")); return;
            }
            if (ShowThemedPopup(shaders ? T("Install shader", "Shader kur") : world ? T("Import world", "Dünya içe aktar") : T("Install pack", "Paket kurulumu"), shaders ? T($"Download {pack.Name} into Cinnabar?", $"{pack.Name} Cinnabar’a indirilsin mi?") : world || skins ? T($"Download and open {pack.Name} in Minecraft?", $"{pack.Name} indirilip Minecraft’ta açılsın mı?") : T($"Download and install {pack.Name}?\n\n{file.Name}\n{file.Size / 1048576d:N1} MB\n\nEnable installed packs in Minecraft world settings.", $"{pack.Name} indirilip kurulsun mu?\n\n{file.Name}\n{file.Size / 1048576d:N1} MB\n\nKurulan paketleri Minecraft dünya ayarlarından etkinleştirebilirsin."), true) != DialogResult.Yes)
            {
                UpdateStatus(T("Pack download canceled.", "Paket indirmesi iptal edildi.")); return;
            }
            timeout.Token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(addonDownloads); staged = Path.Combine(addonDownloads, Guid.NewGuid().ToString("N") + Path.GetExtension(file.Name));
            UpdateStatus(T($"Downloading {pack.Name}…", $"{pack.Name} indiriliyor…"));
            // Worlds, shaders and skins are validated by their own install step below; the pack check would reject them.
            await CurseForgeApi.DownloadAsync(CurseHttp, file, staged, timeout.Token, validateBedrockPack: !(world || shaders || skins));
            timeout.Token.ThrowIfCancellationRequested();
            if (shaders)
            {
                InstallCinnabarShader(staged, file.Name);
                UpdateStatus(T("Shader added. Select it in Cinnabar.", "Shader eklendi. Cinnabar içinden seçebilirsin."));
                return;
            }
            if (world)
            {
                OpenWorldArchive(staged);
                staged = null; // Minecraft opens the archive asynchronously.
                return;
            }
            if (skins)
            {
                CurseForgeApi.ValidateSkinPack(staged);
                if (!Path.GetExtension(staged).Equals(".mcpack", StringComparison.OrdinalIgnoreCase))
                {
                    string package = Path.ChangeExtension(staged, ".mcpack");
                    File.Move(staged, package);
                    staged = package;
                }
                using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(staged) { UseShellExecute = true });
                staged = null;
                UpdateStatus(T("Import requested. Check the result in Minecraft.", "İçe aktarma isteği açıldı. Sonucu Minecraft’ta kontrol et."));
                return;
            }
            int count = InstallPackageArchive(staged, 0);
            LogAction($"Installed {count} CurseForge pack(s), project {pack.Id}", $"{count} CurseForge paketi kuruldu, proje {pack.Id}");
            UpdateStatus(T($"Installed {count} pack(s). Enable them in Minecraft world settings.", $"{count} paket kuruldu. Minecraft dünya ayarlarından etkinleştir."));
            ShowThemedPopup(T("Pack installed", "Paket kuruldu"), T($"{pack.Name} is installed. You can enable it in Minecraft.", $"{pack.Name} kuruldu. Minecraft içinden etkinleştirebilirsin."));
        }
        catch (OperationCanceledException) { if (!IsDisposed) UpdateStatus(T("Pack download canceled or timed out.", "Paket indirmesi iptal edildi veya zaman aşımına uğradı.")); }
        catch (Exception ex) { if (!IsDisposed) { UpdateStatus(T("Pack installation failed.", "Paket kurulamadı.")); ShowThemedPopup(T("Pack installation failed", "Paket kurulamadı"), ex.Message); } }
        finally { installingCursePack = false; if (staged != null) { try { File.Delete(staged); } catch { } } }
    }
}
