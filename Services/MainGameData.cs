namespace KoklukBedrockModloader;

// Earlier builds could switch between Minecraft versions and kept the player's own worlds in
// "%APPDATA%\Minecraft Bedrock Versions\data\main" while another version was in use.
// This puts them back where the game looks for them. Folders are only renamed, never copied or deleted.
internal static class MainGameData
{
    const string Marker = ".bedrockloader-version";

    internal static string LiveFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minecraft Bedrock");
    internal static string OldRoot => LiveFolder + " Versions";

    internal static bool IsWaiting(string root) => Directory.Exists(Path.Combine(root, "data", "main"));

    // Returns where the folder that was in place went, or null when there was none.
    internal static string? Return(string live, string root)
    {
        string main = Path.Combine(root, "data", "main");
        if (!Directory.Exists(live)) { Directory.Move(main, live); return null; }
        string marker = Path.Combine(live, Marker);
        string name = File.Exists(marker) ? File.ReadAllText(marker).Trim() : "";
        if (!Version.TryParse(name, out _)) name = "other";
        string aside = Path.Combine(root, "data", name);
        for (int i = 2; Directory.Exists(aside); i++) aside = Path.Combine(root, "data", $"{name}-{i}");
        Directory.Move(live, aside);
        try { Directory.Move(main, live); }
        catch { Directory.Move(aside, live); throw; }
        return aside;
    }
}
