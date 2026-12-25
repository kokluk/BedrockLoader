using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace KoklukBedrockModloader;

// The frame around every page: the edition rail on the left, and the title bar with its text tabs on top.
public sealed partial class MainForm
{
    static int RailWidth => S(206);
    static int HeaderHeight => S(62);
    static int StatusHeight => S(30);
    static readonly Color FrameColor = Color.FromArgb(19, 19, 19);
    static readonly Color RailColor = Color.FromArgb(49, 46, 45);
    static readonly Color LightGreen = Color.FromArgb(108, 195, 73);
    static readonly Color PlayGreen = Color.FromArgb(60, 133, 39);

    RailButton? updateLauncher, settingsLauncher, profileButton;
    readonly List<(RailButton Button, string Edition)> editionButtons = [];
    Panel? topHeader, statusStrip;
    TableLayoutPanel? mainColumn;
    Bitmap? profileFace;
    Action? localizeShell;

    static bool IsLauncherPage(string key) => key is "Settings" or "Updates" or "Logs" or "About";

    string CurrentEdition => cinnabarMode ? "Cinnabar"
        : settings.UseMinecraftPreview ? "Preview" : "Release";

    Control? shellRoot;

    // The frame stays hidden until RevealShell, so Windows creates and arranges everything in it only once.
    void BuildShell()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Tag = "shell", Visible = false };
        shellRoot = root;
        root.SuspendLayout();
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, RailWidth));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        root.Controls.Add(BuildRail(), 0, 0);

        var column = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, Tag = "shell" };
        mainColumn = column;
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        column.RowStyles.Add(new RowStyle(SizeType.Absolute, HeaderHeight));
        column.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        column.RowStyles.Add(new RowStyle(SizeType.Absolute, StatusHeight));
        root.Controls.Add(column, 1, 0);
        column.Controls.Add(BuildHeader(), 0, 0);

        contentHost.Dock = DockStyle.Fill;
        contentHost.BackColor = Surface;
        contentHost.Tag = "page";
        contentHost.Margin = Padding.Empty;
        column.Controls.Add(contentHost, 0, 1);

        var strip = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Tag = "shell" };
        statusStrip = strip;
        strip.Paint += (_, e) =>
        {
            using var line = new Pen(Color.FromArgb(14, 14, 14));
            e.Graphics.DrawLine(line, 0, 0, strip.Width, 0);
        };
        strip.Padding = new Padding(0, 1, 0, 0);
        status.Dock = DockStyle.Fill;
        status.Font = LauncherFont.Create(8.5f);
        strip.Controls.Add(status);
        column.Controls.Add(strip, 0, 2);
        TrackProximity(root);
        localizeShell?.Invoke();
        if (!rescaling) _ = LoadShellArtAsync();
    }

    void RevealShell()
    {
        if (shellRoot is not { IsDisposed: false } root) return;
        root.ResumeLayout(false);
        root.Visible = true;
    }

    Panel BuildRail()
    {
        var rail = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Tag = "rail", BackColor = RailColor };
        editionButtons.Clear();

        var profile = new RailButton { Height = HeaderHeight, IconSize = S(34), Chevron = true, StackedCaption = true };
        profileButton = profile;
        profile.DrawIcon = DrawProfileFace;
        AttachMenu(profile, languageMenu, RailColor, ProfileMenu);

        void AddEdition(string edition, string caption, string title, Color stripe, Action<Graphics, Rectangle> icon)
        {
            var button = new RailButton { Height = S(50), IconSize = S(30), Caption = caption, Text = title, Stripe = stripe, DrawIcon = icon, AccessibleName = $"{caption} {title}" };
            button.Click += (_, _) => SelectEdition(edition);
            editionButtons.Add((button, edition));
        }
        AddEdition("Release", "MINECRAFT:", "BEDROCK EDITION", PlayGreen, LauncherArt.DrawGrass);
        AddEdition("Preview", "MINECRAFT:", "PREVIEW", Color.FromArgb(227, 168, 50), DrawPreview);
        AddEdition("Cinnabar", "RUST CLIENT:", "CINNABAR", Color.FromArgb(214, 78, 58), DrawCinnabar);

        var updates = new RailButton { Height = S(44), IconSize = S(20), Stripe = PlayGreen, SmallText = true,
            ShowUpdateBadge = ReleaseUpdates.ShouldNotify(availableRelease) };
        updates.DrawIcon = (g, area) => SoftIcons.Draw(g, "update", area, updates.ForeColor, true);
        updates.Click += (_, _) => ShowPage("Updates");
        updateLauncher = updates;
        var settingsButton = new RailButton { Height = S(44), IconSize = S(20), Stripe = PlayGreen, SmallText = true };
        settingsButton.DrawIcon = (g, area) => SoftIcons.Draw(g, "settings", area, settingsButton.ForeColor, true);
        settingsButton.Click += (_, _) => ShowPage("Settings");
        settingsLauncher = settingsButton;

        var version = new RailLink { Text = DisplayVersion };
        var logs = new RailLink();
        var about = new RailLink();
        version.Click += (_, _) => ShowPage("Updates");
        logs.Click += (_, _) => ShowPage("Logs");
        about.Click += (_, _) => ShowPage("About");

        rail.Controls.Add(profile);
        foreach (var (button, _) in editionButtons) rail.Controls.Add(button);
        rail.Controls.AddRange([updates, settingsButton, version, logs, about]);

        void Arrange()
        {
            int width = rail.ClientSize.Width, height = rail.ClientSize.Height, top = 0;
            profile.SetBounds(0, top, width, profile.Height);
            top += profile.Height;
            foreach (var (button, _) in editionButtons)
            {
                button.SetBounds(0, top, width, button.Height);
                top += button.Height;
            }
            settingsButton.SetBounds(0, height - S(32) - settingsButton.Height, width, settingsButton.Height);
            updates.SetBounds(0, settingsButton.Top - updates.Height, width, updates.Height);
            int left = S(8);
            foreach (var link in new[] { version, logs, about })
            {
                int linkWidth = TextRenderer.MeasureText(link.Text, link.Font).Width + S(10);
                link.SetBounds(left, height - S(29), linkWidth, S(26));
                left += linkWidth;
            }
        }
        rail.Resize += (_, _) => Arrange();
        rail.Paint += (_, e) =>
        {
            using var seam = new Pen(Color.FromArgb(9, 9, 9));
            e.Graphics.DrawLine(seam, rail.Width - 1, 0, rail.Width - 1, rail.Height);
        };

        localizeShell = () =>
        {
            string name = NormalizeLocalName(settings.LocalName);
            profile.Text = name.Length == 0 ? T("Player", "Oyuncu") : name;
            profile.Caption = T("Local profile", "Yerel profil");
            profile.AccessibleName = T("Profile and language menu", "Profil ve dil menüsü");
            updates.Text = T("WHAT'S NEW", "YENİLİKLER");
            updates.AccessibleName = T("Updates", "Güncellemeler");
            settingsButton.Text = T("SETTINGS", "AYARLAR");
            settingsButton.AccessibleName = T("Settings", "Ayarlar");
            logs.Text = T("Logs", "Kayıtlar");
            about.Text = T("About", "Hakkında");
            Arrange();
            foreach (Control control in rail.Controls) control.Invalidate();
            topHeader?.Invalidate();
        };
        return rail;
    }

    Panel BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Tag = "shell" };
        topHeader = header;
        void Drag(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks == 2) { ToggleMaximized(); return; }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 2, IntPtr.Zero);
        }
        header.MouseDown += Drag;
        var titleFont = LauncherFont.Create(9.5f, FontStyle.Bold);
        header.Disposed += (_, _) => titleFont.Dispose();

        var tabs = new FlowLayoutPanel { WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty, Tag = "shell" };
        tabs.MouseDown += Drag;
        void AddTab(string key)
        {
            var tab = new HeaderTab { Tag = key };
            tab.Click += (_, _) => ShowPage(key);
            navButtons.Add(tab);
            tabs.Controls.Add(tab);
        }
        foreach (string key in new[] { "Home", "CinnabarMods", "Mods", "Addons", "Skins", "Worlds", "Servers", "MinecraftUsage", "Settings", "Updates", "Logs", "About" })
            AddTab(key);
        header.Controls.Add(tabs);

        var minimize = new WindowButton { Symbol = "minimize" };
        var maximize = new WindowButton { Symbol = "maximize" };
        var close = new WindowButton { Symbol = "close" };
        minimize.Click += (_, _) => ShowWindow(Handle, 6);
        maximize.Click += (_, _) => ToggleMaximized();
        close.Click += (_, _) => Close();
        header.Controls.AddRange([minimize, maximize, close]);

        var tips = new ToolTip();
        header.Disposed += (_, _) => tips.Dispose();
        void Arrange()
        {
            int right = header.ClientSize.Width;
            foreach (var button in new[] { close, maximize, minimize })
            {
                right -= button.Width;
                button.Location = new Point(right, 0);
            }
            tabs.SetBounds(S(12), S(32), Math.Max(0, header.ClientSize.Width - S(12)), S(29));
        }
        header.Resize += (_, _) => Arrange();
        header.Paint += (_, e) =>
        {
            int limit = minimize.Left - S(30);
            TextRenderer.DrawText(e.Graphics, HeaderTitle(), titleFont, new Rectangle(S(20), S(8), Math.Max(0, limit), S(22)), TextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using var line = new Pen(Color.FromArgb(9, 9, 9));
            e.Graphics.DrawLine(line, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        var localizeRail = localizeShell;
        localizeShell = () =>
        {
            localizeRail?.Invoke();
            minimize.AccessibleName = T("Minimize", "Küçült");
            maximize.AccessibleName = T("Maximize / restore", "Büyüt / geri al");
            close.AccessibleName = T("Close", "Kapat");
            foreach (var button in new[] { minimize, maximize, close }) tips.SetToolTip(button, button.AccessibleName);
            Arrange();
        };
        return header;
    }

    // The button that was clicked is replaced along with the interface, so its click has to end first.
    void ToggleMaximized() => BeginInvoke(() => ShowWindow(Handle, WindowState == FormWindowState.Maximized ? 9 : 3));

    string HeaderTitle() => IsLauncherPage(currentPage) ? T("BEDROCKLOADER SETTINGS", "BEDROCKLOADER AYARLARI") : CurrentEdition switch
    {
        "Cinnabar" => "CINNABAR",
        "Preview" => "MINECRAFT: PREVIEW",
        _ => "MINECRAFT: BEDROCK EDITION"
    };

    void SelectEdition(string edition)
    {
        cinnabarMode = edition == "Cinnabar";
        if (!cinnabarMode && settings.UseMinecraftPreview != (edition == "Preview"))
        {
            settings.UseMinecraftPreview = edition == "Preview";
            SaveSettings();
        }
        ShowPage("Home", force: true);
    }

    void UpdateModeNavigation(string key)
    {
        string active = key switch { "CurseForge" => "Addons", "CurseWorlds" => "Worlds", "CurseShaders" => "Mods", "CurseSkins" => "Skins", "Catalog" => "Mods", _ => key };
        bool launcher = IsLauncherPage(key);
        var strip = navButtons.FirstOrDefault()?.Parent;
        strip?.SuspendLayout();
        foreach (var tab in navButtons.OfType<HeaderTab>())
        {
            string navKey = (string)tab.Tag!;
            tab.Text = navKey switch
            {
                "Home" => T("Play", "Oyna"),
                "Settings" => T("General", "Genel"),
                "Updates" => T("What's new", "Yenilikler"),
                "CinnabarMods" => T("Mods", "Modlar"),
                "Mods" when cinnabarMode => T("Shaders", "Shaderlar"),
                _ => NavText(navKey)
            };
            tab.FitText();
            tab.IsActive = navKey == active;
            tab.Visible = launcher == IsLauncherPage(navKey) && navKey switch
            {
                "CinnabarMods" => cinnabarMode,
                "Addons" or "Skins" => !cinnabarMode,
                "MinecraftUsage" => !cinnabarMode && settings.ShowMinecraftUsage,
                _ => true
            };
        }
        strip?.ResumeLayout(true);
        foreach (var (button, edition) in editionButtons) button.Selected = !launcher && edition == CurrentEdition;
        if (updateLauncher != null) updateLauncher.Selected = key == "Updates";
        if (settingsLauncher != null) settingsLauncher.Selected = key is "Settings" or "Logs" or "About";
        topHeader?.Invalidate();
    }

    async Task LoadShellArtAsync()
    {
        string library = Path.Combine(appDataRoot, "Skins", "Library");
        var face = await Task.Run(() => ReadFavoriteFace(library));
        if (IsDisposed) { face?.Dispose(); return; }
        profileFace?.Dispose();
        profileFace = face;
        profileButton?.Invalidate();
        await Task.WhenAll(LauncherArt.LoadAsync(settings.ContentPath), CinnabarArt.LoadAsync(AnyCinnabar));
        if (!IsDisposed) Invalidate(true);
    }

    static Bitmap? ReadFavoriteFace(string library)
    {
        try
        {
            if (new SkinLibrary(library).Read().FirstOrDefault(entry => entry.Favorite) is not { } skin) return null;
            using var stream = new MemoryStream(skin.Png);
            using var texture = new Bitmap(stream);
            int scale = Math.Max(1, texture.Width / 64);
            var face = new Bitmap(8, 8);
            using var graphics = Graphics.FromImage(face);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(texture, new Rectangle(0, 0, 8, 8), new Rectangle(8 * scale, 8 * scale, 8 * scale, 8 * scale), GraphicsUnit.Pixel);
            graphics.DrawImage(texture, new Rectangle(0, 0, 8, 8), new Rectangle(40 * scale, 8 * scale, 8 * scale, 8 * scale), GraphicsUnit.Pixel);
            return face;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    void DrawProfileFace(Graphics graphics, Rectangle area)
    {
        using (var edge = new SolidBrush(Color.FromArgb(10, 10, 10))) graphics.FillRectangle(edge, area);
        var inner = Rectangle.Inflate(area, -1, -1);
        if (profileFace is { } face)
        {
            var state = graphics.Save();
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(face, inner);
            graphics.Restore(state);
            return;
        }
        // Without a favourite skin, show a small face drawn from blocks.
        string[] rows = ["hhhhhhhh", "hhhhhhhh", "hsssssshh", "ssssssss", "swbssbws", "sssnnsss", "ssmmmmss", "ssssssss"];
        float cell = inner.Width / 8f;
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                using var brush = new SolidBrush(rows[y][x] switch
                {
                    'h' => Color.FromArgb(82, 52, 30), 'w' => Color.White, 'b' => Color.FromArgb(52, 110, 60),
                    'n' => Color.FromArgb(176, 122, 88), 'm' => Color.FromArgb(120, 68, 50), _ => Color.FromArgb(206, 152, 114)
                });
                graphics.FillRectangle(brush, inner.X + x * cell, inner.Y + y * cell, cell + .5f, cell + .5f);
            }
    }

    IEnumerable<MenuEntry> ProfileMenu()
    {
        yield return new("Türkçe", "language", () => SetLanguage("TR"), !english);
        yield return new("English", "language", () => SetLanguage("EN"), english);
        yield return new(T("Backups", "Yedekler"), "backup", ShowBackupActions);
        yield return new(T("Minecraft folder", "Minecraft klasörü"), "skin-pack", OpenMinecraftFolder);
        yield return new(T("Setup wizard", "Kurulum sihirbazı"), "sliders", ShowSetupWizard);
    }

    void OpenMinecraftFolder()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo { FileName = Path.GetDirectoryName(modsFolder)!, UseShellExecute = true });
        }
        catch (Exception ex) { ShowThemedPopup(T("Could not open folder", "Klasör açılamadı"), ex.Message); }
    }

    static void PaintCardEdge(Graphics graphics, Rectangle bounds, Color face)
    {
        if (bounds.Width < 4 || bounds.Height < 4) return;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.PixelOffsetMode = PixelOffsetMode.None;
        using var outline = new Pen(Color.FromArgb(11, 11, 11));
        using var rim = new Pen(MixColors(face, Color.White, .10));
        graphics.DrawRectangle(outline, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        graphics.DrawLine(rim, bounds.X + 1, bounds.Y + 1, bounds.Right - 2, bounds.Y + 1);
        graphics.Restore(state);
    }

    // Points down, and up once "open" reaches 1.
    static void DrawChevron(Graphics graphics, float x, float y, Color color, double open = 0)
    {
        float bend = S(2) * (float)(1 - 2 * open);
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1.8f * Ui.Scale) { StartCap = LineCap.Square, EndCap = LineCap.Square };
        graphics.DrawLines(pen, [new PointF(x - S(4), y - bend), new PointF(x, y + bend), new PointF(x + S(4), y - bend)]);
        graphics.Restore(state);
    }

    // Shell controls paint themselves completely and keep their own colours.
    abstract class ShellButton : AnimatedRoundButton
    {
        protected const TextFormatFlags Line = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        protected ShellButton() { ForeColor = Color.FromArgb(242, 242, 242); Margin = Padding.Empty; }
        protected void PaintFocus(Graphics graphics)
        {
            if (FocusAmount <= 0 || !ShowFocusCues) return;
            using var pen = new Pen(Color.FromArgb((int)(220 * FocusAmount), Color.White));
            graphics.DrawRectangle(pen, 2, 2, Width - 5, Height - 5);
        }
    }

    [System.ComponentModel.DesignerCategory("")]
    sealed class RailButton : ShellButton
    {
        static Font CaptionFont => LauncherFont.Shared(7.5f);
        static Font TitleFont => LauncherFont.Shared(9, FontStyle.Bold);
        static Font SmallFont => LauncherFont.Shared(8.5f, FontStyle.Bold);
        internal string Caption = "";
        internal int IconSize = S(28);
        internal bool Chevron, StackedCaption, SmallText;
        internal Color Stripe = Color.Empty;
        internal Action<Graphics, Rectangle>? DrawIcon;
        protected override ClickSound Sound => ClickSound.Tab;
        bool selected, showUpdateBadge;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Selected { get => selected; set { if (selected == value) return; selected = value; AccessibleDescription = value ? "✓" : null; Invalidate(); } }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool ShowUpdateBadge { get => showUpdateBadge; set { showUpdateBadge = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var face = Pressed(Selected ? Color.FromArgb(34, 32, 31) : Blend(RailColor, Color.FromArgb(62, 58, 56), HoverAmount));
            g.Clear(face);
            using (var top = new Pen(Selected ? Color.FromArgb(27, 25, 24) : Color.FromArgb(77, 73, 71))) g.DrawLine(top, 0, 0, Width, 0);
            using (var bottom = new Pen(Color.FromArgb(27, 25, 24))) g.DrawLine(bottom, 0, Height - 2, Width, Height - 2);
            using (var seam = new Pen(Color.FromArgb(9, 9, 9)))
            {
                g.DrawLine(seam, 0, Height - 1, Width, Height - 1);
                g.DrawLine(seam, Width - 1, 0, Width - 1, Height);
            }
            int sink = (int)Math.Round(2 * PressAmount);
            if (sink > 0)
            {
                using var shadow = new SolidBrush(Color.FromArgb(18, 17, 16));
                g.FillRectangle(shadow, 0, 0, Width - 1, sink);
            }
            if (Selected && !Stripe.IsEmpty)
            {
                using var stripe = new SolidBrush(Stripe);
                g.FillRectangle(stripe, 0, 0, S(4), Height - 1);
            }
            int left = SmallText ? S(17) : S(14);
            DrawIcon?.Invoke(g, new Rectangle(left, (Height - 1 - IconSize) / 2 + sink, IconSize, IconSize));
            int text = SmallText ? S(50) : left + IconSize + S(11), width = Width - text - (Chevron ? S(30) : ShowUpdateBadge ? S(34) : S(8));
            if (Caption.Length == 0)
                TextRenderer.DrawText(g, Text, SmallText ? SmallFont : TitleFont, new Rectangle(text, sink, width, Height - 2), ForeColor, Line);
            else
            {
                int middle = (Height - 1) / 2 + sink;
                var caption = new Rectangle(text, StackedCaption ? middle + 1 : middle - S(16), width, S(16));
                var title = new Rectangle(text, StackedCaption ? middle - S(17) : middle - 1, width, S(18));
                TextRenderer.DrawText(g, Caption, CaptionFont, caption, Color.FromArgb(176, 174, 171), Line);
                TextRenderer.DrawText(g, Text, TitleFont, title, ForeColor, Line);
            }
            if (Chevron) DrawChevron(g, Width - S(19), Height / 2f + sink, ForeColor, OpenAmount);
            if (ShowUpdateBadge)
            {
                var badge = new Rectangle(Width - S(32), (Height - S(17)) / 2, S(18), S(17));
                using (var fill = new SolidBrush(Color.FromArgb(196, 48, 48))) g.FillRectangle(fill, badge);
                TextRenderer.DrawText(g, "1", CaptionFont, badge, Color.White, Line | TextFormatFlags.HorizontalCenter);
            }
            PaintFocus(g);
        }
    }

    sealed class RailLink : ShellButton
    {
        public RailLink() => Font = LauncherFont.Create(8);
        protected override ClickSound Sound => ClickSound.Tab;
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? RailColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, (int)Math.Round(PressAmount), Width, Height), Blend(Color.FromArgb(176, 174, 171), Color.White, HoverAmount), Line | TextFormatFlags.HorizontalCenter);
            PaintFocus(e.Graphics);
        }
    }

    sealed class HeaderTab : ShellButton
    {
        bool isActive;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool IsActive { get => isActive; set { isActive = value; AccessibleDescription = value ? "✓" : null; Invalidate(); } }
        protected override ClickSound Sound => ClickSound.Tab;
        public HeaderTab() { Font = LauncherFont.Create(9.5f); Height = S(29); }
        internal void FitText() => Width = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + S(18);
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? FrameColor);
            var color = IsActive ? Color.White : Blend(Color.FromArgb(200, 198, 194), Color.White, HoverAmount);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, (int)Math.Round(2 * PressAmount), Width, Height - S(5)), Pressed(color), Line | TextFormatFlags.HorizontalCenter);
            double amount = IsActive ? 1 : HoverAmount * .45;
            if (amount > 0)
            {
                using var underline = new SolidBrush(Blend(g.GetNearestColor(Parent?.BackColor ?? FrameColor), IsActive ? LightGreen : Color.White, amount));
                g.FillRectangle(underline, S(8), Height - S(3), Width - S(16), S(3));
            }
            PaintFocus(g);
        }
    }

    sealed class WindowButton : ShellButton
    {
        internal string Symbol = "close";
        public WindowButton() { Size = new Size(S(42), S(30)); TabStop = false; Cursor = Cursors.Default; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Pressed(Blend(Parent?.BackColor ?? FrameColor, Symbol == "close" ? Color.FromArgb(196, 43, 43) : Color.FromArgb(58, 56, 55), HoverAmount)));
            using var pen = new Pen(ForeColor);
            int x = (Width - S(10)) / 2, y = (Height - S(10)) / 2;
            switch (Symbol)
            {
                case "minimize": g.DrawLine(pen, x, y + S(5), x + S(9), y + S(5)); break;
                case "maximize" when FindForm()?.WindowState == FormWindowState.Maximized:
                    g.DrawRectangle(pen, x, y + 2, S(7), S(7));
                    g.DrawLines(pen, [new Point(x + 2, y + 2), new(x + 2, y), new(x + 2 + S(7), y), new(x + 2 + S(7), y + S(7)), new(x + S(7), y + S(7))]);
                    break;
                case "maximize": g.DrawRectangle(pen, x, y, S(9), S(9)); break;
                default:
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLine(pen, x, y, x + S(9), y + S(9)); g.DrawLine(pen, x + S(9), y, x, y + S(9));
                    break;
            }
        }
    }

    // The boxes left and right of the PLAY button.
    sealed class DockButton : ShellButton
    {
        internal static readonly Color Face = Color.FromArgb(47, 47, 47);
        static Font CaptionFont => LauncherFont.Shared(8);
        static Font TitleFont => LauncherFont.Shared(9, FontStyle.Bold);
        internal string Caption = "";
        internal bool Chevron;
        // Only shows something: the mouse passes through, so it never lights up, sinks or clicks.
        internal bool IsLabel;
        internal Color Stripe = Color.Empty;
        internal Action<Graphics, Rectangle>? DrawIcon;
        protected override void WndProc(ref Message message)
        {
            if (IsLabel && message.Msg == 0x0084 /* WM_NCHITTEST */) { message.Result = -1; return; }
            base.WndProc(ref message);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? FrameColor);
            var face = Pressed(Blend(Face, Color.FromArgb(60, 60, 60), HoverAmount));
            var ink = Enabled ? ForeColor : Blend(face, ForeColor, .45);
            int sink = PressDepth;
            PaintBevel(g, new Rectangle(0, sink, Width, Height - sink), face, S(4) - sink);
            if (!Stripe.IsEmpty)
            {
                using var stripe = new SolidBrush(Stripe);
                g.FillRectangle(stripe, 1, 1 + sink, S(4), Height - S(6));
            }
            int middle = (Height - S(4)) / 2 + sink, icon = Math.Min(S(28), Height - S(16));
            if (Text.Length == 0)
            {
                icon = Math.Min(S(32), Height - S(10));
                DrawIcon?.Invoke(g, new Rectangle((Width - icon) / 2, middle - icon / 2, icon, icon));
                PaintFocus(g);
                return;
            }
            // A box without room for both keeps the text.
            bool showIcon = Width >= S(136);
            if (showIcon) DrawIcon?.Invoke(g, new Rectangle(S(12), middle - icon / 2, icon, icon));
            int left = showIcon ? S(12) + icon + S(9) : S(12), width = Width - left - (Chevron ? S(24) : S(8));
            TextRenderer.DrawText(g, Text, TitleFont, new Rectangle(left, middle - S(17), width, S(18)), ink, Line);
            TextRenderer.DrawText(g, Caption, CaptionFont, new Rectangle(left, middle, width, S(16)), Blend(face, ink, .68), Line);
            if (Chevron) DrawChevron(g, Width - S(15), middle, ink, OpenAmount);
            PaintFocus(g);
        }
    }

    sealed class PlayButton : ShellButton
    {
        Font? font;
        FontFamily? family;
        (string Text, Size Area) measured;
        RectangleF ink;
        internal float TextSize = 27;
        protected override ClickSound Sound => ClickSound.Launch;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            // Transparent-looking corners: the art behind the upper half is painted by the parent.
            if (Parent is HeroPanel hero) hero.PaintBehind(g, Bounds);
            else g.Clear(Parent?.BackColor ?? FrameColor);
            var face = Enabled ? Pressed(Blend(PlayGreen, Color.FromArgb(76, 159, 51), HoverAmount)) : Color.FromArgb(70, 84, 64);
            int sink = PressDepth;
            PaintBevel(g, new Rectangle(0, sink, Width, Height - sink), face, S(5) - sink);
            // Centred by what is really drawn, and smaller when a long word or the dots of Turkish capitals would crowd the button.
            if (font == null || family != LauncherArt.Pixel || measured != (Text, Size))
            {
                family = LauncherArt.Pixel;
                measured = (Text, Size);
                Fit(TextSize * Ui.Scale);
                float room = Math.Min((Height - S(5)) * .62f / Math.Max(1, ink.Height), Width * .74f / Math.Max(1, ink.Width));
                if (room < 1) Fit(TextSize * Ui.Scale * room);
            }
            float middle = (Height - S(5)) / 2f + sink + Math.Max(0, TextSize - 15) * Ui.Scale / 7;
            DrawPixelText(g, Text, font!, new RectangleF((Width - ink.Width) / 2 - ink.X, (float)Math.Round(middle - ink.Height / 2 - ink.Y), Width, Height), Enabled ? Color.White : Color.FromArgb(214, 220, 210), 2, StringAlignment.Near);
            PaintFocus(g);
        }
        void Fit(float size)
        {
            font?.Dispose();
            font = LauncherArt.PixelFont(size);
            using var outline = new GraphicsPath();
            if (Text.Length > 0) outline.AddString(Text, font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
            ink = outline.GetBounds();
        }
        protected override void Dispose(bool disposing) { if (disposing) font?.Dispose(); base.Dispose(disposing); }
    }

    static void DrawPixelText(Graphics graphics, string text, Font font, RectangleF area, Color color, int shadow, StringAlignment align = StringAlignment.Center)
    {
        var state = graphics.Save();
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var format = new StringFormat(StringFormat.GenericTypographic)
        { Alignment = align, LineAlignment = align, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
        if (shadow > 0)
        {
            using var dark = new SolidBrush(Color.FromArgb(130, 0, 0, 0));
            graphics.DrawString(text, font, dark, new RectangleF(area.X, area.Y + shadow, area.Width, area.Height), format);
        }
        using var brush = new SolidBrush(color);
        graphics.DrawString(text, font, brush, area, format);
        graphics.Restore(state);
    }
}
