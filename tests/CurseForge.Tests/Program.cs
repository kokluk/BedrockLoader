using KoklukBedrockModloader;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

int passed = 0;
void Assert(bool condition, string label) { if (!condition) throw new Exception(label); passed++; Console.WriteLine("PASS " + label); }
async Task Reject(Func<Task> action, string label) { try { await action(); } catch { passed++; Console.WriteLine("PASS " + label); return; } throw new Exception("Expected rejection: " + label); }
string Catalog(int category, int game = 78022, bool allowed = true, string website = "https://www.curseforge.com/minecraft-bedrock/texture-packs/example") => JsonSerializer.Serialize(new
{
    data = new[] { new { id = 123, gameId = game, classId = category, name = "Example", summary = "Test pack", authors = new[] { new { name = "Creator" } }, logo = new { thumbnailUrl = "https://media.forgecdn.net/avatars/example.png" }, links = new { websiteUrl = website }, allowModDistribution = allowed } },
    pagination = new { index = 0, resultCount = 2, totalCount = 8 }
});
CursePage Parse(string json, int category) { using var doc = JsonDocument.Parse(json); return CurseForgeApi.ParseSearch(doc.RootElement, category); }
Assert(Parse(Catalog(6929), 6929).Packs.Count == 1, "resource category parsed");
Assert(Parse(Catalog(4984), 4984).Packs.Count == 1, "behavior category parsed");
Assert(Parse(Catalog(6913), 6929).Packs.Count == 0, "world class excluded");
Assert(Parse(Catalog(6929, 432), 6929).Packs.Count == 0, "Java projects excluded");
Assert(Parse(Catalog(4984), 6929).Packs.Count == 0, "categories stay separated");
Assert(!Parse(Catalog(6929, allowed: false), 6929).Packs.Single().CanDistribute, "distribution opt-out respected");
Assert(Parse(Catalog(6929, website: "https://example.com/"), 6929).Packs.Count == 0, "untrusted project URL excluded");
Assert(Parse(Catalog(6929), 6929).HasNext, "pagination metadata used");
Assert(!CurseForgeApi.IsCdn(new Uri("https://forgecdn.net.evil.example/file")), "CDN lookalike rejected");
Assert(!CurseForgeApi.IsCdn(new Uri("http://edge.forgecdn.net/file")), "HTTP CDN rejected");
Assert(!CurseForgeApi.IsCdn(new Uri("https://name:secret@edge.forgecdn.net/file")), "userinfo rejected");
Assert(!CurseForgeApi.IsPackFile("example.mcworld"), "world extension excluded");
using (var mod = JsonDocument.Parse("""
    {"downloadCount":1234567.0,"dateModified":"2026-12-01T10:00:00Z","categories":[{"name":"Realistic"}],
     "screenshots":[{"title":"One","url":"https://media.forgecdn.net/a.png","thumbnailUrl":"https://media.forgecdn.net/a-small.png"},{"title":"Bad","url":"javascript:alert(1)"}],
     "galleryItems":[{"title":"Again","url":"https://media.forgecdn.net/a.png"},{"title":"Two","url":"https://media.forgecdn.net/b.png"}],
     "videos":[{"title":"Trailer","url":"https://www.youtube.com/watch?v=abcdefghijk"}]}
    """))
{
    var details = CurseForgeApi.ParseDetails(mod.RootElement, "<p>Hello <b>world</b></p><script>alert(1)</script><a href=\"/projects/x\">x</a><iframe src=\"https://www.youtube.com/embed/abcdefghijk\"></iframe>");
    Assert(details.Images.Count == 2 && details.Videos.Count == 1, "detail page keeps every photo once and lists videos");
    Assert(details.Images[0].Thumbnail.AbsolutePath == "/a-small.png" && details.Images[1].Thumbnail == details.Images[1].Full, "photo thumbnails fall back to the full photo");
    var pack = Parse(Catalog(6929), 6929).Packs.Single() with { Name = "<img src=x onerror=1>" };
    string html = CurseForgeApi.BuildPage(pack, details, new("#000", "#111", "#fff", "#aaa", "#0f8", false), new("tr", "indirme", "Güncelleme", "Fotoğraflar", "Videolar", "Açıklama", "Kapat"));
    Assert(html.Contains("<p>Hello <b>world</b></p>") && html.Contains("1.234.567 indirme"), "detail page shows the description and downloads");
    Assert(!html.Contains("<script") && !html.Contains("<iframe") && !html.Contains("<img src=x"), "detail page drops scripts and frames and escapes names");
    Assert(html.Contains("href=\"https://www.curseforge.com/projects/x\"") && html.Contains("i.ytimg.com/vi/abcdefghijk"), "site links and embedded videos are resolved");
}
using (var empty = JsonDocument.Parse("{}"))
    Assert(CurseForgeApi.ParseDetails(empty.RootElement, "") is { Images.Count: 0, Updated: null }, "projects without photos are accepted");
