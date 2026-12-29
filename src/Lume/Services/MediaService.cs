using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume.Services;

public sealed record TrackInfo(
    string Title,
    string Artist,
    string Album,
    BitmapSource? Art,
    AccentPair Palette,
    string SourceApp,
    string Identity);

public sealed record PlaybackState(
    bool HasSession,
    Status Status,
    bool CanPlayPause,
    bool CanPrevious,
    bool CanNext,
    bool CanSeek,
    double PlaybackRate,
    string SourceApp)
{
    public bool IsPlaying => Status == Status.Playing;
    public bool IsPaused => Status == Status.Paused;
}

public readonly record struct TimelineInfo(
    TimeSpan StartTime,
    TimeSpan EndTime,
    TimeSpan Position,
    DateTimeOffset LastUpdatedTime,
    TimeSpan MinSeekTime,
    TimeSpan MaxSeekTime)
{
    public double DurationSeconds => Math.Max(0, (EndTime - StartTime).TotalSeconds);
}

/// <summary>Talks to whichever media app currently owns the Windows system media transport controls.</summary>
public sealed partial class MediaService
{
    private readonly Dispatcher _dispatcher;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private int _metadataVersion;
    private readonly CoverCache covers=new();
    internal void SetCoverCache(bool enabled)=>covers.Enabled=enabled;
    private BitmapSource? Reuse(string key,out double duration)=>covers.Find(key,out duration);
    private void RememberCover(string key,BitmapSource art,double duration=0)=>covers.Store(key,art,duration);
    private string _sourceApp = "";
    private bool _initialized;
    private bool acquiring;
    private long retryManagerAt;
    private long retryTrackAt;
    internal static bool MissingSong(TrackInfo? track)=>track==null || string.IsNullOrWhiteSpace(track.Title) || track.Title=="未知曲目";
    private string _netEaseTitle = "";
    private string _netEaseKey = "";
    private bool _netEasePlaying = true;
    private string _lastNetEaseSeen = "";
    private bool? _lastCdpPlaying;
    private bool _preferNetEase;
    private string _lastPlayingApp="";
    private readonly CloudFallbackClock _cloudClock=new();
    private DateTimeOffset _netAnchorUtc = DateTimeOffset.UtcNow;
    private TimeSpan _netAnchorPos = TimeSpan.Zero;
    private double _netDurationSeconds;
    private static readonly bool NetEaseFallbackEnabled =
        Environment.GetEnvironmentVariable("LUME_DISABLE_NETEASE_FALLBACK") != "1"
        && System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name?.StartsWith("Lume.Tests", StringComparison.OrdinalIgnoreCase) != true;
    private readonly DispatcherTimer _poll;
    private readonly List<GlobalSystemMediaTransportControlsSession> _observed=new();
    private bool _stopped;
    private void ObserveSessions()
    {
        foreach(var session in _observed)
            try {session.PlaybackInfoChanged-=OnCandidatePlayback;} catch { }
        _observed.Clear();
        if(_manager==null || _stopped)return;
        try
        {
            foreach(var session in _manager.GetSessions())
            {
                try {session.PlaybackInfoChanged+=OnCandidatePlayback;_observed.Add(session);}
                catch { /* An application can disappear during enumeration. */ }
            }
        }
        catch(Exception ex){AppLog.Info($"GSMTC observe failed: {ex.Message}");}
    }

    private static Status ReadStatus(GlobalSystemMediaTransportControlsSession? session)
    {
        try{return session?.GetPlaybackInfo().PlaybackStatus??Status.Closed;}
        catch{return Status.Closed;}
    }

    private void OnCandidatePlayback(GlobalSystemMediaTransportControlsSession sender,PlaybackInfoChangedEventArgs args)
    {
        _dispatcher.BeginInvoke(new Action(()=>{
            if(_stopped || !_observed.Contains(sender))return;
            if(SmartPath!="" && ReadStatus(sender)==Status.Playing)
                try{if(IsCloudMusic(sender.SourceAppUserModelId))HeardPlaying();}catch{}
            if(ReferenceEquals(sender,_session))return;
            if(ReadStatus(sender)==Status.Playing && ReadStatus(_session)!=Status.Playing)
                AttachBestSession();
        }));
    }

