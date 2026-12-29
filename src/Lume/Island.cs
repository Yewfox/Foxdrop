using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
namespace Lume;
public partial class MainWindow
{
    private readonly DispatcherTimer _islandTimer=new(){Interval=TimeSpan.FromSeconds(3.4)};
    private bool _pausedBadge;
    private void InitIsland()
    {
        _islandTimer.Tick+=(_,_)=>{
            _islandTimer.Stop();
            if(!_exiting && _discMode && _discPreview && !GlassHost.IsMouseOver && !EdgeCatch.IsMouseOver &&
               !_dragging && !_dragPending && _contextMenu?.IsOpen!=true)ReleasePreview();
        };
    }
    private void AnnounceTrack()
    {
        if(!_settings.Island || !_settings.IslandTrack || !_discMode || _hiddenToTray || !IsVisible ||
            _resting || _covered || _dragging || _dragPending || _waitForDiscExit || GlassHost.IsMouseOver || _songHidden)return;
        if(_discPreview && !_islandTimer.IsEnabled)return;
        RevealEdge(true);
        _discHover.Stop();_discLeave.Stop();
        if(!_discPreview)PreviewDisc();
        _islandTimer.Stop();_islandTimer.Start();
    }
    private void UpdateIslandPause()
    {
        bool show=_settings.Island && _settings.IslandPause && _fold>.85 && _playback.HasSession && !_playback.IsPlaying;
        if(_pausedBadge==show)return;
        _pausedBadge=show;
        PauseIsland.BeginAnimation(OpacityProperty,_motionEnabled && !_settings.PowerLimited?Tween(show?1:0,260):null);
        if(!_motionEnabled || _settings.PowerLimited)PauseIsland.Opacity=show?1:0;
    }
}
