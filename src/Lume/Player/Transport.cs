using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lume.Controls;
using Lume.Interop;
using Lume.Services;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume;

public partial class MainWindow
{
    private void ReconcileLyricsTimeline(double duration)
    {
        if(_lookupDuration<0 || !WantsLyrics || !_playback.HasSession || _exiting ||
           _track is not {} track || track.Identity!=_lyricsKey || _media.CurrentTrack?.Identity!=_lyricsKey)return;
        bool qq=IsQq(track);
        if(!qq && !MediaService.IsCloudMusic(track.SourceApp))return;
        long id=qq?0:MediaService.NetEaseIdFor(track);
        bool corrected=duration>0 && (_lookupDuration<=0 || Math.Abs(duration-_lookupDuration)>.5);
        if(!corrected && (id<=0 || id==_lookupCloudId))return;
        AppLog.Info($"Lyrics timeline updated: {track.SourceApp} {_lookupDuration:F3}s -> {duration:F3}s");
        _=LoadLyricsForTrackAsync(track,true);
    }

    private void ApplyTimelineUi()
    {
        double duration = _timeline?.DurationSeconds ?? 0;
        bool hasSession = _playback.HasSession;
        if (!hasSession) duration = 0;
        ProgressBar.IsEnabled=hasSession && InteractiveTimeline && duration>0;
        ReconcileLyricsTimeline(duration);
        double real = _timeline is not null && hasSession
            ? MediaService.EffectiveSeconds(_timeline.Value, _playback, DateTimeOffset.Now)
            : 0;
        if (duration > 0) real = Math.Clamp(real, 0, duration);

        if(_settings.StudioLoop&&loopA>=0&&loopB>loopA&&_playback.IsPlaying&&real>=loopB&&_scrubSeconds==null&&Environment.TickCount64>=nextLoop){
            nextLoop=Environment.TickCount64+900;SeekAt(loopA);
        }
        if (_scrubSeconds is double scrub && !_isScrubbing)
        {
            bool arrived = duration > 0 && Math.Abs(real - scrub) <= Math.Max(1.6, duration * 0.025);
            bool timedOut = (DateTimeOffset.Now - _seekCommittedAt).TotalMilliseconds > 1500;
            if (arrived || timedOut || !hasSession) _scrubSeconds = null;
        }

        if(!FrozenPlayer || Math.Abs(ProgressBar.DurationSeconds-duration)>.001 || Math.Abs(ProgressBar.PositionSeconds-real)>.001){
            ProgressBar.DurationSeconds = duration;
            ProgressBar.PositionSeconds = real;
        }
        UpdateRing();
        if (_scrubSeconds is double shown)
        {
            ElapsedText.Text = PlaybackTime.FormatTime(duration > 0 ? Math.Min(shown, duration) : shown);
        }
        else
        {
            ElapsedText.Text = PlaybackTime.FormatTime(real);
        }
        DurationText.Text = PlaybackTime.FormatTime(duration);
    }

    private async Task RecoverMetadataAsync()
    {
        if(_recoveringMetadata || Environment.TickCount64<_retryMetadataAt)return;
        _recoveringMetadata=true;
        _retryMetadataAt=Environment.TickCount64+5000;
        try{await SyncFromServiceAsync(refreshMetadata:true);}
        catch(Exception ex){AppLog.Info($"Media resync: {ex.GetType().Name}");}
        finally{_recoveringMetadata=false;}
    }

    private void RecoverCurrentLyrics(bool resumed)
    {
        if(!WantsLyrics || _hiddenToTray || _suspendDockClockForTest || _track is not {} song ||
            _media.CurrentTrack?.Identity!=song.Identity)return;
        long now=Environment.TickCount64;
        if(_lyricsGrace.Pending)_lyricsGrace.Reset();
        if(_lyricsKey!=song.Identity)
        {
            OnTrackForLyrics(song);
            return;
        }
        if(_lyricsDocument is {HasContent:true} doc && doc.Provider!="visual-fallback")
        {
            if(_settings.DockLyricsEnabled && _dockLyrics is {} dock && (resumed || !dock.HasDocument))
                dock.SetLyrics(doc,CurrentTrackDuration());
            if(resumed)
            {
                _clockSong=null;
                if(_settings.DesktopLyrics)_floating?.ResumeLyrics();
                if(!_lyricFrames && !_lyricsClockTimer.IsEnabled)_lyricsClockTimer.Start();
                TickLyricsClock();
            }
            return;
        }
        if(_lyricsLoading || _lyricRetries>=2 || now<_retryLyricsAt ||
            (!_settings.LyricsOnline && _lookupDuration>=0))return;
        _lyricRetries++;
        AppLog.Info($"Retry current lyrics ({_lyricRetries}/2)");
        _=LoadLyricsForTrackAsync(song,true);
    }