Assert(CurseForgeApi.ResolveLink("https://www.curseforge.com/linkout?remoteUrl=https%253a%252f%252fexample.com%252fa")?.AbsoluteUri == "https://example.com/a", "outgoing links are unwrapped");
Assert(CurseForgeApi.ResolveLink("https://www.curseforge.com/linkout?remoteUrl=file%253a%252f%252f%252fc%253a%252fx") == null && CurseForgeApi.ResolveLink("ms-settings:about") == null, "only web links may be opened");
CurseFile? FileChoice(string name = "example.mcpack", string url = "https://edge.forgecdn.net/files/example.mcpack", long size = 1024, string? hash = null)
{
    using var json = JsonDocument.Parse(JsonSerializer.Serialize(new { data = new[] { new { fileName = name, isAvailable = true, fileLength = size, downloadUrl = url, fileDate = "2026-10-28T00:00:00Z", hashes = new[] { new { algo = 1, value = hash ?? new string('a', 40) } } } } }));
    return CurseForgeApi.PickFile(json.RootElement);
}
Assert(FileChoice() is not null, "available Bedrock file selected");
Assert(FileChoice("world.mcworld") is null, "world downloads never selected");
Assert(FileChoice("../file.mcpack") is null, "unsafe file name rejected");
Assert(FileChoice(url: "https://example.com/file.mcpack") is null, "untrusted download rejected");
Assert(FileChoice(size: CurseForgeApi.MaxDownload + 1) is null, "oversized download rejected");
Assert(FileChoice(hash: "bad") is null, "missing verification hash rejected");

using (var handler = new FakeHandler(request =>
{
    Assert(request.RequestUri!.Host == "api.curseforge.com", "key sent only to API host");
    Assert(request.Headers.GetValues("x-api-key").Single() == "fixture-key", "API key sent in header");
    Assert(!request.RequestUri.AbsoluteUri.Contains("fixture-key"), "key absent from URL");
    Assert(request.RequestUri.Query.Contains("classId=6929"), "request uses resource class");
    return Reply(Encoding.UTF8.GetBytes(Catalog(6929)), "application/json");
}))
using (var http = new HttpClient(handler))
    Assert((await CurseForgeApi.SearchAsync(http, "fixture-key", 6929, "test", 0, default)).Packs.Count == 1, "search client parses API response");

using (var handler = new FakeHandler(request =>
{
    if (request.RequestUri!.AbsolutePath.EndsWith("/categories", StringComparison.Ordinal))
        return Reply(Encoding.UTF8.GetBytes("""
            {"data":[
              {"id":10,"slug":"maps","isClass":false,"classId":6929,"name":"Other"},
              {"id":6913,"slug":"Maps","isClass":true,"name":"Maps"},
              {"id":20,"slug":"survival","isClass":false,"classId":6913,"name":"Survival"}
            ]}
            """), "application/json");
    Assert(request.RequestUri.Query.Contains("classId=6913"), "search uses the Bedrock world class");
    return Reply(Encoding.UTF8.GetBytes(Catalog(6913, website: "https://www.curseforge.com/minecraft-bedrock/maps/example")), "application/json");
}))
using (var http = new HttpClient(handler))
{
    var maps = await CurseForgeApi.WorldCategoriesAsync(http, "fixture-key", default);
    Assert(maps.ClassId == 6913 && maps.Categories.SequenceEqual([(20, "Survival")]), "world class and its subcategories resolved from the Bedrock catalog");
    Assert((await CurseForgeApi.SearchAsync(http, "fixture-key", maps.ClassId, "", 0, default)).Packs.Count == 1, "Bedrock map appears in search results");
}

