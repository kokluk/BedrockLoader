using KoklukBedrockModloader;

int passed = 0;
void Assert(bool ok, string name) { if (!ok) throw new Exception("FAIL " + name); passed++; Console.WriteLine("PASS " + name); }

string temp = Path.Combine(Path.GetTempPath(), "bedrock-main-data-" + Guid.NewGuid().ToString("N"));
try
{
    string live = Path.Combine(temp, "Minecraft Bedrock"), root = Path.Combine(temp, "Minecraft Bedrock Versions"), data = Path.Combine(root, "data");
    void Add(string folder, string world, string? marker = null)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, world), world);
        if (marker != null) File.WriteAllText(Path.Combine(folder, ".bedrockloader-version"), marker);
    }
    Add(live, "home");
    Assert(!MainGameData.IsWaiting(root), "nothing to do for a normal player");

    Directory.CreateDirectory(data);
    Directory.Move(live, Path.Combine(data, "main"));
    Add(live, "old", "1.26.0.2");
    Assert(MainGameData.IsWaiting(root) && MainGameData.Return(live, root) == Path.Combine(data, "1.26.0.2"), "the other version's data steps aside");
    Assert(File.Exists(Path.Combine(live, "home")) && !File.Exists(Path.Combine(live, "old")) && File.Exists(Path.Combine(data, "1.26.0.2", "old")), "the main worlds are back and nothing is lost");
    Assert(!MainGameData.IsWaiting(root), "it happens only once");

    Directory.Move(live, Path.Combine(data, "main"));
    Assert(MainGameData.Return(live, root) == null && File.Exists(Path.Combine(live, "home")), "a missing live folder is no problem");

    Directory.Move(live, Path.Combine(data, "main"));
    Add(live, "second", "1.26.0.2");
    Assert(MainGameData.Return(live, root) == Path.Combine(data, "1.26.0.2-2"), "existing data is never overwritten");

    Directory.Move(live, Path.Combine(data, "main"));
    Add(live, "odd", @"..\..\evil");
    Assert(MainGameData.Return(live, root) == Path.Combine(data, "other"), "a damaged marker cannot choose the folder");

    Directory.Move(live, Path.Combine(data, "main"));
    Add(live, "new", "1.26.0.2");
    bool refused = false;
    using (File.Open(Path.Combine(data, "main", "home"), FileMode.Open, FileAccess.Read, FileShare.None))
        try { MainGameData.Return(live, root); } catch (IOException) { refused = true; }
    Assert(refused && File.Exists(Path.Combine(live, "new")) && MainGameData.IsWaiting(root), "a folder in use leaves everything in place");
}
finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
Console.WriteLine($"{passed} checks passed. The real Minecraft folders were not accessed.");
