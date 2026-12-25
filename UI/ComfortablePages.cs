using System.Drawing.Drawing2D;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    string? lastHomeGreeting;

    string HomeGreeting(DateTime localTime)
    {
        // The time of day or the day of the week, always followed by the player's name.
        string day = (english
            ? new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" }
            : ["pazarlar", "pazartesiler", "salılar", "çarşambalar", "perşembeler", "cumalar", "cumartesiler"])[(int)localTime.DayOfWeek];
        List<string> choices = localTime.Hour switch
        {
            >= 5 and < 12 => [T("Good morning", "Günaydın"), T("Have a nice morning", "Hayırlı sabahlar")],
            >= 12 and < 15 => [T("Good afternoon", "İyi öğlenler"), T("Have a nice day", "Tünaydın")],
            >= 15 and < 18 => [T("Good afternoon", "İyi günler"), T("Have a nice afternoon", "Hayırlı günler")],
            >= 18 and < 23 => [T("Good evening", "İyi akşamlar"), T("Have a nice evening", "Hayırlı akşamlar")],
            _ => [T("Good night", "İyi geceler"), T("Have a nice night", "Hayırlı geceler")]
        };
        choices.Add(T($"Happy {day}", $"Hayırlı {day}"));
        choices.Remove(lastHomeGreeting ?? "");
        lastHomeGreeting = choices[Random.Shared.Next(choices.Count)];
        return $"{lastHomeGreeting} {NormalizeLocalName(settings.LocalName)}".TrimEnd();
    }

    Label WrappedText(string text, float size = 10, bool bold = false) => new()
    {
        Text = text, AutoSize = false, Dock = DockStyle.Top, Height = S(23),
        Font = LauncherFont.Create(size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = TextColor, BackColor = Color.Transparent
    };

    void TrackProximity(Control shell, Func<bool>? isEnabled = null)
    {
        var tracker = new System.Windows.Forms.Timer { Interval = 33 };
        var glowing = new HashSet<AnimatedRoundButton>();
        (Point Cursor, Rectangle Bounds, string Page, bool Cinnabar, bool Active)? previous = null;
        void FindNearby(Control parent, Point cursor, HashSet<AnimatedRoundButton> result)
        {
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible || !child.IsHandleCreated) continue;
                var region = child.RectangleToScreen(child.ClientRectangle);
                region.Inflate(S(48), S(48));
                if (!region.Contains(cursor)) continue;
                if (child is AnimatedRoundButton button)
                {
                    if (button is ShellButton) continue;
                    result.Add(button);
                    button.SetProximityShine(button.PointToClient(cursor), true);
                }
                else if (child.HasChildren) FindNearby(child, cursor, result);
            }
        }
        tracker.Tick += (_, _) =>
        {
            var cursor = Cursor.Position;
            var window = shell.FindForm();
            bool active = (isEnabled?.Invoke() ?? settings.ShinyHomeIcons) &&
                window is { ContainsFocus: true } && window.WindowState != FormWindowState.Minimized;
            var state = (cursor, window?.Bounds ?? Bounds, currentPage, cinnabarMode, active);
            if (previous == state) return;
            previous = state;
            var nearby = new HashSet<AnimatedRoundButton>();
            if (active) FindNearby(shell, cursor, nearby);
            foreach (var button in glowing)
                if (!button.IsDisposed && !nearby.Contains(button)) button.SetProximityShine(Point.Empty, false);
            glowing = nearby;
        };
        shell.VisibleChanged += (_, _) =>
        {
            previous = null;
            tracker.Enabled = shell.Visible;
            if (!shell.Visible)
            {
                foreach (var button in glowing)
                    if (!button.IsDisposed) button.SetProximityShine(Point.Empty, false);
                glowing.Clear();
            }
        };
        shell.ParentChanged += (_, _) => tracker.Enabled = shell.Parent != null && shell.Visible;
        shell.Disposed += (_, _) => tracker.Dispose();
        tracker.Enabled = shell.Visible;
    }

    void BuildSoftAddons()
    {
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = false, Tag = "page" };
        var layout = new BufferedActionLayout { Dock = DockStyle.Fill, Height = 390, ColumnCount = 1, RowCount = 3, Tag = "page", Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(158))); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        ConfigureDropPanel(true); dropPanel.BorderStyle = BorderStyle.None;
        dropPanel.Dock = DockStyle.Fill; dropPanel.Margin = new Padding(0, 0, 0, S(16)); dropPanel.Padding = new Padding(S(18));
        dropTitle.Dock = DockStyle.Top; dropTitle.AutoSize = false; dropTitle.Height = S(30); dropTitle.Font = LauncherFont.Create(11, FontStyle.Bold);
        dropSubtitle.Dock = DockStyle.Top; dropSubtitle.AutoSize = false; dropSubtitle.Height = S(32);
        dropSubtitle.Text = T("Drop a .mcpack, .mcaddon or .zip package here.", ".mcpack, .mcaddon veya .zip paketini buraya bırak.");
        dropPanel.Controls.Clear();
        var install = MakeButton(T("Choose file & install", "Dosya seç ve yükle"), ChooseAndInstallAddon, 190); install.Dock = DockStyle.Bottom; install.Tag = "primary"; install.Height = S(32);
        dropPanel.Controls.Add(install); dropPanel.Controls.Add(dropSubtitle); dropPanel.Controls.Add(dropTitle);
        layout.Controls.Add(dropPanel, 0, 0);
        void FitPackHeader()
        {
            bool compact = page.ClientSize.Height < S(330);
            layout.RowStyles[0].Height = compact ? S(118) : S(158);
            dropPanel.Padding = new Padding(compact ? S(12) : S(18));
            dropPanel.Margin = new Padding(0, 0, 0, compact ? S(12) : S(16));
            dropTitle.Height = compact ? S(24) : S(30);
            dropSubtitle.Height = compact ? S(24) : S(32);
        }
        page.Resize += (_, _) => FitPackHeader();
        FitPackHeader();
        var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Tag = "page", Margin = Padding.Empty };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        RoundedPanel PackColumn(CheckedListBox list, string headingText, string emptyText, int column, out Label count, out Label empty)
        {
            var card = new RoundedPanel { Dock = DockStyle.Fill, CornerRadius = S(22), Padding = new Padding(S(16)), Margin = column == 0 ? new Padding(0, 0, S(6), 0) : new Padding(S(6), 0, 0, 0) };
            var header = new Panel { Dock = DockStyle.Top, Height = S(38), Tag = "card" };
            var heading = WrappedText(headingText, 11, true); heading.Dock = DockStyle.Fill;
            count = WrappedText("0", 9); count.Dock = DockStyle.Right; count.Width = S(30); count.TextAlign = ContentAlignment.TopRight;
            header.Controls.Add(heading); header.Controls.Add(count);
            list.Dock = DockStyle.Fill; list.CheckOnClick = true; list.IntegralHeight = false; list.BorderStyle = BorderStyle.None; list.Font = LauncherFont.Create(9.5f);
            list.ItemCheck -= AddonList_ItemCheck; list.ItemCheck += AddonList_ItemCheck;
            empty = WrappedText(emptyText, 10); empty.Dock = DockStyle.Fill;
            card.Controls.Add(list); card.Controls.Add(empty); card.Controls.Add(header);
            return card;
        }
        columns.Controls.Add(PackColumn(resourcePackList, T("Resource packs", "Kaynak paketleri"), T("No resource packs yet.", "Henüz kaynak paketi yok."), 0, out var resourcesCount, out var resourcesEmpty), 0, 0);
        columns.Controls.Add(PackColumn(behaviorPackList, T("Behavior packs", "Davranış paketleri"), T("No behavior packs yet.", "Henüz davranış paketi yok."), 1, out var behaviorsCount, out var behaviorsEmpty), 1, 0);
        resourcePackCount = resourcesCount; resourcePackEmpty = resourcesEmpty; behaviorPackCount = behaviorsCount; behaviorPackEmpty = behaviorsEmpty;
        var deletePacks = MakeButton(T("Delete checked", "Seçilenleri sil"), RemoveSelectedAddon, 150);
        deleteAddonsButton = deletePacks;
        deleteAddonsReveal = new AnimatedActionReveal(deletePacks, S(38), S(10), height =>
        {
            if (layout.IsDisposed || layout.RowStyles[2].Height == height) return;
            layout.RowStyles[2].Height = height;
        }, MakeButton(T("Export", "Dışa aktar"), ExportSelectedPacks, icon: "download"))
            { Dock = DockStyle.Fill, BackColor = Surface, Tag = "page" };
        layout.Controls.Add(columns, 0, 1); layout.Controls.Add(deleteAddonsReveal, 0, 2);
        page.Controls.Add(layout); contentHost.Controls.Add(page);
        AddPageHeading(T("Packs", "Packler"), T("Install and manage your Bedrock packs.", "Bedrock paketlerini yükle ve yönet.")); RefreshAddonList();
        AddCurseForgeHeadingButton("CurseForge");
        AddFolderHeadingButton(OpenAddonFolder);
    }

    void AddCurseForgeHeadingButton(string page)
    {
        var curseForge = MakeButton("CurseForge", () => ShowPage(page), 166, "external");
        curseForge.Height = S(32); curseForge.Font = LauncherFont.Create(9);
        if (pageHeadingPanel is { } heading)
        {
            heading.Controls.Add(curseForge);
            void PlaceCurseForge() => curseForge.Location = new Point(Math.Max(0, heading.ClientSize.Width - curseForge.Width), S(3));
            heading.Resize += (_, _) => PlaceCurseForge(); PlaceCurseForge();
        }
    }

    // Call after the page's own heading button; the folder button sits to its left.
    void AddFolderHeadingButton(Action open)
    {
        if (pageHeadingPanel is not { } heading) return;
        var button = new SymbolButton
        {
            Symbol = "skin-pack", Size = new Size(S(32), S(32)), Tag = "icon", Cursor = Cursors.Hand,
            AccessibleName = T("Open folder", "Klasörü aç")
        };
        var tip = new ToolTip();
        tip.SetToolTip(button, button.AccessibleName);
        button.Disposed += (_, _) => tip.Dispose();
        button.Click += (_, _) => open();
        void Place()
        {
            int right = heading.Controls.OfType<Button>().Where(other => other != button)
                .Select(other => other.Left - S(6)).DefaultIfEmpty(heading.ClientSize.Width).Min();
            button.Location = new Point(Math.Max(0, right - button.Width), S(3));
        }
        heading.Controls.Add(button);
        heading.Resize += (_, _) => Place();
        Place();
        button.BringToFront();
    }

    void OpenDataFolder(string path)
    {
        if (Directory.Exists(path)) OpenPath(path);
        else UpdateStatus(T("This folder does not exist yet.", "Bu klasör henüz oluşturulmamış."));
    }

    sealed class AboutLogo : Control
    {
        readonly Bitmap image;
        public AboutLogo()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.Transparent;
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("BedrockLoader.WolfTransparent.png")!;
            using var source = Image.FromStream(stream);
            image = new Bitmap(source);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            int size = Math.Max(1, Math.Min(S(104), Math.Min(Width, Height)));
            var bounds = new Rectangle((Width - size) / 2, (Height - size) / 2, size, size);
            using var attributes = new System.Drawing.Imaging.ImageAttributes();
            var tint = new System.Drawing.Imaging.ColorMatrix { Matrix00 = ForeColor.R / 255f, Matrix11 = ForeColor.G / 255f, Matrix22 = ForeColor.B / 255f };
            attributes.SetColorMatrix(tint);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(image, bounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
        }
        protected override void Dispose(bool disposing) { if (disposing) image.Dispose(); base.Dispose(disposing); }
    }
}
