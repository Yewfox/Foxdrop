using System.Net;
using System.Text.RegularExpressions;

namespace Lume.Services;

/// <summary>One timed lyric line, in track-local seconds.</summary>
public readonly record struct LyricLine(TimeSpan Time, string Text, LyricWord[]? Words = null);
public readonly record struct LyricWord(int StartMs, int DurationMs, int Offset, int Count);

internal static partial class WordLyrics
{
    [GeneratedRegex(@"^\[(\d+),\d+\]")]
    private static partial Regex Header();
    [GeneratedRegex(@"\((\d+),(\d+),\d+\)")]
    private static partial Regex Timing();

    public static LyricsDocument? Parse(string? raw, string provider)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        var lines = new List<LyricLine>();
        foreach (var row in raw.Split('\n'))
        {
            var h = Header().Match(row);
            if (!h.Success || !int.TryParse(h.Groups[1].Value, out int start)) continue;
            var matches = Timing().Matches(row);
            var text = new System.Text.StringBuilder();
            var words = new List<LyricWord>();
            for (int i=0; i<matches.Count; i++)
            {
                var m=matches[i];
                if (!int.TryParse(m.Groups[1].Value,out int at) || !int.TryParse(m.Groups[2].Value,out int duration)) continue;
                var token = row[(m.Index+m.Length)..(i+1<matches.Count ? matches[i+1].Index : row.Length)].TrimEnd('\r');
                if (token.Length==0) continue;
                words.Add(new(at, Math.Max(1,duration), text.Length, token.Length));
                text.Append(token);
            }
            if (words.Count>0 && !string.IsNullOrWhiteSpace(text.ToString()))
                lines.Add(new(TimeSpan.FromMilliseconds(start),text.ToString(),words.ToArray()));
        }
        return lines.Count==0 ? null : new LyricsDocument(lines.OrderBy(l=>l.Time).ToArray(),true,false,provider,raw);
    }
}


public readonly record struct LyricSnapshot(string Current, string Next, int Index);

public sealed class LyricsDocument
{
    public IReadOnlyList<LyricLine> Lines { get; }
    public bool IsSynced { get; }
    public bool Instrumental { get; }
    public string Provider { get; }
    internal bool TimingPending { get; init; }
    public string Raw { get; }

    public LyricsDocument(IReadOnlyList<LyricLine> lines, bool isSynced, bool instrumental, string provider, string raw)
    {
        Lines = lines;
        IsSynced = isSynced;
        Instrumental = instrumental;
        Provider = provider;
        Raw = raw;
    }

    internal string[]? RomanRows { get; init; }
    internal string[]? ExtraLines { get; init; }
    internal LyricsDocument? InlineVersion { get; init; }
    internal string Secondary(int index,string fallback)=>ExtraLines!=null && index>=0 &&
        index<ExtraLines.Length && ExtraLines[index].Length>0?ExtraLines[index]:fallback;

    public bool HasContent => Instrumental || Lines.Count > 0;

    // Desktop and taskbar typically query the same line for hundreds of consecutive frames.
    private int lastLine;
    /// <summary>Reuse the current time interval, binary search after a seek.</summary>
    public LyricSnapshot SnapshotAt(double seconds)
    {
        if (Lines.Count == 0) return new LyricSnapshot(Instrumental ? Ui.T("纯音乐，请欣赏") : "", "", -1);
        if (!double.IsFinite(seconds)) seconds = 0;
        double at=seconds+.0005;
        int cached=Volatile.Read(ref lastLine);
        if(cached<Lines.Count && Lines[cached].Time.TotalSeconds<=at &&
           (cached+1==Lines.Count || Lines[cached+1].Time.TotalSeconds>at))
            return new(Lines[cached].Text,cached+1==Lines.Count?"":Lines[cached+1].Text,cached);
        int lo = 0, hi = Lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (Lines[mid].Time.TotalSeconds <= seconds + 0.0005)
            {
                found = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        if (found < 0)
        {
            return new LyricSnapshot("", Lines[0].Text, -1);
        }
        Volatile.Write(ref lastLine,found);
        string next = found + 1 < Lines.Count ? Lines[found + 1].Text : "";
        return new LyricSnapshot(Lines[found].Text, next, found);
    }
}

/// <summary>LRC + plain lyric parsing; tolerant of common timestamp, enhanced-word and metadata formats.</summary>
public static partial class LrcParser
{
    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex TimeTagRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex EnhancedTagRegex();

