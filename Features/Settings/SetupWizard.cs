using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

namespace KoklukBedrockModloader;

// The setup wizard: key art with the step title on top, an experience bar as progress, one page per step and a footer.
public sealed partial class MainForm
{
    static string NormalizeLocalName(string? name) => string.Concat((name ?? "").EnumerateRunes()
        .Where(rune => !Rune.IsControl(rune) && Rune.GetUnicodeCategory(rune) != System.Globalization.UnicodeCategory.Format)
        .Take(24).Select(rune => rune.ToString())).Trim();

    PopupToggle MakeShineToggle() => new(Accent, SurfaceAlt)
    {
        Text = T("Button glow", "Düğme parlaması"),
        Checked = settings.ShinyHomeIcons, Dock = DockStyle.Fill, Cursor = Cursors.Hand
    };

    PopupToggle MakeAnimationToggle(bool advanced) => new(Accent, SurfaceAlt)
    {
        Text = advanced ? T("Advanced animations", "Gelişmiş animasyonlar") : T("Interface animations", "Arayüz animasyonları"),
        Checked = advanced ? settings.AdvancedAnimationsEnabled : settings.AnimationsEnabled,
        Dock = DockStyle.Fill, Cursor = Cursors.Hand
    };

    void ShowSetupWizard() => ShowSetupWizard(beforeLauncher: false);

    void ShowSetupWizard(bool beforeLauncher)
    {
        bool originalEnglish = english;
        PopupToggle[] choices = [];
        using var popup = new RoundedPopupForm(Accent)
        {
            Text = "BedrockLoader", StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = beforeLauncher,
            Bounds = beforeLauncher ? settings.WindowMaximized ? Screen.FromPoint(Cursor.Position).WorkingArea : Bounds : RectangleToScreen(ClientRectangle), AnimateEntrance = false,
            TrackPopupProximity = shell => TrackProximity(shell, () => choices.Length > 0 && choices[0].Checked),
            BackColor = Surface, ForeColor = TextColor, Icon = Icon
        };
        var wizard = new WizardView(this) { Dock = DockStyle.Fill, Tag = "page" };
        wizard.Finished = accepted => popup.DialogResult = accepted ? DialogResult.OK : DialogResult.Cancel;
        wizard.Built = () => { choices = wizard.Customization; popup.AcceptButton = wizard.Next; popup.CancelButton = wizard.Skip; RecolorTree(popup); };
        popup.Controls.Add(wizard);
        wizard.Build();
        popup.Shown += (_, _) => wizard.Next?.Focus();
        var result = beforeLauncher ? popup.ShowDialog() : popup.ShowDialog(this);
        if (result != DialogResult.OK)
        {
            english = originalEnglish;
            AnimatedRoundButton.AnimationsEnabled = settings.AnimationsEnabled;
            AnimatedRoundButton.AdvancedAnimationsEnabled = settings.AdvancedAnimationsEnabled;
            clickSoundsEnabled = settings.ClickSounds;
            ApplyTheme();
            return;
        }
        wizard.Apply();
        settings.Language = english ? "EN" : "TR";
        settings.IntroSeen = true;
        SaveSettings();
        RefreshDiscordOptions();
        BuildShellRefresh();
    }

    sealed class WizardView : Panel
    {
        readonly MainForm owner;
        // Kept outside the controls, so changing the language can rebuild every page without losing a choice.
        string localName;
        string iconSymbol;
        DiscordOptions discord;
        Action applyCustomization = () => { };
        int page;

        Panel[] pages = [];
        WizardStep[] steps = [];
        WizardBanner? banner;
        Action refreshSummary = () => { };
        AnimatedRoundButton? back;
        internal PopupToggle[] Customization = [];
        internal PlayButton? Next;
        internal AnimatedRoundButton? Skip;
        internal Action<bool>? Finished;
        internal Action? Built;

        public WizardView(MainForm owner)
        {
            this.owner = owner;
            localName = owner.settings.LocalName;
            iconSymbol = AppIconSymbols.Contains(owner.settings.AppIconSymbol) ? owner.settings.AppIconSymbol : AppIconSymbols[0];
            discord = owner.settings.Discord ?? new DiscordOptions();
            DoubleBuffered = true;
            Margin = Padding.Empty;
            _ = RefreshArtAsync();
        }