    private long _nextLayerCheck;
    internal void RepairLayer()
    {
        if(_stage!=null || _hwnd==0 || _exiting || _hiddenToTray || !IsVisible || WindowState==WindowState.Minimized)
        { _acrylicBackdrop?.Hide();return; }
        if(_settings.Topmost && !_songHidden && !_resting)NativeMethods.KeepLyricsAboveForeground(_hwnd,checkTaskbars:true);
        if(_acrylicBackdrop is {Showing:true} glass && !glass.IsOrderedFor(_hwnd))glass.PlaceBelow(_hwnd);
    }

    private void TickTimeline()
    {
        UpdateBudget();
        if(Environment.TickCount64>=_nextLayerCheck){_nextLayerCheck=Environment.TickCount64+400;RepairLayer();}
        if(_resting || _exiting)return;
        SetCovered(Obscured());
        if(WantsAudio || _spectrum!=null)SyncBeat(_playback.IsPlaying);
        if (!_isScrubbing && _scrubSeconds is null)
        {
            var prior=_playback;
            _playback=_media.GetPlaybackState();
            if(!_playback.HasSession)
            {
                if(prior.HasSession)
                {
                    _track=null;
                    ResetToEmptyVisuals(animate:false);
                    UpdateChromeState();
                }
                return;
            }
            var live=_media.GetTimeline();
            if(live!=null || _track?.Identity!=_media.CurrentTrack?.Identity)_timeline=live;
            if(_track==null || _media.CurrentTrack?.Identity!=_track.Identity ||
                (_playback.IsPlaying && MediaService.MissingSong(_track)))
            {
                _=RecoverMetadataAsync();
                return;
            }
            if(_playback.IsPlaying && !_hiddenToTray && HasSong(_track) && (_songHidden || _retracting) && !_previewHidden)
                UpdateSongPresence(_track);
            bool resumed=_resumeLyrics || !prior.HasSession || _lyricsGrace.Pending;
            _resumeLyrics=false;
            if(resumed || prior.IsPlaying!=_playback.IsPlaying)
            {
                ApplyPlaybackUi();
                UpdateChromeState();
            }
            RecoverCurrentLyrics(resumed);
        }
        ApplyTimelineUi();
    }

    private void ResetScrub()
    {
        seekRequest++;
        _isScrubbing = false;
        _scrubSeconds = null;
    }

    private async void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_playback.CanPlayPause) return;
        await _media.TogglePlayPauseAsync();
        await SyncTransportStateAsync();
    }

    private async void PrevButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_playback.CanPrevious) return;
        ChooseDirection(-1);
        await _media.SkipPreviousAsync();
        await SyncTransportStateAsync();
    }

    private async void NextButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_playback.CanNext) return;
        ChooseDirection(1);
        await _media.SkipNextAsync();
        await SyncTransportStateAsync();
    }

    private async Task SyncTransportStateAsync()
    {
        await Task.Delay(90);
        _playback = _media.GetPlaybackState();
        _timeline = _media.GetTimeline();
        if (!_playback.HasSession)
        {
            _track = null;
            ResetToEmptyVisuals(animate: true);
        }
        else
        {
            ApplyPlaybackUi();
            ApplyTimelineUi();
        }
    }

    private void ProgressBar_ScrubSecondsChanged(object? sender, double seconds)
    {
        _isScrubbing = true;
        _scrubSeconds = seconds;
        ElapsedText.Text = PlaybackTime.FormatTime(seconds);
    }

    // Some QQ Music sessions publish a timeline without advertising seek.
    // Allow explicit user requests only. Loop and auto-resume still require CanSeek.
    private bool InteractiveTimeline => _playback.CanSeek || _playback.SourceApp.Contains("QQMusic",StringComparison.OrdinalIgnoreCase);
    private int seekRequest;
    internal async void ProgressBar_SeekRequested(object? sender, double fraction)
    {
        double duration = _timeline?.DurationSeconds ?? 0;
        if (duration <= 0){ResetScrub();ProgressBar.CancelPendingSeek();return;}
        int request=++seekRequest;
        double target = Math.Clamp(fraction, 0, 1) * duration;
        _isScrubbing = false;
        _scrubSeconds = target;
        _seekCommittedAt = DateTimeOffset.Now;
        ElapsedText.Text = PlaybackTime.FormatTime(target);
        bool ok = await _media.SeekFractionAsync(fraction);
        if(request!=seekRequest || _isScrubbing || _exiting)return;
        if (!ok)
        {
            if((_settings.SeekPreview || _settings.SeekLyrics) && ProgressBar.IsMouseOver && _playback.SourceApp.Contains("QQMusic",StringComparison.OrdinalIgnoreCase))
            {
                ShowTimePreview(fraction);
                PreviewTime.Text=Ui.T("QQ 音乐未接受跳转");
                SeekHint.Width=Math.Min(148,GlassWidth-26);
                Canvas.SetLeft(SeekHint,Math.Clamp(Canvas.GetLeft(SeekHint),12,Math.Max(12,GlassWidth-SeekHint.Width-12)));
            }
            ProgressBar.CancelPendingSeek();
            _scrubSeconds = null;
            _isScrubbing = false;
            ApplyTimelineUi();
            return;
        }
        _timeline = _media.GetTimeline();
        ApplyTimelineUi();
    }
}
