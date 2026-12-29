using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net;

namespace Lume.Services;

public sealed partial class LyricsService
{
    internal static async Task<LyricsDocument?> FetchNetEaseAsync(LyricsQuery query, CancellationToken ct)
    {
        if (query.NetEaseId > 0) return await FetchByIdAsync(query.NetEaseId, query.DurationSeconds, ct).ConfigureAwait(false);
        long id=await FindCloudSong(query,ct).ConfigureAwait(false);
        return id>0?await FetchByIdAsync(id,query.DurationSeconds,ct).ConfigureAwait(false):null;
    }

    private static async Task<long> FindCloudSong(LyricsQuery query,CancellationToken ct)
    {
        var artist = query.Artist.Split('/', '、', '&', ',')[0].Trim();
        var keyword = Uri.EscapeDataString((query.Title + " " + artist).Trim());
        const string host = "https://music.163.com/";
        var json = await GetStringAsync(host + "api/search/get/web?s=" + keyword + "&type=1&limit=10&offset=0", host, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(json)) return 0;
        using var search = JsonDocument.Parse(json);
        if (!TryPath(search.RootElement, out var songs, "result", "songs") || songs.ValueKind != JsonValueKind.Array) return 0;
        foreach (var song in songs.EnumerateArray())
        {
            if (!song.TryGetProperty("id", out var id) || !id.TryGetInt64(out var number)) continue;
            if (LyricsMatcher.Normalize(GetString(song,"name")) != LyricsMatcher.Normalize(query.Title)) continue;
            if (artist.Length != 0 && (!song.TryGetProperty("artists", out var list) ||
                !list.EnumerateArray().Any(a => LyricsMatcher.Normalize(GetString(a,"name")) == LyricsMatcher.Normalize(artist)))) continue;
            if (query.DurationSeconds > 0 && song.TryGetProperty("duration",out var ms) && ms.TryGetDouble(out double length)
                && Math.Abs(length / 1000 - query.DurationSeconds) > 4) continue;
            return number;
        }
        return 0;
    }

    private static async Task<LyricsDocument?> FetchByIdAsync(long number, double duration, CancellationToken ct)
    {
        const string host="https://music.163.com/";
        LyricsDocument? fallback=null;
        foreach (var path in new[]{"api/song/lyric/v1","api/song/lyric"})
        {
            try
            {
                var data=await GetStringAsync(host+$"{path}?id={number}&lv=-1&kv=-1&tv=-1&yv=-1&ytv=-1&yrv=-1",host,ct).ConfigureAwait(false);
                if(string.IsNullOrWhiteSpace(data)) continue;
                using var result=JsonDocument.Parse(data);
                if(TryPath(result.RootElement,out var yrc,"yrc","lyric") &&
                    WordLyrics.Parse(yrc.GetString(),"网易云 YRC") is { } words) return words;
                if(!TryPath(result.RootElement,out var lyric,"lrc","lyric")) continue;
                fallback=TimedSources.Parse(lyric.GetString()??"","网易云音乐",duration);
                if(TimedSources.Timed(fallback))return fallback;
                if(fallback?.IsSynced==true)break;
            }
            catch(Exception ex) when (ex is HttpRequestException or JsonException) { }
        }
        return await CommunityAsync("ncm",number.ToString(),duration,ct).ConfigureAwait(false)??fallback;
    }