        async Task RefreshArtAsync()
        {
            await LauncherArt.LoadAsync(owner.settings.ContentPath);
            if (IsDisposed) return;
            banner?.Invalidate();
            Next?.Invalidate();
            refreshSummary();
        }

        internal void Apply()
        {
            applyCustomization();
            owner.settings.LocalName = NormalizeLocalName(localName);
            owner.settings.AppIconSymbol = iconSymbol;
            owner.settings.Discord = discord;
        }

        internal void Build()
        {
            var kept = Customization.Select(choice => choice.Checked).ToArray();
            SuspendLayout();
            foreach (Control control in Controls.Cast<Control>().ToArray()) control.Dispose();

            Customization = owner.MakeCustomizationChoices(out applyCustomization, previewMotion: true, styled: true, includeMinecraftUsage: true);
            for (int i = 0; i < kept.Length; i++) Customization[i].Checked = kept[i];

            banner = new WizardBanner(owner);
            string[] names = [owner.T("Welcome", "Hoş geldin"), owner.T("Profile", "Profil"), owner.T("Look and sound", "Görünüm ve ses"), "Discord", owner.T("Ready", "Hazır")];
            string[] icons = ["Home", "Skins", "sliders", "discord", "check-mark"];
            steps = names.Select((name, index) => new WizardStep { Text = name, Symbol = icons[index], AccessibleName = $"{index + 1}. {name}" }).ToArray();
            for (int i = 0; i < steps.Length; i++)
            {
                int target = i;
                steps[i].Click += (_, _) => GoTo(target);
            }
            pages = [BuildWelcome(), BuildProfile(), BuildLook(), BuildDiscord(), BuildReady()];

            var footer = new Panel { Tag = "shell", Margin = Padding.Empty };
            Skip = owner.MakeButton(owner.T("Skip", "Atla"), () => Finished?.Invoke(false), 110);
            back = owner.MakeButton(owner.T("Back", "Geri"), () => GoTo(page - 1), 110);
            Next = new PlayButton { TextSize = 13 };
            Next.Click += (_, _) => { if (page < pages.Length - 1) GoTo(page + 1); else Finished?.Invoke(true); };
            footer.Controls.AddRange([Skip, back, Next]);
            footer.Resize += (_, _) =>
            {
                int middle = footer.ClientSize.Height / 2;
                Skip.SetBounds(S(16), middle - S(21), S(120), S(42));
                Next.SetBounds(footer.ClientSize.Width - S(16) - S(150), middle - S(21), S(150), S(42));
                back.SetBounds(Next.Left - S(10) - S(120), middle - S(21), S(120), S(42));
            };
            footer.Paint += (_, e) => { using var line = new Pen(Color.FromArgb(9, 9, 9)); e.Graphics.DrawLine(line, 0, 0, footer.Width, 0); };

            Controls.Add(banner);
            Controls.AddRange([.. steps]);
            Controls.AddRange([.. pages]);
            Controls.Add(footer);
            this.footer = footer;
            ResumeLayout(false);
            Arrange();
            Built?.Invoke();
            GoTo(page);
        }

        Panel? footer;

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (footer != null) Arrange(); }

        void Arrange()
        {
            int width = ClientSize.Width, height = ClientSize.Height;
            if (width < S(100) || height < S(100) || banner == null || footer == null) return;
            int art = Math.Clamp(height * 27 / 100, S(128), S(230)), top = art;
            banner.SetBounds(0, 0, width, art);
            for (int i = 0; i < steps.Length; i++)
            {
                int left = width * i / steps.Length;
                steps[i].SetBounds(left, top, width * (i + 1) / steps.Length - left, S(48));
            }
            top += S(48);
            footer.SetBounds(0, height - S(64), width, S(64));
            int content = Math.Min(S(860), width - S(40));
            foreach (var panel in pages) panel.SetBounds((width - content) / 2, top + S(14), content, Math.Max(0, footer.Top - top - S(24)));
        }

