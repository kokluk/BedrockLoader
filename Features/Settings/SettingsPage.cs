namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    bool showAdvancedSettings;

    void BuildSettingsPage()
    {
        AddPageHeading(T("Settings", "Ayarlar"), T("Choose the language and how the launcher behaves.", "Dili ve launcher’ın davranışını seç."));
        const int customizationRow = 1, advancedRow = 2, separatorRow = 3, rpcRow = 4, shortcutsRow = 5;
        const int cleanupRow = shortcutsRow + 1, removalRow = cleanupRow + 1;
        var layout = new RoundedSettingsList(this) { Height = S(640), ColumnCount = 2, RowCount = removalRow + 1, Padding = new Padding(S(16), S(14), S(16), S(14)), Tag = "settings-card" };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(140))); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int[] rowHeights = [S(52), S(58), S(56), 1, S(58), S(58), S(58), S(104)];
        foreach (int height in rowHeights)
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        var advancedSeparator = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, TabStop = false, Tag = "settings-card" };
        advancedSeparator.Paint += (_, e) =>
        {
            using var pen = new Pen(MixColors(advancedSeparator.BackColor, TextColor, .13));
            e.Graphics.DrawLine(pen, 0, 0, advancedSeparator.ClientSize.Width, 0);
        };
        layout.Controls.Add(advancedSeparator, 0, separatorRow);
        layout.SetColumnSpan(advancedSeparator, 2);

        layout.Controls.Add(MakeLabel(T("Language", "Dil"), 10, true), 0, 0);
        var lang = MakeThemeCombo(250); lang.Margin = new Padding(0, S(3), S(8), S(8));
        lang.Items.AddRange(new object[] { "Türkçe", "English" }); lang.SelectedIndex = english ? 1 : 0; layout.Controls.Add(lang, 1, 0);
        lang.SelectedIndexChanged += (_, _) =>
        {
            string selected = lang.SelectedIndex == 1 ? "EN" : "TR";
            if (selected != settings.Language) SetLanguage(selected);
        };

        var advancedButton = MakeButton("", () => { }, 225, "sliders");
        advancedButton.Click += (_, _) => { showAdvancedSettings = !showAdvancedSettings; RefreshSettingsRows(); };
        advancedButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        advancedButton.Margin = new Padding(0, S(8), S(3), 0);
        layout.Controls.Add(advancedButton, 1, advancedRow);
        void RefreshSettingsRows()
        {
            layout.SuspendLayout();
            foreach (int row in Enumerable.Range(separatorRow, removalRow - separatorRow + 1))
            {
                layout.RowStyles[row].Height = showAdvancedSettings ? rowHeights[row] : 0;
                for (int column = 0; column < 2; column++)
                    if (layout.GetControlFromPosition(column, row) is { } item) item.Visible = showAdvancedSettings;
            }
            advancedButton.Text = showAdvancedSettings ? T("Hide advanced settings", "Gelişmiş ayarları gizle") :
                T("Show advanced settings", "Gelişmiş ayarları göster");
            layout.Height = (int)layout.RowStyles.Cast<RowStyle>().Sum(style => style.Height) + layout.Padding.Vertical;
            layout.ResumeLayout(true);
        }
        layout.Controls.Add(MakeLabel(T("Folder shortcuts", "Klasör kısayolları"), 10, true), 0, rpcRow);
        var discord = MakeButton("Discord RPC", ConfigureDiscordPresence, icon: "discord");
        const int shortcutWidth = 275;
        var paths = MakeButton(T("Installation folders", "Kurulum klasörleri"), ShowInstallationFolders, shortcutWidth, "Addons");
        discord.Dock = DockStyle.Fill;
        discord.Margin = new Padding(0, S(7), S(6), S(7));
        paths.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        paths.Margin = new Padding(0, S(8), S(3), 0);
        layout.Controls.Add(paths, 1, rpcRow);
        layout.Controls.Add(MakeLabel(T("Customization", "Özelleştirme"), 10, true), 0, customizationRow);
        var customize = MakeButton(T("Customization settings", "Özelleştirme ayarları"), ShowCustomization, 205, "sliders");
        customize.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        customize.Margin = new Padding(0, S(9), S(3), 0);
        var customizationActions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Tag = "settings-card" };
        customizationActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        customizationActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        customize.Dock = DockStyle.Fill;
        customize.Margin = new Padding(S(6), S(7), 0, S(7));
        customizationActions.Controls.Add(discord, 0, 0);
        customizationActions.Controls.Add(customize, 1, 0);
        layout.Controls.Add(customizationActions, 1, customizationRow);
        layout.Controls.Add(MakeLabel(T("Shortcuts", "Kısayollar"), 10, true), 0, shortcutsRow);
        var wizard = MakeButton(T("Show setup wizard", "Kurulum sihirbazını tekrar göster"), ShowSetupWizard, shortcutWidth, "settings");
        wizard.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        wizard.Margin = new Padding(0, S(8), S(3), 0);
        layout.Controls.Add(wizard, 1, shortcutsRow);
        layout.Controls.Add(MakeLabel(T("Updates", "Güncellemeler"), 10, true), 0, cleanupRow);
        var cleanup = MakeButton(T("Clean old update files", "Eski güncelleme dosyalarını temizle"),
            () => OfferUpdateCleanup(), shortcutWidth, "trash");
        cleanup.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        cleanup.Margin = new Padding(0, S(8), S(3), 0);
        layout.Controls.Add(cleanup, 1, cleanupRow);
        layout.Controls.Add(MakeLabel(T("Warning", "Uyarı"), 10, true), 0, removalRow);
        var removal = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Tag = "settings-card", Margin = Padding.Empty };
        removal.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        removal.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        var deleteData = MakeButton(T("Delete app data", "Uygulama verilerini sil"), DeleteLauncherData, icon: "trash");
        var uninstall = MakeButton(T("Uninstall app", "Uygulamayı sil"), UninstallLauncher, icon: "trash");
        foreach (var button in new[] { deleteData, uninstall })
        {
            button.Tag = "danger";
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(0, S(5), S(8), S(5));
            removal.Controls.Add(button);
        }
        layout.Controls.Add(removal, 1, removalRow);
        foreach (Control label in layout.Controls)
            if (label is Label) { label.Anchor = AnchorStyles.Top | AnchorStyles.Left; label.Margin = new Padding(S(12), S(10), S(8), 0); }
        RefreshSettingsRows();
        contentHost.Controls.Add(new ThemedScrollPanel(this, layout) { Dock = DockStyle.Fill });
        if (settings.UpdateCleanupPending && IsHandleCreated)
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed && currentPage == "Settings" && settings.UpdateCleanupPending)
                    OfferUpdateCleanup(automatic: true);
            }));
    }

    sealed class RoundedSettingsList : TableLayoutPanel
    {
        readonly MainForm owner;

        public RoundedSettingsList(MainForm owner)
        {
            this.owner = owner;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < S(20) || Height < S(20)) return;
            PaintCardEdge(e.Graphics, ClientRectangle, BackColor);
        }
    }
}