    internal void StopPolling()
    {
        _stopped=true;
        smartStop.Cancel();
        _poll.Stop();
        ObserveSessions();
        if(_manager!=null)
        {
            _manager.CurrentSessionChanged-=OnManagerCurrentSessionChanged;
            _manager.SessionsChanged-=OnManagerSessionsChanged;
        }
    }
    private IntPtr _cloudWindow;
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr h, System.Text.StringBuilder text, int cap);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);

    private int _filter=-1;
    private bool AllowCloud=>_filter!=2;
    private bool Accept(GlobalSystemMediaTransportControlsSession session)
    {
#if DEBUG
        if(Environment.GetEnvironmentVariable("LUME_FIXTURE_ONLY")=="1")
            return session.SourceAppUserModelId.Contains("MediaFixture",StringComparison.OrdinalIgnoreCase);
#endif
        if(_filter<0)return true;
        var app=session.SourceAppUserModelId;
        return (AllowCloud && IsCloudMusic(app)) ||
               (_filter!=1 && app.Contains("QQMusic",StringComparison.OrdinalIgnoreCase));
    }
    private volatile bool _onlineArtwork;
    internal void ConfigureFilter(WidgetSettings settings)
    {
        _onlineArtwork=settings.OnlineArtwork;
        int next=settings.SourceLock?settings.PlayerChoice:-1;
        if(next==_filter)return;
        _filter=next;
        if(!AllowCloud){smartStop.Cancel();smartStop=new();}
        _preferNetEase=false;
        _lastNetEaseSeen="";
        if(_manager!=null || CurrentTrack!=null)
            AttachBestSession(true);
    }

    private bool HasNetEaseWindow()
    {
        if (!AllowCloud || !NetEaseFallbackEnabled) return false;
        var title = new System.Text.StringBuilder(512);
        IntPtr h = IntPtr.Zero;
        while ((h = Lume.Interop.NativeMethods.FindWindowExW(IntPtr.Zero, h, "OrpheusBrowserHost", null)) != IntPtr.Zero)
        {
            if (GetWindowTextW(h, title, title.Capacity) <= 0) continue;
            var value = title.ToString().Trim();
            if (value.LastIndexOf(" - ", StringComparison.Ordinal) <= 0) continue;
            _netEaseTitle = value;
            _cloudWindow = h;
            return true;
        }
        _netEaseTitle = "";
        _cloudWindow = IntPtr.Zero;
        return false;
    }

    private bool SendNetEaseCommand(int command) => _cloudWindow != IntPtr.Zero &&
        PostMessageW(_cloudWindow, 0x0319, _cloudWindow, (IntPtr)(command << 16));

    private TimeSpan NetEasePosition(DateTimeOffset now)
        => _netEasePlaying ? _netAnchorPos + (now - _netAnchorUtc) : _netAnchorPos;

    public MediaService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _poll = new DispatcherTimer(TimeSpan.FromMilliseconds(900), DispatcherPriority.Background, (_, _) =>
        {
            long tick=Environment.TickCount64;
            if(_manager==null && !acquiring && tick>=retryManagerAt)_=AcquireManagerAsync();
            if(AllowCloud && probeTicks++%5==0)ProbeCloud();
            if(packet==null && MissingSong(CurrentTrack) && tick>=retryTrackAt &&
                (ReadStatus(_session)==Status.Playing || (AllowCloud && NetEaseCdpBridge.Shared.Ready && NetEaseCdpBridge.Shared.Playing)))
            {
                retryTrackAt=tick+3600;
                MetadataChanged?.Invoke();
            }
            if(!AllowCloud)
            {
                if(ReadStatus(_session)!=Status.Playing) AttachBestSession();
                return;
            }
            var cdp = NetEaseCdpBridge.Shared;
            // A paused system session can resume without becoming "current" again.
            // Recheck even when Lume started with NetEase and no GSMTC attachment.
            bool netPlaying=cdp.Ready && cdp.Playing;
            if(_session==null)
            {
                if(!netPlaying) AttachBestSession();
            }
            else if(ReadStatus(_session)!=Status.Playing)
            {
                if(netPlaying)_preferNetEase=true;
                AttachBestSession();
            }
            if(cdp.Ready)
            {
                if(_lastCdpPlaying!=netPlaying)
                {
                    _lastCdpPlaying=netPlaying;
                    _netEasePlaying=netPlaying;
                    if(_session==null) PlaybackChanged?.Invoke();
                }
            }
            else { _lastCdpPlaying=null;_preferNetEase=false; }
            if (_session is not null) return;
            string now;
            if (cdp.Ready && !string.IsNullOrWhiteSpace(cdp.Title))
                now = "store|" + cdp.TrackId + "|" + cdp.Title + "|" + cdp.Artist + "|" + cdp.Album;
            else if (_preferNetEase && CurrentTrack?.Identity.StartsWith("netease|", StringComparison.Ordinal) == true)
                now = _lastNetEaseSeen;
            else
                now = HasNetEaseWindow() ? _netEaseTitle : "";
            if (now == _lastNetEaseSeen) return;
            string previous = _lastNetEaseSeen;
            _lastNetEaseSeen = now;
            if (now.Length == 0 || previous.Length == 0) SessionChanged?.Invoke();
            else MetadataChanged?.Invoke();
        }, dispatcher);
        _poll.Stop();
    }

    public TrackInfo? CurrentTrack { get; private set; }
    MusicPacket? packet;
    DateTimeOffset packetAt;
    internal void SetLocalPacket(MusicPacket? next){
        bool change=packet?.Title!=next?.Title||packet?.Artist!=next?.Artist||packet?.Album!=next?.Album||packet?.Playing!=next?.Playing;
        packet=next;packetAt=DateTimeOffset.UtcNow;
        if(change){Interlocked.Increment(ref _metadataVersion);SessionChanged?.Invoke();}
    }
    public bool HasAnySystemSession
    {
        get
        {
            try { return _manager?.GetSessions().Count > 0; }
            catch { return false; }
        }
    }

    public event Action? SessionChanged;
    public event Action? MetadataChanged;
    public event Action? PlaybackChanged;
    public event Action? TimelineChanged;
    public event Action<string>? Error;

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        if (NetEaseFallbackEnabled && Environment.GetEnvironmentVariable("LUME_USE_EXISTING_CDP") != "0")
            NetEaseCdpBridge.Shared.Start();
        _poll.Start();
        await AcquireManagerAsync();
    }

    private async Task AcquireManagerAsync()
    {
        if(acquiring || _stopped)return;
        acquiring=true;
        try
        {
            var manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(6));
            if(_stopped)return;
            _manager=manager;
            _manager.CurrentSessionChanged += OnManagerCurrentSessionChanged;
            _manager.SessionsChanged += OnManagerSessionsChanged;
            ObserveSessions();
            AppLog.Info("GSMTC manager acquired");
            AttachBestSession();
        }
        catch (Exception ex)
        {
            AppLog.Info($"GSMTC init failed: {ex.GetType().Name}: {ex.Message}");
            if(retryManagerAt==0)Error?.Invoke(Ui.T("无法连接 Windows 媒体控制，稍后自动重试"));
            retryManagerAt=Environment.TickCount64+15000;
        }
        finally{acquiring=false;}
    }

    private void OnManagerCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        _dispatcher.BeginInvoke(new Action(AttachBestSession));
    }

    private void OnManagerSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        _dispatcher.BeginInvoke(new Action(()=>{ ObserveSessions(); AttachBestSession(); if(AllowCloud && SmartPath!="")ProbeCloud(); }));
    }

    private void OnSessionMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
    {
        MetadataChanged?.Invoke();
    }

    private void OnSessionPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
    {
        PlaybackChanged?.Invoke();
    }

    private void OnSessionTimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
    {
        TimelineChanged?.Invoke();
    }

    private GlobalSystemMediaTransportControlsSession? PickBestSession()
    {
        if (_manager is null) return null;
        try
        {
            var current = _manager.GetCurrentSession();
            if(current!=null && !Accept(current))current=null;
            if(ReadStatus(current)==Status.Playing)return current;
            var sessions=_manager.GetSessions().Where(Accept).ToArray();
            foreach(var candidate in sessions)
                if(ReadStatus(candidate)==Status.Playing)return candidate;

            var net=NetEaseCdpBridge.Shared;
            var cloud=sessions.FirstOrDefault(s=>IsCloudMusic(s.SourceAppUserModelId) && ReadStatus(s)!=Status.Closed);
            // A native session owns transport. The local bridge only fills missing data.
            if(AllowCloud && cloud==null && net.Ready && net.Playing)return null;
            // WinRT may wrap the same app in a new session object at pause.
            // The system's current app may change even though nothing resumed.
            foreach(string app in new[]{_lastPlayingApp,_sourceApp})
            {
                if(app.Length==0)continue;
                var match=sessions.FirstOrDefault(s=>string.Equals(s.SourceAppUserModelId,app,
                    StringComparison.OrdinalIgnoreCase) && ReadStatus(s)!=Status.Closed);
                if(match!=null)return match;
            }
            if(ReadStatus(current)!=Status.Closed)return current;
            if(cloud!=null)return cloud;
            if(AllowCloud && (net.Ready || HasNetEaseWindow()))return null;
            return sessions.FirstOrDefault(x=>ReadStatus(x)!=Status.Closed);
        }
        catch (Exception ex)
        {
            AppLog.Info($"GSMTC session pick failed: {ex.Message}");
            return null;
        }
    }

    private void AttachBestSession()=>AttachBestSession(false);
    private void AttachBestSession(bool force)
    {
        if(_stopped)return;
        var picked = PickBestSession();
        if(picked!=null)
        {
            _preferNetEase=false;
            if(ReadStatus(picked)==Status.Playing)_lastPlayingApp=picked.SourceAppUserModelId;
        }
        if (!force && ReferenceEquals(picked, _session)) return;

        if (_session is not null)
        {
            try
            {
                _session.MediaPropertiesChanged -= OnSessionMediaPropertiesChanged;
                _session.PlaybackInfoChanged -= OnSessionPlaybackInfoChanged;
                _session.TimelinePropertiesChanged -= OnSessionTimelinePropertiesChanged;
            }
            catch
            {
                // Session had already closed.
            }
        }

        if(IsCloudMusic(_sourceApp))_cloudClock.Freeze();
        _session = picked;
        if(picked!=null) _lastNetEaseSeen="";
        else
        {
            var net=NetEaseCdpBridge.Shared;
            _lastNetEaseSeen=net.Ready && !string.IsNullOrWhiteSpace(net.Title)
                ? "store|"+net.TrackId+"|"+net.Title+"|"+net.Artist+"|"+net.Album : _netEaseTitle;
        }
        Interlocked.Increment(ref _metadataVersion);
        CurrentTrack = null;

        if (_session is not null)
        {
            try
            {
                _session.MediaPropertiesChanged += OnSessionMediaPropertiesChanged;
                _session.PlaybackInfoChanged += OnSessionPlaybackInfoChanged;
                _session.TimelinePropertiesChanged += OnSessionTimelinePropertiesChanged;
                _sourceApp = _session.SourceAppUserModelId ?? "";
            }
            catch (Exception ex)
            {
                AppLog.Info($"GSMTC subscribe failed: {ex.Message}");
                _session = null;
                _sourceApp = "";
            }
        }
        else
        {
            _sourceApp = "";
        }

        AppLog.Info(_session is null ? "GSMTC: no active session" : $"GSMTC session: {_sourceApp}");
        SessionChanged?.Invoke();
    }

}