using (var handler = new FakeHandler(request =>
{
    string query = request.RequestUri!.Query;
    if (request.RequestUri.AbsolutePath.EndsWith("/categories", StringComparison.Ordinal))
    {
        bool java = query.Contains("gameId=432");
        Assert(query.Contains(java ? "classId=6552" : "classId=4984"), "categories are requested for one class");
        return Reply(Encoding.UTF8.GetBytes(java
            ? """{"data":[{"id":6553,"classId":6552,"name":"Realistic"},{"id":6552,"isClass":true,"name":"Shaders"}]}"""
            : """{"data":[{"id":4984,"isClass":true,"name":"Addons"},{"id":31,"classId":4984,"name":"Survival"},{"id":32,"classId":6929,"name":"Other class"},{"id":33,"classId":4984,"name":""}]}"""), "application/json");
    }
    Assert(query.Contains("categoryId=31") && query.Contains($"pageSize={CurseForgeApi.PageSize}"), "a chosen category filters the page");
    return Reply(Encoding.UTF8.GetBytes(Catalog(4984)), "application/json");
}))
using (var http = new HttpClient(handler))
{
    Assert((await CurseForgeApi.CategoriesAsync(http, "fixture-key", CurseForgeApi.Behaviors, default)).SequenceEqual([(31, "Survival")]), "add-on categories exclude other classes and empty names");
    Assert((await CurseForgeApi.CategoriesAsync(http, "fixture-key", CurseForgeApi.Shaders, default, shaders: true)).SequenceEqual([(6553, "Realistic")]), "shader categories come from the Java catalog");
    Assert((await CurseForgeApi.SearchAsync(http, "fixture-key", CurseForgeApi.Behaviors, "", 0, default, filter: 31)).Packs.Count == 1, "category results parsed");
    await Reject(() => CurseForgeApi.SearchAsync(http, "fixture-key", CurseForgeApi.Behaviors, "", CurseForgeApi.LastResult, default), "pages past the API limit are rejected");
    Assert(CurseForgeApi.PageSize % 3 == 0, "a page fills whole rows of three cards");
}

