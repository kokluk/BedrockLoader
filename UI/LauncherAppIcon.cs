using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    static readonly string[] AppIconSymbols = ["wolf", "game"];
    Icon? generatedAppIcon;
    System.Windows.Forms.Timer? shortcutIconTimer;
    (string Symbol, int Color) appliedAppIcon;

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(nint icon);

    void ShowLauncherIconSettings(Form owner)
    {
        string title = T("Launcher Settings", "Launcher Ayarları");
        using var dialog = new RoundedPopupForm(Accent)
        {
            Text = title, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false, ClientSize = new Size(S(500), S(196)), BackColor = Surface, ForeColor = TextColor
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(S(16), S(8), S(16), S(4)) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));
        var header = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        header.Controls.Add(new AboutLogo { Size = new Size(S(36), S(36)), ForeColor = Color.White });
        var heading = WrappedText(title, 15, true);
        heading.Dock = DockStyle.None; heading.AutoSize = true; heading.Margin = new Padding(S(6), S(4), 0, 0);
        header.Controls.Add(heading);
        layout.Controls.Add(header, 0, 0);
        var editor = BuildAppIconEditor(out var saveIcon, out _);
        layout.Controls.Add(editor, 0, 1);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        var save = MakeButton(T("Save", "Kaydet"), () => dialog.DialogResult = DialogResult.OK, 116, "check-mark");
        save.Tag = "primary";
        var cancel = MakeButton(T("Cancel", "Vazgeç"), () => dialog.DialogResult = DialogResult.Cancel, 116);
        footer.Controls.AddRange([save, cancel]);
        layout.Controls.Add(footer, 0, 2);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        RecolorTree(dialog);
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;
        saveIcon();
        SaveSettings();
        RefreshAppIcon();
    }

    void RefreshAppIcon()
    {
        string symbol = AppIconSymbols.Contains(settings.AppIconSymbol) ? settings.AppIconSymbol : "wolf";
        Color color = Color.White;
        var key = (symbol, color.ToArgb());
        if (generatedAppIcon != null && appliedAppIcon == key) return;

        using var bitmap = RenderAppIcon(symbol, color);
        nint handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            var replacement = (Icon)borrowed.Clone();
            var previous = generatedAppIcon;
            Icon = generatedAppIcon = replacement;
            if (trayIcon != null) trayIcon.Icon = replacement;
            appliedAppIcon = key;
            previous?.Dispose();
        }
        finally { DestroyIcon(handle); }

        // Theme previews change the icon repeatedly; update the shortcuts once it settles.
        if (shortcutIconTimer == null)
        {
            shortcutIconTimer = new System.Windows.Forms.Timer { Interval = 800 };
            shortcutIconTimer.Tick += (_, _) => { shortcutIconTimer.Stop(); UpdateShortcutIcons(); };
            Disposed += (_, _) => shortcutIconTimer.Dispose();
        }
        shortcutIconTimer.Stop();
        shortcutIconTimer.Start();
    }

    void UpdateShortcutIcons()
    {
        if (Environment.ProcessPath is not { } executable) return;
        var (symbol, color) = appliedAppIcon;
        try
        {
            string folder = Path.Combine(appDataRoot, "Icons");
            Directory.CreateDirectory(folder);
            // A separate file for each look keeps the Windows icon cache from showing the old one.
            string icon = Path.Combine(folder, $"{symbol}-{color:X8}.ico");
            if (!File.Exists(icon)) ShortcutIcons.WriteIcon(icon, size => RenderAppIcon(symbol, Color.FromArgb(color), size));
            string? pinned = ShortcutIcons.Apply(icon, executable,
            [
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar")
            ]);
            if (IsHandleCreated) TaskbarIdentity.Set(Handle, executable, icon, pinned);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException)
        { LogAction($"Shortcut icons could not be updated: {ex.Message}", $"Kısayol simgeleri güncellenemedi: {ex.Message}"); }
    }

    static Bitmap RenderAppIcon(string symbol, Color color, int size = 64)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        var bounds = new Rectangle(size / 16, size / 16, size - size / 8, size - size / 8);
        if (symbol != "wolf")
        {
            SoftIcons.Draw(graphics, symbol, bounds, color, true);
            return bitmap;
        }

        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("BedrockLoader.WolfTransparent.png")!;
        using var wolf = Image.FromStream(stream);
        using var tint = new ImageAttributes();
        tint.SetColorMatrix(new ColorMatrix
        {
            Matrix00 = 0, Matrix11 = 0, Matrix22 = 0,
            Matrix40 = color.R / 255f, Matrix41 = color.G / 255f, Matrix42 = color.B / 255f
        });
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(wolf, bounds, 0, 0, wolf.Width, wolf.Height, GraphicsUnit.Pixel, tint);
        return bitmap;
    }

    TableLayoutPanel BuildAppIconEditor(out Action save, out Action refresh)
    {
        var profile = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            Margin = Padding.Empty, Tag = "settings-card" };
        profile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        profile.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(84)));
        foreach (int height in new[] { 25, 48 })
            profile.RowStyles.Add(new RowStyle(SizeType.Absolute, S(height)));
        var iconShape = MakeThemeCombo(220);
        iconShape.Items.AddRange([T("Fox", "Tilki"), T("Controller", "Oyun kumandası")]);
        iconShape.SelectedIndex = Math.Max(0, Array.IndexOf(AppIconSymbols, settings.AppIconSymbol));
        iconShape.AccessibleName = T("Taskbar icon", "Görev çubuğu simgesi");
        iconShape.Dock = DockStyle.Fill;
        profile.Controls.Add(WrappedText(iconShape.AccessibleName, 10, true), 0, 0);
        profile.Controls.Add(iconShape, 0, 1);
        var iconPreview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.CenterImage };
        profile.Controls.Add(iconPreview, 1, 0);
        profile.SetRowSpan(iconPreview, 2);
        iconPreview.Disposed += (_, _) => iconPreview.Image?.Dispose();
        iconShape.SelectedIndexChanged += (_, _) => RefreshIconPreview();
        save = () => settings.AppIconSymbol = AppIconSymbols[iconShape.SelectedIndex];
        refresh = RefreshIconPreview;
        refresh();
        return profile;

        void RefreshIconPreview()
        {
            var previous = iconPreview.Image;
            iconPreview.Image = RenderAppIcon(AppIconSymbols[iconShape.SelectedIndex], Color.White);
            previous?.Dispose();
        }

    }
}
