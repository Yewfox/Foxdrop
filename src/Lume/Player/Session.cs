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
    // ──────────────────────────────────────────────────────────────── media

    private async Task InitializeMediaAsync()
    {
        await _media.InitializeAsync();
        await SyncFromServiceAsync(refreshMetadata: true);
    }

    private void OnMediaSessionChanged()=>mediaUpdates.Request(MediaUpdate.Session);
    private void OnMediaMetadataChanged()=>mediaUpdates.Request(MediaUpdate.Track);
    private void OnMediaPlaybackChanged()=>mediaUpdates.Request(MediaUpdate.Playback);
    private void OnMediaTimelineChanged()=>mediaUpdates.Request(MediaUpdate.Timeline);

    private void ProcessMediaUpdates(MediaUpdate changes)
    {
        if(_exiting)return;
        bool session=changes.HasFlag(MediaUpdate.Session);
        bool metadata=session || changes.HasFlag(MediaUpdate.Track);
        if(session){
            ++_sessionGeneration;
            ResetScrub();
            ProgressBar.CancelPendingSeek();
        }
        if(session)_settingsWindow?.BindSong(null);
        if(changes==MediaUpdate.Timeline){
            _timeline=_media.GetTimeline();
            ApplyTimelineUi();
            return;
        }
        _=SyncFromServiceAsync(metadata);
    }

    private bool ReadPlayback()
    {
        _playback=_media.GetPlaybackState();
        _timeline=_media.GetTimeline();
        if(_playback.HasSession)return true;
        _track=null;
        ResetToEmptyVisuals(animate:true);
        UpdateChromeState();
        return false;
    }

    private int metadataRequest;
    private async Task SyncFromServiceAsync(bool refreshMetadata)
    {
        if(_exiting || !ReadPlayback())return;
        if(refreshMetadata)
        {
            int session=_sessionGeneration,request=++metadataRequest;
            if(_track is null)ShowReadingState();
            ApplyPlaybackUi();
            ApplyTimelineUi();
            TrackInfo? track;
            try{track=await _media.RefreshMetadataAsync();}
            catch(Exception e){AppLog.Info($"Metadata unavailable: {e.GetType().Name}");return;}
            if(_exiting || request!=metadataRequest || session!=_sessionGeneration || !ReadPlayback())return;
            if(!ReferenceEquals(track,_track) || _songHidden || _retracting || track==null)
                ApplyTrack(track,animate:true);
            else _settingsWindow?.BindSong(SongKey());
        }
        ApplyPlaybackUi();
        ApplyTimelineUi();
        UpdateChromeState();
    }
}
