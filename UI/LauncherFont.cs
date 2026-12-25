namespace KoklukBedrockModloader;

internal static class LauncherFont
{
    internal static readonly string Family = ResolveFamily();

    static string ResolveFamily()
    {
        if (!LauncherAppearance.IsFluent) return "Segoe UI";
        using var font = new Font("Segoe UI Variable Text", 9);
        return font.Name == "Segoe UI Variable Text" ? font.Name : "Segoe UI";
    }

    public static Font Create(float size, FontStyle style = FontStyle.Regular) => new(Family, Ui.F(size), style);

    // Fonts for controls that paint themselves. They live as long as the launcher.
    static readonly Dictionary<(float, FontStyle), Font> shared = [];
    internal static Font Shared(float size, FontStyle style = FontStyle.Regular)
    {
        var key = (Ui.F(size), style);
        return shared.TryGetValue(key, out var font) ? font : shared[key] = new(Family, key.Item1, style);
    }
}
