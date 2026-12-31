using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Lume.Services;

namespace Lume;

public partial class MainWindow
{
    private bool _songHidden;
    private double _entrance=1;
    private readonly DispatcherTimer _emptyDelay=new(){Interval=TimeSpan.FromMilliseconds(850)};
    private static bool HasSong(TrackInfo? song)=>song!=null && !string.IsNullOrWhiteSpace(song.Title)
        && song.Title!=Ui.T("未知曲目");
    private bool _retracting,_previewHidden;
    private bool CanAnimatePresence=>_initialized && IsVisible && !_hiddenToTray && !_resting &&
        _motionEnabled && !_settings.PowerLimited && !_exiting;

    private void UpdateSongPresence(TrackInfo? song)
    {
        if(_settings.HideUntitled && !HasSong(song))
        {
            if(_songHidden || _retracting || _previewHidden)return;
            if(!_initialized){HideUntitledSong();return;}
            if(!_emptyDelay.IsEnabled)
            {
                _emptyDelay.Tick+=EmptyElapsed;
                _emptyDelay.Start();
            }
            return;
        }
        _emptyDelay.Stop();
        _emptyDelay.Tick-=EmptyElapsed;
        if(!_songHidden && !_retracting && !_previewHidden)return;
        if(_floating?.Presence.IsLeaving==true)_floating.Presence.Enter();
        if(_dockLyrics?.Presence.IsLeaving==true)_dockLyrics.Presence.Enter();
        _previewHidden=false;
        double from=_songHidden?0:_entrance;
        _songHidden=false;
        if(!_resting)Root.Visibility=Visibility.Visible;
        SyncMonitoring();
        ArmFold();
        AnimatePresence(true,from,FinishReveal,HasSong(song));
    }

    private void FinishReveal()
    {
        SyncMonitoring();
        _dockLyrics?.SetHostAvailable(_stage==null && !_resting && IsVisible && !_hiddenToTray);
        ArmFold();
        ArmTuck();
    }

    private void EmptyElapsed(object? sender,EventArgs e)
    {
        _emptyDelay.Stop();
        _emptyDelay.Tick-=EmptyElapsed;
        if(_exiting || !_settings.HideUntitled || HasSong(_track))return;
        _tuckTimer.Stop();
        _autoFold.Stop();
        _inkTimer.Stop();
        if(_floating is {IsVisible:true} desktop)desktop.Presence.Exit(desktop.Hide);
        if(_dockLyrics is {IsVisible:true} dock)dock.Presence.Exit(()=>dock.SetHostAvailable(false));
        AnimatePresence(false,_entrance,HideUntitledSong,!_tucked && !_edgeFold);
    }

    private void PreviewPresence()
    {
        if(!CanAnimatePresence || _retracting || _previewHidden || _emptyDelay.IsEnabled)return;
        _tuckTimer.Stop();
        _autoFold.Stop();
        if(_tucked || _edgeFold)RevealEdge(true);
        _previewHidden=_songHidden;
        _songHidden=false;
        Root.Visibility=Visibility.Visible;
        AnimatePresence(false,_entrance,()=>AnimatePresence(true,0,()=>
        {
            if(_previewHidden)
            {
                _previewHidden=false;
                HideUntitledSong();
            }
            else FinishReveal();
        }));
    }

    private void AnimatePresence(bool show,double from,Action completed,bool animate=true)
    {
        CancelPresence();
        StopGlassSheen();
        double distance=show?1-from:from;
        if(!animate || !CanAnimatePresence || distance<.001 ||
            !(show?_settings.RevealOnSong:_settings.RetractOnEmpty))
        {
            completed();
            UpdateAcrylicHost();
            return;
        }
        _retracting=!show;
        var cancel=new CancellationTokenSource();
        GlassClipRoot.Tag=cancel;
        var mask=new RectangleGeometry();
        GlassClipRoot.Clip=mask;
        int duration=Math.Max(1,(int)Math.Round(distance*(show?_settings.RevealDurationMs:_settings.RetractDurationMs)));
        void Frame(double elapsed)
        {
            double t=Math.Clamp(elapsed/duration,0,1);
            double eased=show?1-Math.Pow(1-t,3):SmoothStep(0,1,t);
            _entrance=from+(show?distance:-distance)*eased;
            var r=GlassClipGeometry.Rect;
            r.Width*=_entrance;
            mask.Rect=r;
            mask.RadiusX=mask.RadiusY=Math.Min(GlassClipGeometry.RadiusX,r.Width*.5);
            GlassClipRoot.Opacity=SmoothStep(0,.45,_entrance);
            if(t>=1)
            {
                CancelPresence();
                completed();
            }
            UpdateAcrylicHost();
        }
        Frame(0);
        if(show && _settings.GlassSheen)PulseGlass(true,true);
        _=FrameClock.RunAsync(GlassClipRoot,cancel,duration,_settings.MotionRate,Frame);
    }

    private void CancelPresence()
    {
        if(GlassClipRoot.Tag is CancellationTokenSource c)c.Cancel();
        GlassClipRoot.Tag=null;
        GlassClipRoot.Clip=null;
        GlassClipRoot.Opacity=1;
        _retracting=false;
        _entrance=1;
    }

    private void HideUntitledSong()
    {
        _songHidden=true;
        if(_dockLyrics?.Presence.IsLeaving!=true)_dockLyrics?.SetHostAvailable(false);
        if(_floating?.Presence.IsLeaving!=true)_floating?.Hide();
        _inkTimer.Stop();
        _autoFold.Stop();
        _tuckTimer.Stop();
        Root.Visibility=Visibility.Hidden;
        if(_tucked || _edgeFold)RevealEdge(true);
        CancelPresence();
        StopGlassSheen();
        _acrylicBackdrop?.Hide();
        if(_initialized && _track==null)SetEmptyContent(false);
    }
}
