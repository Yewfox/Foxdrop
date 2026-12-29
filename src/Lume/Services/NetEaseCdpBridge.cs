using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace Lume.Services;

/// <summary>
/// Local-only NetEase Chromium control channel (port 9223, loopback). Uses the official
/// player's own DOM controls and progress readout, so no window is restored, no pointer is
/// moved, and manual seeks in NetEase are reflected back into Lume.
/// </summary>
internal sealed class NetEaseCdpBridge
{
    public static readonly NetEaseCdpBridge Shared = new();
    private const int Port = 9223;
    private static readonly HttpClient Http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(2) };
    private ClientWebSocket? _socket;
    private string? _wsUrl;
    private int _id;
    private int pageIndex,missingClock;
    internal bool EndpointAvailable {get;private set;}
    internal static (int Position,int Duration)? ParseClock(string text)
    {
        var m=System.Text.RegularExpressions.Regex.Match(text,@"(?<!\d)(?:(\d{1,2}):)?(\d{1,3}):([0-5]\d)\s*[/／]\s*(?:(\d{1,2}):)?(\d{1,3}):([0-5]\d)(?!\d)");
        if(!m.Success)return null;
        int Seconds(int n)=>(m.Groups[n].Success?int.Parse(m.Groups[n].Value)*3600:0)+int.Parse(m.Groups[n+1].Value)*60+int.Parse(m.Groups[n+2].Value);
        int pos=Seconds(1),total=Seconds(4);
        return total>0 && pos<=total?(pos,total):null;
    }
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _cts;
    private string _runtimeScript = "";

    private long lastPositionRead;
    internal long LastRead=>Interlocked.Read(ref lastPositionRead);
    internal bool HasRecentPosition => LastRead>0 && Environment.TickCount64-LastRead<3000;
    public bool Ready { get; private set; }
    public bool Playing { get; private set; }
    private readonly PlayerSecondClock _clock = new();
    public double PositionSeconds => _clock.Sample.Seconds;
    public double DurationSeconds { get; private set; }
    public long PositionStamp => _clock.Sample.Stamp;
    public PlayerSecondClock.Anchor Position => _clock.Sample;
    public string Title { get; private set; } = "";
    public string Artist { get; private set; } = "";
    public string Album { get; private set; } = "";
    public string CoverUrl { get; private set; } = "";
    public string TrackId { get; private set; } = "";

    public void Start()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => LoopAsync(_cts.Token));
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!await ConnectAsync(ct))
                {
                    Ready = false;
                    await Task.Delay(1200, ct);
                    continue;
                }
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    deadline.CancelAfter(3500);
                    await PollAsync(deadline.Token);
                }
                await Task.Delay(350, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch { Ready = false; ResetSocket(); await Task.Delay(700, ct); }
        }
    }

    private async Task<bool> ConnectAsync(CancellationToken ct)
    {
        if (_socket?.State == WebSocketState.Open && Ready) return true;
        ResetSocket();
        string json;
        try { json = await Http.GetStringAsync($"http://127.0.0.1:{Port}/json", ct); }
        catch { EndpointAvailable=false;return false; }
        EndpointAvailable=true;
        using var doc = JsonDocument.Parse(json);
        var pages=new List<Uri>();
        foreach(var item in doc.RootElement.EnumerateArray())
        {
            if(item.TryGetProperty("url",out var u) && Uri.TryCreate(u.GetString(),UriKind.Absolute,out var page) &&
                page.Scheme=="orpheus" && page.Host=="orpheus" && item.TryGetProperty("webSocketDebuggerUrl",out var ws) &&
                Uri.TryCreate(ws.GetString(),UriKind.Absolute,out var candidate) && candidate.Scheme=="ws" &&
                candidate.Host=="127.0.0.1" && candidate.Port==Port)pages.Add(candidate);
        }
        if(pages.Count==0)return false;
        _wsUrl=pages[pageIndex%pages.Count].AbsoluteUri;
        pageIndex=(pageIndex+1)%pages.Count;
        missingClock=0;
        _socket = new ClientWebSocket();
        _socket.Options.Proxy = null;
        _socket.Options.SetRequestHeader("Origin", "http://127.0.0.1");
        // NetEase 3.x embeds Chromium 91; .NET's default 30 s WebSocket keepalive probes
        // make that endpoint close the connection. Polling itself keeps the channel alive.
        _socket.Options.KeepAliveInterval = TimeSpan.Zero;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(4000);
        await _socket.ConnectAsync(new Uri(_wsUrl), timeout.Token);
        if (_runtimeScript.Length == 0)
        {
            string scriptPath = Path.Combine(AppContext.BaseDirectory, "client_runtime.js");
            _runtimeScript = File.Exists(scriptPath) ? await File.ReadAllTextAsync(scriptPath, ct) : "";
        }
        string caps = _runtimeScript.Length > 0 ? await EvaluateRawAsync(_runtimeScript, ct) : "";
        // Chromium can expose the page before the player has finished starting.
        if (string.IsNullOrWhiteSpace(caps)) return false;
        using var info = JsonDocument.Parse(caps);
        if (info.RootElement.ValueKind != JsonValueKind.Object ||
            !info.RootElement.TryGetProperty("store_ready", out var ok) || ok.ValueKind != JsonValueKind.True)
            return false;
        Ready = true;
        AppLog.Info("NetEase CDP connected");
        return true;
    }

    private void ResetSocket()
    {
        try { _socket?.Dispose(); } catch { }
        _socket = null; Ready = false;
        Interlocked.Exchange(ref lastPositionRead,0);
        _clock.Reset();
        DurationSeconds = 0;
        TrackId = Title = Artist = Album = CoverUrl = "";
    }

    private async Task<string> EvaluateRawAsync(string expression, CancellationToken ct)
    {
        var socket = _socket ?? throw new InvalidOperationException("no socket");
        await _gate.WaitAsync(ct);
        try
        {
            int id = Interlocked.Increment(ref _id);
            string payload = JsonSerializer.Serialize(new { id, method = "Runtime.evaluate", @params = new { expression, returnByValue = true, awaitPromise = true } });
            await socket.SendAsync(Encoding.UTF8.GetBytes(payload), WebSocketMessageType.Text, true, ct);
            byte[] buf = new byte[65536];
            while (!ct.IsCancellationRequested)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult rr;
                do
                {
                    rr = await socket.ReceiveAsync(buf, ct);
                    if (rr.MessageType == WebSocketMessageType.Close) throw new WebSocketException("closed");
                    ms.Write(buf, 0, rr.Count);
                } while (!rr.EndOfMessage);
                using var doc = JsonDocument.Parse(ms.ToArray());
                if (!doc.RootElement.TryGetProperty("id", out var idEl) || idEl.GetInt32() != id) continue;
                if (doc.RootElement.TryGetProperty("result", out var res) &&
                    res.TryGetProperty("result", out var inner) && inner.TryGetProperty("value", out var val))
                    return val.ValueKind == JsonValueKind.String ? val.GetString() ?? "" : val.GetRawText();
                return "";
            }
            return "";
        }
        finally { _gate.Release(); }
    }

    private async Task PollAsync(CancellationToken ct)
    {
        // Official initialized Redux store is the primary source for identity/playback.
        // DOM is used only for the whole-second transport clock (not present in the store).
        const string probe = @"(()=>{let out={seek:!!document.querySelector('.slider-default:not(.dragging) .curtime-thumb'),time:Array.from(document.querySelectorAll('.curtime-thumb')).map(n=>n.textContent||n.innerText||'').join(' '),ariaPause:document.querySelectorAll('[aria-label=pause]').length};try{let b=window.__cm_bridge__;if(b&&b.store){let p=b.store.getStore().playing||{};let c=p.curPlaying||p.curTrack||{};let t=c.track||c||{};let al=t.album||{};let ar=[];if(Array.isArray(t.artists))for(let a of t.artists)ar.push(a.name||'');out.state=p.playingState;out.title=t.name||c.name||'';out.artist=ar.filter(Boolean).join(' / ');out.album=al.name||'';out.cover=al.picUrl||'';out.id=String(t.id||c.id||'');out.duration=Number(t.duration||c.duration||0)}}catch(e){out.storeError=String(e)}return JSON.stringify(out)})()";
        string raw = await EvaluateRawAsync(probe, ct);
        if (string.IsNullOrWhiteSpace(raw)){if(++missingClock>=6)ResetSocket();return;}
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        seekControl=root.TryGetProperty("seek",out var seek) && seek.ValueKind==JsonValueKind.True;
        int ariaPause = root.TryGetProperty("ariaPause", out var ap) ? ap.GetInt32() : 0;
        bool hasStoreState = root.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.Number;
        Playing = hasStoreState ? st.GetInt32() == 2 : ariaPause > 0;
        if (root.TryGetProperty("title", out var ti)) Title = ti.GetString() ?? "";
        if (root.TryGetProperty("artist", out var arEl)) Artist = arEl.GetString() ?? "";
        if (root.TryGetProperty("album", out var alEl)) Album = alEl.GetString() ?? "";
        if (root.TryGetProperty("cover", out var cv)) CoverUrl = (cv.GetString() ?? "").Replace("http://", "https://", StringComparison.OrdinalIgnoreCase);
        if (root.TryGetProperty("id", out var idEl) && TrackId != (idEl.GetString() ?? ""))
        {
            TrackId = idEl.GetString() ?? "";
            _clock.Reset();
            DurationSeconds = 0;
        }
        if (root.TryGetProperty("duration", out var durEl) && durEl.TryGetDouble(out double durMs) && durMs > 1000)
            DurationSeconds = durMs / 1000.0;
        string text = root.GetProperty("time").GetString() ?? "";
        if(ParseClock(text) is {} clock)
        {
            missingClock=0;
            if(DurationSeconds<=0)DurationSeconds=clock.Duration;
            _clock.Observe(clock.Position,Playing,System.Diagnostics.Stopwatch.GetTimestamp());
            Interlocked.Exchange(ref lastPositionRead,Environment.TickCount64);
        }
        else if((Playing || Title.Length>0) && ++missingClock>=14)ResetSocket();
    }

    private async Task<string> EvaluateAsync(string expression)
    {
        try
        {
            using var cts = new CancellationTokenSource(2200);
            return await EvaluateRawAsync(expression, cts.Token);
        }
        catch (Exception ex) { AppLog.Info($"NetEase CDP evaluate failed: {ex.GetType().Name}"); ResetSocket(); return ""; }
    }

    internal async Task<LyricsDocument?> ReadLyricsAsync(long id,CancellationToken ct)
    {
        if(id<=0 || !Ready || TrackId!=id.ToString()) return null;
        // Only ask for the current song, once per lookup, never on the transport clock.
        const string script=@"(()=>{
          const l=window.__cm_bridge__?.store?.getStore()?.['async:lyric'];
          if(!l||l.isLoading||String(l.resourceTrackId)!=='TRACK')return '';
          for(const raw of [l.yrcInfo?.lyric,l.yrcInfo?.yrc?.lyric,l.yrc?.lyric])
            if(typeof raw==='string' && raw.length<1000000 && /^\[\d+,\d+\]\(\d+,/m.test(raw))return 'Y'+raw;
          if(!Array.isArray(l.lyricLines))return '';
          const rows=l.lyricLines.slice(0,3000),lines=[],timed=[];
          for(const row of rows){
            if(!Number.isFinite(row.time)||typeof row.lyric!=='string'||!row.lyric.trim())continue;
            let t=Math.round(row.time*1000);
            const tokens=row.words||row.lyricWords||row.dynamicLyric;
            if(Array.isArray(tokens)&&tokens.length){
              const parts=tokens.map(w=>[w.startMs??w.startTime??w.time,w.durationMs??w.duration,w.word??w.text??w.lyric]);
              const factor=Math.abs(parts[0][0]*1000-t)<Math.abs(parts[0][0]-t)?1000:1;
              let body='',end=t;
              for(const [start,len,text] of parts){
                if(!Number.isFinite(start)||!Number.isFinite(len)||len<=0||typeof text!=='string'){body='';break;}
                const ms=Math.round(start*factor),span=Math.round(len*factor);
                if(ms<t-300||ms>t+90000||span>60000||span<1){body='';break;}
                body+='('+ms+','+span+',0)'+text;
                end=ms+span;
              }
              if(body && parts.map(w=>w[2]).join('').trim()===row.lyric.trim())
                timed.push('['+t+','+Math.max(1,end-t)+']'+body);
            }
            lines.push('['+Math.floor(t/60000)+':'+String(Math.floor(t/1000)%60).padStart(2,'0')+'.'+String(t%1000).padStart(3,'0')+']'+row.lyric);
          }
          if(timed.length && timed.length===lines.length)return 'Y'+timed.join('\n');
          return lines.length?'L'+lines.join('\n'):'';
        })()";
        for(int i=0;i<3;i++)
        {
            if(i!=0)await Task.Delay(170,ct);
            ct.ThrowIfCancellationRequested();
            if(!Ready || TrackId!=id.ToString())return null;
            var result=await EvaluateAsync(script.Replace("TRACK",id.ToString()));
            if(result.Length>1 && TrackId==id.ToString())
                return TimedSources.Parse(result[1..],result[0]=='Y'?"网易云本机 YRC":"网易云本机 LRC",DurationSeconds);
        }
        return null;
    }

    private volatile bool seekControl;
    internal bool CanSeek=>Ready && seekControl && HasRecentPosition && DurationSeconds>0 && PositionSeconds>=0 && TrackId.Length>0;
    private int seekVersion;
    internal async Task<bool> SeekAsync(double fraction)
    {
        if(!CanSeek || !double.IsFinite(fraction))return false;
        var version=Interlocked.Increment(ref seekVersion);
        string id=TrackId;
        double ratio=Math.Clamp(fraction,0,1),target=ratio*DurationSeconds;
        string script=$$"""
        (()=>{
          const p=window.__cm_bridge__?.store?.getStore()?.playing;
          const c=p?.curPlaying||p?.curTrack;
          if(!c||String(c.track?.id||c.id||'')!=={{JsonSerializer.Serialize(id)}})return false;
          const slider=[...document.querySelectorAll('.slider-default')].find(e=>e.querySelector('.curtime-thumb') && e.getBoundingClientRect().width>0);
          if(!slider||slider.classList.contains('dragging'))return false;
          const r=slider.getBoundingClientRect();
          const x=Math.min(r.right-1,Math.ceil(r.left+{{JsonSerializer.Serialize(ratio)}}*r.width));
          const event={view:window,bubbles:true,cancelable:true,button:0,clientX:x,clientY:r.top+r.height/2};
          slider.dispatchEvent(new MouseEvent('mousedown',{...event,buttons:1}));
          return new Promise(resolve=>setTimeout(()=>{
            window.dispatchEvent(new MouseEvent('mouseup',{...event,buttons:0}));
            resolve(!slider.classList.contains('dragging'));
          },70));
        })()
        """;
        if(await EvaluateAsync(script)!="true")return false;
        long sent=Environment.TickCount64,confirmed=0;
        for(int i=0;i<16;i++)
        {
            await Task.Delay(120);
            if(version!=seekVersion || !Ready || TrackId!=id)return false;
            long sample=LastRead;
            if(sample<=sent)continue;
            var elapsed=Playing?(sample-sent)/1000d:0;
            if(!seekControl || Math.Abs(PositionSeconds-target-elapsed)>1.65){confirmed=0;continue;}
            if(confirmed!=0 && sample>confirmed)return true;
            confirmed=sample;
        }
        return false;
    }

    public async Task<bool> ToggleAsync()
    {
        if (!Ready) return false;
        string r = await EvaluateAsync("(()=>{let p=document.querySelector('[aria-label=pause]');if(p){p.click();return 'pause'}let a=[...document.querySelectorAll('[aria-label=play]')];let e=a[a.length-1];if(e){e.click();return 'play'}return 'none'})()");
        AppLog.Info($"NetEase CDP toggle: {r}");
        if (r is "pause" or "play") Playing = r == "play";
        return r is "pause" or "play";
    }
    internal async Task<bool> HasSkipControlsAsync() =>
        Ready && await EvaluateAsync("!!(document.querySelector('.cmd-icon-next') && document.querySelector('.cmd-icon-pre'))") == "true";

    public async Task<bool> NextAsync() => await ClickIconAsync(".cmd-icon-next", "next");
    public async Task<bool> PreviousAsync() => await ClickIconAsync(".cmd-icon-pre", "prev");
    private async Task<bool> ClickIconAsync(string selector, string name)
    {
        if (!Ready) return false;
        string r = await EvaluateAsync($"(()=>{{let e=document.querySelector('{selector}');if(!e)return 'none';e.click();return 'ok'}})()");
        AppLog.Info($"NetEase CDP {name}: {r}");
        return r == "ok";
    }
}
