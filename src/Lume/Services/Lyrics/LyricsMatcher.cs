using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net;

namespace Lume.Services;

/// <summary>Pure fuzzy matching for lyrics candidates; swapped title/artist metadata is tolerated.</summary>
public static partial class LyricsMatcher
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"[\s\p{P}\p{S}]+")]
    private static partial Regex NoiseRegex();

    [GeneratedRegex(@"\s*[\(\[（【].*?[\)\]）】]\s*")]
    private static partial Regex BracketRegex();

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string s = text.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        // Keep letters/digits/CJK; drop punctuation, symbols and whitespace.
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
        }
        return sb.ToString();
    }

    public static double Similarity(string? a, string? b)
    {
        string x = Normalize(a), y = Normalize(b);
        if (x.Length == 0 || y.Length == 0) return 0;
        if (x == y) return 1.0;
        if (x.Contains(y) || y.Contains(x)) return 0.80 + 0.14 * Math.Min(x.Length, y.Length) / Math.Max(x.Length, y.Length);
        return DiceBigrams(x, y);
    }

    private static double DiceBigrams(string a, string b)
    {
        if (a.Length < 2 || b.Length < 2) return a == b ? 1 : 0;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < a.Length - 1; i++)
        {
            string g = a.Substring(i, 2);
            counts[g] = counts.TryGetValue(g, out int c) ? c + 1 : 1;
        }
        int overlap = 0;
        for (int i = 0; i < b.Length - 1; i++)
        {
            string g = b.Substring(i, 2);
            if (counts.TryGetValue(g, out int c) && c > 0)
            {
                overlap++;
                counts[g] = c - 1;
            }
        }
        return 2.0 * overlap / (a.Length - 1 + b.Length - 1);
    }

    public static double NameMatchScore(string normalizedTitle, string normalizedArtist, string normalizedFileName)
    {
        if (normalizedTitle.Length == 0 || normalizedFileName.Length == 0) return 0;
        double titleSim = normalizedFileName.Contains(normalizedTitle) ? 1.0 : Similarity(normalizedTitle, normalizedFileName);
        double artistBonus = normalizedArtist.Length > 0 && normalizedFileName.Contains(normalizedArtist) ? 0.18 : 0;
        return Math.Min(1.2, titleSim + artistBonus);
    }

    public static double Score(string title, string artist, string album, double durationSeconds,
        string candidateTitle, string candidateArtist, string candidateAlbum, double candidateDuration)
    {
        string nt = Normalize(title), na = Normalize(artist), nal = Normalize(album);
        string ct = Normalize(candidateTitle), ca = Normalize(candidateArtist), cal = Normalize(candidateAlbum);
        if (nt.Length == 0 || ct.Length == 0 && ca.Length == 0) return 0;
        // Some community databases occasionally swap artist/trackName; evaluate both layouts.
        double titleSim = Math.Max(Similarity(title, candidateTitle), na.Length > 0 ? Similarity(title, candidateArtist) : 0);
        double artistSim = string.IsNullOrWhiteSpace(artist)
            ? 0.5
            : Math.Max(Similarity(artist, candidateArtist), nt.Length > 0 ? Similarity(artist, candidateTitle) : 0);
        double albumSim = string.IsNullOrWhiteSpace(album) || string.IsNullOrWhiteSpace(candidateAlbum) ? 0 : Similarity(album, candidateAlbum);
        double score = titleSim * 48 + artistSim * 28 + albumSim * 8;
        if (titleSim < 0.50) return -1000;
        // A same-named song by another artist is a different recording with different lyrics.
        if (!string.IsNullOrWhiteSpace(artist) && artistSim < 0.30) return -500;
        if (durationSeconds > 0 && candidateDuration > 0)
        {
            double diff = Math.Abs(durationSeconds - candidateDuration);
            score += diff <= 1.5 ? 20 : diff <= 3 ? 16 : diff <= 6 ? 10 : diff <= 12 ? 4 : -Math.Min(25, diff - 12);
        }
        return score;
    }
}
