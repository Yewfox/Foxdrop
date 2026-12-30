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
    // ──────────────────────────────────────────────────────────────── settings & appearance commands

    internal void ReopenLanguage(int page)
    {
        _tray?.Localize();
        BuildContextMenu();
        Ui.Apply(this);
        _dockLyrics?.RefreshLanguage();
        SetPlayGeometry(_playback.IsPlaying);
        if(_track==null){
            TitleText.Text=Ui.T("未在播放");
            ArtistText.Text=Ui.T("播放音乐后自动出现");
        }
        OpenSettings();
        if(_settingsWindow?.FindName("Nav"+page) is RadioButton tab)tab.IsChecked=true;
    }

    private void OpenAbout(){OpenSettings();_settingsWindow?.ShowAbout();}

    private void OpenSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }
        var window = new SettingsWindow(_settings, OnSettingsEdited) { Owner = this };
        window.BindSong(_media.CurrentTrack?.Identity==_track?.Identity?SongKey():null);
        // Preview just the effect without rebuilding the lyric layout during a drag.
        window.GlowPreview+=()=>{ApplyLightStyles();RefreshAmbient();UpdateAlbumInk();SyncBeat(_playback.IsPlaying);ScheduleSave();};
        window.ListeningPreview+=()=>{ArrangeMusic();SyncBeat(_playback.IsPlaying);_floating?.RefreshEdge();_dockLyrics?.RefreshEdge();ScheduleSave();};
        window.PresenceEdited+=ScheduleSave;
        window.ExtrasEdited+=()=>{
            _floating?.Bars(false);_dockLyrics?.Bars(false);
            if(_track!=null && _lyricsDocument?.Instrumental!=false) _=LoadLyricsForTrackAsync(_track,true);
            SyncBeat(_playback.IsPlaying);ScheduleSave();
        };
        window.PresencePreview+=PreviewPresence;
        window.LyricPreview+=dock=>
        {
            if(_retracting || _songHidden || _emptyDelay.IsEnabled)return;
            if(dock && _dockLyrics is {IsVisible:true})_dockLyrics.Presence.Preview();
            if(!dock && _floating is {IsVisible:true})_floating.Presence.Preview();
        };
        window.SheenEdited+=()=>{
            if(_settings.SheenStrength==0)StopGlassSheen();
            else _sheen?.SetStrength(_settings.SheenStrength);
            ScheduleSave();
        };
        window.GlassSheenPreview+=()=>PulseGlass(true);
        window.ZoomPreview+=()=>{ TickLyricsClock(); ScheduleSave(); };
        window.PositionRequested += mode => _floating?.Place(mode);
        window.EdgePreview += () =>
        {
            _dockLyrics?.RefreshEdge();
            _floating?.RefreshEdge();
            ScheduleSave();
        };
        window.BindKeys(ChangeTransportKey,KeyStatus);
        window.ShowTiming(_lyricsDocument,_lyricsLoading);
        _settingsWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_settingsWindow, window)) _settingsWindow = null; };
        window.Show();
    }

    internal void OnSettingsEdited(WidgetSettings settings)
    {
        if(Topmost!=settings.Topmost)ApplyWindowLayer(settings.Topmost);
        bool lightInkBefore = _resolvedLightInk;
        double previousBlur = _appliedBlurRadius;
        double previousRadius = _appliedRadius;
        double previousHighlight = _appliedHighlight;
        bool styleChanged = settings.Layout != _appliedLayout;
        bool layoutChanged = styleChanged || settings.WidgetWidth != _appliedWidth || WidgetZoom.ScaleX!=Zoom || Math.Abs(Width-Root.Width*Math.Max(Zoom,_settings.WidgetScale/100d))>1;
        if(layoutChanged && (_tucked || _edgeFold))RevealEdge(true);
        var languages=(settings.LyricOriginal,settings.LyricTranslation,settings.LyricRoman,settings.SimplifyLyrics);
        bool lyricsModeChanged = languages!=_appliedLanguages || settings.LyricsEnabled != _appliedLyricsEnabled
            || settings.DesktopLyrics != _appliedDesktop
            || settings.DockLyricsEnabled != _appliedDockLyricsEnabled
            || settings.LyricsOnline != _appliedLyricsOnline
            || settings.LyricsSource != _appliedLyricsSource;
        settings.Normalize();

        UpdateSongPresence(_track);
        ConfigureInteractions();
        ConfigureStudio();ConfigureWorkspace();ConfigureHub();
        _settingsWindow?.BindSong(SongKey());
        if (layoutChanged) ApplyWidgetLayout(styleChanged && _motionEnabled && IsVisible);
        else {ApplyGlassGeometry();ArrangeMusic();}
        SyncMonitoring();
        ApplyBackdropAppearance();
        if(!settings.GlassSheen)StopGlassSheen();
        else if(lightInkBefore!=_resolvedLightInk)PulseGlass();
        _appliedBlurRadius = settings.BlurRadius;
        _appliedRadius = settings.CornerRadius;
        _appliedHighlight = settings.HighlightStrength;
        _appliedLanguages=languages;
        _appliedLyricsEnabled = settings.LyricsEnabled;
        _appliedDesktop=settings.DesktopLyrics;
        _appliedDockLyricsEnabled = settings.DockLyricsEnabled;
        _appliedLyricsOnline = settings.LyricsOnline;
        _appliedLyricsSource = settings.LyricsSource;
        bool opticsChanged = Math.Abs(settings.BlurRadius - previousBlur) > 0.01
            || Math.Abs(settings.CornerRadius - previousRadius) > 0.01
            || Math.Abs(settings.HighlightStrength - previousHighlight) > 0.001
            || lightInkBefore != _resolvedLightInk;
        UpdateChromeState();
        if (lyricsModeChanged || (!layoutChanged && (_dockLyrics is not null || _floating is not null)))
        {
            RefreshDockConfiguration(lyricsModeChanged);
            TickLyricsClock();
        }
        ScheduleSave();

        if (_initialized)
        {
            UpdateAcrylicTint();
            UpdateAcrylicHost();
        }
    }
}
