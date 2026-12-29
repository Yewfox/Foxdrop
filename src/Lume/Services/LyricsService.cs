using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net;

namespace Lume.Services;

public sealed record LyricsQuery(string Title, string Artist, string Album, double DurationSeconds, long NetEaseId = 0);

/// <summary>
/// Prefer local and player-supplied word timing. Keep line timing for immediate display
/// while checking compatible recordings from the selected online sources.
/// </summary>
public sealed partial class LyricsService : IDisposable
{
    private static readonly HttpClient Http = CreateClient();
    private readonly string _localDir;
    private readonly string _cacheDir;
    private CancellationTokenSource? _cts;
    private int _generation;

    public string LocalDirectory => _localDir;
    public string CacheDirectory => _cacheDir;

    public LyricsService(string? localDirectory = null, string? cacheDirectory = null)
    {
        _localDir = localDirectory ?? Path.Combine(AppPaths.StateDirectory, "Lyrics");
        _cacheDir = cacheDirectory ?? Path.Combine(AppPaths.StateDirectory, "lyrics", "cache");
        try { Directory.CreateDirectory(_localDir); } catch { }
        try { Directory.CreateDirectory(_cacheDir); } catch { }
    }

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(5)
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(9) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Lume/2.0 (Windows desktop widget; lyrics lookup)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/plain, */*");
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { }
        return client;
    }

    public void CancelPending()
    {
        Interlocked.Increment(ref _generation);
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
    }

    internal bool RankResults {get;set;}=true;
    internal static double Quality(LyricsDocument? doc,double duration){
        if(doc?.HasContent!=true || doc.Lines.Count==0)return 0;
        int n=doc.Lines.Count,valid=0,words=0;
        double last=-1;
        foreach(var l in doc.Lines){
            double t=l.Time.TotalSeconds;
            if(t>last && (duration<=0||t<=duration+1) && !string.IsNullOrWhiteSpace(l.Text)){
                valid++;
                if(l.Words is {Length:>0} a && a.All(w=>w.DurationMs>0 && w.StartMs>=0))words++;
            }
            last=t;
        }
        return (doc.IsSynced?20:0)+45d*words/n+20d*valid/n+10*Math.Min(1,n/12d)
            +(duration>0 && last<=duration+1 ? 5*Math.Clamp(last/duration,0,1):0);
    }

    public async Task<LyricsDocument?> LoadForAsync(LyricsQuery query, bool onlineEnabled, LyricsSourceMode sourceMode, CancellationToken external = default, Action<LyricsDocument>? preview=null)
    {
        int generation = Interlocked.Increment(ref _generation);
        _cts?.Cancel();
        _cts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(external);
        _cts = cts;
        CancellationToken ct = cts.Token;

        string queryKey=QueryKey(query);
        string recording=queryKey+"-"+query.NetEaseId+"-";
        string prefix=recording+sourceMode;
        string key=prefix+"-words3";
        bool rank=RankResults;
        bool Ready(LyricsDocument? d)=>TimedSources.Timed(d) && (!rank || Quality(d,query.DurationSeconds)>=82);
        LyricsDocument? best=null;
        void Consider(LyricsDocument? doc)
        {
            if(doc?.HasContent!=true)return;
            if(best==null || (rank ? Quality(doc,query.DurationSeconds)>Quality(best,query.DurationSeconds):
               TimedSources.Count(doc)>TimedSources.Count(best) || (!TimedSources.Timed(best) && !best.IsSynced && doc.IsSynced)))best=doc;
        }
        var local=await Task.Run(()=>TryLoadLocal(query),ct).ConfigureAwait(false);
        if(Ready(local))return local;
        Consider(local);
        var cached=TryReadCache(key);
        if(Ready(cached)){Consider(cached);return best;}
        if(query.NetEaseId>0)
        {
            try
            {
                var live=await NetEaseCdpBridge.Shared.ReadLyricsAsync(query.NetEaseId,ct).ConfigureAwait(false);
                if(TimedSources.Timed(live))
                {
                    if(live!=null && !ct.IsCancellationRequested)WriteCache(key,query,live);
                    return live;
                }
                Consider(live);
            }
            catch(Exception ex) when(!ct.IsCancellationRequested){ AppLog.Info($"Local timing: {ex.GetType().Name}"); }
        }
        ct.ThrowIfCancellationRequested();
        Consider(cached);
        var old=TryReadCache(prefix+"-words2");
        if(Ready(old)){Consider(old);return best;}
        Consider(old);
        foreach(string mode in new[]{"Auto","QqMusic","Lrclib"})
        {
            if(mode==sourceMode.ToString())continue;
            var alternate=TryReadCache(recording+mode+"-words3");
            if(Ready(alternate)){Consider(alternate);return best;}
            Consider(alternate);
        }
        if(!onlineEnabled || sourceMode==LyricsSourceMode.Local)return best;
        if(cached!=null && File.GetLastWriteTimeUtc(CachePath(key))>DateTime.UtcNow.AddHours(-12))return best;

        bool previewed=false;
        void ShowLineTiming()
        {
            if(previewed || preview==null || best is not {IsSynced:true,Instrumental:false} || TimedSources.Timed(best))return;
            previewed=true;
            preview(new LyricsDocument(best.Lines,true,false,best.Provider,best.Raw){TimingPending=true});
        }
        ShowLineTiming();
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(7));
        async Task<LyricsDocument?> Attempt(Func<LyricsQuery,CancellationToken,Task<LyricsDocument?>> fetch)
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
            deadline.CancelAfter(4100);
            try {return await fetch(query,deadline.Token).ConfigureAwait(false);}
            catch(OperationCanceledException){return null;}
            catch(Exception ex){AppLog.Info($"Lyrics source: {ex.GetType().Name}");return null;}
        }
        // Honour the selected first provider. A line-only result is provisional.
        Func<LyricsQuery,CancellationToken,Task<LyricsDocument?>>[] sources=sourceMode switch
        {
            LyricsSourceMode.QqMusic=>[FetchQqMusicAsync,FetchNetEaseAsync,FetchLrclibAsync],
            LyricsSourceMode.Lrclib=>[FetchLrclibAsync,FetchNetEaseAsync,FetchQqMusicAsync],
            _=>[FetchNetEaseAsync,FetchQqMusicAsync,FetchLrclibAsync]
        };
        var preferred=Attempt(sources[0]);
        var pending=new List<Task<LyricsDocument?>>();
        if(await Task.WhenAny(preferred,Task.Delay(650,budget.Token)).ConfigureAwait(false)==preferred)
        {
            Consider(await preferred.ConfigureAwait(false));
            ShowLineTiming();
        }
        else pending.Add(preferred);
        if(!Ready(best) && !budget.IsCancellationRequested)
        {
            pending.Add(Attempt(sources[1]));
            pending.Add(Attempt(sources[2]));
            while(pending.Count!=0)
            {
                var task=await Task.WhenAny(pending).ConfigureAwait(false);
                pending.Remove(task);
                Consider(await task.ConfigureAwait(false));
                ShowLineTiming();
                if(Ready(best)){budget.Cancel();break;}
            }
        }
        if(ct.IsCancellationRequested || generation!=Volatile.Read(ref _generation))return null;
        if(best!=null && (TimedSources.Timed(best) || !budget.IsCancellationRequested))WriteCache(key,query,best);
        return best??TryReadCache(queryKey);
    }

    public void Dispose()
    {
        CancelPending();
    }
}

