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
    // ──────────────────────────────────────────────────────────────── lyrics + dock bar

    internal DockLyricsWindow? DockForTest => _dockLyrics;
    internal LyricsService LyricsServiceForTest => _lyricsService;
    internal LyricsDocument? LyricsDocumentForTest => _lyricsDocument;
    internal bool LyricsLoadingForTest => _lyricsLoading;
    internal double LyricsPositionForTest => PositionForLyrics();
    internal void RefreshDockConfigurationForTest(bool reloadLyrics = false) => RefreshDockConfiguration(reloadLyrics);
    internal void ReloadLyricsForTest()
    {
        if (_track is not null) _ = LoadLyricsForTrackAsync(_track, force: true);
    }

    private DockLyricsWindow EnsureDockWindow()
    {
        if (_dockLyrics is null)
        {
            _dockLyrics = new DockLyricsWindow(_settings);
            _dockLyrics.PreviewMouseWheel+=ReviewWheel;
            _dockLyrics.SetHostAvailable(_stage==null && !_songHidden && !_resting && IsVisible && !_hiddenToTray);
        }
        else
        {
            _dockLyrics.Configure(_settings);
        }
        _dockLyrics.Artwork = _track?.Art;
        return _dockLyrics;
    }

    private readonly LyricsGrace _lyricsGrace = new();

    private void DeferLyricsClear()
    {
        if (_lyricsDocument is null && !_lyricsLoading) ClearLyricsForIdle();
        else _lyricsGrace.Begin(Environment.TickCount64);
    }

    private void ClearLyricsForIdle()
    {
        _lyricsGrace.Reset();
        _lyricsGeneration++;
        _lyricsKey = "";
        _lyricsDocument = null;
        _lyricsLoading = false;
        _settingsWindow?.ShowTiming(_lyricsDocument,false);
        _lyricsService.CancelPending();
        _dockLyrics?.ClearLyrics();
        _floating?.Hide();
    }

    private void RefreshDockConfiguration(bool reloadLyrics)
    {
        bool enabled = WantsLyrics;
        if(!enabled || !_settings.DesktopLyrics) _floating?.Hide();
        else _floating?.Configure();
        if (!enabled)
        {
            _lyricsGrace.Reset();
            _lyricsGeneration++;
            _lyricsService.CancelPending();
            _lyricsDocument = null;
            _lyricsLoading = false;
            _settingsWindow?.ShowTiming(null,false);
            _lyricsKey = "";
            if (_dockLyrics is not null)
            {
                _dockLyrics.Configure(_settings);
                _dockLyrics.ClearLyrics();
            }
            return;
        }
        DockLyricsWindow dock = EnsureDockWindow();
        dock.SetHostAvailable(_stage==null && !_songHidden && !_resting && IsVisible && !_hiddenToTray);
        if (reloadLyrics && _track is not null && _playback.HasSession)
        {
            _ = LoadLyricsForTrackAsync(_track, force: true);
        }
        else if (_lyricsDocument is not null)
        {
            dock.SetLyrics(_lyricsDocument, CurrentTrackDuration());
        }
    }

    private double CurrentTrackDuration()
    {
        double d = _timeline?.DurationSeconds ?? 0;
        return double.IsFinite(d) && d > 0 ? d : 0;
    }

    private double PositionForLyrics()
    {
        if (!_playback.HasSession || _timeline is null) return 0;
        double pos = _scrubSeconds ?? MediaService.EffectiveSeconds(_timeline.Value, _playback, DateTimeOffset.UtcNow);
        int extra=_settings.SongSync?SongOffset():Preference?.Offset??0;
        pos += (_settings.LyricAdvanceMs+Math.Clamp(extra,-3000,3000))*.001;
        double duration = CurrentTrackDuration();
        if (duration > 0) pos = Math.Clamp(pos, 0, duration);
        return Math.Max(0, pos);
    }

    private double _lyricClockPosition;
    private long _lyricClockStamp;
    private LyricsDocument? _clockSong;
    private double SmoothLyrics(double position,bool active)
    {
        long now=Stopwatch.GetTimestamp();
        double dt=(now-_lyricClockStamp)/(double)Stopwatch.Frequency;
        if(active && _scrubSeconds==null && dt<.18 && _clockSong==_lyricsDocument)
        {
            double next=_lyricClockPosition+dt*Math.Clamp(_playback.PlaybackRate,.1,8);
            double drift=position-next;
            // Correct sub-second clock jitter without running the animation backwards.
            // Explicit seeks and large discontinuities still snap immediately.
            if(Math.Abs(drift)<.42)
            {
                double weight=_settings.AdaptiveClock?Math.Clamp((Math.Abs(drift)-.035)/.25,0,1):0;
                double cap=dt*(.32+.49*weight);
                position=next+Math.Clamp(drift*(1-Math.Exp(-dt/(.24-.165*weight))),-cap,cap);
            }
        }
        _clockSong=active?_lyricsDocument:null;
        _lyricClockStamp=now;
        _lyricClockPosition=position;
        return position;
    }
    private void TickLyricsClock()
    {
        if(_resting || _stage!=null)return;
        bool active = _lyricsDocument is not null && _playback.IsPlaying && !_hiddenToTray;
        if(meetingHidden)return;
        double position=SmoothLyrics(PositionForLyrics(),active);
        if(_settings.StudioReview&&reviewIndex>=0&&_lyricsDocument is {} review&&reviewIndex<review.Lines.Count&&Environment.TickCount64<reviewUntil)
            position=review.Lines[reviewIndex].Time.TotalSeconds+.01;
        else reviewIndex=-1;
        int line = active ? _lyricsDocument!.SnapshotAt(position).Index : -1;
        bool scrolling=_settings.FollowText && (_floating?.Following==true || _dockLyrics?.Following==true);
        bool timed = line>=0 && _lyricsDocument?.TimingPending!=true && _motionEnabled && (_settings.WordGlow || _settings.WordSweep || _settings.FocusLyrics || scrolling || _settings.LongBreath)
            && !_lyricsDocument!.Instrumental;
        bool dots=active && LyricFlow.ShowDots(_settings,_lyricsDocument!,line,position);
        int cadence=LyricInterval(_settings,active,timed);
        if(dots && !_settings.PowerLimited) cadence=33;
        if(_settings.LeanRendering && active && !_settings.PowerLimited && !_settings.DiscMoving &&
            !_settings.DesktopLyrics && _dockLyrics?.IsVisible!=true) cadence=150;
        bool visibleLyrics=(_settings.DockLyricsEnabled && _dockLyrics?.IsVisible==true) ||
            (_settings.DesktopLyrics && _floating?.IsVisible==true);
        if(!visibleLyrics && _settings.IdleSaver) cadence=Math.Max(150,cadence);
        var interval=TimeSpan.FromMilliseconds(cadence);
        if(_lyricsClockTimer.Interval!=interval)_lyricsClockTimer.Interval=interval;
        UseLyricFrames(active && timed && visibleLyrics && !dots && !_settings.PowerLimited && !_lyricsGrace.Pending && !_suspendDockClockForTest);
        if (_dockLyrics is null || _suspendDockClockForTest) return;
        if (_lyricsGrace.Pending)
        {
            if (!_retracting && _floating?.Presence.IsLeaving!=true && _dockLyrics?.Presence.IsLeaving!=true && _lyricsGrace.Expired(Environment.TickCount64))
            {
                ClearLyricsForIdle();
                if (_media.GetPlaybackState().HasSession) _ = SyncFromServiceAsync(refreshMetadata: true);
            }
            return;
        }
        if (_songHidden || !_playback.HasSession || _timeline is null || _hiddenToTray) return;
        if (_settings.DockLyricsEnabled)
            _dockLyrics.UpdatePlayback(_playback.HasSession, _playback.IsPlaying, position, CurrentTrackDuration());
        if (_settings.LyricsEnabled && _settings.DesktopLyrics && !_hiddenToTray && _lyricsDocument is {HasContent:true} doc)
        {
            if(_floating==null){_floating=new DesktopLyricWindow(_settings,ScheduleSave);_floating.PreviewMouseWheel+=ReviewWheel;}
            _floating.Sync(doc,position,_playback.IsPlaying,this);
        }
    }

    internal void SuspendDockClockForTest(bool suspend) => _suspendDockClockForTest = suspend;

    private void OnTrackForLyrics(TrackInfo? track)
    {
        if (track is null)
        {
            DeferLyricsClear();
            return;
        }
        _lyricsGrace.Reset();
        if (!WantsLyrics) return;
        string key = track.Identity;
        if (key == _lyricsKey && (_lyricsDocument is not null || _lyricsLoading)) return;
        _ = LoadLyricsForTrackAsync(track, force: true);
    }

    private async Task LoadLyricsForTrackAsync(TrackInfo track, bool force)
    {
        if (!WantsLyrics) return;
        if (!_playback.HasSession) return;
        string key=track.Identity;
        if(!force && key==_lyricsKey && _lyricsDocument!=null)return;
        int generation=++_lyricsGeneration;
        bool newSong=_lyricsKey!=key;
        if(newSong)_lyricRetries=0;
        _retryLyricsAt=Environment.TickCount64+8000;
        var previous=!newSong && _lyricsDocument?.Provider!="visual-fallback" && _lyricsDocument?.TimingPending!=true?_lyricsDocument:null;
        double priorDuration=_lookupDuration;
        _lookupDuration=-1;
        _lookupCloudId=0;
        _lyricsService.CancelPending();
        _lyricsKey = key;
        _lyricsDocument = previous;
        _lyricsLoading = true;
        _settingsWindow?.ShowTiming(null,true);
        DockLyricsWindow dock = EnsureDockWindow();
        string secondary = string.IsNullOrWhiteSpace(track.Artist) ? track.Title : $"{track.Artist} · {track.Title}";
        if (previous is null)
        {
            _floating?.Hide();
            dock.ShowMessage(Ui.T("正在寻找歌词…"), secondary);
        }

        // QQ publishes the title and cover before replacing the previous timeline.
        // Wait only across a handoff, and bail out as soon as a distinct duration arrives.
        if(newSong && IsQq(track))
        {
            var start=Environment.TickCount64;
            var arrived=DateTimeOffset.UtcNow;
            double initial=CurrentTrackDuration();
            bool inherited=initial<=0 || priorDuration<=0 || Math.Abs(initial-priorDuration)<=.5;
            if(inherited)
            {
                while(Environment.TickCount64-start<1850)
                {
                    await Task.Delay(140);
                    if(_exiting || generation!=_lyricsGeneration || !WantsLyrics)return;
                    if(_track?.Identity!=key || _media.CurrentTrack?.Identity!=key)
                    {
                        _lyricsLoading=false;
                        return;
                    }
                    var latest=_media.GetTimeline();
                    if(latest is not {DurationSeconds:>0} fresh)continue;
                    _timeline=fresh;
                    if(Math.Abs(fresh.DurationSeconds-initial)>.5 ||
                        (fresh.Position.TotalSeconds<2.5 && fresh.LastUpdatedTime>arrived))break;
                }
            }
        }
        double duration=_lookupDuration=CurrentTrackDuration();
        long id=_lookupCloudId=MediaService.NetEaseIdFor(track);
        if(IsQq(track))AppLog.Info($"QQ lyric lookup: duration={duration:F3}s");
        var query = new LyricsQuery(track.Title, track.Artist, track.Album, duration,id);
        bool online = _settings.LyricsOnline
            && Environment.GetEnvironmentVariable("LUME_DISABLE_ONLINE_LYRICS") != "1";
        LyricsDocument? doc = null;
        try
        {
            _lyricsService.RankResults=_settings.RankLyrics;
            doc = PreferredLyrics()??ExtensionLyrics(track)??await _lyricsService.LoadForAsync(query,online,_settings.LyricsSource,preview:partialDoc=>
            {
                if(previous!=null || Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(()=>
                {
                    if(generation!=_lyricsGeneration || !_lyricsLoading || !WantsLyrics || _lyricsKey!=key || _exiting)return;
                    _lyricsDocument=LyricScript.Display(partialDoc,_settings.SimplifyLyrics);
                    _dockLyrics?.SetLyrics(_lyricsDocument!,duration);
                    TickLyricsClock();
                }));
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppLog.Info($"Lyrics load failed: {ex.GetType().Name}: {ex.Message}");
        }
        if (generation != _lyricsGeneration || _exiting) return;
        if(IsQq(track) && _media.CurrentTrack?.Identity==key && _track?.Identity==key &&
            _media.GetTimeline() is {DurationSeconds:>0} current && Math.Abs(current.DurationSeconds-duration)>.5)
        {
            _timeline=current;
            ReconcileLyricsTimeline(current.DurationSeconds);
            if(generation!=_lyricsGeneration)return;
        }
        _lyricsLoading = false;
        _settingsWindow?.ShowTiming(_lyricsDocument,false);
        if (!WantsLyrics || (!_playback.HasSession && !_lyricsGrace.Pending))
        {
            _dockLyrics?.ClearLyrics();
            return;
        }
        if(doc?.HasContent!=true)
        {
            _retryLyricsAt=Environment.TickCount64+(_lyricRetries==0?8000:30000);
            if(previous!=null || _lyricsDocument?.HasContent==true)return;
        }
        var original=doc;
        _lyricsDocument = doc=Edited(doc);
        _settingsWindow?.ShowTiming(doc,false);
        if (doc is not null && doc.HasContent)
        {
            _lyricRetries=0;
            _dockLyrics?.SetLyrics(doc, duration);
            AppLog.Info($"Lyrics: {track.Title} — {track.Artist} | provider={doc.Provider}, synced={doc.IsSynced}, wordTimed={doc.Lines.Count(l=>l.Words is {Length:>0})}, lines={doc.Lines.Count}, instrumental={doc.Instrumental}");
            var languages=Languages();
            if(languages.translation || languages.roman)
            {
                TickLyricsClock();
                try
                {
                    var enriched=await _lyricsService.AddLanguagesAsync(original!,query,
                        online && _settings.LyricsSource!=LyricsSourceMode.Local,languages.original,
                        languages.translation,languages.roman);
                    if(enriched!=null && generation==_lyricsGeneration && _lyricsKey==key && !_exiting && WantsLyrics)
                    {
                        _lyricsDocument=enriched=Edited(enriched)!;
                        _dockLyrics?.SetLyrics(enriched,duration);
                        TickLyricsClock();
                    }
                }
                catch(OperationCanceledException){}
                catch(Exception ex){AppLog.Info($"Lyric languages unavailable: {ex.GetType().Name}");}
            }
        }
        else
        {
            string message = online ? Ui.T("暂无歌词") : Ui.T("未找到本地歌词");
            if(_settings.InstrumentBars)
            {
                _lyricsDocument=new LyricsDocument(Array.Empty<LyricLine>(),false,true,"visual-fallback","");
                _dockLyrics?.SetLyrics(_lyricsDocument,duration);
                TickLyricsClock();
            }
            else _dockLyrics?.ShowMessage(message, secondary, autoHideSeconds: 6);
            AppLog.Info($"Lyrics not found: {track.Title} — {track.Artist} | online={online}, source={_settings.LyricsSource}");
        }
    }
}
