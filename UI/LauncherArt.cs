using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Xml;

namespace KoklukBedrockModloader;

// The key art, logo and pixel font belong to Mojang, so they are never shipped with the launcher.
// They are read from the Minecraft copy installed on this PC and kept in the launcher's own data folder, so they stay
// when the game is removed or replaced. Without any copy, simple drawn art is used.
internal static class LauncherArt
{
    const int MaxFile = 24 * 1024 * 1024;
    static readonly List<PrivateFontCollection> Fonts = [];
    static string SavedFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BedrockLoader", "GameArt");
    static Task? loading;

    internal static Bitmap? Hero { get; private set; }
    internal static Bitmap? Logo { get; private set; }
    internal static Bitmap? PreviewLogo { get; private set; }
    internal static Bitmap? Grass { get; private set; }
    internal static FontFamily? Pixel { get; private set; }
    internal static FontFamily? Text { get; private set; }
    internal static string? GameVersion { get; private set; }

    // Looks again when nothing was found before, because the game can be installed at any time.
    internal static Task LoadAsync(string contentPath)
    {
        if (loading is { IsCompleted: true } && Hero == null) loading = null;
        return loading ??= Task.Run(() => Load(contentPath));
    }

    static void Load(string contentPath)
    {
        foreach (string game in MinecraftInstallation.FindGameDirectories(contentPath))
        {
            string ui = Path.Combine(game, "data", "gui", "dist", "hbui");
            GameVersion ??= ReadVersion(Path.Combine(game, "appxmanifest.xml"));
            ReadAll(Path.Combine(ui, "assets"), Path.Combine(ui, "fonts"));
            if (Hero != null && Logo != null) break;
        }
        ReadAll(SavedFolder, SavedFolder);
    }

    static void ReadAll(string images, string fonts)
    {
        Hero ??= ReadImage(images, "default-*.png", 1920, minimumWidth: 1200);
        Logo ??= ReadImage(images, "minecraft-logo-*.png", 851);
        PreviewLogo ??= ReadImage(images, "minecraft-preview-logo-*.png", 968);
        Grass ??= ReadImage(images, "grass_block-*.png", 112);
        Pixel ??= ReadFont(fonts, "MinecraftFiveV3-*.ttf");
        Text ??= ReadFont(fonts, "Minecraft-Seven-Pixel-Perfect-*.ttf");
    }

