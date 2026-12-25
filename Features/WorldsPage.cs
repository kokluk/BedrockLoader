using System.Diagnostics;
using System.IO.Compression;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    void BuildWorldsPage()
    {
        bool cinnabar = cinnabarMode;
        var grid = new FlowLayoutPanel { Tag = "page", Margin = Padding.Empty };
        // The themed panel scrolls the grid, so the grid itself grows to fit every row.
        grid.Layout += (_, _) => grid.Height = grid.GetPreferredSize(new Size(grid.Width, 0)).Height;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = S(48), Tag = "page" };
        contentHost.Controls.Add(new ThemedScrollPanel(this, grid) { Dock = DockStyle.Fill, Tag = "page" });
        contentHost.Controls.Add(actions);

        if (!cinnabarMode) actions.Controls.Add(MakeButton(T("Import world", "Dünya içe aktar"), ImportWorld, 155));
        SymbolButton? selected = null;
        string? selectedFolder = null;
        string? selectedTitle = null;
        var export = MakeButton(T("Export", "Dışa aktar"), async () =>
        {
            var folder = selectedFolder;
            if (folder == null) return;
            if (!BedrockSkinSource.IsGameClosed())
            {
                ShowThemedPopup(T("Close Minecraft", "Minecraft’ı kapat"),
                    T("Close Minecraft before exporting a world.", "Dünyayı dışa aktarmadan önce Minecraft’ı kapat."));
                return;
            }
            await ExportSelectionAsync(selectedTitle ?? "world", "mcworld", archive => WriteExportFolder(archive, folder), [folder]);
        }, 135, "download");
        export.Visible = false;
        actions.Controls.Add(MakeButton(T("Refresh", "Yenile"), LoadWorlds, 95));
        actions.Controls.Add(export);
        AddPageHeading(T("Worlds", "Dünyalar"), cinnabarMode ? T("Browse Cinnabar local worlds.", "Cinnabar’ın yerel dünyalarını görüntüle.") : T("Browse your worlds and import downloaded .mcworld files.", "Dünyalarını görüntüle ve indirdiğin .mcworld dosyalarını içe aktar."));
        if (!cinnabarMode) AddCurseForgeHeadingButton("CurseWorlds");
        AddFolderHeadingButton(() => OpenDataFolder(cinnabarMode ? Path.Combine(CinnabarDataRoot(), "worlds") : MainWorldRoot()));
        // What was read last is shown at once. The disk is read in the background, and the list only changes if something is different.
        if (knownWorlds is { } known && known.Cinnabar == cinnabar) ShowWorlds(known.Worlds);
        LoadWorlds();

        async void LoadWorlds()
        {
            var worlds = await Task.Run(() => ReadWorlds(cinnabar));
            if (IsDisposed || grid.IsDisposed)
            {
                foreach (var world in worlds) world.Picture?.Dispose();
                return;
            }
            var previous = knownWorlds;
            if (previous is { } old && old.Cinnabar == cinnabar && grid.Controls.Count > 0 &&
                old.Worlds.Select(world => (world.Folder, world.Title, world.Stamp)).SequenceEqual(worlds.Select(world => (world.Folder, world.Title, world.Stamp))))
            {
                foreach (var world in worlds) world.Picture?.Dispose();
                return;
            }
            knownWorlds = (cinnabar, worlds);
            ShowWorlds(worlds);
            foreach (var world in previous?.Worlds ?? []) world.Picture?.Dispose();
        }

        void ShowWorlds(IReadOnlyList<WorldEntry> worlds)
        {
            selected = null;
            selectedFolder = selectedTitle = null;
            export.Visible = false;
            grid.SuspendLayout();
            while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
            foreach (var world in worlds) AddWorld(world.Folder, world.Title, world.Picture);
            if (grid.Controls.Count == 0)
                grid.Controls.Add(new Label { AutoSize = true, ForeColor = TextColor, Text = T("No local worlds found.", "Yerel dünya bulunamadı.") });
            grid.ResumeLayout(true);
        }

        void AddWorld(string folder, string title, Bitmap? picture)
        {
            var card = new RoundedPanel { HoverOutline = true, Width = S(158), Height = S(158), CornerRadius = S(19), BackColor = SurfaceAlt, Tag = "card", Margin = new Padding(S(4), S(4), S(9), S(9)) };
            var image = new PictureBox { Size = new Size(S(126), S(85)), Location = new Point(S(16), S(10)), SizeMode = PictureBoxSizeMode.Zoom, Image = picture };
            image.Paint += (_, e) =>
            {
                if (image.Image == null)
                    SoftIcons.Draw(e.Graphics, "Worlds", new RectangleF(S(40), S(19), S(46), S(46)), Accent);
            };
            var label = new Label { Text = title, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter, ForeColor = TextColor, Bounds = new Rectangle(S(8), S(97), S(142), S(21)) };
            var open = MakeButton(T("Open folder", "Klasörü aç"), () => OpenUrl(folder), 126);
            open.Outline = true;
            open.Bounds = new Rectangle(S(16), S(121), S(126), S(29));
            card.Controls.AddRange([image, label, open]);
            if (!cinnabarMode)
            {
                var check = new SymbolButton
                {
                    Symbol = "circle", Bounds = new Rectangle(S(123), S(6), S(28), S(28)), CornerRadius = S(14),
                    AccessibleName = T($"Select {title}", $"{title} dünyasını seç"), Cursor = Cursors.Hand
                };
                check.Click += (_, _) =>
                {
                    bool select = selected != check;
                    if (selected != null)
                    {
                        selected.Symbol = "circle";
                        selected.Invalidate();
                    }
                    selected = select ? check : null;
                    selectedFolder = select ? folder : null;
                    selectedTitle = select ? title : null;
                    if (select) { check.Symbol = "status"; check.Invalidate(); }
                    export.Visible = select;
                };
                card.Controls.Add(check);
                check.BringToFront();
            }
            grid.Controls.Add(card);
        }
    }

    // Stamp tells whether the picture of a world has changed.
    sealed record WorldEntry(string Folder, string Title, long Stamp, Bitmap? Picture);
    (bool Cinnabar, IReadOnlyList<WorldEntry> Worlds)? knownWorlds;

    List<WorldEntry> ReadWorlds(bool cinnabar)
    {
        var worlds = new List<WorldEntry>();
        foreach (string root in cinnabar ? new[] { Path.Combine(CinnabarDataRoot(), "worlds") } : WorldRoots())
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (string folder in Directory.EnumerateDirectories(root))
                {
                    try
                    {
                        var safe = BedrockSkinSource.SafeChild(root, Path.GetFileName(folder));
                        if (File.Exists(BedrockSkinSource.SafeChild(safe, cinnabar ? "world.json" : "level.dat"))) worlds.Add(ReadWorld(safe, cinnabar));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return worlds;
    }

    static WorldEntry ReadWorld(string folder, bool cinnabar)
    {
        var nameFile = BedrockSkinSource.SafeChild(folder, "levelname.txt");
        string title = File.Exists(nameFile) && new FileInfo(nameFile).Length <= 4096 ? File.ReadAllText(nameFile).Trim() : "";
        if (cinnabar)
        {
            var metadata = BedrockSkinSource.SafeChild(folder, "world.json");
            try
            {
                if (new FileInfo(metadata).Length <= 1024 * 1024)
                {
                    using var data = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(metadata));
                    if (data.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                        data.RootElement.TryGetProperty("name", out var name) && name.ValueKind == System.Text.Json.JsonValueKind.String)
                        title = name.GetString() ?? "";
                }
            }
            catch (System.Text.Json.JsonException) { }
        }
        if (title.Length == 0) title = Path.GetFileName(folder);
        try
        {
            foreach (string file in new[] { "world_icon.jpeg", "world_icon.jpg", "world_icon.png", "icon.png" })
            {
                var icon = new FileInfo(BedrockSkinSource.SafeChild(folder, file));
                if (!icon.Exists || icon.Length > 12 * 1024 * 1024) continue;
                using var original = Image.FromFile(icon.FullName);
                if (original.Width > 8192 || original.Height > 8192) continue;
                // Twice the size on the card, so it stays sharp at every window size.
                double scale = Math.Min(252d / original.Width, 170d / original.Height);
                var thumbnail = new Bitmap(Math.Max(1, (int)(original.Width * scale)), Math.Max(1, (int)(original.Height * scale)));
                using (var graphics = Graphics.FromImage(thumbnail))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(original, new Rectangle(0, 0, thumbnail.Width, thumbnail.Height));
                }
                return new(folder, title, icon.LastWriteTimeUtc.Ticks, thumbnail);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or OutOfMemoryException) { }
        return new(folder, title, 0, null);
    }

    // Each game profile has its own worlds folder; open the one that holds the most worlds.
    static string MainWorldRoot() => WorldRoots().Where(Directory.Exists).DefaultIfEmpty("").MaxBy(CountFolders)!;

    static IEnumerable<string> WorldRoots()
    {
        var users = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minecraft Bedrock", "Users");
        string[] profiles = [];
        try { if (Directory.Exists(users)) profiles = Directory.GetDirectories(users); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        foreach (var profile in profiles)
        {
            string root;
            try { root = BedrockSkinSource.SafeChild(users, Path.GetFileName(profile), "games", "com.mojang", "minecraftWorlds"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { continue; }
            yield return root;
        }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", "Microsoft.MinecraftUWP_8wekyb3d8bbwe", "LocalState", "games", "com.mojang", "minecraftWorlds");
    }

    void ImportWorld()
    {
        using var picker = new OpenFileDialog { Filter = "Minecraft World (*.mcworld)|*.mcworld" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            OpenWorldArchive(picker.FileName);
        }
        catch (Exception ex) { ShowError(ex, T("Could not open the world", "Dünya açılamadı")); }
    }
    void OpenWorldArchive(string path)
    {
        if (!Path.GetExtension(path).Equals(".mcworld", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected an .mcworld file.");
        using (var archive = ZipFile.OpenRead(path))
        {
            if (archive.GetEntry("level.dat") is not { Length: > 8 } ||
                !archive.Entries.Any(entry => entry.FullName.StartsWith("db/", StringComparison.Ordinal) && entry.Length > 0) ||
                archive.Entries.Any(entry => entry.FullName.Split('/', '\\').Contains("..") || Path.IsPathRooted(entry.FullName) || entry.FullName.Contains(':')))
                throw new InvalidDataException("Invalid Minecraft world archive.");
        }
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        UpdateStatus(T("Complete the import in Minecraft, then refresh this list.", "İçe aktarmayı Minecraft’ta tamamla, ardından listeyi yenile."));
    }
}
