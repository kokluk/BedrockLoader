using KoklukBedrockModloader;

int passed = 0;
void Assert(bool ok, string name) { if (!ok) throw new Exception("FAIL " + name); passed++; Console.WriteLine("PASS " + name); }
foreach (var (text, kind) in new[]
{
    ("Uygulama başlatıldı", LogKind.Launcher), ("Application started", LogKind.Launcher),
    ("Mod kuruldu: ForceCloseOreUI 26.70+", LogKind.Mods), ("Yerel mod klasörü açıldı", LogKind.Mods),
    ("Seçilen 2 mod dosyası silindi", LogKind.Mods), ("Deleted 2 checked mod file(s)", LogKind.Mods),
    ("Mod kurulamadı: X: hata", LogKind.Error), ("Update check failed: timeout", LogKind.Error),
    ("Güncelleme dosyası silinemedi: x", LogKind.Error), ("Discord etkinlik isteğini reddetti.", LogKind.Error),
    ("Ana dünyalar geri taşınamadı: x", LogKind.Error), ("Discord etkinlik güncellemesini onayladı.", LogKind.Discord),
    ("Doğrulanmış güncelleme yükleyicisi başlatıldı: v0.19", LogKind.Updates),
    ("3 CurseForge paketi kuruldu, proje 5", LogKind.Packs), ("Paket silindi: x", LogKind.Packs),
    ("Ana dünyaların Minecraft klasörüne geri taşındı", LogKind.Packs)
}) Assert(ActivityLog.Classify(text) == kind, $"{kind}: {text}");

var entries = ActivityLog.Parse(["[2026-12-25 23:59:59] A", "[2026-12-26 00:00:01] A", "[2026-12-26 00:00:02] A", "broken line", "", "[2026-99-99 00:00:00] B", "[2026-12-26 00:00:03] C"]);
Assert(entries.Select(entry => (entry.Text, entry.Count)).SequenceEqual([("C", 1), ("A", 2), ("A", 1)]), "newest first, repeats of one day are counted, damaged lines are skipped");
Assert(entries[1].Time.Second == 2, "a repeated entry shows its last time");
Console.WriteLine($"{passed} checks passed.");
