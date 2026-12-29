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
    private bool CanSeekCloud()=>AllowCloud && NetEaseCdpBridge.Shared.CanSeek &&
        CurrentTrack is {} song && IsCloudMusic(song.SourceApp) &&
        long.TryParse(NetEaseCdpBridge.Shared.TrackId,out var id) && id>0 && NetEaseIdFor(song)==id;

    public PlaybackState GetPlaybackState()
    {
        if(packet is {} p)return new PlaybackState(true,p.Playing?Status.Playing:Status.Paused,false,false,false,false,1,"Foxdrop.Local");
        var session = _session;
        if (session is null)
        {
            if (AllowCloud && NetEaseCdpBridge.Shared.Ready)
            {
                _netEasePlaying = NetEaseCdpBridge.Shared.Playing;
                return new PlaybackState(true, _netEasePlaying ? Status.Playing : Status.Paused, true, true, true, CanSeekCloud(), 1.0, "cloudmusic.exe");
            }
            if (HasNetEaseWindow())
                return new PlaybackState(true, _netEasePlaying ? Status.Playing : Status.Paused, true, true, true, false, 1.0, "cloudmusic.exe");
            return new PlaybackState(false, Status.Closed, false, false, false, false, 1.0, "");
        }
        try
        {
            var info = session.GetPlaybackInfo();
            if(info.PlaybackStatus==Status.Playing)_lastPlayingApp=_sourceApp;
            var controls = info.Controls;
            bool canPlay = controls is not null
                && (controls.IsPlayEnabled || controls.IsPauseEnabled || controls.IsPlayPauseToggleEnabled);
            double rate = info.PlaybackRate is double r && r > 0 ? r : 1.0;
            return new PlaybackState(
                true,
                info.PlaybackStatus,
                canPlay,
                controls?.IsPreviousEnabled ?? false,
                controls?.IsNextEnabled ?? false,
                controls?.IsPlaybackPositionEnabled==true || (IsCloudMusic(_sourceApp) && CanSeekCloud()),
                rate,
                _sourceApp);
        }
        catch (Exception ex)
        {
            AppLog.Info($"GSMTC playback read failed: {ex.GetType().Name}: {ex.Message}");
            return new PlaybackState(false, Status.Closed, false, false, false, false, 1.0, "");
        }
    }

    internal static bool IsCloudMusic(string? source)=>
        string.Equals(Path.GetFileName(source),"cloudmusic.exe",StringComparison.OrdinalIgnoreCase);

    internal static long NetEaseIdFor(TrackInfo? track)
    {
        if(track==null)return 0;
        if(track.Identity.StartsWith("netease|",StringComparison.Ordinal) &&
           long.TryParse(track.Identity[8..],out long direct))return direct;
        var bridge=NetEaseCdpBridge.Shared;
        if(!IsCloudMusic(track.SourceApp) || !bridge.Ready ||
            !long.TryParse(bridge.TrackId,out long id) ||
            LyricsMatcher.Normalize(track.Title)!=LyricsMatcher.Normalize(bridge.Title))return 0;
        if(!string.IsNullOrWhiteSpace(bridge.Artist) && track.Artist!="未知艺术家" &&
            LyricsMatcher.Similarity(track.Artist,bridge.Artist)<.55)return 0;
        return id;
    }

    private TimelineInfo? LocalCloudTimeline(bool native)
    {
        if(native && NetEaseIdFor(CurrentTrack)==0)
        {
            var source=NetEaseCdpBridge.Shared;
            if(CurrentTrack is not {} song || !IsCloudMusic(song.SourceApp) ||
                string.IsNullOrWhiteSpace(source.Title) ||
                LyricsMatcher.Normalize(song.Title)!=LyricsMatcher.Normalize(source.Title) ||
                (song.Artist!="未知艺术家" && !string.IsNullOrWhiteSpace(source.Artist) &&
                LyricsMatcher.Similarity(song.Artist,source.Artist)<.55))return null;
        }
        if(!native && CurrentTrack is {} active && NetEaseCdpBridge.Shared.Ready &&
            active.Identity!="netease|"+NetEaseCdpBridge.Shared.TrackId &&
            LyricsMatcher.Normalize(active.Title)!=LyricsMatcher.Normalize(NetEaseCdpBridge.Shared.Title))return null;
        if(!native && CurrentTrack?.Identity.StartsWith("netease|",StringComparison.Ordinal)!=true)return null;
        var now=DateTimeOffset.UtcNow;
        var cdp=NetEaseCdpBridge.Shared;
        var anchor=cdp.Position;
        if(cdp.Ready && anchor.Seconds>=0 && cdp.DurationSeconds>0 && cdp.HasRecentPosition)
        {
            double elapsed=cdp.Playing ? Math.Max(0,(System.Diagnostics.Stopwatch.GetTimestamp()-anchor.Stamp)/(double)System.Diagnostics.Stopwatch.Frequency):0;
            double live=Math.Clamp(anchor.Seconds+Math.Min(elapsed,1.25),0,cdp.DurationSeconds);
            return new TimelineInfo(TimeSpan.Zero,TimeSpan.FromSeconds(cdp.DurationSeconds),TimeSpan.FromSeconds(live),now,TimeSpan.Zero,TimeSpan.FromSeconds(cdp.DurationSeconds));
        }
        if(native || _netDurationSeconds<=0)return null;
        double pos=Math.Clamp(NetEasePosition(now).TotalSeconds,0,_netDurationSeconds);
        return new TimelineInfo(TimeSpan.Zero,TimeSpan.FromSeconds(_netDurationSeconds),TimeSpan.FromSeconds(pos),now,TimeSpan.Zero,TimeSpan.FromSeconds(_netDurationSeconds));
    }

    private TimelineInfo? CloudTimeline(GlobalSystemMediaTransportControlsSession session,TimelineInfo? system=null)
    {
        if(CurrentTrack is not {} track || !IsCloudMusic(track.SourceApp))return null;
        var actual=LocalCloudTimeline(true) ?? _cloudClock.SystemPosition(system,DateTimeOffset.UtcNow);
        return _cloudClock.Read(track.Identity,ReadStatus(session)==Status.Playing,actual);
    }

    // QQ Music sometimes converts whole milliseconds to 100 ns ticks in 32 bits.
    // A wrap leaves a distinctive non-millisecond remainder (432093 ms -> 25962704 ticks).
    internal static TimelineInfo NormalizeQqTimeline(string? source,TimelineInfo t)
    {
        if(source?.Contains("QQMusic",StringComparison.OrdinalIgnoreCase)!=true ||
           t.StartTime!=TimeSpan.Zero)return t;
        static TimeSpan Restore(TimeSpan raw)
        {
            long ticks=raw.Ticks;
            if(ticks<int.MinValue || ticks>uint.MaxValue || ticks%TimeSpan.TicksPerMillisecond==0)return raw;
            const long wrap=1L<<32;
            for(long v=ticks+wrap;v<=3*TimeSpan.TicksPerHour;v+=wrap)
                if(v%TimeSpan.TicksPerMillisecond==0)return TimeSpan.FromTicks(v);
            return raw;
        }
        var end=Restore(t.EndTime);
        var position=Restore(t.Position);
        if(position>end || position<TimeSpan.Zero)position=t.Position;
        return t with {EndTime=end,Position=position,MaxSeekTime=t.MaxSeekTime==t.EndTime?end:t.MaxSeekTime};
    }

    public TimelineInfo? GetTimeline()
    {
        if(packet is {} p)return new TimelineInfo(TimeSpan.Zero,TimeSpan.FromSeconds(p.Duration),TimeSpan.FromSeconds(p.Position),packetAt,TimeSpan.Zero,TimeSpan.FromSeconds(p.Duration));
        var session = _session;
        if(session==null)return AllowCloud?LocalCloudTimeline(false):null;
        try
        {
            var t=session.GetTimelineProperties();
            var info=new TimelineInfo(t.StartTime,t.EndTime,t.Position,t.LastUpdatedTime,t.MinSeekTime,t.MaxSeekTime);
            return IsCloudMusic(_sourceApp)?CloudTimeline(session,info):NormalizeQqTimeline(_sourceApp,info);
        }
        catch {return IsCloudMusic(_sourceApp)?CloudTimeline(session):null;}
    }

    public static double EffectiveSeconds(TimelineInfo timeline, PlaybackState playback, DateTimeOffset now)
    {
        double duration = timeline.DurationSeconds;
        double baseSeconds = (timeline.Position - timeline.StartTime).TotalSeconds;
        double pos = Math.Max(0, baseSeconds);
        if (playback.Status == Status.Playing)
        {
            double elapsed = (now - timeline.LastUpdatedTime).TotalSeconds;
            if (elapsed > 0)
            {
                pos += elapsed * Math.Clamp(playback.PlaybackRate, 0.1, 8.0);
            }
        }
        if (duration > 0) pos = Math.Clamp(pos, 0, duration);
        return Math.Max(0, pos);
    }
}
