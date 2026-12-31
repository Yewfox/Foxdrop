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
    private void ShowReadingState()
    {
        if(_settings.HideUntitled)return;
        StopTitle();
        TitleText.Text = Ui.T("正在读取…");
        ArtistText.Text = Ui.T("系统媒体会话");
        CoverImage.Source = null;
        RefreshAmbient();
        CoverImage.Visibility = Visibility.Collapsed;
        CoverPlaceholder.Visibility = Visibility.Visible;
        TitleText.ToolTip = null;
        ArtistText.ToolTip = null;
    }

    private void ResetToEmptyVisuals(bool animate)
    {
        ClearDiscSwap();
        ClearTrackMotion();
        DeferLyricsClear();
        ResetScrub();
        ProgressBar.CancelPendingSeek();
        _track = null;
        UpdateSongPresence(null);
        _settingsWindow?.BindSong(null);
        if(_initialized && _settings.HideUntitled && !_songHidden)
        {
            SetPlayGeometry(false);
            PlayButton.IsEnabled=PrevButton.IsEnabled=NextButton.IsEnabled=ProgressBar.IsEnabled=false;
            return;
        }
        SetEmptyContent(animate);
    }

    private void SetEmptyContent(bool animate)
    {
        _coverPalette = AccentPair.Default;
        StopTitle();
        TitleText.Text = Ui.T("未在播放");
        ArtistText.Text = Ui.T("播放音乐后自动出现");
        TitleText.ToolTip = null;
        ArtistText.ToolTip = null;
        CoverImage.Source = null;
        RefreshAmbient();
        CoverImage.Visibility = Visibility.Collapsed;
        CoverPlaceholder.Visibility = Visibility.Visible;
        ProgressBar.DurationSeconds = 0;
        ProgressBar.PositionSeconds = 0;
        UpdateRing();
        ElapsedText.Text = "0:00";
        DurationText.Text = "0:00";
        SetPlayGeometry(false);
        PlayButton.IsEnabled = false;
        PrevButton.IsEnabled = false;
        NextButton.IsEnabled = false;
        ProgressBar.IsEnabled = false;
        UpdateResolvedAccent();
        if (animate)
        {
            // Returning to idle: a small settled breath, never a looping distraction.
            CoverScale.ScaleX = CoverScale.ScaleY = 1;
            CoverVisual.Opacity = 1;
        }
    }

    internal void ApplyTrack(TrackInfo? track, bool animate)
    {
        if (track is null)
        {
            if(_settings.HideUntitled){ResetToEmptyVisuals(animate);return;}
            _track=null;
            UpdateSongPresence(null);
            _settingsWindow?.BindSong(null);
            ClearDiscSwap();
            ClearTrackMotion();
            StopTitle();
            TitleText.Text = Ui.T("正在播放系统音频");
            ArtistText.Text = Ui.T("等待播放器提供曲目信息");
            TitleText.ToolTip = null;
            ArtistText.ToolTip = null;
            CoverImage.Source = null;
            CoverImage.Visibility = Visibility.Collapsed;
            CoverPlaceholder.Visibility = Visibility.Visible;
            _coverPalette = AccentPair.Default;
            RefreshAmbient();
            UpdateResolvedAccent();
            DeferLyricsClear();
            return;
        }

        bool switched=_track!=null && _track.Identity!=track.Identity;
        TransitionSong(track,animate && !_songHidden);
        ChangeNotebook(track);
        _track = track;
        RefreshAura();
        SongKey();
        _settingsWindow?.BindSong(SongKey());
        if (_dockLyrics!=null) _dockLyrics.Artwork=track.Art;
        TitleText.Text = track.Title=="未知曲目"?Ui.T(track.Title):track.Title;
        string artistLine = string.IsNullOrWhiteSpace(track.Album) || string.Equals(track.Album, track.Artist, StringComparison.OrdinalIgnoreCase)
            ? track.Artist
            : $"{track.Artist} · {track.Album}";
        if(track.Artist is "未知艺术家" or "网易云音乐")artistLine=Ui.T(track.Artist)+artistLine[track.Artist.Length..];
        ArtistText.Text = artistLine;
        if(_settings.FitMetadata)ArrangeMusic();
        UpdateTitleInk();
        TitleText.ToolTip = TitleText.Text;
        RefreshTitle();
        ArtistText.ToolTip = artistLine;

        if (track.Art is not null)
        {
            CoverImage.Source = track.Art;
            CoverImage.Visibility = Visibility.Visible;
            CoverPlaceholder.Visibility = Visibility.Collapsed;
        }
        else
        {
            CoverImage.Source = null;
            CoverImage.Visibility = Visibility.Collapsed;
            CoverPlaceholder.Visibility = Visibility.Visible;
        }
        _coverPalette = track.Palette;
        var tint=track.Palette.Accent;
        if(!RecordTint.IsFrozen){
            var before=RecordTint.Color;
            var after=Color.FromArgb(116,tint.R,tint.G,tint.B);
            RecordTint.Color=after;
            if(switched && animate && _settings.BlendChanges && _motionEnabled && !_settings.PowerLimited)
                RecordTint.BeginAnimation(System.Windows.Media.GradientStop.ColorProperty,new System.Windows.Media.Animation.ColorAnimation(before,after,TimeSpan.FromMilliseconds(460)){
                    EasingFunction=new System.Windows.Media.Animation.SineEase(),FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
        }
        RefreshAmbient();
        _settings.SongColors=track.Palette;
        _settingsWindow?.UpdateColors();
        UpdateResolvedAccent();
        UpdateSongPresence(track);
        OnTrackForLyrics(track);
        if(switched)AnnounceTrack();
        _dockLyrics?.SetHostAvailable(_stage==null && !_songHidden && !_resting && IsVisible && !_hiddenToTray);

    }

    private void ApplyPlaybackUi()
    {
        RefreshAura();
        bool has = _playback.HasSession;
        bool playing = _playback.IsPlaying;
        PlayButton.IsEnabled = has && _playback.CanPlayPause;
        PrevButton.IsEnabled = has && _playback.CanPrevious;
        NextButton.IsEnabled = has && _playback.CanNext;
        ProgressBar.IsEnabled = has && InteractiveTimeline && (_timeline?.DurationSeconds ?? 0) > 0;
        SetPlayGeometry(playing);
        UpdateRing();
    }

    private void SetPlayGeometry(bool playing)
    {
        UpdateSleep();
        UpdateSpin(playing && IsVisible);
        MorphPlay(playing);
        PlayButton.IsIconFilled = true;
        string name = playing ? Ui.T("暂停") : Ui.T("播放");
        PlayButton.ToolTip = name;
        AutomationProperties.SetName(PlayButton, name);
    }

    // Timeline events and the existing low-frequency tick share this check. A change
    // invalidates both misses and any in-flight request made for the previous duration.
}