    private static async Task<LyricsDocument?> CommunityAsync(string catalog,string id,double duration,CancellationToken ct)
    {
        if(!Regex.IsMatch(id,"^[a-zA-Z0-9]{1,32}$"))return null;
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(2200);
            var raw=await GetStringAsync($"https://raw.githubusercontent.com/amll-dev/amll-ttml-db/main/{catalog}-lyrics/{id}.ttml",null,timeout.Token).ConfigureAwait(false);
            if(raw==null)return null;
            var doc=TimedSources.Ttml(raw,catalog=="qq"?"AMLL · QQ 曲库 TTML":"AMLL · 网易云曲库 TTML",duration);
            return TimedSources.Timed(doc)?doc:null;
        }
        catch(Exception) when(!ct.IsCancellationRequested){return null;}
    }

    internal static async Task<LyricsDocument?> FetchQqMusicAsync(LyricsQuery query, CancellationToken ct)
    {
        var best=await FindQqSong(query,ct).ConfigureAwait(false);
        if(best.Mid==null)return null;
        var community=Task.WhenAll(CommunityAsync("qq",best.Mid,query.DurationSeconds,ct),
            CommunityAsync("qq",best.Id??"",query.DurationSeconds,ct));
        var lines=QqLines(best.Mid,query.DurationSeconds,ct);
        var timed=await community.ConfigureAwait(false);
        return timed.FirstOrDefault(d=>d!=null)??await lines.ConfigureAwait(false);
    }

    private static async Task<LyricsDocument?> QqLines(string mid,double duration,CancellationToken ct)
    {
        try
        {
            string lyricUrl = "https://c.y.qq.com/lyric/fcgi-bin/fcg_query_lyric_new.fcg?format=json&nobase64=1&g_tk=5381&songmid=" + Uri.EscapeDataString(mid);
            string? lyricJson = await GetStringAsync(lyricUrl, "https://y.qq.com/", ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(lyricJson)) return null;
            string? lyricText;
            using (var doc = JsonDocument.Parse(lyricJson))
            {
                if (doc.RootElement.TryGetProperty("retcode", out JsonElement rc) && rc.ValueKind == JsonValueKind.Number && rc.GetInt32() != 0) return null;
                lyricText = doc.RootElement.TryGetProperty("lyric", out JsonElement lyr) && lyr.ValueKind == JsonValueKind.String ? lyr.GetString() : null;
            }
            if (string.IsNullOrWhiteSpace(lyricText)) return null;
            return TimedSources.Parse(lyricText,"QQ 音乐",duration);
        }
        catch(Exception) when(!ct.IsCancellationRequested){return null;}
    }

    private static async Task<(string? Mid,string? Id)> FindQqSong(LyricsQuery query,CancellationToken ct)
    {
        string keywords=(query.Title+" "+query.Artist.Split('/', '、', '&', ',')[0]).Trim();
        string searchUrl = "https://c.y.qq.com/soso/fcgi-bin/client_search_cp?format=json&p=1&n=8&cr=1&new_json=1&w=" + Uri.EscapeDataString(keywords);
        string? searchJson = await GetStringAsync(searchUrl, "https://y.qq.com/", ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(searchJson)) return default;

        var candidates = new List<(string Mid, string Id, string Name, string Artists, string Album, double Duration, double Score)>();
        using (var doc = JsonDocument.Parse(searchJson))
        {
            if (!TryPath(doc.RootElement, out JsonElement list, "data", "song", "list") || list.ValueKind != JsonValueKind.Array) return default;
            foreach (JsonElement song in list.EnumerateArray())
            {
                string mid = GetString(song, "mid");
                if (mid.Length == 0) mid = GetString(song, "songmid");
                string name = System.Net.WebUtility.HtmlDecode(GetString(song, "title")).Trim();
                if(name.Length==0)name=System.Net.WebUtility.HtmlDecode(GetString(song,"name")).Trim();
                if(name.Length==0)name=System.Net.WebUtility.HtmlDecode(GetString(song,"songname")).Trim();
                string album = song.TryGetProperty("album", out JsonElement al) ? GetString(al, "name") : "";
                double dur = song.TryGetProperty("interval", out JsonElement iv) && iv.ValueKind == JsonValueKind.Number ? iv.GetDouble() : 0;
                var artists = new List<string>();
                if (song.TryGetProperty("singer", out JsonElement singers) && singers.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement singer in singers.EnumerateArray()) artists.Add(GetString(singer, "name"));
                string artistText = string.Join(" / ", artists.Where(a => a.Length > 0));
                if (mid.Length == 0 || name.Length == 0) continue;
                double score = LyricsMatcher.Score(query.Title, query.Artist, query.Album, query.DurationSeconds, name, artistText, album, dur);
                if(LyricsMatcher.Normalize(query.Title)!=LyricsMatcher.Normalize(name) ||
                    query.DurationSeconds>0 && dur>0 && Math.Abs(query.DurationSeconds-dur)>4)continue;
                string id=song.TryGetProperty("id",out var sid)?sid.ToString():"";
                candidates.Add((mid,id,name,artistText,album,dur,score));
            }
        }
        var best = candidates.OrderByDescending(c => c.Score).FirstOrDefault();
        if (best.Mid is null || best.Score < 58) return default;

        return (best.Mid,best.Id);
    }

    // ─────────────────────────────────────────────── LRCLIB

    private static async Task<LyricsDocument?> FetchLrclibAsync(LyricsQuery query, CancellationToken ct)
    {
        string q = string.IsNullOrWhiteSpace(query.Artist) ? query.Title : $"{query.Title} {query.Artist}";
        string url = "https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q);
        string? json = await GetStringAsync(url, null, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json)) return null;
        var candidates = new List<(double Score, bool Instrumental, string Synced, string Plain)>();
        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            foreach (JsonElement item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string name = GetString(item, "trackName");
                string artist = GetString(item, "artistName");
                string album = GetString(item, "albumName");
                double dur = item.TryGetProperty("duration", out JsonElement de) && de.ValueKind == JsonValueKind.Number ? de.GetDouble() : 0;
                if(LyricsMatcher.Normalize(name)!=LyricsMatcher.Normalize(query.Title) ||
                   query.DurationSeconds>0 && dur>0 && Math.Abs(dur-query.DurationSeconds)>4)continue;
                double score = LyricsMatcher.Score(query.Title, query.Artist, query.Album, query.DurationSeconds, name, artist, album, dur);
                bool instrumental = item.TryGetProperty("instrumental", out JsonElement inst) && inst.ValueKind == JsonValueKind.True;
                string synced = GetString(item, "syncedLyrics");
                string plain = GetString(item, "plainLyrics");
                if (!instrumental && string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain)) score -= 15;
                if (!string.IsNullOrWhiteSpace(synced)) score += 1.5;
                candidates.Add((score, instrumental, synced, plain));
            }
        }
        var best = candidates.OrderByDescending(c => c.Score).FirstOrDefault();
        if (best.Score < 58) return null;
        if (best.Instrumental) return new LyricsDocument(Array.Empty<LyricLine>(), false, true, "LRCLIB", "");
        string? syncedLyrics = best.Synced;
        string? plainLyrics = best.Plain;
        bool syncedSource = !string.IsNullOrWhiteSpace(syncedLyrics);
        return TimedSources.Parse((syncedSource?syncedLyrics:plainLyrics)??"","LRCLIB",query.DurationSeconds);
    }

    // ─────────────────────────────────────────────── HTTP helpers

    private static async Task<string?> GetStringAsync(string url, string? referer, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(referer)) request.Headers.Referrer = new Uri(referer);
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    private static bool TryPath(JsonElement root, out JsonElement value, params string[] path)
    {
        value = root;
        foreach (string part in path)
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(part, out value)) return false;
        }
        return true;
    }

    private static string GetString(JsonElement obj, string property)
        => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(property, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? "" : "";
}