    // The saved copy has a name that fits the same pattern, so it is read exactly like the game's own file.
    static void Save(string source, string pattern, byte[] bytes)
    {
        try
        {
            string target = Path.Combine(SavedFolder, pattern.Replace("*", "saved"));
            if (source.Equals(target, StringComparison.OrdinalIgnoreCase) || new FileInfo(target) is { Exists: true } saved && saved.Length == bytes.Length) return;
            Directory.CreateDirectory(SavedFolder);
            string temporary = target + ".tmp";
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, target, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static string? ReadVersion(string manifest)
    {
        try
        {
            using var reader = XmlReader.Create(manifest, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Identity")
                    return Version.TryParse(reader.GetAttribute("Version"), out var version) ? DisplayVersion(version) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException) { }
        return null;
    }

    // The package stores 1.26.71.1 as 1.26.7101.0.
    internal static string DisplayVersion(Version package)
    {
        int patch = package.Build / 100, revision = package.Build % 100;
        string text = $"{package.Major}.{package.Minor}.{patch}";
        return revision > 0 ? $"{text}.{revision}" : text;
    }

    static Bitmap? ReadImage(string folder, string pattern, int maxWidth, int minimumWidth = 0)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;
            foreach (string file in Directory.EnumerateFiles(folder, pattern))
            {
                if (new FileInfo(file).Length > MaxFile) continue;
                byte[] bytes = File.ReadAllBytes(file);
                using var stream = new MemoryStream(bytes);
                using var source = Image.FromStream(stream);
                if (source.Width < minimumWidth || source.Width > 8192 || source.Height > 8192) continue;
                Save(file, pattern, bytes);
                float scale = Math.Min(1, maxWidth / (float)source.Width);
                return Resize(source, Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or ExternalException or OutOfMemoryException) { }
        return null;
    }

    static FontFamily? ReadFont(string folder, string pattern)
    {
        try
        {
            // The regular style has the shortest name; bold and italic carry their style in it.
            string? file = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, pattern).MinBy(path => path.Length) : null;
            if (file == null || new FileInfo(file).Length > MaxFile) return null;
            byte[] bytes = File.ReadAllBytes(file);
            // GDI+ keeps reading this memory for as long as the font is in use.
            IntPtr memory = Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            var collection = new PrivateFontCollection();
            Fonts.Add(collection);
            collection.AddMemoryFont(memory, bytes.Length);
            var family = collection.Families.FirstOrDefault();
            if (family?.IsStyleAvailable(FontStyle.Regular) != true) return null;
            Save(file, pattern, bytes);
            return family;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or ExternalException) { return null; }
    }

    internal static Bitmap Resize(Image source, int width, int height)
    {
        var result = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(result);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
        return result;
    }

    // Fills the target like CSS "cover": keeps the ratio and trims what does not fit.
    internal static Bitmap Cover(Image source, int width, int height, float focusY = .5f)
    {
        float scale = Math.Max(width / (float)source.Width, height / (float)source.Height);
        float cropWidth = width / scale, cropHeight = height / scale;
        var result = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(result);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(source, new Rectangle(0, 0, width, height),
            (source.Width - cropWidth) / 2, (source.Height - cropHeight) * focusY, cropWidth, cropHeight, GraphicsUnit.Pixel, edges);
        return result;
    }

    // The finished backgrounds of the last few window sizes, so going back to one of them costs nothing.
    static readonly List<(Bitmap? Art, Size Size, Bitmap Scene)> scenes = [];
    internal static Bitmap Scene(Bitmap? art, int width, int height, float focusY)
    {
        int known = scenes.FindIndex(item => item.Art == art && item.Size == new Size(width, height));
        (Bitmap? Art, Size Size, Bitmap Scene) scene = known >= 0 ? scenes[known]
            : (art, new Size(width, height), art == null ? DrawnHero(width, height) : Cover(art, width, height, focusY));
        if (known >= 0) scenes.RemoveAt(known);
        scenes.Add(scene);
        if (scenes.Count > 4) { scenes[0].Scene.Dispose(); scenes.RemoveAt(0); }
        return scene.Scene;
    }

    internal static Font PixelFont(float pixels) => Pixel is { } family
        ? new Font(family, pixels, FontStyle.Regular, GraphicsUnit.Pixel)
        : new Font("Segoe UI", pixels * .92f, FontStyle.Bold, GraphicsUnit.Pixel);

    // The yellow line of the title screen: the game's text font with its hard shadow, one font pixel down and right.
    internal static Bitmap DrawSplash(string text, float pixel)
    {
        using var font = Text is { } family ? new Font(family, pixel * 10, FontStyle.Regular, GraphicsUnit.Pixel) : new Font("Segoe UI", pixel * 9.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var outline = new GraphicsPath();
        outline.AddString(text, font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
        var ink = outline.GetBounds();
        int edge = (int)Math.Ceiling(pixel) + 1;
        var result = new Bitmap((int)Math.Ceiling(ink.Width + pixel) + edge * 2, (int)Math.Ceiling(ink.Height + pixel) + edge * 2, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(edge - ink.X + pixel, edge - ink.Y + pixel);
        using (var shadow = new SolidBrush(Color.FromArgb(63, 63, 0))) g.FillPath(shadow, outline);
        g.TranslateTransform(-pixel, -pixel);
        using (var yellow = new SolidBrush(Color.FromArgb(255, 255, 0))) g.FillPath(yellow, outline);
        return result;
    }

    // Sunset hills made of blocks, used when no installed game provides the key art.
    internal static Bitmap DrawnHero(int width, int height)
    {
        var result = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(result);
        using (var sky = new LinearGradientBrush(new Rectangle(0, 0, width, height + 1), Color.FromArgb(74, 134, 190), Color.FromArgb(226, 196, 150), 90f))
            graphics.FillRectangle(sky, 0, 0, width, height);
        const int block = 24;
        (Color Top, Color Side, double Base, double Wave, double Speed)[] hills =
        [
            (Color.FromArgb(104, 150, 120), Color.FromArgb(92, 132, 108), .56, .10, .31),
            (Color.FromArgb(86, 148, 62), Color.FromArgb(74, 112, 52), .70, .09, .47),
            (Color.FromArgb(94, 168, 56), Color.FromArgb(110, 78, 52), .86, .07, .62)
        ];
        foreach (var hill in hills)
            for (int x = 0, column = 0; x < width; x += block, column++)
            {
                int top = (int)((hill.Base + Math.Sin(column * hill.Speed) * hill.Wave) * height) / block * block;
                using var side = new SolidBrush(column % 2 == 0 ? hill.Side : ControlPaint.Light(hill.Side, .06f));
                using var grass = new SolidBrush(hill.Top);
                graphics.FillRectangle(side, x, top, block, height - top);
                graphics.FillRectangle(grass, x, top, block, block / 3);
            }
        return result;
    }

    internal static void DrawBlock(Graphics graphics, Rectangle bounds, Color top, Color left, Color right)
    {
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height, mid = x + w / 2f, edge = h * .25f;
        using (var brush = new SolidBrush(left)) graphics.FillPolygon(brush, [new PointF(x, y + edge), new(mid, y + edge * 2), new(mid, y + h), new(x, y + h - edge)]);
        using (var brush = new SolidBrush(right)) graphics.FillPolygon(brush, [new PointF(x + w, y + edge), new(mid, y + edge * 2), new(mid, y + h), new(x + w, y + h - edge)]);
        using (var brush = new SolidBrush(top)) graphics.FillPolygon(brush, [new PointF(mid, y), new(x + w, y + edge), new(mid, y + edge * 2), new(x, y + edge)]);
        graphics.Restore(state);
    }

    // A pixel folder with a grass block on it, drawn on a 16 x 16 grid like the game's item icons.
    static readonly string[] FolderPixels =
    [
        "................", ".oooooo.........", "ollllllo........", "olmmmmmmoooooo..", "olmmmmmmllllllo.", "olddddddddddddo.",
        "ohhhhhhhhhhhhhho", "ohmmmmggggmmmmdo", "ohmmmggGgggmmmdo", "ohmmmgbgbbgmmmdo", "ohmmmbbBbbbmmmdo", "ohmmmbbbbBbmmmdo",
        "ohmmmmbbbbmmmmdo", "ohddddddddddddDo", ".oooooooooooooo.", "................"
    ];

    internal static void DrawFolder(Graphics graphics, Rectangle bounds)
    {
        int size = Math.Min(bounds.Width, bounds.Height), left = bounds.X + (bounds.Width - size) / 2, top = bounds.Y + (bounds.Height - size) / 2;
        int At(int pixel) => (pixel * size + 8) / 16;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.PixelOffsetMode = PixelOffsetMode.None;
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                Color? color = FolderPixels[y][x] switch
                {
                    'o' => Color.FromArgb(58, 38, 14), 'l' => Color.FromArgb(246, 208, 112), 'h' => Color.FromArgb(255, 226, 140),
                    'm' => Color.FromArgb(226, 176, 72), 'd' => Color.FromArgb(180, 130, 44), 'D' => Color.FromArgb(146, 102, 32),
                    'g' => Color.FromArgb(106, 176, 62), 'G' => Color.FromArgb(136, 206, 86), 'b' => Color.FromArgb(134, 96, 67), 'B' => Color.FromArgb(100, 70, 48),
                    _ => null
                };
                if (color == null) continue;
                using var brush = new SolidBrush(color.Value);
                graphics.FillRectangle(brush, left + At(x), top + At(y), At(x + 1) - At(x), At(y + 1) - At(y));
            }
        graphics.Restore(state);
    }

    internal static void DrawGrass(Graphics graphics, Rectangle bounds)
    {
        if (Grass is { } image)
        {
            var state = graphics.Save();
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(image, bounds);
            graphics.Restore(state);
        }
        else DrawBlock(graphics, bounds, Color.FromArgb(106, 176, 62), Color.FromArgb(134, 96, 67), Color.FromArgb(104, 73, 50));
    }
}