        void GoTo(int target)
        {
            page = Math.Clamp(target, 0, pages.Length - 1);
            if (page == pages.Length - 1) refreshSummary();
            pages[page].Visible = true;
            for (int i = 0; i < pages.Length; i++)
            {
                if (i != page) pages[i].Visible = false;
                steps[i].SetState(filled: i <= page, current: i == page);
            }
            back!.Enabled = page > 0;
            Next!.Text = page == pages.Length - 1 ? owner.T("FINISH", "BİTİR") : owner.T("NEXT", "İLERİ");
            Next.AccessibleName = page == pages.Length - 1 ? owner.T("Finish", "Bitir") : owner.T("Next", "İleri");
            var (title, text) = page switch
            {
                0 => (owner.T("Welcome", "Hoş geldin"), owner.T("Set up BedrockLoader in five short steps. You can change everything later in Settings.",
                    "BedrockLoader’ı beş kısa adımda hazırla. Hepsini sonradan Ayarlar’dan değiştirebilirsin.")),
                1 => (owner.T("Your profile", "Profilin"), owner.T("Your name greets you on the Play page. It stays on this PC unless you share it on Discord.",
                    "Adın Oyna sayfasında seni karşılar. Discord’da paylaşmadığın sürece bu bilgisayarda kalır.")),
                2 => (owner.T("Look and sound", "Görünüm ve ses"), owner.T("Changes to motion and sound can be tried right away on this page.",
                    "Animasyon ve ses seçimlerini bu sayfada hemen deneyebilirsin.")),
                3 => ("Discord", owner.T("Choose what your friends see on Discord while you play.", "Oynarken arkadaşlarının Discord’da ne göreceğini seç.")),
                _ => (owner.T("All set", "Her şey hazır"), owner.T("A last look before you start.", "Başlamadan önce son bir bakış."))
            };
            banner!.Show(title.ToUpper(CultureInfo.GetCultureInfo(owner.english ? "en-US" : "tr-TR")), text,
                owner.T($"STEP {page + 1} / {pages.Length}", $"ADIM {page + 1} / {pages.Length}"));
        }

        static Panel MakePage() => new() { Tag = "page", Margin = Padding.Empty, Visible = false };

        Label Heading(string text)
        {
            var label = owner.WrappedText(text, 11, true);
            label.Dock = DockStyle.None;
            return label;
        }

        Panel BuildWelcome()
        {
            var panel = MakePage();
            var heading = Heading("Dil / Language");
            var turkish = new WizardCard { Text = "Türkçe", Detail = "Launcher Türkçe olsun", Badge = "TR", Selected = !owner.english };
            var english = new WizardCard { Text = "English", Detail = "Use the launcher in English", Badge = "EN", Selected = owner.english };
            // The clicked card is rebuilt too, so wait until its click has finished.
            turkish.Click += (_, _) => BeginInvoke(() => ChangeLanguage(false));
            english.Click += (_, _) => BeginInvoke(() => ChangeLanguage(true));
            var features = new InfoList(owner,
            [
                new("play", owner.T("Play", "Oyna"), owner.T("Start Minecraft or Cinnabar and switch between game versions.", "Minecraft’ı veya Cinnabar’ı başlat, oyun sürümleri arasında geç.")),
                new("Addons", owner.T("Packs and worlds", "Paketler ve dünyalar"), owner.T("Browse CurseForge with photos and install with one button.", "CurseForge’a fotoğraflarla göz at, tek düğmeyle kur.")),
                new("Mods", owner.T("Mods and skins", "Modlar ve skinler"), owner.T("Keep your mods and skins in one library.", "Modlarını ve skinlerini tek kütüphanede tut.")),
                new("backup", owner.T("Backups", "Yedekler"), owner.T("Back up your worlds, packs and settings.", "Dünyalarını, paketlerini ve ayarlarını yedekle."))
            ]) { Columns = 2 };
            panel.Controls.AddRange([heading, turkish, english, features]);
            panel.Resize += (_, _) =>
            {
                int width = panel.ClientSize.Width, half = (width - S(12)) / 2;
                heading.SetBounds(0, 0, width, S(24));
                turkish.SetBounds(0, S(28), half, S(64));
                english.SetBounds(half + S(12), S(28), width - half - S(12), S(64));
                features.SetBounds(0, S(106), width, features.MeasureHeight(width));
            };
            return panel;
        }

