using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net;

namespace Lume.Services;

public sealed partial class LyricsService
{
    private LyricsDocument? TryLoadLocal(LyricsQuery query)
    {
        var title=LyricsMatcher.Normalize(query.Title);
        var artist=LyricsMatcher.Normalize(query.Artist);
        if(title.Length==0)return null;
        LyricsDocument? fallback=null;
        var qq=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Tencent","QQMusic","QQMusicCache","QQMusicLyricNew");
        foreach(var folder in new[]{_localDir,qq})
        {
            if(!Directory.Exists(folder))continue;
            try
            {
                var files=Directory.EnumerateFiles(folder).Where(f=>Path.GetExtension(f).ToLowerInvariant() is ".lrc" or ".yrc" or ".ttml" or ".qrc")
                    .Select(path=>(path,name:Path.GetFileNameWithoutExtension(path)))
                    .Select(f=>(f.path,f.name,score:LyricsMatcher.NameMatchScore(title,artist,LyricsMatcher.Normalize(f.name))))
                    .Where(f=>f.score>=.99).OrderByDescending(f=>f.score).Take(10);
                foreach(var file in files)
                {
                    var parts=file.name.Split(" - ");
                    if(folder==_localDir && LyricsMatcher.Normalize(file.name)!=title &&
                       !parts.Any(p=>LyricsMatcher.Normalize(p)==title) &&
                       (artist.Length==0 || !LyricsMatcher.Normalize(file.name).Contains(artist)))continue;
                    if(folder==qq && (parts.Length<3 || LyricsMatcher.Normalize(parts[1])!=title ||
                       artist.Length>0 && LyricsMatcher.Similarity(query.Artist,parts[0])<.55 ||
                       query.DurationSeconds>0 && int.TryParse(parts[2],out int len) && Math.Abs(len-query.DurationSeconds)>3))continue;
                    if(new FileInfo(file.path).Length>2000000)continue;
                    string kind=Path.GetExtension(file.path)[1..].ToUpperInvariant();
                    try
                    {
                        var raw=ReadText(file.path);
                        if(kind=="QRC" && !raw.TrimStart().StartsWith('[') && !raw.TrimStart().StartsWith('<'))continue;
                        var doc=TimedSources.Parse(raw,(folder==qq?"QQ 音乐本机 ":"本地 ")+kind,query.DurationSeconds);
                        if(TimedSources.Timed(doc))return doc;
                        fallback??=doc;
                    }
                    catch(Exception){ /* An incomplete or binary cache file is not a text source. */ }
                }
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return fallback;
    }

    private static string ReadText(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch
        {
            try { return Encoding.GetEncoding(936).GetString(bytes); }
            catch { return Encoding.UTF8.GetString(bytes); }
        }
    }
}