byte[] Archive(string type, string path = "manifest.json")
{
    using var memory = new MemoryStream();
    using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
    using (var writer = new StreamWriter(zip.CreateEntry(path).Open())) writer.Write(JsonSerializer.Serialize(new { modules = new[] { new { type } } }));
    return memory.ToArray();
}
string root = Path.Combine(Path.GetTempPath(), "bedrock-curse-tests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
try
{
    byte[] valid = Archive("resources");
    var file = new CurseFile("example.mcpack", new Uri("https://edge.forgecdn.net/files/example.mcpack"), valid.Length, Convert.ToHexString(SHA1.HashData(valid)));
    using var handler = new FakeHandler(request =>
    {
        Assert(!request.Headers.Contains("x-api-key"), "key never forwarded to CDN");
        return Reply(valid, "application/octet-stream");
    });
    using var http = new HttpClient(handler);
    string output = Path.Combine(root, "pack.mcpack");
    await CurseForgeApi.DownloadAsync(http, file, output, default);
    Assert(File.ReadAllBytes(output).SequenceEqual(valid), "verified archive downloaded unchanged");
    await Reject(() => CurseForgeApi.DownloadAsync(http, file, output, default), "existing file is not overwritten");
    Assert(File.ReadAllBytes(output).SequenceEqual(valid), "existing file preserved");
    byte[] worldBytes;
    using (var memory = new MemoryStream())
    {
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
            foreach (string name in new[] { "level.dat", "levelname.txt", "db/CURRENT" })
                using (var entry = zip.CreateEntry(name).Open()) entry.Write(new byte[16]);
        worldBytes = memory.ToArray();
    }
    var worldFile = new CurseFile("world.mcworld", new Uri("https://edge.forgecdn.net/files/world.mcworld"), worldBytes.Length, Convert.ToHexString(SHA1.HashData(worldBytes)));
    using var worldHandler = new FakeHandler(_ => Reply(worldBytes, "application/octet-stream"));
    using var worldHttp = new HttpClient(worldHandler);
    string worldPath = Path.Combine(root, "world.mcworld");
    await Reject(() => CurseForgeApi.DownloadAsync(worldHttp, worldFile, worldPath, default), "plain world fails the pack check");
    Assert(!File.Exists(worldPath), "rejected world cleaned up");
    await CurseForgeApi.DownloadAsync(worldHttp, worldFile, worldPath, default, validateBedrockPack: false);
    Assert(File.ReadAllBytes(worldPath).SequenceEqual(worldBytes), "plain world downloaded when the pack check is off");
    await Reject(() => CurseForgeApi.DownloadAsync(worldHttp, worldFile with { Sha1 = new string('0', 40) }, Path.Combine(root, "bad.mcworld"), default, validateBedrockPack: false), "world hash still verified");
    string bad = Path.Combine(root, "bad.mcpack");
    await Reject(() => CurseForgeApi.DownloadAsync(http, file with { Sha1 = new string('0', 40) }, bad, default), "hash mismatch rejected");
    Assert(!File.Exists(bad), "failed download cleaned up");
    await Reject(() => CurseForgeApi.DownloadAsync(http, file with { Size = valid.Length + 4 }, bad, default), "truncated download rejected");
    foreach (string type in new[] { "resources", "data", "script" })
    {
        string path = Path.Combine(root, type + ".zip"); File.WriteAllBytes(path, Archive(type)); CurseForgeApi.ValidateArchive(path); Assert(true, type + " manifest accepted");
    }
    foreach (string type in new[] { "world_template", "skin_pack", "unknown" })
    {
        string path = Path.Combine(root, type + ".zip"); File.WriteAllBytes(path, Archive(type));
        await Reject(() => { CurseForgeApi.ValidateArchive(path); return Task.CompletedTask; }, type + " manifest rejected");
    }
    string traversal = Path.Combine(root, "traversal.zip"); File.WriteAllBytes(traversal, Archive("resources", "../manifest.json"));
    await Reject(() => { CurseForgeApi.ValidateArchive(traversal); return Task.CompletedTask; }, "archive traversal rejected");
    foreach (string type in new[] { "resources", "world_template" })
    {
        string path = Path.Combine(root, type + ".mcaddon");
        using (var disk = File.Create(path))
        using (var bundle = new ZipArchive(disk, ZipArchiveMode.Create))
        using (var entry = bundle.CreateEntry("pack.mcpack").Open()) entry.Write(Archive(type));
        if (type == "resources") { CurseForgeApi.ValidateArchive(path); Assert(true, "nested resource pack accepted"); }
        else await Reject(() => { CurseForgeApi.ValidateArchive(path); return Task.CompletedTask; }, "world hidden inside addon rejected");
    }
    using var redirectHandler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://example.com/private") } });
    using var redirectHttp = new HttpClient(redirectHandler);
    await Reject(() => CurseForgeApi.DownloadAsync(redirectHttp, file, bad, default), "redirect outside CDN rejected");
    using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
    await Reject(() => CurseForgeApi.DownloadAsync(http, file, bad, cancellation.Token), "cancellation honored");
}
finally { Directory.Delete(root, true); }
foreach (string fixture in args)
{
    if (Path.GetExtension(fixture) == ".json")
    {
        using var json = JsonDocument.Parse(File.ReadAllText(fixture));
        Assert(CurseForgeApi.PickFile(json.RootElement) != null, "live file metadata selects a verified Bedrock download");
    }
    else { CurseForgeApi.ValidateArchive(fixture); Assert(true, "live CurseForge download has valid pack manifests"); }
}
Console.WriteLine($"{passed} checks passed. No user packs were installed or changed.");

static HttpResponseMessage Reply(byte[] bytes, string type)
{
    var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
    response.Content.Headers.ContentType = new(type); return response;
}
sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) { cancel.ThrowIfCancellationRequested(); return Task.FromResult(respond(request)); }
}
