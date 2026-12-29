using System.Collections.Concurrent;
using System.Text.Json;

namespace Lume.Services;

public sealed partial class LyricsService
{
    private readonly ConcurrentDictionary<string,LyricsDocument> _parsed=new();
    internal volatile bool CacheEnabled=true;
    internal void SetCache(bool enabled)
    {
        CacheEnabled=enabled;
        if(!enabled)_parsed.Clear();
    }
    private void Remember(string key,LyricsDocument doc)
    {
        if(!CacheEnabled || doc.Raw.Length>350000)return;
        if(_parsed.Count>=32)_parsed.TryRemove(_parsed.Keys.FirstOrDefault()??"",out _);
        _parsed[key]=doc;
    }
    private sealed record LanguageData(string Translation,string Roman);
    private static string ReadTimed(JsonElement root,params string[] keys)
    {
        foreach(var key in keys)
            if(TryPath(root,out var lyric,key,"lyric") && lyric.ValueKind==JsonValueKind.String &&
                lyric.GetString() is {Length:>0} value)return value;
        return "";
    }
    internal async Task<LyricsDocument?> AddLanguagesAsync(LyricsDocument doc,LyricsQuery query,
        bool online,bool original,bool translation,bool roman)
    {
        if(!doc.IsSynced || doc.Instrumental || (!translation && !roman))return null;
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(_cts?.Token??CancellationToken.None);
        budget.CancelAfter(5500);
        var ct=budget.Token;
        using var extraBudget=CancellationTokenSource.CreateLinkedTokenSource(ct);
        extraBudget.CancelAfter(4600);
        var fetch=extraBudget.Token;
        string path=CachePath(QueryKey(query)+"-"+query.NetEaseId+"-languages");
        LanguageData? data=null;
        if(CacheEnabled && File.Exists(path) && (!online || File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddDays(-7)))
        {
            try{data=JsonSerializer.Deserialize<LanguageData>(await File.ReadAllTextAsync(path,ct).ConfigureAwait(false));}
            catch(JsonException){}
        }
        if(data==null && online)
        {
            try
            {
                long id=query.NetEaseId>0?query.NetEaseId:await FindCloudSong(query,fetch).ConfigureAwait(false);
    
                const string host="https://music.163.com/";
                if(id>0)foreach(var api in new[]{"api/song/lyric/v1","api/song/lyric"})
                {
                    var json=await GetStringAsync(host+$"{api}?id={id}&lv=-1&tv=-1&rv=-1&yv=-1&ytv=-1&yrv=-1",host,fetch).ConfigureAwait(false);
                    if(string.IsNullOrWhiteSpace(json))continue;
                    using var result=JsonDocument.Parse(json);
                    var root=result.RootElement;
                    if(!root.TryGetProperty("lrc",out _) && !root.TryGetProperty("yrc",out _))continue;
                    string t=ReadTimed(root,"ytlrc","tlyric"),r=ReadTimed(root,"yromalrc","romalrc");
                    data=new(t.Length>0?t:data?.Translation??"",r.Length>0?r:data?.Roman??"");
                    if((!translation || data.Translation.Length>0) && (!roman || data.Roman.Length>0))break;
                }
                if(translation && string.IsNullOrWhiteSpace(data?.Translation))
                {
                    var song=await FindQqSong(query,fetch).ConfigureAwait(false);
                    if(song.Mid!=null)
                    {
                        string url="https://c.y.qq.com/lyric/fcgi-bin/fcg_query_lyric_new.fcg?format=json&nobase64=1&g_tk=5381&songmid="+Uri.EscapeDataString(song.Mid);
                        var raw=await GetStringAsync(url,"https://y.qq.com/",fetch).ConfigureAwait(false);
                        if(!string.IsNullOrEmpty(raw))
                        {
                            using var qq=JsonDocument.Parse(raw);
                            data=new(GetString(qq.RootElement,"trans"),data?.Roman??"");
                        }
                    }
                }
            }
            catch(Exception e) when(!ct.IsCancellationRequested && e is OperationCanceledException or System.Net.Http.HttpRequestException or JsonException)
            {
                // Preserve the first provider's material if a supplemental lookup failed.
                if(data==null)return null;
            }
            if(CacheEnabled && data!=null)
            {
                try{await File.WriteAllTextAsync(path,JsonSerializer.Serialize(data),ct).ConfigureAwait(false);}
                catch(IOException){}
            }
        }
        if(data==null)return null;
        ct.ThrowIfCancellationRequested();
        return await Task.Run(()=>MergeLanguages(doc,data,original,translation,roman),ct).ConfigureAwait(false);
    }

    private static LyricsDocument? MergeLanguages(LyricsDocument doc,LanguageData data,bool original,bool translation,bool roman)
    {
        var lines=doc.Lines.ToArray();
        var inline=doc.Lines.ToArray();
        var extras=Enumerable.Repeat("",lines.Length).ToArray();
        bool changed=false;
        var romanRows=new string[lines.Length];
        void Align(string raw,bool phonetic=false)
        {
            if(string.IsNullOrWhiteSpace(raw))return;
            var alt=LrcParser.Parse(raw);
            if(!alt.IsSynced)return;
            foreach(var row in alt.Lines)
            {
                int i=doc.SnapshotAt(row.Time.TotalSeconds).Index;
                if(i<0 || i+1<lines.Length && (lines[i+1].Time-row.Time).Duration()<(lines[i].Time-row.Time).Duration())i++;
                if(i>=lines.Length || Math.Abs((lines[i].Time-row.Time).TotalSeconds)>.65 ||
                   row.Text==lines[i].Text || row.Text==extras[i] || string.IsNullOrWhiteSpace(row.Text))continue;
                if(phonetic)romanRows[i]=row.Text;
                extras[i]=extras[i].Length==0?row.Text:extras[i]+"  ·  "+row.Text;
                changed=true;
            }
        }
        if(translation)Align(data.Translation);
        if(roman)Align(data.Roman,true);
        if(!changed)return null;
        for(int i=0;i<lines.Length;i++)
        {
            if(extras[i].Length==0)continue;
            if(original)inline[i]=lines[i] with { Text=lines[i].Text+"  ·  "+extras[i] };
            else
            {
                lines[i]=inline[i]=new LyricLine(lines[i].Time,extras[i]);
                extras[i]="";
            }
        }
        return new LyricsDocument(lines,true,false,doc.Provider,doc.Raw){
            RomanRows=romanRows,ExtraLines=extras,InlineVersion=new LyricsDocument(inline,true,false,doc.Provider,doc.Raw)};
    }
}
