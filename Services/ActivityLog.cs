using System.Globalization;
using System.Text.RegularExpressions;

namespace KoklukBedrockModloader;

internal enum LogKind { Launcher, Mods, Packs, Updates, Discord, Error }

internal sealed record LogEntry(DateTime Time, string Text, LogKind Kind, int Count = 1);

// Turns the lines of logs.txt ("[2026-12-26 01:21:21] text") into entries, newest first.
internal static partial class ActivityLog
{
    [GeneratedRegex(@"^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\] (.+)$")]
    private static partial Regex Line();
    // Turkish failures end in "-emedi" or "-amadı".
    [GeneratedRegex(@"[ea]m[ea]d[iı]\b|başarısız|reddetti|\bfailed\b|\bcould not\b|\brejected\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Failure();
    [GeneratedRegex(@"\bmods?\b|\bmod(ları|u|una)\b|modloader", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Mod();
    [GeneratedRegex(@"\bpacks?\b|\bpack\(s\)|paket|curseforge|add-on|eklenti|\bworlds?\b|dünya", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pack();
    [GeneratedRegex(@"\bupdate|güncelleme", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Update();

    internal static LogKind Classify(string text) =>
        Failure().IsMatch(text) ? LogKind.Error
        : text.Contains("Discord", StringComparison.OrdinalIgnoreCase) ? LogKind.Discord
        : Mod().IsMatch(text) ? LogKind.Mods
        : Update().IsMatch(text) ? LogKind.Updates
        : Pack().IsMatch(text) ? LogKind.Packs
        : LogKind.Launcher;

    // The same message several times in a row becomes one entry with a count.
    internal static List<LogEntry> Parse(IEnumerable<string> lines)
    {
        var result = new List<LogEntry>();
        foreach (string line in lines)
        {
            var match = Line().Match(line);
            if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) continue;
            string text = match.Groups[2].Value.Trim();
            if (result.Count > 0 && result[^1] is var last && last.Text == text && last.Time.Date == time.Date)
                result[^1] = last with { Time = time, Count = last.Count + 1 };
            else result.Add(new(time, text, Classify(text)));
        }
        result.Reverse();
        return result;
    }
}
