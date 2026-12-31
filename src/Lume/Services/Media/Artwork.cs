using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume.Services;

public sealed partial class MediaService
{
    private static string? Clean(string? text)
    {
        return CleanCore(text);
    }

    private static readonly HttpClient NetEaseHttp = CreateNetEaseHttp();
    private static HttpClient CreateNetEaseHttp()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
        client.DefaultRequestHeaders.Referrer = new Uri("https://music.163.com/");
        return client;
    }

    /// <summary>Public NetEase catalogue: resolve current title+artist to album artwork bytes.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string,string),int> Years=new();
    internal static int? KnownYear(TrackInfo track)=>Years.TryGetValue((track.Title,track.Artist),out var y)?y:null;
    private static async Task<(byte[]? Cover, double DurationSeconds)> FetchNetEaseCoverAsync(string title, string artist)
    {
        try
        {
            string query = Uri.EscapeDataString(string.IsNullOrWhiteSpace(artist) || artist == "网易云音乐" ? title : title + " " + artist.Split('/', '、', '&', ',')[0]);
            string searchUrl = $"https://music.163.com/api/search/get/web?csrf_token=&s={query}&type=1&offset=0&total=true&limit=3";
            using var searchResponse = await NetEaseHttp.GetAsync(searchUrl);
            if (!searchResponse.IsSuccessStatusCode) return (null, 0);
            using var searchDoc = System.Text.Json.JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync());
            if (!searchDoc.RootElement.TryGetProperty("result", out var result) ||
                !result.TryGetProperty("songs", out var songs) || songs.ValueKind != System.Text.Json.JsonValueKind.Array) return (null, 0);
            long id = 0;
            string bestTitle = title, bestArtist = artist;
            foreach (var song in songs.EnumerateArray())
            {
                if (!song.TryGetProperty("id", out var idEl)) continue;
                string candidate = song.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? "" : "";
                string candidateArtist = "";
                if (song.TryGetProperty("artists", out var artists) && artists.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    var names = new List<string>();
                    foreach (var a in artists.EnumerateArray())
                        if (a.TryGetProperty("name", out var an)) names.Add(an.GetString() ?? "");
                    candidateArtist = string.Join("/", names);
                }
                if (!string.Equals(candidate, title, StringComparison.OrdinalIgnoreCase)) continue;
                if (artist.Length > 0 && artist != "网易云音乐" && !candidateArtist.Split('/').Contains(artist.Split('/', '、', '&', ',')[0].Trim(), StringComparer.OrdinalIgnoreCase)) continue;
                id = idEl.GetInt64();
                break;
            }
            if (id == 0) return (null, 0);
            string detailUrl = $"https://music.163.com/api/song/detail?id={id}&ids=[{id}]";
            using var detailResponse = await NetEaseHttp.GetAsync(detailUrl);
            if (!detailResponse.IsSuccessStatusCode) return (null, 0);
            using var detailDoc = System.Text.Json.JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
            if (!detailDoc.RootElement.TryGetProperty("songs", out var details) || details.GetArrayLength() == 0) return (null, 0);
            var first = details[0];
            double duration = first.TryGetProperty("duration", out var durEl) && durEl.TryGetDouble(out double ms) ? ms / 1000.0 : 0;
            if (!first.TryGetProperty("album", out var album) || !album.TryGetProperty("picUrl", out var picEl)) return (null, duration);
            if(album.TryGetProperty("publishTime",out var stamp)&&stamp.TryGetInt64(out long when)&&when>0&&when<253402300800000){
                if(Years.Count>512)Years.Clear();
                Years[(title,artist)]=DateTimeOffset.FromUnixTimeMilliseconds(when).Year;
            }
            string? picUrl = picEl.GetString();
            if (string.IsNullOrWhiteSpace(picUrl)) return (null, duration);
            byte[] bytes = await NetEaseHttp.GetByteArrayAsync(picUrl);
            return bytes.Length is > 0 and < 24 * 1024 * 1024 ? (bytes, duration) : (null, duration);
        }
        catch { return (null, 0); }
    }

    private static string? CleanCore(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var sb = new System.Text.StringBuilder(text.Length);
        bool lastSpace = false;
        foreach (char ch in text.Trim())
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch))
            {
                if (!lastSpace) sb.Append(' ');
                lastSpace = true;
            }
            else
            {
                sb.Append(ch);
                lastSpace = false;
            }
        }
        string cleaned = sb.ToString().Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static async Task<byte[]> ReadBytesAsync(IRandomAccessStreamReference reference, uint maxBytes)
    {
        using var stream = await reference.OpenReadAsync();
        ulong size = stream.Size;
        if (size == 0 || size > maxBytes) return Array.Empty<byte>();
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        uint loaded = await reader.LoadAsync((uint)size);
        if (loaded == 0) return Array.Empty<byte>();
        byte[] bytes = new byte[loaded];
        reader.ReadBytes(bytes);
        return bytes;
    }

    internal byte[]? StageSource(BitmapSource thumbnail)=>covers.Original(thumbnail);
    internal bool LeanRendering { get; set; }
    internal BitmapSource DecodeBitmap(byte[] bytes)=>covers.Decode(bytes,LeanRendering?192:320);
}
