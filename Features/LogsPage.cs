using System.Globalization;

namespace KoklukBedrockModloader;

// The activity log: entries grouped by day, with filters for the kind of entry and a search field.
public sealed partial class MainForm
{
    const int LogPageSize = 80;
    Action? logChanged;

    List<LogEntry> ReadLogEntries()
    {
        try
        {
            string[] lines;
            lock (logLock) lines = File.Exists(logFile) ? File.ReadLines(logFile).TakeLast(MaxLogLines).ToArray() : [];
            return ActivityLog.Parse(lines);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    string LogKindName(LogKind kind) => kind switch
    {
        LogKind.Error => T("Errors", "Hatalar"),
        LogKind.Mods => T("Mods", "Modlar"),
        LogKind.Packs => T("Packs", "Paketler"),
        LogKind.Updates => T("Updates", "Güncelleme"),
        LogKind.Discord => "Discord",
        _ => "Launcher"
    };

    string LogDayName(DateTime day) => day.Date == DateTime.Today ? T("Today", "Bugün")
        : day.Date == DateTime.Today.AddDays(-1) ? T("Yesterday", "Dün")
        : day.ToString(english ? "dddd, MMMM d" : "d MMMM dddd", CultureInfo.GetCultureInfo(english ? "en-US" : "tr-TR"));

    void BuildLogsPage()
    {
        var entries = ReadLogEntries();
        LogKind? filter = null;
        int limit = LogPageSize;
        LogEntry[] matching = [];

        var root = new Panel { Dock = DockStyle.Fill, Tag = "page", Margin = Padding.Empty };
        var bar = new Panel { Tag = "page", Margin = Padding.Empty };
        var list = new Panel { Tag = "page", Margin = Padding.Empty };
        var scroller = new ThemedScrollPanel(this, list) { Tag = "page", Margin = Padding.Empty };
        var search = MakeTextBox();
        search.PlaceholderText = search.AccessibleName = T("Search logs", "Kayıtlarda ara");
        var field = WrapPopupInput(search);
        var chips = new LogKind?[] { null, LogKind.Error, LogKind.Mods, LogKind.Packs, LogKind.Updates, LogKind.Discord, LogKind.Launcher }
            .Select(kind => new ShelfButton { Tag = kind, IsActive = kind == null }).ToArray();
        AnimatedRoundButton older = null!;
        older = MakeButton(T("Show older entries", "Daha eski kayıtları göster"), () => { limit += LogPageSize; Render(); }, 230);
        bar.Controls.Add(field);
        bar.Controls.AddRange(chips);
        root.Controls.AddRange([bar, scroller]);

        foreach (var chip in chips)
            chip.Click += (_, _) =>
            {
                filter = (LogKind?)chip.Tag;
                foreach (var other in chips) other.IsActive = other == chip;
                limit = LogPageSize;
                Render();
                scroller.ScrollToTop();
            };
        search.TextChanged += (_, _) => { limit = LogPageSize; Render(); scroller.ScrollToTop(); };

        void ArrangeBar()
        {
            int width = root.ClientSize.Width, box = Math.Min(S(220), width / 3), right = width - box - S(12), left = 0, top = 0;
            field.SetBounds(width - box, 0, box, S(34));
            foreach (var chip in chips.Where(chip => chip.Text.Length > 0))
            {
                int size = chip.IdealWidth;
                if (left > 0 && left + size > right) { left = 0; top += S(38); }
                chip.SetBounds(left, top, size, S(32));
                left += size + S(6);
            }
            bar.SetBounds(0, 0, width, top + S(46));
            scroller.SetBounds(0, bar.Bottom, width, Math.Max(0, root.ClientSize.Height - bar.Bottom));
        }
        void ArrangeList()
        {
            int width = list.ClientSize.Width, top = 0;
            if (width < S(120)) return;
            foreach (Control control in list.Controls)
            {
                if (control is LogDay day) day.SetBounds(0, top, width, day.MeasureHeight(width));
                else if (control is InfoList note) note.SetBounds(0, top, width, note.MeasureHeight(width));
                else control.Location = new Point((width - control.Width) / 2, top);
                top = control.Bottom + S(12);
            }
            if (list.Height != top) list.Height = Math.Max(1, top);
        }
        void Render()
        {
            foreach (var chip in chips)
            {
                var kind = (LogKind?)chip.Tag;
                int count = kind == null ? entries.Count : entries.Count(entry => entry.Kind == kind);
                chip.Visible = kind is null or LogKind.Error || count > 0 || kind == filter;
                chip.Text = chip.Visible || !root.IsHandleCreated && (kind is null or LogKind.Error || count > 0)
                    ? $"{(kind is { } value ? LogKindName(value) : T("All", "Tümü"))}  {count}" : "";
            }
            string words = search.Text.Trim();
            var culture = CultureInfo.GetCultureInfo(english ? "en-US" : "tr-TR").CompareInfo;
            matching = entries.Where(entry => (filter == null || entry.Kind == filter) &&
                (words.Length == 0 || culture.IndexOf(entry.Text, words, CompareOptions.IgnoreCase) >= 0)).ToArray();
            list.SuspendLayout();
            list.Controls.Remove(older);
            foreach (Control control in list.Controls.Cast<Control>().ToArray()) control.Dispose();
            foreach (var day in matching.Take(limit).GroupBy(entry => entry.Time.Date))
                list.Controls.Add(new LogDay(this, LogDayName(day.Key), [.. day]));
            if (matching.Length == 0)
                list.Controls.Add(new InfoList(this, [], entries.Count == 0 ? T("Nothing here yet", "Henüz kayıt yok") : T("No matching entries", "Eşleşen kayıt yok"),
                    entries.Count == 0 ? T("What you do in BedrockLoader appears on this page.", "BedrockLoader’da yaptıkların bu sayfada görünür.")
                        : T("Choose another filter or change the search.", "Başka bir filtre seç ya da aramayı değiştir.")));
            if (matching.Length > limit) list.Controls.Add(older);
            list.ResumeLayout(false);
            ArrangeBar();
            ArrangeList();
        }

        root.Resize += (_, _) => ArrangeBar();
        list.Resize += (_, _) => ArrangeList();
        contentHost.Controls.Add(root);
        AddPageHeading(T("Logs", "Kayıtlar"), T("What BedrockLoader did, newest first.", "BedrockLoader’ın yaptıkları, en yenisi üstte."));
        var export = MakeButton(T("Export", "Dışa aktar"), ExportDiagnostics, 126, "download");
        var copy = MakeButton(T("Copy", "Kopyala"), () => RunClipboardAction(() =>
        {
            if (matching.Length == 0) return;
            WriteClipboardText(string.Join(Environment.NewLine, matching.Select(entry =>
                $"[{entry.Time:yyyy-MM-dd HH:mm:ss}] {entry.Text}{(entry.Count > 1 ? $" (x{entry.Count})" : "")}")));
            UpdateStatus(T("The shown entries were copied.", "Görünen kayıtlar kopyalandı."));
        }), 90);
        var clear = MakeButton(T("Clear", "Temizle"), ClearLogs, 90);
        var heading = pageHeadingPanel!;
        foreach (var button in new[] { clear, copy, export }) { button.Height = S(32); button.Font = LauncherFont.Create(9); heading.Controls.Add(button); }
        void PlaceButtons()
        {
            int right = heading.ClientSize.Width;
            foreach (var button in new[] { clear, copy, export }) { button.Location = new Point(Math.Max(0, right - button.Width), S(3)); right = button.Left - S(6); }
        }
        heading.Resize += (_, _) => PlaceButtons();
        PlaceButtons();
        Render();

        // Entries written while the page is open appear at once; they can come from another thread.
        Action refresh = () =>
        {
            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke(() => { if (!root.IsDisposed && currentPage == "Logs") { entries = ReadLogEntries(); Render(); } });
        };
        logChanged = refresh;
        root.Disposed += (_, _) => { if (logChanged == refresh) logChanged = null; older.Dispose(); };
    }

    void ClearLogs()
    {
        if (ShowThemedPopup(T("Clear logs?", "Kayıtlar temizlensin mi?"), T("Every entry on this page is deleted. Your mods, packs and worlds are not affected.",
            "Bu sayfadaki bütün kayıtlar silinir. Modların, paketlerin ve dünyaların etkilenmez."), true, T("Clear", "Temizle"), destructive: true) != DialogResult.Yes) return;
        try
        {
            lock (logLock) File.WriteAllText(logFile, string.Empty);
            UpdateStatus(T("Logs cleared.", "Kayıtlar temizlendi."));
            logChanged?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError(ex, T("Could not clear logs", "Kayıtlar temizlenemedi")); }
    }

    // One day of the log as a painted card.
    sealed class LogDay : Control
    {
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        static Font HeadingFont => LauncherFont.Shared(11, FontStyle.Bold);
        static Font TextFont => LauncherFont.Shared(9.5f);
        static Font SmallFont => LauncherFont.Shared(8.5f);
        readonly MainForm owner;
        readonly string heading;
        readonly LogEntry[] entries;

        public LogDay(MainForm owner, string heading, LogEntry[] entries)
        {
            this.owner = owner; this.heading = heading; this.entries = entries;
            TabStop = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = heading;
            AccessibleDescription = string.Join("\n", entries.Select(entry => $"{entry.Time:HH:mm} {entry.Text}"));
        }

        static (string Icon, Color Color) Look(LogKind kind) => kind switch
        {
            LogKind.Error => ("close", Color.FromArgb(232, 104, 92)),
            LogKind.Mods => ("Mods", LightGreen),
            LogKind.Packs => ("Addons", Color.FromArgb(240, 186, 82)),
            LogKind.Updates => ("update", Color.FromArgb(110, 184, 236)),
            LogKind.Discord => ("discord", Color.FromArgb(146, 156, 250)),
            _ => ("Home", Color.FromArgb(196, 194, 190))
        };

        internal int MeasureHeight(int width) => Render(null, width, Rectangle.Empty);

        protected override void OnPaint(PaintEventArgs e)
        {
            var face = MixColors(owner.Surface, owner.SurfaceAlt, .48);
            e.Graphics.Clear(face);
            PaintCardEdge(e.Graphics, ClientRectangle, face);
            Render(e.Graphics, Width, e.ClipRectangle);
        }

        int Render(Graphics? g, int width, Rectangle clip)
        {
            int edge = S(16), top = S(12);
            if (g != null) TextRenderer.DrawText(g, heading, HeadingFont, new Point(edge, top), owner.TextColor, Wrap);
            top += S(28);
            int time = edge + S(34), text = time + S(48), available = Math.Max(S(60), width - text - edge - S(40));
            foreach (var entry in entries)
            {
                int height = Math.Max(S(20), TextRenderer.MeasureText(entry.Text, TextFont, new Size(available, int.MaxValue), Wrap).Height) + S(14);
                if (g != null && top + height >= clip.Top && top <= clip.Bottom)
                {
                    var (icon, color) = Look(entry.Kind);
                    using (var line = new Pen(MixColors(owner.Surface, owner.TextColor, .09))) g.DrawLine(line, edge, top, width - edge, top);
                    SoftIcons.Draw(g, icon, new RectangleF(edge + 1, top + S(7), S(20), S(20)), color, true);
                    TextRenderer.DrawText(g, entry.Time.ToString("HH:mm"), SmallFont, new Point(time, top + S(9)), owner.Muted, Wrap);
                    TextRenderer.DrawText(g, entry.Text, TextFont, new Rectangle(text, top + S(8), available, height), entry.Kind == LogKind.Error ? Color.FromArgb(248, 178, 168) : owner.TextColor, Wrap);
                    if (entry.Count > 1)
                        TextRenderer.DrawText(g, $"×{entry.Count}", SmallFont, new Rectangle(width - edge - S(36), top + S(9), S(36), S(18)), owner.Muted, TextFormatFlags.Right | TextFormatFlags.NoPadding);
                }
                top += height;
            }
            return top + S(6);
        }
    }
}
