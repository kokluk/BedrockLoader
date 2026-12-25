using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KoklukBedrockModloader;

internal sealed record CurseImage(Uri Full, Uri Thumbnail, string Title);
internal sealed record CurseVideo(Uri Link, Uri? Thumbnail, string Title);
internal sealed record CurseDetails(string Description, IReadOnlyList<CurseImage> Images, IReadOnlyList<CurseVideo> Videos,
    IReadOnlyList<string> Categories, long Downloads, DateTimeOffset? Updated);
internal sealed record CursePageStyle(string Background, string Card, string Text, string Muted, string Accent, bool Light);
internal sealed record CursePageLabels(string Language, string Downloads, string Updated, string Gallery, string Videos, string About, string Close);

internal static partial class CurseForgeApi
{
    const string Site = "https://www.curseforge.com";
    const RegexOptions Html = RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant;

    static Uri? Web(string value) => Uri.TryCreate(value.StartsWith("//", StringComparison.Ordinal) ? "https:" + value : value, UriKind.Absolute, out var uri)
        && uri.Scheme == "https" && uri.UserInfo.Length == 0 ? uri : null;

    static IEnumerable<JsonElement> Items(JsonElement value, string property) =>
        value.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];

    static long Downloads(JsonElement mod) =>
        mod.TryGetProperty("downloadCount", out var count) && count.ValueKind == JsonValueKind.Number ? (long)Math.Max(0, count.GetDouble()) : 0;

    public static async Task<CurseDetails> DetailsAsync(HttpClient http, string key, CursePack pack, CancellationToken cancel)
    {
        var modRequest = Request(http, key, $"mods/{pack.Id}", cancel);
        var descriptionRequest = Request(http, key, $"mods/{pack.Id}/description", cancel);
        await Task.WhenAll(modRequest, descriptionRequest);
        using var mod = await modRequest;
        using var description = await descriptionRequest;
        return ParseDetails(mod.RootElement.GetProperty("data"), Text(description.RootElement, "data"));
    }

    public static CurseDetails ParseDetails(JsonElement mod, string description)
    {
        var images = new List<CurseImage>();
        var videos = new List<CurseVideo>();
        foreach (var item in Items(mod, "screenshots").Concat(Items(mod, "galleryItems")).Concat(Items(mod, "videos")))
        {
            string title = Text(item, "title");
            var thumbnail = Cdn(Text(item, "thumbnailUrl"));
            if (Web(Text(item, "url")) is not { } link) continue;
            if (IsCdn(link))
            {
                if (images.All(image => image.Full != link)) images.Add(new CurseImage(link, thumbnail ?? link, title));
            }
            else if (videos.All(video => video.Link != link)) videos.Add(new CurseVideo(link, thumbnail, title));
        }
        return new CurseDetails(description, images, videos,
            Items(mod, "categories").Select(item => Text(item, "name")).Where(name => name.Length > 0).Distinct().ToArray(),
            Downloads(mod),
            DateTimeOffset.TryParse(Text(mod, "dateModified"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var updated) ? updated : null);
    }

    // CurseForge wraps outgoing links as /linkout?remoteUrl=<address encoded twice>.
    public static Uri? ResolveLink(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return null;
        if (uri.Host.EndsWith("curseforge.com", StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath.Equals("/linkout", StringComparison.OrdinalIgnoreCase))
        {
            var target = Regex.Match(uri.Query, "[?&]remoteUrl=([^&]+)", Html);
            if (!target.Success || !Uri.TryCreate(Uri.UnescapeDataString(Uri.UnescapeDataString(target.Groups[1].Value)), UriKind.Absolute, out uri)) return null;
        }
        return uri.Scheme is "https" or "http" ? uri : null;
    }

    // The page also runs without scripts and with a strict content policy; this keeps the layout tidy.
    public static string CleanDescription(string html)
    {
        html = Regex.Replace(html, "<!--.*?-->", "", Html);
        html = Regex.Replace(html, @"<(script|style|object|template|noscript|title)\b[^>]*>.*?</\1\s*>", "", Html);
        html = Regex.Replace(html, "<iframe\\b[^>]*?\\bsrc\\s*=\\s*[\"']([^\"']+)[\"'][^>]*>(?:.*?</iframe\\s*>)?", match =>
        {
            if (Web(WebUtility.HtmlDecode(match.Groups[1].Value)) is not { } source) return "";
            var id = Regex.Match(source.AbsoluteUri, @"(?:youtube(?:-nocookie)?\.com/embed/|youtu\.be/)([\w-]{6,20})", Html);
            return id.Success
                ? VideoCard(new Uri("https://www.youtube.com/watch?v=" + id.Groups[1].Value), new Uri($"https://i.ytimg.com/vi/{id.Groups[1].Value}/hqdefault.jpg"), "YouTube")
                : VideoCard(source, null, source.Host);
        }, Html);
        html = Regex.Replace(html, @"</?(script|style|object|embed|iframe|form|meta|link|base|html|head|body|input|button|textarea|select|frame|frameset)\b[^>]*>", "", Html);
        html = Regex.Replace(html, "\\b(href|src)\\s*=\\s*([\"'])//", "$1=$2https://", Html);
        html = Regex.Replace(html, "\\b(href|src)\\s*=\\s*([\"'])/", "$1=$2" + Site + "/", Html);
        return Regex.Replace(html, "\\bsrc\\s*=\\s*([\"'])http://", "src=$1https://", Html);
    }

    static string Encode(string value) => WebUtility.HtmlEncode(value);

    static string VideoCard(Uri link, Uri? thumbnail, string title) =>
        $"<a class=\"video\" href=\"{Encode(link.AbsoluteUri)}\">{(thumbnail == null ? "" : $"<img src=\"{Encode(thumbnail.AbsoluteUri)}\" alt=\"\">")}<span>&#9654;&ensp;{Encode(title)}</span></a>";

    public static string BuildPage(CursePack pack, CurseDetails details, CursePageStyle style, CursePageLabels labels)
    {
        var culture = CultureInfo.GetCultureInfo(labels.Language == "tr" ? "tr-TR" : "en-US");
        var page = new StringBuilder();
        page.Append($$"""
            <!DOCTYPE html><html lang="{{labels.Language}}"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src https: data:; style-src 'unsafe-inline'; form-action 'none'; base-uri 'none'">
            <meta name="referrer" content="no-referrer"><title>{{Encode(pack.Name)}}</title><style>
            :root{color-scheme:{{(style.Light ? "light" : "dark")}};--bg:{{style.Background}};--card:{{style.Card}};--text:{{style.Text}};--muted:{{style.Muted}};--accent:{{style.Accent}} }
            *{box-sizing:border-box}
            html{scroll-behavior:smooth;scrollbar-color:color-mix(in srgb,var(--accent) 60%,var(--bg)) transparent;scrollbar-width:thin}
            body{margin:0;background:var(--bg);color:var(--text);font:15px/1.65 "Segoe UI Variable Text","Segoe UI",sans-serif;overflow-wrap:anywhere}
            main{max-width:1080px;margin:0 auto;padding:20px 28px 56px}
            header{display:flex;gap:22px;align-items:center;padding:22px;border-radius:16px;background:linear-gradient(120deg,color-mix(in srgb,var(--accent) 20%,var(--card)),var(--card) 65%)}
            header img{width:112px;height:112px;object-fit:cover;border-radius:14px;flex:none}
            h1{font-size:27px;line-height:1.2;margin:0 0 4px}
            h2.part{font-size:18px;margin:32px 0 12px}
            .muted{color:var(--muted)} header p{margin:6px 0 0}
            .chips{display:flex;flex-wrap:wrap;gap:8px;margin-top:12px}
            .chips span{padding:3px 12px;border-radius:99px;font-size:13px;background:color-mix(in srgb,var(--text) 9%,transparent)}
            .chips .key{background:color-mix(in srgb,var(--accent) 24%,transparent)}
            .shots{display:grid;grid-template-columns:repeat(auto-fill,minmax(230px,1fr));gap:12px}
            .shots a{display:block;aspect-ratio:16/9;border-radius:12px;overflow:hidden;background:var(--card)}
            .shots img{width:100%;height:100%;object-fit:cover;transition:transform .25s}
            .shots a:hover img{transform:scale(1.05)}
            .shots a:focus-visible,.video:focus-visible{outline:2px solid var(--accent);outline-offset:2px}
            .view{display:none;position:fixed;inset:0;z-index:9;padding:20px;background:rgba(0,0,0,.9);color:#fff}
            .view:target{display:grid;grid-template:1fr auto/56px 1fr 56px;align-items:center;justify-items:center}
            .view img{grid-column:2;max-width:100%;max-height:calc(100vh - 90px);border-radius:10px;object-fit:contain}
            .view p{grid-column:1/-1;margin:10px 0 0}
            .view a.nav{color:#fff;font-size:40px;text-decoration:none;padding:10px 14px;z-index:1}
            .view a.shut{position:absolute;inset:0} .view a.x{position:absolute;top:10px;right:20px;font-size:30px;color:#fff;text-decoration:none;z-index:1}
            .videos{display:flex;flex-wrap:wrap;gap:12px}
            .video{display:inline-block;width:300px;max-width:100%;border-radius:12px;overflow:hidden;background:var(--card);color:var(--text);text-decoration:none}
            .video img{display:block;width:100%;aspect-ratio:16/9;object-fit:cover;margin:0;border-radius:0} .video span{display:block;padding:9px 14px}
            article{padding:6px 24px 18px;border-radius:16px;background:var(--card)}
            article img{max-width:100%;height:auto;border-radius:8px}
            article a:not(.video){color:color-mix(in srgb,var(--accent) 60%,var(--text))}
            article table{border-collapse:collapse;display:block;overflow-x:auto} article td,article th{border:1px solid color-mix(in srgb,var(--text) 20%,transparent);padding:6px 10px}
            article pre{overflow-x:auto;padding:12px;border-radius:8px;background:var(--bg)} article hr{border:0;border-top:1px solid color-mix(in srgb,var(--text) 18%,transparent)}
            article blockquote{margin:12px 0;padding-left:14px;border-left:3px solid var(--accent)}
            @media(prefers-reduced-motion:reduce){*{transition:none!important;scroll-behavior:auto!important} }
            </style></head><body><main id="top"><header>
            """);
        if (pack.Logo != null) page.Append($"<img src=\"{Encode(pack.Logo.AbsoluteUri)}\" alt=\"\">");
        page.Append($"<div><h1>{Encode(pack.Name)}</h1><div class=\"muted\">{Encode(pack.Authors)}</div><p>{Encode(pack.Summary)}</p><div class=\"chips\">");
        page.Append($"<span class=\"key\">{details.Downloads.ToString("N0", culture)} {Encode(labels.Downloads)}</span>");
        if (details.Updated is { } updated) page.Append($"<span class=\"key\">{Encode(labels.Updated)}: {updated.ToLocalTime().ToString("d MMMM yyyy", culture)}</span>");
        foreach (string category in details.Categories) page.Append($"<span>{Encode(category)}</span>");
        page.Append("</div></div></header>");

        if (details.Images.Count > 0)
        {
            page.Append($"<h2 class=\"part\" id=\"gallery\">{Encode(labels.Gallery)} ({details.Images.Count})</h2><div class=\"shots\">");
            for (int i = 0; i < details.Images.Count; i++)
                page.Append($"<a href=\"#shot-{i}\" title=\"{Encode(details.Images[i].Title)}\"><img src=\"{Encode(details.Images[i].Thumbnail.AbsoluteUri)}\" alt=\"{Encode(details.Images[i].Title)}\"></a>");
            page.Append("</div>");
        }
        if (details.Videos.Count > 0)
        {
            page.Append($"<h2 class=\"part\">{Encode(labels.Videos)}</h2><div class=\"videos\">");
            foreach (var video in details.Videos) page.Append(VideoCard(video.Link, video.Thumbnail, video.Title.Length > 0 ? video.Title : video.Link.Host));
            page.Append("</div>");
        }
        // Viewers come before the author's markup so that unclosed tags cannot swallow them.
        for (int i = 0; i < details.Images.Count; i++)
        {
            int last = details.Images.Count - 1;
            page.Append($"<div class=\"view\" id=\"shot-{i}\"><a class=\"shut\" href=\"#gallery\" aria-label=\"{Encode(labels.Close)}\"></a><a class=\"x\" href=\"#gallery\" title=\"{Encode(labels.Close)}\">&times;</a>");
            page.Append($"<a class=\"nav\" href=\"#shot-{(i == 0 ? last : i - 1)}\">&#8249;</a><img loading=\"lazy\" src=\"{Encode(details.Images[i].Full.AbsoluteUri)}\" alt=\"\"><a class=\"nav\" href=\"#shot-{(i == last ? 0 : i + 1)}\">&#8250;</a>");
            page.Append($"<p>{Encode(details.Images[i].Title)}</p></div>");
        }
        page.Append($"<h2 class=\"part\">{Encode(labels.About)}</h2><article>{CleanDescription(details.Description)}</article></main></body></html>");
        return page.ToString();
    }
}
