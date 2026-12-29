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
    public async Task<bool> TogglePlayPauseAsync()
    {
        if(packet!=null)return false;
        var session = _session;
        if (session is null)
        {
            if (AllowCloud && NetEaseCdpBridge.Shared.Ready && await NetEaseCdpBridge.Shared.ToggleAsync())
            {
                PlaybackChanged?.Invoke();
                return true;
            }
            if (!HasNetEaseWindow()) return false;
            if (!SendNetEaseCommand(14)) return false;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            TimeSpan positionAtToggle = NetEasePosition(now);
            _netAnchorPos = positionAtToggle;
            _netAnchorUtc = now;
            _netEasePlaying = !_netEasePlaying;
            PlaybackChanged?.Invoke();
            return true;
        }
        try
        {
            bool ok = await session.TryTogglePlayPauseAsync();
            AppLog.Info($"TogglePlayPause -> {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            AppLog.Info($"TogglePlayPause failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> SkipNextAsync()
    {
        if(packet!=null)return false;
        var session = _session;
        if (session is null)
        {
            if (AllowCloud && NetEaseCdpBridge.Shared.Ready && await NetEaseCdpBridge.Shared.NextAsync()) return true;
            if (!HasNetEaseWindow()) return false;
            return SendNetEaseCommand(11);
        }
        try
        {
            bool ok = await session.TrySkipNextAsync();
            AppLog.Info($"SkipNext -> {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            AppLog.Info($"SkipNext failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> SkipPreviousAsync()
    {
        if(packet!=null)return false;
        var session = _session;
        if (session is null)
        {
            if (AllowCloud && NetEaseCdpBridge.Shared.Ready && await NetEaseCdpBridge.Shared.PreviousAsync()) return true;
            if (!HasNetEaseWindow()) return false;
            return SendNetEaseCommand(12);
        }
        try
        {
            bool ok = await session.TrySkipPreviousAsync();
            AppLog.Info($"SkipPrevious -> {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            AppLog.Info($"SkipPrevious failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> SeekFractionAsync(double fraction)
    {
        if(packet!=null || !double.IsFinite(fraction))return false;
        var session = _session;
        if((session==null || IsCloudMusic(_sourceApp)) && CanSeekCloud())
        {
            var key=CurrentTrack?.Identity;
            bool moved=await NetEaseCdpBridge.Shared.SeekAsync(fraction);
            if(!moved || key!=CurrentTrack?.Identity)return false;
            TimelineChanged?.Invoke();
            return true;
        }
        if (session is null) return false;
        try
        {
            var t = session.GetTimelineProperties();
            var corrected=NormalizeQqTimeline(_sourceApp,new TimelineInfo(t.StartTime,t.EndTime,t.Position,t.LastUpdatedTime,t.MinSeekTime,t.MaxSeekTime));
            double durationTicks = (corrected.EndTime - corrected.StartTime).Ticks;
            if (durationTicks <= 0) return false;
            fraction = Math.Clamp(fraction, 0.0, 1.0);
            long ticks = t.StartTime.Ticks + (long)Math.Round(durationTicks * fraction);
            bool ok = await session.TryChangePlaybackPositionAsync(ticks);
            AppLog.Info($"Seek {fraction:0.000} -> {ok}");
            if (ok) TimelineChanged?.Invoke();
            return ok;
        }
        catch (Exception ex)
        {
            AppLog.Info($"Seek failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
