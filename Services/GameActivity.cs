using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace KoklukBedrockModloader;

// Tells what the player is doing without touching the game. Only three things are read, all from outside:
//  1. which world database files the game holds open (their own world),
//  2. the join the game itself writes to minecraftpe\recentlyPlayed (server, Realm, friend's or LAN world),
//  3. which UDP sockets of the game are open, to notice that the player left such a session.
// World, server and Realm names stay on this PC; only the kind is returned.
internal static class GameActivity
{
    internal const string Menu = "menu", World = "world", Server = "server", Realm = "realm", Friend = "friend", Lan = "lan";

    internal readonly record struct Join(string Kind, DateTime Utc);
    internal readonly record struct Socket(int Port, DateTime OpenedUtc);

    static IEnumerable<string> DataRoots()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new[] { "Minecraft Bedrock", "Minecraft Bedrock Preview" }.Select(name => Path.Combine(appData, name));
    }

    // Null means that the state cannot be told, so nothing is claimed.
    internal static string? Read(int pid, DateTime startedUtc) => Read(DataRoots(), pid, startedUtc, () => OpenSockets(pid));

    internal static string? Read(IEnumerable<string> roots, int pid, DateTime startedUtc, Func<IReadOnlyList<Socket>?> sockets)
    {
        try
        {
            var games = roots.SelectMany(UserFolders).ToArray();
            if (games.Any(folder => HasOpenWorld(folder, pid, startedUtc))) { seenWorld = (pid, startedUtc); return World; }
            var records = games.Select(folder => Path.Combine(folder, "minecraftpe", "recentlyPlayed")).Where(Directory.Exists).ToArray();
            // Older game versions do not record joins, so a server cannot be told apart from the menu there.
            if (records.Length == 0) return null;
            Join? last = null;
            foreach (string file in records.SelectMany(folder => Directory.EnumerateFiles(folder, "*.json")))
                if (LastJoin(file) is { } join && (last == null || join.Utc > last.Value.Utc)) last = join;
            // The time is stored in whole seconds.
            if (last is not { } latest || latest.Utc < startedUtc.AddSeconds(-1)) return Menu;
            // A world was joined but its open files were never seen, so leaving it cannot be noticed either.
            if (latest.Kind == World) return seenWorld == (pid, startedUtc) ? Menu : null;
            // The game itself recorded this join, so it counts until its connection is seen closing.
            return SessionOpen(sockets(), latest.Utc) == false ? Menu : latest.Kind;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    static IEnumerable<string> UserFolders(string root)
    {
        string users = Path.Combine(root, "Users");
        return Directory.Exists(users)
            ? Directory.EnumerateDirectories(users).Select(user => Path.Combine(user, "games", "com.mojang")).Where(Directory.Exists) : [];
    }

    static bool HasOpenWorld(string games, int pid, DateTime startedUtc)
    {
        string worlds = Path.Combine(games, "minecraftWorlds");
        if (!Directory.Exists(worlds)) return false;
        foreach (string world in Directory.EnumerateDirectories(worlds))
        {
            string database = Path.Combine(world, "db");
            // Opening a world creates new database files, so folders untouched since the game started are skipped.
            if (Directory.GetLastWriteTimeUtc(database) < startedUtc.AddSeconds(-5)) continue;
            // The game keeps the manifest and the write log of a running world open.
            foreach (string pattern in new[] { "MANIFEST-*", "*.log" })
                foreach (string file in Directory.EnumerateFiles(database, pattern))
                    if (IsOpenBy(file, pid)) return true;
        }
        return false;
    }

    internal static Join? LastJoin(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length is 0 or > 1024 * 1024) return null;
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("entries", out var entries) ||
                entries.ValueKind != JsonValueKind.Array) return null;
            Join? last = null;
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object ||
                    !entry.TryGetProperty("lastSuccessfulJoinTimeEpochSeconds", out var time) || time.ValueKind != JsonValueKind.Number ||
                    !time.TryGetInt64(out long seconds) || seconds is < 0 or > 253402300799 ||
                    !entry.TryGetProperty("target", out var target) || target.ValueKind != JsonValueKind.Object ||
                    !target.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) continue;
                string? kind = type.GetString() switch
                {
                    "LocalWorld" => World, "RealmWorld" => Realm, "FriendWorld" => Friend, "LanWorld" => Lan,
                    // Featured servers are recorded as "Experience".
                    "ExternalServer" or "Experience" => Server,
                    { } other when other.Contains("Server", StringComparison.OrdinalIgnoreCase) => Server,
                    _ => null
                };
                var utc = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
                if (kind != null && (last == null || utc > last.Value.Utc)) last = new(kind, utc);
            }
            return last;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    // A session opens its own UDP sockets while joining. When all of them are gone, the player has left.
    // The join is recorded after the server's packs are downloaded, so the sockets can be minutes older than it.
    // Null: no such socket was found, so nothing can be said about leaving.
    static readonly HashSet<int> SharedPorts = [7551, 19132, 19133, 5353, 1900]; // Discovery sockets, also open in the menu.
    static readonly object Gate = new();
    static DateTime seenJoin;
    static HashSet<Socket> seenSockets = [];
    static (int Pid, DateTime Started) seenWorld;

    internal static bool? SessionOpen(IReadOnlyList<Socket>? sockets, DateTime joinUtc)
    {
        if (sockets == null) return null;
        lock (Gate)
        {
            if (seenJoin != joinUtc)
            {
                var own = sockets.Where(socket => !SharedPorts.Contains(socket.Port) &&
                    socket.OpenedUtc >= joinUtc.AddMinutes(-5) && socket.OpenedUtc <= joinUtc.AddSeconds(15)).ToArray();
                var session = own.Where(socket => socket.OpenedUtc >= joinUtc.AddSeconds(-25)).ToArray();
                // Without one from the join itself, the latest one before it belongs to the session.
                if (session.Length == 0 && own.Length > 0)
                {
                    var newest = own.Max(socket => socket.OpenedUtc);
                    session = own.Where(socket => socket.OpenedUtc >= newest.AddSeconds(-2)).ToArray();
                }
                if (session.Length == 0) return null;
                seenJoin = joinUtc;
                seenSockets = [.. session];
            }
            return sockets.Any(seenSockets.Contains);
        }
    }

    // ---- Windows queries ----

    [StructLayout(LayoutKind.Sequential)]
    struct IoStatus { public nint Status; public nuint Information; }

    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationFile(SafeFileHandle file, out IoStatus status, nint buffer, int length, int kind);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    // Asks Windows for the processes using a file. Attribute access never blocks the game from using it.
    internal static bool IsOpenBy(string path, int pid)
    {
        using var file = CreateFileW(path, 0x80 /* FILE_READ_ATTRIBUTES */, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, 0, 0);
        if (file.IsInvalid) return false;
        const int size = 1024;
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQueryInformationFile(file, out _, buffer, size, 47 /* FileProcessIdsUsingFileInformation */) != 0) return false;
            int count = Math.Min(Marshal.ReadInt32(buffer), (size - IntPtr.Size) / IntPtr.Size);
            for (int i = 0; i < count; i++)
                if (Marshal.ReadIntPtr(buffer, IntPtr.Size * (i + 1)) == pid) return true;
            return false;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedUdpTable(nint table, ref int size, bool order, int family, int kind, uint reserved);

    internal static IReadOnlyList<Socket>? OpenSockets(int pid)
    {
        var result = new List<Socket>();
        // Row layouts of MIB_UDPROW_OWNER_MODULE and MIB_UDP6ROW_OWNER_MODULE.
        return Read(2, 160, 4, 8, 16) && Read(23, 176, 20, 24, 32) ? result : null;

        bool Read(int family, int row, int portAt, int pidAt, int timeAt)
        {
            int size = 0;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                nint table = size == 0 ? 0 : Marshal.AllocHGlobal(size);
                try
                {
                    uint error = GetExtendedUdpTable(table, ref size, false, family, 2 /* UDP_TABLE_OWNER_MODULE */, 0);
                    if (error == 122) { size += row * 16; continue; }
                    if (error != 0 || table == 0) return error == 0;
                    int count = Marshal.ReadInt32(table);
                    for (int i = 0; i < count; i++)
                    {
                        nint entry = table + 8 + i * row;
                        if (Marshal.ReadInt32(entry, pidAt) != pid) continue;
                        long opened = Marshal.ReadInt64(entry, timeAt);
                        result.Add(new((ushort)IPAddress.NetworkToHostOrder((short)Marshal.ReadInt32(entry, portAt)),
                            opened > 0 ? DateTime.FromFileTimeUtc(opened) : DateTime.MinValue));
                    }
                    return true;
                }
                finally { if (table != 0) Marshal.FreeHGlobal(table); }
            }
            return false;
        }
    }
}
