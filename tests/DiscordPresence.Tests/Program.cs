using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using KoklukBedrockModloader;

int passed = 0;
void Check(bool result, string description)
{
    if (!result) throw new Exception(description);
    Console.WriteLine("PASS " + description);
    passed++;
}
using var process = Process.GetCurrentProcess();
var game = new MinecraftInstallation.RunningGame(process.Id, process.StartTime.ToUniversalTime(), "1.26.20");
var options = JsonSerializer.Deserialize<MainForm.DiscordOptions>("{}")! with { English = true };
MainForm.PresenceSnapshot? Project(string? activity, MainForm.DiscordOptions? choices = null)
    => MainForm.MakePresence(choices ?? options, game, activity, false);

Check(Project(null) is { Details: "Minecraft 1.26.20", State: null } basic && basic.StartedUtc == game.StartedUtc, "nothing is claimed when the activity cannot be told");
Check(Project(GameActivity.Menu)?.State == "In the main menu" && Project(GameActivity.World)?.State == "In their own world" &&
    Project(GameActivity.Server)?.State == "Playing on a server" && Project(GameActivity.Realm)?.State == "Playing on a Realm", "menu, world, server and Realm are told apart");
var turkish = options with { English = false };
Check(Project(GameActivity.Menu, turkish)?.State == "Ana menüde" && Project(GameActivity.World, turkish)?.State == "Kendi dünyasında" &&
    Project(GameActivity.Server, turkish)?.State == "Sunucuda oynuyor" && Project(GameActivity.Realm, turkish)?.State == "Realm’de oynuyor", "activities are localized");
Check(Project(GameActivity.World, options with { LocalName = "Alex" })?.State == "In their own world · Alex", "local name follows the activity");
Check(Project("something new")?.State == null, "unknown activity is not shown");
Check(Project(GameActivity.Server, options with { ShowGameState = false, ShowTime = false, ShowVersion = false })
    is { Details: "Minecraft", State: null, StartedUtc: null }, "independent sharing switches");
Check(MainForm.MakePresence(options, null, GameActivity.Server, true) == null &&
    MainForm.MakePresence(options, null, null, false)?.Details == "Main Menu", "game exit clears activity, startup idle preserved");
Check(Project(GameActivity.World, options with { Enabled = false }) == null, "RPC off");
Check(Encoding.UTF8.GetByteCount(GamePresenceFrame.Text(new string('界', 100), 64)!) <= 64 &&
    GamePresenceFrame.Text("a\n\u202Eb", 64) == "ab", "Unicode byte limit and formatting controls");

// Stand-in process with Windows version resources, entirely inside a temporary install folder.
var folder = Directory.CreateTempSubdirectory("BedrockPresence-");
try
{
    string image = Path.Combine(folder.FullName, "Minecraft.Windows.exe");
    File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), image);
    var start = new ProcessStartInfo(image) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
    start.ArgumentList.Add("-n"); start.ArgumentList.Add("3"); start.ArgumentList.Add(IPAddress.Loopback.ToString());
    using var fixture = Process.Start(start)!;
    try
    {
        Check(MinecraftInstallation.FindRunningGame("")?.Pid != fixture.Id, "unregistered namesake ignored");
        var found = MinecraftInstallation.FindRunningGame(folder.FullName);
        Check(found?.Pid == fixture.Id && found.Version != null && found.StartedUtc == fixture.StartTime.ToUniversalTime(), "process start and file version detected");
        Check(ReferenceEquals(found, MinecraftInstallation.FindRunningGame(folder.FullName, found)), "stable identity reuses metadata");
    }
    finally { await fixture.WaitForExitAsync(); }
    Check(MinecraftInstallation.FindRunningGame(folder.FullName)?.Pid != fixture.Id, "process exit observed");
}
finally { folder.Delete(true); }

async Task<GamePresenceFrame> RoundTrip(GamePresenceFrame frame)
{
    using var stream = new MemoryStream();
    await frame.WriteAsync(stream, default);
    stream.Position = 0;
    return await GamePresenceFrame.ReadAsync(stream, default);
}
Check(await RoundTrip(new("menu", "End", "stale", "old")) == new GamePresenceFrame("menu"), "menu drops leftover fields");
Check(await RoundTrip(new("other", "Nether")) == GamePresenceFrame.Unknown, "unknown activity is generic");
foreach (var body in new[] { "{}", "{", "{\"Kind\":\"menu\",\"Protocol\":2}", new string('a', 4097) })
{
    using var stream = new MemoryStream();
    var data = Encoding.UTF8.GetBytes(body);
    stream.Write(BitConverter.GetBytes(data.Length)); stream.Write(data); stream.Position = 0;
    bool rejected = false;
    try { await GamePresenceFrame.ReadAsync(stream, default); }
    catch (Exception ex) when (ex is InvalidDataException or JsonException) { rejected = true; }
    Check(rejected, "invalid frame rejected");
}

await DiscordReconnect.Verify();
Check(true, "launcher republishes activity after simulated Discord restart");
Console.WriteLine($"{passed} checks passed.");