        void ChangeLanguage(bool value)
        {
            if (IsDisposed || owner.english == value) return;
            owner.english = value;
            Build();
        }

        Panel BuildProfile()
        {
            var panel = MakePage();
            var nameHeading = Heading(owner.T("Your name", "Adın"));
            var name = owner.MakeTextBox(localName);
            name.MaxLength = 48;
            name.AccessibleName = name.PlaceholderText = owner.T("Optional", "İsteğe bağlı");
            var field = owner.WrapPopupInput(name);
            var greeting = owner.WrappedText("", 10);
            greeting.Dock = DockStyle.None;
            void Greet()
            {
                string clean = NormalizeLocalName(localName);
                greeting.Text = clean.Length == 0 ? owner.T("The Play page will say “Hello”.", "Oyna sayfasında “Merhaba” yazacak.")
                    : owner.T($"The Play page will say “Hello, {clean}”.", $"Oyna sayfasında “Merhaba, {clean}” yazacak.");
            }
            name.TextChanged += (_, _) => { localName = name.Text; Greet(); };
            Greet();

            var iconHeading = Heading(owner.T("Taskbar icon", "Görev çubuğu simgesi"));
            var cards = new[] { ("wolf", owner.T("Fox", "Tilki")), ("game", owner.T("Controller", "Oyun kumandası")) }.Select(item =>
            {
                Bitmap? image = null;
                var card = new WizardCard { Text = item.Item2, Detail = owner.T("Taskbar and shortcuts", "Görev çubuğu ve kısayollar"), Tag = item.Item1, Selected = iconSymbol == item.Item1 };
                card.DrawIcon = (g, area) =>
                {
                    image ??= RenderAppIcon(item.Item1, Color.White);
                    g.DrawImage(image, area);
                };
                card.Disposed += (_, _) => image?.Dispose();
                return card;
            }).ToArray();
            foreach (var card in cards)
                card.Click += (_, _) =>
                {
                    iconSymbol = (string)card.Tag!;
                    foreach (var other in cards) other.Selected = other == card;
                };

            panel.Controls.AddRange([nameHeading, field, greeting, iconHeading, .. cards]);
            panel.Resize += (_, _) =>
            {
                int width = panel.ClientSize.Width, half = (width - S(12)) / 2;
                nameHeading.SetBounds(0, 0, width, S(24));
                field.SetBounds(0, S(28), half, S(38));
                greeting.SetBounds(half + S(12), S(36), width - half - S(12), S(24));
                iconHeading.SetBounds(0, S(82), width, S(24));
                cards[0].SetBounds(0, S(110), half, S(64));
                cards[1].SetBounds(half + S(12), S(110), width - half - S(12), S(64));
            };
            return panel;
        }

        Panel BuildLook()
        {
            var panel = MakePage();
            var grid = BuildChoiceGrid(Customization, 2);
            grid.Dock = DockStyle.None;
            grid.Tag = "page";
            foreach (var choice in Customization) choice.Margin = new Padding(Array.IndexOf(Customization, choice) % 2 == 0 ? 0 : S(6), S(3), Array.IndexOf(Customization, choice) % 2 == 0 ? S(6) : 0, S(3));
            var hint = owner.WrappedText("", 9);
            hint.Dock = DockStyle.None;
            string idle = owner.T("Point at an option to see what it does.", "Ne işe yaradığını görmek için bir seçeneğin üstüne gel.");
            hint.Text = idle;
            foreach (var choice in Customization)
            {
                choice.MouseEnter += (_, _) => hint.Text = choice.AccessibleDescription;
                choice.MouseLeave += (_, _) => hint.Text = idle;
                choice.Enter += (_, _) => hint.Text = choice.AccessibleDescription;
            }
            panel.Controls.AddRange([grid, hint]);
            panel.Resize += (_, _) =>
            {
                int rows = (Customization.Length + 1) / 2, row = Math.Clamp((panel.ClientSize.Height - S(30)) / rows, S(38), S(54));
                grid.SetBounds(0, 0, panel.ClientSize.Width, row * rows);
                hint.SetBounds(2, grid.Bottom + S(6), panel.ClientSize.Width - S(4), S(22));
            };
            return panel;
        }

