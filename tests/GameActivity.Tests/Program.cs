using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using KoklukBedrockModloader;

int passed = 0;
void Check(bool result, string description)
{
    if (!result) throw new Exception(description);
    Console.WriteLine("PASS " + description);
    passed++;
}

int pid = Environment.ProcessId;
var started = DateTime.UtcNow.AddMinutes(-10);
var root = Directory.CreateTempSubdirectory("GameActivity-");
try
{
    string games = Path.Combine(root.FullName, "Users", "1", "games", "com.mojang");
    string db = Path.Combine(games, "minecraftWorlds", "abc=", "db"), records = Path.Combine(games, "minecraftpe", "recentlyPlayed");
    Directory.CreateDirectory(db);
    string log = Path.Combine(db, "000006.log"), json = Path.Combine(records, "1.json");
    File.WriteAllText(log, "x");
    IReadOnlyList<GameActivity.Socket>? sockets = [];
    string? Now() => GameActivity.Read([root.FullName, root.FullName + "-missing"], pid, started, () => sockets);
    void Record(params (string Type, DateTime Utc)[] joins) => File.WriteAllText(json, "{\"version\":1,\"entries\":[" + string.Join(",", joins.Select(join =>
        $"{{\"displayName\":\"private\",\"lastSuccessfulJoinTimeEpochSeconds\":{new DateTimeOffset(join.Utc).ToUnixTimeSeconds()},\"target\":{{\"type\":\"{join.Type}\"}}}}")) + "]}");

    Check(Now() == null, "older games without join records claim nothing");
    Directory.CreateDirectory(records);
    Check(Now() == "menu", "running game without a join is in the menu");
    using (new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        Check(GameActivity.IsOpenBy(log, pid) && !GameActivity.IsOpenBy(log, 4), "exclusively opened file reports its process");
        Check(Now() == "world", "open world database means own world");
    }
    Check(!GameActivity.IsOpenBy(log, pid) && Now() == "menu", "closing the world returns to the menu");
    File.WriteAllText(log, "y");
    File.Delete(log);
    Check(!File.Exists(log), "query leaves the file free");

    var join = DateTime.UtcNow.AddMinutes(-5);
    foreach (var (type, kind) in new[] { ("ExternalServer", "server"), ("RealmWorld", "realm"), ("FriendWorld", "friend"), ("LanWorld", "lan"), ("Experience", "server"), ("GatheringServer", "server") })
    {
        join = join.AddSeconds(30);
        Record(("LocalWorld", started.AddMinutes(1)), (type, join));
        sockets = [new(19132, join)];
        Check(Now() == kind, type + " is shown even when its socket is unknown");
        sockets = [new(19132, join), new(50123, join.AddSeconds(-4))];
        Check(Now() == kind, type + " recognised");
        sockets = [new(19132, join), new(50999, join.AddMinutes(-3))];
        Check(Now() == "menu", type + " left when its sockets close");
        join = join.AddSeconds(2);
        Record((type, join));
        sockets = [new(19132, join), new(50001, join.AddMinutes(-9)), new(50002, join.AddMinutes(-2))];
        Check(Now() == kind, type + " recognised after a long pack download");
        sockets = [new(19132, join), new(50001, join.AddMinutes(-9))];
        Check(Now() == "menu", type + " left after a long pack download");
    }
    sockets = null;
    join = join.AddSeconds(2);
    Record(("ExternalServer", join));
    Check(Now() == "server", "an unreadable socket table does not hide the recorded join");
    sockets = [new(50123, started.AddMinutes(-20))];
    Record(("ExternalServer", started.AddMinutes(-20)));
    Check(Now() == "menu", "joins of an earlier game run are ignored");
    foreach (string bad in new[] { "", "{", "[]", "{\"entries\":[1,{},{\"lastSuccessfulJoinTimeEpochSeconds\":\"x\"}]}",
        "{\"entries\":[{\"lastSuccessfulJoinTimeEpochSeconds\":999999999999999,\"target\":{\"type\":\"RealmWorld\"}}]}" })
    {
        File.WriteAllText(json, bad);
        Check(GameActivity.LastJoin(json) == null && Now() == "menu", "damaged record ignored");
    }
}
finally { root.Delete(true); }

foreach (var address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
{
    var before = DateTime.UtcNow;
    using var udp = new UdpClient(new IPEndPoint(address, 0));
    int port = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
    var found = GameActivity.OpenSockets(pid)!.Where(socket => socket.Port == port).ToArray();
    Check(found.Length == 1 && Math.Abs((found[0].OpenedUtc - before).TotalSeconds) < 5, address.AddressFamily + " socket with its opening time");
    udp.Close();
    Check(GameActivity.OpenSockets(pid)!.All(socket => socket.Port != port), "closed socket disappears");
}

// The real folders, read only, to measure the cost on this PC.
var clock = Stopwatch.StartNew();
GameActivity.Read(pid, started);
Console.WriteLine($"Real folders read in {clock.ElapsedMilliseconds} ms");
Console.WriteLine($"{passed} checks passed.");
