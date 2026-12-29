using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net;

namespace Lume.Services;

public sealed partial class LyricsService
{
    private sealed class CacheEntry
    {
        public string Provider { get; set; } = "";
        public bool IsSynced { get; set; }
        public bool Instrumental { get; set; }
        public string Raw { get; set; } = "";
        public double DurationSeconds { get; set; }
        public string Title { get; set; } = "";
        public string Artist { get; set; } = "";
    }

    private string CachePath(string key) => Path.Combine(_cacheDir, key + ".json");

    private LyricsDocument? TryReadCache(string key)
    {
        if(!CacheEnabled)return null;
        if(_parsed.TryGetValue(key,out var hit))return hit;
        var doc=ReadFile(key);
        if(doc!=null)Remember(key,doc);
        return doc;
    }

    private LyricsDocument? ReadFile(string key)
    {
        try
        {
            string path = CachePath(key);
            if (!File.Exists(path)) return null;
            var entry = JsonSerializer.Deserialize<CacheEntry>(File.ReadAllText(path, Encoding.UTF8));
            if (entry is null || string.IsNullOrEmpty(entry.Provider)) return null;
            if (entry.Instrumental)
                return new LyricsDocument(Array.Empty<LyricLine>(), entry.IsSynced, true, entry.Provider, entry.Raw);
            return TimedSources.Parse(entry.Raw,entry.Provider,entry.DurationSeconds);
        }
        catch
        {
            return null;
        }
    }

    private void WriteCache(string key, LyricsQuery query, LyricsDocument doc)
    {
        if(!CacheEnabled)return;
        Remember(key,doc);
        try
        {
            var entry = new CacheEntry
            {
                Provider = doc.Provider,
                IsSynced = doc.IsSynced,
                Instrumental = doc.Instrumental,
                Raw = doc.Raw,
                DurationSeconds = query.DurationSeconds,
                Title = query.Title,
                Artist = query.Artist
            };
            string path = CachePath(key);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(entry), new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Info($"Lyrics cache write failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static string QueryKey(LyricsQuery query)
    {
        string raw = $"{LyricsMatcher.Normalize(query.Title)}|{LyricsMatcher.Normalize(query.Artist)}|{Math.Round(Math.Clamp(query.DurationSeconds, 0, 3600))}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash, 0, 12).ToLowerInvariant();
    }

    internal void SeedCacheForTest(LyricsQuery query, LyricsDocument document) => WriteCache(QueryKey(query) + "-" + query.NetEaseId + "-Auto-words2", query, document);

    // ─────────────────────────────────────────────── QQ Music
}
