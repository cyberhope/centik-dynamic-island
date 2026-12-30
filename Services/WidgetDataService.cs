using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using Centik.Models;
using Windows.Devices.Geolocation;

namespace Centik.Services;

public class WidgetDataService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Centik/1.0");
        return client;
    }

    public async Task<List<WidgetNewsItemDto>> FetchNewsAsync(string category)
    {
        string cat = (category ?? "tech").Trim().ToLowerInvariant();
        if (cat == "github")
        {
            return await FetchHackerNewsTechAsync();
        }

        (string Source, string Url)[] feeds = cat == "general"
            ? new[]
            {
                ("TRT Haber", "https://www.trthaber.com/sondakika_articles.rss"),
                ("BBC Türkçe", "https://feeds.bbci.co.uk/turkce/rss.xml"),
                ("NTV", "https://www.ntv.com.tr/gundem.rss")
            }
            : new[]
            {
                ("ShiftDelete", "https://shiftdelete.net/feed"),
                ("Webrazzi", "https://webrazzi.com/feed/"),
                ("DonanımHaber", "https://www.donanimhaber.com/rss/tum/")
            };

        foreach (var (srcName, url) in feeds)
        {
            try
            {
                string xml = await Http.GetStringAsync(url);
                var items = ParseRssItems(xml, srcName, 5);
                if (items.Count > 0)
                    return items;
            }
            catch
            {
            }
        }

        return await FetchHackerNewsTechAsync();
    }

    private static List<WidgetNewsItemDto> ParseRssItems(string xml, string sourceName, int maxItems)
    {
        var list = new List<WidgetNewsItemDto>();
        try
        {
            var doc = XDocument.Parse(xml);
            var itemNodes = doc.Descendants().Where(e =>
                string.Equals(e.Name.LocalName, "item", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(e.Name.LocalName, "entry", StringComparison.OrdinalIgnoreCase));

            foreach (var node in itemNodes)
            {
                string rawTitle = node.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value ?? "";
                string title = CleanText(rawTitle);
                if (string.IsNullOrWhiteSpace(title)) continue;

                var linkEl = node.Elements().FirstOrDefault(e => e.Name.LocalName == "link");
                string link = linkEl?.Attribute("href")?.Value ?? linkEl?.Value ?? "";
                link = link.Trim();

                string pubRaw = node.Elements().FirstOrDefault(e =>
                    e.Name.LocalName is "pubDate" or "published" or "updated")?.Value ?? "";
                string timeTxt = FormatRelativeOrShortTime(pubRaw);

                list.Add(new WidgetNewsItemDto
                {
                    Title = title,
                    Source = sourceName,
                    Url = link,
                    TimeText = timeTxt
                });

                if (list.Count >= maxItems)
                    break;
            }
        }
        catch
        {
        }
        return list;
    }

    private static async Task<List<WidgetNewsItemDto>> FetchHackerNewsTechAsync()
    {
        var list = new List<WidgetNewsItemDto>();
        try
        {
            string json = await Http.GetStringAsync("https://hn.algolia.com/api/v1/search?tags=front_page&hitsPerPage=5");
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("hits", out var hits) && hits.ValueKind == JsonValueKind.Array)
            {
                foreach (var h in hits.EnumerateArray())
                {
                    string title = h.TryGetProperty("title", out var tEl) ? (tEl.GetString() ?? "") : "";
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    string url = h.TryGetProperty("url", out var uEl) ? (uEl.GetString() ?? "") : "";
                    int pts = h.TryGetProperty("points", out var pEl) && pEl.TryGetInt32(out int p) ? p : 0;
                    if (string.IsNullOrWhiteSpace(url) && h.TryGetProperty("objectID", out var idEl))
                    {
                        url = $"https://news.ycombinator.com/item?id={idEl.GetString()}";
                    }

                    list.Add(new WidgetNewsItemDto
                    {
                        Title = title,
                        Source = "Dev/HN",
                        Url = url,
                        TimeText = pts > 0 ? $"▲ {pts}" : "Yeni"
                    });
                    if (list.Count >= 5) break;
                }
            }
        }
        catch
        {
        }
        return list;
    }

    public async Task<List<WidgetMatchItemDto>> FetchSportsMatchesAsync(string favoriteTeam)
    {
        string fav = NormalizeTr(favoriteTeam ?? "");
        if (fav is "tumu" or "all" or "hepsi") fav = "";

        (string Code, string Label)[] leagues =
        {
            ("tur.1", "Süper Lig"),
            ("uefa.champions", "Şampiyonlar Ligi"),
            ("uefa.europa", "Avrupa Ligi"),
            ("eng.1", "Premier Lig"),
            ("esp.1", "La Liga")
        };

        var allMatches = new List<WidgetMatchItemDto>();

        var tasks = leagues.Select(async lg =>
        {
            var partial = new List<WidgetMatchItemDto>();
            try
            {
                string url = $"https://site.api.espn.com/apis/site/v2/sports/soccer/{lg.Code}/scoreboard";
                string json = await Http.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
                    return partial;

                foreach (var ev in events.EnumerateArray())
                {
                    if (!ev.TryGetProperty("competitions", out var comps) || comps.GetArrayLength() == 0)
                        continue;

                    var comp = comps[0];
                    if (!comp.TryGetProperty("competitors", out var competitors) || competitors.GetArrayLength() < 2)
                        continue;

                    string home = "", away = "", homeScore = "0", awayScore = "0";
                    foreach (var c in competitors.EnumerateArray())
                    {
                        string side = c.TryGetProperty("homeAway", out var ha) ? (ha.GetString() ?? "") : "";
                        string teamName = "";
                        if (c.TryGetProperty("team", out var tm))
                        {
                            teamName = tm.TryGetProperty("shortDisplayName", out var sdn) ? (sdn.GetString() ?? "")
                                     : (tm.TryGetProperty("displayName", out var dn) ? (dn.GetString() ?? "") : "");
                        }
                        string sc = c.TryGetProperty("score", out var scEl) ? (scEl.GetString() ?? "0") : "0";
                        if (side == "home") { home = teamName; homeScore = sc; }
                        else { away = teamName; awayScore = sc; }
                    }

                    if (string.IsNullOrWhiteSpace(home) || string.IsNullOrWhiteSpace(away))
                        continue;

                    string stateStr = "pre";
                    string detailStr = "";
                    if (ev.TryGetProperty("status", out var st) && st.TryGetProperty("type", out var stType))
                    {
                        stateStr = stType.TryGetProperty("state", out var sEl) ? (sEl.GetString() ?? "pre") : "pre";
                        detailStr = stType.TryGetProperty("shortDetail", out var dEl) ? (dEl.GetString() ?? "") : "";
                    }

                    bool isLive = stateStr == "in";
                    bool isPre = stateStr == "pre";
                    string scoreText = isPre ? "vs" : $"{homeScore} - {awayScore}";

                    string statusLocal = detailStr;
                    if (isPre && ev.TryGetProperty("date", out var dtEl) &&
                        DateTimeOffset.TryParse(dtEl.GetString(), out var dto))
                    {
                        var local = dto.ToLocalTime();
                        statusLocal = local.Date == DateTime.Today
                            ? $"Bugün {local:HH:mm}"
                            : local.ToString("dd MMM HH:mm", new CultureInfo("tr-TR"));
                    }
                    else if (stateStr == "post")
                    {
                        statusLocal = "MS";
                    }

                    bool isFav = !string.IsNullOrEmpty(fav) &&
                                 (NormalizeTr(home).Contains(fav) || NormalizeTr(away).Contains(fav));

                    partial.Add(new WidgetMatchItemDto
                    {
                        League = lg.Label,
                        HomeTeam = home,
                        AwayTeam = away,
                        ScoreText = scoreText,
                        StatusText = statusLocal,
                        IsLive = isLive,
                        IsFavorite = isFav
                    });
                }
            }
            catch
            {
            }
            return partial;
        });

        var results = await Task.WhenAll(tasks);
        foreach (var chunk in results)
            allMatches.AddRange(chunk);

        return allMatches
            .OrderByDescending(m => m.IsFavorite)
            .ThenByDescending(m => m.IsLive)
            .ThenBy(m => m.League == "Süper Lig" ? 0 : m.League == "Şampiyonlar Ligi" ? 1 : 2)
            .Take(4)
            .ToList();
    }

    public async Task<(bool Ok, string ResultText, string MetaLabel)> QuickTranslateAsync(string inputText)
    {
        string q = (inputText ?? "").Trim();
        if (string.IsNullOrWhiteSpace(q))
            return (false, "", "");

        // Detect whether input looks Turkish or foreign language -> auto-flip TR <-> EN
        bool looksTurkish = ContainsTurkishHint(q);
        string targetLang = looksTurkish ? "en" : "tr";
        string dirLabel = looksTurkish ? "TR → EN" : "AUTO → TR";

        try
        {
            string url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl={targetLang}&dt=t&q={Uri.EscapeDataString(q)}";
            string json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 && root[0].ValueKind == JsonValueKind.Array)
            {
                var parts = new List<string>();
                foreach (var seg in root[0].EnumerateArray())
                {
                    if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                    {
                        parts.Add(seg[0].GetString() ?? "");
                    }
                }
                string translated = string.Concat(parts).Trim();
                string srcLang = (root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
                    ? (root[2].GetString() ?? "").ToUpperInvariant()
                    : "";

                // If auto-detected language happened to equal targetLang (e.g. English without Turkish chars wasn't Turkish, or plain Turkish without special chars was detected as TR when target was TR), flip target!
                if (!string.IsNullOrEmpty(srcLang) && string.Equals(srcLang, targetLang, StringComparison.OrdinalIgnoreCase))
                {
                    string altTarget = targetLang == "tr" ? "en" : "tr";
                    string url2 = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl={altTarget}&dt=t&q={Uri.EscapeDataString(q)}";
                    string json2 = await Http.GetStringAsync(url2);
                    using var doc2 = JsonDocument.Parse(json2);
                    var r2 = doc2.RootElement;
                    if (r2.ValueKind == JsonValueKind.Array && r2.GetArrayLength() > 0 && r2[0].ValueKind == JsonValueKind.Array)
                    {
                        var p2 = new List<string>();
                        foreach (var seg in r2[0].EnumerateArray())
                        {
                            if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                                p2.Add(seg[0].GetString() ?? "");
                        }
                        translated = string.Concat(p2).Trim();
                        dirLabel = $"{srcLang} → {altTarget.ToUpperInvariant()}";
                    }
                }
                else if (!string.IsNullOrEmpty(srcLang))
                {
                    dirLabel = $"{srcLang} → {targetLang.ToUpperInvariant()}";
                }

                if (!string.IsNullOrWhiteSpace(translated))
                    return (true, translated, dirLabel);
            }
        }
        catch
        {
        }

        return (false, "Çeviri servisine ulaşılamadı.", dirLabel);
    }

    public async Task<(bool Ok, string City, double Lat, double Lon, string Source)> DetectCurrentWeatherLocationAsync()
    {
        // 1) Try native Windows 10/11 Geolocation Sensor (GPS / Wi-Fi Triangulation) with fast timeout
        try
        {
            var accessTask = Geolocator.RequestAccessAsync().AsTask();
            var completedAccess = await Task.WhenAny(accessTask, Task.Delay(2500));
            if (completedAccess == accessTask && accessTask.Result == GeolocationAccessStatus.Allowed)
            {
                var locator = new Geolocator { DesiredAccuracyInMeters = 500 };
                var posTask = locator.GetGeopositionAsync(TimeSpan.FromMinutes(15), TimeSpan.FromSeconds(3.5)).AsTask();
                var completedPos = await Task.WhenAny(posTask, Task.Delay(4000));
                if (completedPos == posTask && posTask.IsCompletedSuccessfully && posTask.Result?.Coordinate?.Point != null)
                {
                    var basic = posTask.Result.Coordinate.Point.Position;
                    double lat = Math.Round(basic.Latitude, 5);
                    double lon = Math.Round(basic.Longitude, 5);
                    if (Math.Abs(lat) > 0.001 || Math.Abs(lon) > 0.001)
                    {
                        string city = await ReverseGeocodeCityAsync(lat, lon);
                        return (true, string.IsNullOrWhiteSpace(city) ? "Mevcut Konum" : city, lat, lon, "GPS / Wi-Fi");
                    }
                }
            }
        }
        catch
        {
        }

        // 2) Fallback: Multi-provider HTTPS IP Geolocation (works on all Desktop PCs even if Windows Location is turned off!)
        try
        {
            string json = await Http.GetStringAsync("https://ipwho.is/?lang=tr");
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if ((!r.TryGetProperty("success", out var sEl) || sEl.GetBoolean()) &&
                r.TryGetProperty("latitude", out var latEl) && r.TryGetProperty("longitude", out var lonEl))
            {
                double lat = Math.Round(latEl.GetDouble(), 5);
                double lon = Math.Round(lonEl.GetDouble(), 5);
                string city = r.TryGetProperty("city", out var cEl) ? (cEl.GetString() ?? "") : "";
                if (string.IsNullOrWhiteSpace(city) && r.TryGetProperty("region", out var rgEl))
                    city = rgEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(city))
                    return (true, city.Trim(), lat, lon, "Ağ Konumu");
            }
        }
        catch
        {
        }

        try
        {
            string json = await Http.GetStringAsync("https://ipapi.co/json/");
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.TryGetProperty("latitude", out var latEl) && r.TryGetProperty("longitude", out var lonEl))
            {
                double lat = Math.Round(latEl.GetDouble(), 5);
                double lon = Math.Round(lonEl.GetDouble(), 5);
                string city = r.TryGetProperty("city", out var cEl) ? (cEl.GetString() ?? "") : "";
                if (string.IsNullOrWhiteSpace(city) && r.TryGetProperty("region", out var rgEl))
                    city = rgEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(city))
                    return (true, city.Trim(), lat, lon, "Ağ Konumu");
            }
        }
        catch
        {
        }

        try
        {
            string json = await Http.GetStringAsync("https://get.geojs.io/v1/ip/geo.json");
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            string latStr = r.TryGetProperty("latitude", out var la) ? (la.GetString() ?? "") : "";
            string lonStr = r.TryGetProperty("longitude", out var lo) ? (lo.GetString() ?? "") : "";
            string city = r.TryGetProperty("city", out var cEl) ? (cEl.GetString() ?? "") : "";
            if (double.TryParse(latStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(lonStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon) &&
                !string.IsNullOrWhiteSpace(city))
            {
                return (true, city.Trim(), Math.Round(lat, 5), Math.Round(lon, 5), "Ağ Konumu");
            }
        }
        catch
        {
        }

        return (false, "", 0, 0, "");
    }

    private static async Task<string> ReverseGeocodeCityAsync(double lat, double lon)
    {
        string latS = lat.ToString(CultureInfo.InvariantCulture);
        string lonS = lon.ToString(CultureInfo.InvariantCulture);

        try
        {
            string url = $"https://api.bigdatacloud.net/data/reverse-geocode-client?latitude={latS}&longitude={lonS}&localityLanguage=tr";
            string json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            string city = r.TryGetProperty("city", out var cEl) ? (cEl.GetString() ?? "") : "";
            if (string.IsNullOrWhiteSpace(city) && r.TryGetProperty("principalSubdivision", out var pEl))
                city = pEl.GetString() ?? "";
            if (string.IsNullOrWhiteSpace(city) && r.TryGetProperty("locality", out var lEl))
                city = lEl.GetString() ?? "";
            if (!string.IsNullOrWhiteSpace(city))
                return city.Replace(" İli", "", StringComparison.OrdinalIgnoreCase).Trim();
        }
        catch
        {
        }

        try
        {
            string url = $"https://nominatim.openstreetmap.org/reverse?format=json&lat={latS}&lon={lonS}&accept-language=tr";
            string json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("address", out var addr))
            {
                foreach (string k in new[] { "province", "city", "town", "state", "county" })
                {
                    if (addr.TryGetProperty(k, out var vEl) && !string.IsNullOrWhiteSpace(vEl.GetString()))
                        return vEl.GetString()!.Trim();
                }
            }
        }
        catch
        {
        }

        return "";
    }

    private static bool ContainsTurkishHint(string s)
    {
        if (s.IndexOfAny(new[] { 'ç', 'Ç', 'ğ', 'Ğ', 'ı', 'İ', 'ö', 'Ö', 'ş', 'Ş', 'ü', 'Ü' }) >= 0)
            return true;

        string low = " " + s.ToLowerInvariant() + " ";
        string[] trWords = { " merhaba ", " nasılsın ", " nedir ", " için ", " veya ", " bir ", " bu ", " çok ", " iyi ", " günaydın ", " teşekkür " };
        return trWords.Any(w => low.Contains(w, StringComparison.Ordinal));
    }

    private static string NormalizeTr(string s)
    {
        return s.Trim().ToLowerInvariant()
            .Replace('ç', 'c').Replace('ğ', 'g').Replace('ı', 'i')
            .Replace('ö', 'o').Replace('ş', 's').Replace('ü', 'u');
    }

    private static string CleanText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string noTags = Regex.Replace(raw, "<.*?>", " ");
        string decoded = WebUtility.HtmlDecode(noTags);
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    private static string FormatRelativeOrShortTime(string pubRaw)
    {
        if (string.IsNullOrWhiteSpace(pubRaw)) return "";
        if (DateTimeOffset.TryParse(pubRaw, out var dto))
        {
            var diff = DateTimeOffset.Now - dto;
            if (diff.TotalMinutes < 1) return "Az önce";
            if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes}dk";
            if (diff.TotalHours < 24) return $"{(int)diff.TotalHours}sa";
            return dto.ToLocalTime().ToString("dd MMM", new CultureInfo("tr-TR"));
        }
        return "";
    }
}