        Panel BuildDiscord()
        {
            var panel = MakePage();
            // The toggles start from the saved settings, so show the choices made before a language change instead.
            var saved = owner.settings.Discord;
            owner.settings.Discord = discord;
            PopupToggle[] toggles;
            Func<DiscordOptions> read;
            try { toggles = owner.MakeDiscordChoices(out read); }
            finally { owner.settings.Discord = saved!; }
            var grid = BuildChoiceGrid(toggles, 1);
            grid.Dock = DockStyle.None;
            grid.Tag = "page";
            var preview = new DiscordPreview(owner);
            void Refresh() { discord = read(); preview.Show(discord, NormalizeLocalName(localName)); }
            foreach (var toggle in toggles) toggle.CheckedChanged += (_, _) => Refresh();
            panel.VisibleChanged += (_, _) => { if (panel.Visible) Refresh(); };
            Refresh();
            panel.Controls.AddRange([grid, preview]);
            panel.Resize += (_, _) =>
            {
                int width = panel.ClientSize.Width, half = (width - S(16)) / 2, row = Math.Clamp(panel.ClientSize.Height / toggles.Length, S(38), S(54));
                grid.SetBounds(0, 0, half, row * toggles.Length);
                preview.SetBounds(half + S(16), 2, width - half - S(16), Math.Max(S(150), row * toggles.Length - 5));
            };
            return panel;
        }