    [GeneratedRegex(@"^\s*\[([a-zA-Z#]+):([^\]]*)\]\s*$")]
    private static partial Regex MetadataRegex();

    public static LyricsDocument Parse(string? text, TimeSpan? duration = null)
    {
        string raw = text ?? "";
        if (string.IsNullOrWhiteSpace(raw))
            return new LyricsDocument(Array.Empty<LyricLine>(), false, false, "", raw);

        double offsetSeconds = 0;
        var timed = new List<(double Time, int Order, string Text)>();
        int order = 0;
        foreach (string rawLine in raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            string line = rawLine.Trim('\uFEFF', ' ', '\t');
            if (line.Length == 0) continue;
            Match metadata = MetadataRegex().Match(line);
            if (metadata.Success)
            {
                string key = metadata.Groups[1].Value.ToLowerInvariant();
                string value = WebUtility.HtmlDecode(metadata.Groups[2].Value).Trim();
                if (key == "offset" && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ms))
                {
                    // LRC offset milliseconds: positive shifts lyrics earlier in common players.
                    offsetSeconds = ms / 1000.0;
                }
                continue;
            }

            // A line can carry multiple [mm:ss.xx] timestamps, e.g. a repeated chorus cue.
            var matches = TimeTagRegex().Matches(line);
            if (matches.Count == 0) continue;
            int lastEnd = 0;
            foreach (Match m in matches) lastEnd = Math.Max(lastEnd, m.Index + m.Length);
            string lyric = CleanLine(line[lastEnd..]);
            foreach (Match m in matches)
            {
                int mm = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                int ss = int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                double frac = 0;
                if (m.Groups[3].Success) frac = int.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) / Math.Pow(10, m.Groups[3].Value.Length);
                double seconds = mm * 60.0 + ss + frac - offsetSeconds;
                if (seconds < 0) seconds = 0;
                timed.Add((seconds, order++, lyric));
            }
        }

        if (timed.Count == 0)
        {
            var plain = raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
                .Select(x => CleanLine(x.Trim()))
                .Where(x => x.Length > 0)
                .ToList();
            if (plain.Count == 0)
                return new LyricsDocument(Array.Empty<LyricLine>(), false, false, "", raw);
            // Plain text has no timing. Distribute lines evenly across the known duration as a
            // best-effort readable fallback (never presented as exact timestamped sync).
            double total = Math.Max(8.0, (duration?.TotalSeconds ?? Math.Min(240.0, plain.Count * 4.0)) - 1.0);
            var fallback = new List<LyricLine>(plain.Count);
            for (int i = 0; i < plain.Count; i++)
            {
                double t = total * i / plain.Count;
                fallback.Add(new LyricLine(TimeSpan.FromSeconds(t), plain[i]));
            }
            return new LyricsDocument(fallback, false, false, "", raw);
        }

        // Merge cues that share a timestamp (e.g. duet lines or stacked translation).
        var merged = new List<LyricLine>();
        foreach (var group in timed.GroupBy(x => x.Time).OrderBy(g => g.Key))
        {
            string combined = string.Join("  ", group.OrderBy(x => x.Order).Select(x => x.Text).Where(x => x.Length > 0));
            if (combined.Length > 0) merged.Add(new LyricLine(TimeSpan.FromSeconds(group.Key), combined));
        }
        return new LyricsDocument(merged, true, false, "", raw);
    }

    public static LyricsDocument ParsePlain(string? text, TimeSpan duration)
        => Parse(string.IsNullOrWhiteSpace(text) ? null : StripTimestamps(text), duration);

    private static string StripTimestamps(string text)
    {
        // Force the plain path for provider plainLyrics fields even if a line happens to contain brackets.
        return string.Join("\n", text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Select(line => CleanLine(line.Trim())));
    }

    private static string CleanLine(string line)
    {
        string cleaned = EnhancedTagRegex().Replace(line ?? "", "");
        cleaned = WebUtility.HtmlDecode(cleaned);
        return cleaned.Trim();
    }
}