        Panel BuildReady()
        {
            var panel = MakePage();
            var summary = new InfoList(owner, []) { Columns = 2 };
            void Fit() { int width = panel.ClientSize.Width; if (width > S(100)) summary.SetBounds(0, 0, width, summary.MeasureHeight(width)); }
            refreshSummary = () =>
            {
                if (summary.IsDisposed) return;
                var warning = Color.FromArgb(227, 168, 50);
                bool game = MinecraftInstallation.IsInstalled(owner.settings.ContentPath), key = owner.ReadCurseKey().Length > 0;
                string name = NormalizeLocalName(localName), on = owner.T("On", "Açık"), off = owner.T("Off", "Kapalı");
                summary.SetRows(
                [
                    game ? new("check-mark", "Minecraft", LauncherArt.GameVersion is { } version ? owner.T($"Found, version {version}.", $"Bulundu, sürüm {version}.") : owner.T("Found on this PC.", "Bu bilgisayarda bulundu."))
                        : new("download", "Minecraft", owner.T("Not found. The button on the Play page opens the store.", "Bulunamadı. Oyna sayfasındaki düğme mağazayı açar."), warning),
                    key ? new("check-mark", "CurseForge", owner.T("API key is ready, packs can be browsed.", "API anahtarı hazır, paketlere göz atabilirsin."))
                        : new("download", "CurseForge", owner.T("Add your API key on the Play page to browse packs.", "Paketlere göz atmak için Oyna sayfasından API anahtarını ekle."), warning),
                    new("Skins", owner.T("Profile", "Profil"), name.Length > 0 ? name : owner.T("No name", "Ad yok")),
                    new("language", owner.T("Language", "Dil"), owner.english ? "English" : "Türkçe"),
                    new("sound", owner.T("Click sounds", "Tıklama sesleri"), Customization[3].Checked ? on : off),
                    new("discord", "Discord", discord.Enabled ? on : off)
                ]);
                Fit();
            };
            panel.Controls.Add(summary);
            panel.Resize += (_, _) => Fit();
            return panel;
        }
    }

    [System.ComponentModel.DesignerCategory("")]
    sealed class WizardBanner : Panel
    {
        readonly MainForm owner;
        readonly Font textFont = LauncherFont.Create(10.5f);
        Bitmap? scene;
        (Size Size, bool Game) sceneKey;
        string title = "", text = "", step = "";
        internal bool ShowMark;
        Bitmap? mark;

        public WizardBanner(MainForm owner)
        {
            this.owner = owner;
            Margin = Padding.Empty;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal void Show(string title, string text, string step)
        {
            this.title = title; this.text = text; this.step = step;
            AccessibleName = $"{title}. {text}";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Width < S(10) || Height < S(10)) return;
            var key = (Size, LauncherArt.Hero != null);
            if (scene == null || sceneKey != key)
            {
                scene?.Dispose();
                scene = LauncherArt.Hero is { } art ? LauncherArt.Cover(art, Width, Height, .80f) : LauncherArt.DrawnHero(Width, Height);
                using var shade = Graphics.FromImage(scene);
                using var dark = new LinearGradientBrush(new Rectangle(0, 0, Width, Height + 1), Color.FromArgb(90, 0, 0, 0), Color.FromArgb(205, 0, 0, 0), 90f);
                shade.FillRectangle(dark, 0, 0, Width, Height);
                sceneKey = key;
            }
            g.DrawImageUnscaled(scene, 0, 0);
            if (ShowMark && Width > S(860))
            {
                mark ??= RenderAppIcon("wolf", Color.White, S(112));
                g.DrawImageUnscaled(mark, S(28), (Height - mark.Height) / 2);
            }
            using var small = LauncherArt.PixelFont(13 * Ui.Scale);
            using var large = LauncherArt.PixelFont(Math.Clamp(Height * .24f, S(30), S(46)));
            // Leaves room for the dots above and the tails below Turkish capitals.
            float size = large.Size, top = Math.Max(S(4), (Height - S(41) - size * 2.15f) / 2);
            DrawPixelText(g, step, small, new RectangleF(0, top - 2, Width, S(20)), LightGreen, 1);
            DrawPixelText(g, title, large, new RectangleF(0, top + S(18) + size * .38f, Width, size * 1.5f), Color.White, S(3));
            TextRenderer.DrawText(g, text, textFont, new Rectangle(S(24), (int)(top + S(21) + size * 2.15f), Width - S(48), S(44)), Color.FromArgb(228, 226, 223),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { scene?.Dispose(); mark?.Dispose(); textFont.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // One part of the experience bar with its name below. Finished steps stay filled.
    sealed class WizardStep : ShellButton
    {
        internal string Symbol = "Home";
        bool filled, current;
        double fill;
        protected override ClickSound Sound => ClickSound.Tab;
        public WizardStep() => Font = LauncherFont.Create(9.5f, FontStyle.Bold);

        internal void SetState(bool filled, bool current)
        {
            this.filled = filled; this.current = current;
            AccessibleDescription = current ? "✓" : null;
            if (!IsHandleCreated || ReducedMotion) fill = filled ? 1 : 0;
            Animate();
            Invalidate();
        }

        protected override bool AdvanceExtraMotion(double factor)
        {
            fill = Approach(fill, filled ? 1 : 0, factor * .6);
            return fill != (filled ? 1 : 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(FrameColor);
            using (var edge = new SolidBrush(Color.FromArgb(8, 8, 8))) g.FillRectangle(edge, 0, 0, Width, S(10));
            using (var empty = new SolidBrush(Color.FromArgb(48, 56, 44))) g.FillRectangle(empty, 1, 2, Width - 2, S(6));
            int length = (int)Math.Round((Width - 2) * fill);
            if (length > 0)
            {
                using var bar = new SolidBrush(LightGreen);
                using var shine = new SolidBrush(Color.FromArgb(178, 232, 142));
                g.FillRectangle(bar, 1, 2, length, S(6));
                g.FillRectangle(shine, 1, 2, length, 2);
            }
            using (var notch = new Pen(Color.FromArgb(8, 8, 8)))
                for (int i = 1; i < 4; i++) g.DrawLine(notch, Width * i / 4, 2, Width * i / 4, S(7));
            var ink = current ? Color.White : Blend(Color.FromArgb(filled ? 190 : 140, filled ? 188 : 138, filled ? 184 : 135), Color.White, HoverAmount);
            int sink = (int)Math.Round(2 * PressAmount);
            int text = Math.Min(Width - S(40), TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + 2);
            int left = Math.Max(S(8), (Width - text - S(26)) / 2);
            SoftIcons.Draw(g, Symbol, new RectangleF(left, S(20) + sink, S(18), S(18)), current ? LightGreen : ink, true);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left + S(26), S(12) + sink, text, S(34)), ink, Line);
            PaintFocus(g);
        }
    }

    sealed class WizardCard : ShellButton
    {
        static Font TitleFont => LauncherFont.Shared(11, FontStyle.Bold);
        static Font DetailFont => LauncherFont.Shared(9);
        internal string Detail = "", Badge = "";
        internal Action<Graphics, Rectangle>? DrawIcon;
        bool selected;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Selected { get => selected; set { selected = value; AccessibleDescription = value ? "✓" : null; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? FrameColor);
            int sink = PressDepth, middle = (Height - S(4)) / 2 + sink;
            var face = Pressed(Blend(Selected ? Color.FromArgb(46, 62, 40) : Color.FromArgb(47, 46, 45), Color.White, HoverAmount * .06));
            PaintBevel(g, new Rectangle(0, sink, Width, Height - sink), face, S(4) - sink);
            if (Selected)
            {
                using var edge = new Pen(LightGreen, 2);
                g.DrawRectangle(edge, 2, 2 + sink, Width - S(4), Height - S(8));
                SoftIcons.Draw(g, "check-mark", new RectangleF(Width - S(38), middle - S(11), S(22), S(22)), LightGreen);
            }
            var icon = new Rectangle(S(16), middle - S(18), S(36), S(36));
            if (DrawIcon != null) DrawIcon(g, icon);
            else
            {
                using var font = LauncherArt.PixelFont(18 * Ui.Scale);
                DrawPixelText(g, Badge, font, icon, Color.White, 2);
            }
            int width = Width - S(66) - S(46);
            TextRenderer.DrawText(g, Text, TitleFont, new Rectangle(S(66), middle - S(21), width, S(22)), ForeColor, Line);
            TextRenderer.DrawText(g, Detail, DetailFont, new Rectangle(S(66), middle + 1, width, S(18)), Color.FromArgb(176, 174, 171), Line);
            PaintFocus(g);
        }
    }

    // An example of the activity card on Discord, updated by the switches next to it.
    sealed class DiscordPreview : Control
    {
        readonly MainForm owner;
        readonly Font smallFont = LauncherFont.Create(9), nameFont = LauncherFont.Create(11, FontStyle.Bold), textFont = LauncherFont.Create(9.5f);
        readonly Bitmap logo;
        string[] lines = [];
        bool active;

        public DiscordPreview(MainForm owner)
        {
            this.owner = owner;
            logo = RenderAppIcon("wolf", Color.White, 96);
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal void Show(DiscordOptions options, string name)
        {
            active = options.Enabled;
            var state = new[] { options.ShowGameState ? ActivityText(GameActivity.World, owner.english)! : "", name }.Where(part => part.Length > 0);
            lines = active ? [.. new[]
            {
                options.ShowVersion ? $"Minecraft {LauncherArt.GameVersion ?? "1.26"}" : "Minecraft", string.Join(" · ", state),
                options.ShowTime ? owner.T("12:34 elapsed", "12:34 geçti") : ""
            }.Where(line => line.Length > 0)] : [owner.T("Nothing is shown on Discord.", "Discord’da hiçbir şey görünmez.")];
            AccessibleName = owner.T("Example on Discord", "Discord’da örnek görünüm") + ": " + string.Join(", ", lines);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var face = MixColors(owner.Surface, owner.SurfaceAlt, .48);
            g.Clear(face);
            PaintCardEdge(g, ClientRectangle, face);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, owner.T("Example on Discord", "Discord’da örnek görünüm"), smallFont, new Rectangle(S(16), S(14), Width - S(32), S(18)), owner.Muted, flags);
            int top = Math.Max(S(40), (Height - S(72)) / 2 + S(8));
            using (var tile = new SolidBrush(active ? Color.FromArgb(88, 101, 242) : Color.FromArgb(62, 60, 58))) g.FillRectangle(tile, S(16), top, S(72), S(72));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(logo, S(24), top + S(8), S(56), S(56));
            int left = S(102), width = Width - left - S(14), line = top - 2;
            TextRenderer.DrawText(g, "BedrockLoader", nameFont, new Rectangle(left, line, width, S(22)), active ? owner.TextColor : owner.Muted, flags);
            line += S(23);
            foreach (string text in lines)
            {
                TextRenderer.DrawText(g, text, textFont, new Rectangle(left, line, width, S(19)), owner.Muted, flags);
                line += S(18);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { smallFont.Dispose(); nameFont.Dispose(); textFont.Dispose(); logo.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
