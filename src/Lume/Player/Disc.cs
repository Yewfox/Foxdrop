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
    internal void UpdateSpin(bool play)
    {
        SyncBeat(play);
        if(scratch)return;
        bool run=play && !_covered && _motionEnabled && !_settings.PowerLimited;
        int rate=_settings.AdaptiveRate ? Math.Min(_settings.LeanRendering?36:48,_settings.MotionRate) : _settings.MotionRate;
        if(_inertia==_settings.DiscInertia && _spinning==run && _spinRate==rate && (!run || HighlightAngle.HasAnimatedProperties==_settings.VinylLight)) return;
        bool change=_spinning!=run;
        _inertia=_settings.DiscInertia;
        _spinRate=rate;
        double sheen=HighlightAngle.Angle;
        HighlightAngle.BeginAnimation(RotateTransform.AngleProperty,null);
        HighlightAngle.Angle=sheen;
        _spinning=run;
        double angle=DiscRotation.Angle % 360;
        DiscRotation.BeginAnimation(RotateTransform.AngleProperty,null);
        DiscRotation.Angle=angle;
        bool ramp=change && !_covered && _inertia && IsVisible && !_exiting && _motionEnabled && !_settings.PowerLimited;
        if(!run)
        {
            if(ramp)
            {
                var coast=new DoubleAnimation(angle,angle+7.64,TimeSpan.FromMilliseconds(800)){EasingFunction=new SineEase { EasingMode=EasingMode.EaseOut }};
                Timeline.SetDesiredFrameRate(coast,rate);
                DiscRotation.BeginAnimation(RotateTransform.AngleProperty,coast);
            }
            return;
        }
        // At full speed the disc travels 15 degrees/sec. Match velocity at the handoff.
        double start=ramp?angle+5.73:angle;
        void Cruise()
        {
            var spin=new DoubleAnimation(start,start+360,TimeSpan.FromSeconds(24)){RepeatBehavior=RepeatBehavior.Forever};
            Timeline.SetDesiredFrameRate(spin,rate);
            DiscRotation.BeginAnimation(RotateTransform.AngleProperty,spin);
        }
        if(ramp)
        {
            var accelerate=new DoubleAnimation(angle,start,TimeSpan.FromMilliseconds(600)){EasingFunction=new SineEase { EasingMode=EasingMode.EaseIn }};
            accelerate.Completed+=(_,_)=>{ if(_spinning) Cruise(); };
            Timeline.SetDesiredFrameRate(accelerate,rate);
            DiscRotation.BeginAnimation(RotateTransform.AngleProperty,accelerate);
        }
        else Cruise();
        if(_settings.VinylLight)
        {
            var glint=new DoubleAnimation(sheen,sheen+360,TimeSpan.FromSeconds(38)){RepeatBehavior=RepeatBehavior.Forever};
            Timeline.SetDesiredFrameRate(glint,rate);
            HighlightAngle.BeginAnimation(RotateTransform.AngleProperty,glint);
        }
    }

    private void FoldButton_Click(object sender,RoutedEventArgs e) => SetDiscMode(true);

    private void QueueDiscPreview()
    {
        RevealEdge();
        _discLeave.Stop();
        if(!_discMode || _discPreview || _waitForDiscExit || _dragging || _dragPending) return;
        if(_discHover.IsEnabled)return;
        bool hint=_settings.DiscHint && _track!=null;
        if(hint)ShowHint();
        _discHover.Interval=TimeSpan.FromMilliseconds(hint?720:130);
        _discHover.Start();
    }

    internal void PreviewDisc()
    {
        if(!_discMode || _discPreview || _waitForDiscExit) return;
        CloseHint();
        if(TryVertical())return;
        _discPreview=true;
        MoveDisc(false);
    }

    internal void ReleasePreview()
    {
        _discHover.Stop();
        _discLeave.Stop();
        _islandTimer.Stop();
        _waitForDiscExit=false;
        if(!_discPreview) return;
        _discPreview=false;
        MoveDisc(true);
    }

    internal void SetDiscMode(bool compact)
    {
        if(_edgeFold || _edgeDelta!=default){RevealEdge(true);if(_edgeDelta!=default)MoveDisc(false,false);}
        if (compact && TrackPanel.IsKeyboardFocusWithin) Keyboard.ClearFocus();
        bool pinning = !compact && _discPreview;
        _islandTimer.Stop();
        _discMode=compact;
        RevealEdge();
        CloseHint();
        ArmQuiet();
        ArmFold();
        _discPreview=false;
        _waitForDiscExit=compact && GlassHost.IsMouseOver;
        _discHover.Stop();
        _discLeave.Stop();
        if(compact)
        {
            PointerGlow.BeginAnimation(OpacityProperty,null);
            PointerGlow.Opacity=0;
            _pointerInside=false;
            ConcealSettingsAffordance();
            StageButton.IsHitTestVisible=SettingsButton.IsHitTestVisible=FoldButton.IsHitTestVisible=false;
        }
        else StageButton.IsHitTestVisible=SettingsButton.IsHitTestVisible=FoldButton.IsHitTestVisible=true;
        CoverGroup.ToolTip=compact && !_settings.DiscHint?Ui.T("单击固定展开 · 拖动唱片移动"):null;
        UpdateChromeState();
        if (!pinning) MoveDisc(compact);
        else SyncMonitoring();
    }

    private void MoveDisc(bool shrink) => MoveDisc(shrink, !_resting && _motionEnabled && IsVisible);

    internal void OrientDisc(double center, double workLeft, double workRight)
    {
        // Only change sides while the rest of the panel is fully masked.
        if (_fold < .999) return;
        double local = Canvas.GetLeft(CoverGroup) + CoverGroup.Width / 2;
        double inset = _opensLeft ? GlassWidth - local : local;
        double rightRoom = workRight - center;
        bool reverse = rightRoom < GlassWidth - inset && center - workLeft > rightRoom;
        if (reverse == _opensLeft) return;
        _opensLeft = reverse;
        Left += (local - (reverse ? GlassWidth - inset : inset))*Zoom;
        PresentShape();
        ScheduleSave();
    }

    private void OrientForMonitor()
    {
        if (!_initialized || _fold < .999 || !NativeMethods.GetWindowRect(_hwnd, out var bounds)) return;
        var dpi = PlayerDpi();
        double cx = bounds.Left + (GlassHost.Margin.Left + _spring.CenterX) * dpi.DpiScaleX;
        double cy = bounds.Top + (GlassHost.Margin.Top + _spring.CenterY) * dpi.DpiScaleY;
        var work = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)cx, (int)cy)).WorkingArea;
        OrientDisc(cx / dpi.DpiScaleX, work.Left / dpi.DpiScaleX, work.Right / dpi.DpiScaleX);
    }

    // A single WPF clock drives the clip, native glass and controls on the same render tick.
    private static readonly DependencyProperty FoldTimeProperty=DependencyProperty.Register(
        "FoldTime",typeof(double),typeof(MainWindow),
        new PropertyMetadata(0d,(owner,e)=>((MainWindow)owner)._foldFrame?.Invoke((double)e.NewValue)));
    private Action<double>? _foldFrame;

    private void StopFoldClock()
    {
        _foldFrame=null;
        _settings.DiscMoving=false;
        BeginAnimation(FoldTimeProperty,null);
    }

    internal void MoveDisc(bool shrink, bool animate)
    {
        SyncMonitoring();
        StopFoldClock();
        FadePrism();
        if (!shrink && _edgeDelta==default) OrientForMonitor();
        else StopTitle();
        double initialScale = _spring.ScaleX;
        double from=_fold,to=shrink?1:0;
        double distance=Math.Abs(from-to);
        int ms=(int)((150+(shrink ? 230 : 390)*distance)*100/_settings.MotionSpeed);
        void Frame(double elapsed)
        {
            double t=Math.Clamp(elapsed/ms,0,1);
            // Ease into expansion from rest so the first frame cannot lurch out of the disc.
            double u=Math.Min(t/.73,1);
            double travel = shrink ? SmoothStep(0,1,t) : u*u*(6+u*(3*u-8));
            _fold = Lerp(from, to, travel);
            if(_edgeDelta!=default)
            {
                _edgeShift.X=_edgeDelta.X*_fold;
                _edgeShift.Y=_edgeDelta.Y*_fold;
                if(!shrink && t>=1)_edgeDelta=default;
            }
            UpdateRing();
            // Keep the clip valid; the glass and its native backdrop spring together.
            double bump = shrink ? 0 : SmoothStep(.32, .63, t) * (1 - SmoothStep(.63, 1, t));
            _spring.ScaleX = _spring.ScaleY = Lerp(initialScale, 1, travel) + .023 * distance * bump;
            _contentScale.ScaleX = _contentScale.ScaleY = 1 - .34 * _fold;

            StageContent((double)GetValue(QuietMixProperty));
            TrackPanel.Visibility=_fold>=.999?Visibility.Collapsed:Visibility.Visible;
            TrackPanel.IsHitTestVisible=_fold<.25 && !shrink;
            if(!shrink && t>=1) RefreshTitle();

            ApplyGlassGeometry();
            if(shrink && t>=1)ArmTuck();
        }
        if(!animate || (distance<.001 && initialScale == 1)) { Frame(ms); return; }
        _settings.DiscMoving=true;
        _foldFrame=Frame;
        Frame(0);
        var clock=new DoubleAnimation(0,ms,TimeSpan.FromMilliseconds(ms));
        if(_settings.MotionRate<=60) Timeline.SetDesiredFrameRate(clock,_settings.MotionRate);
        clock.Completed+=(_,_)=>{
            if(_foldFrame!=Frame) return;
            StopFoldClock();
            Frame(ms);
        };
        BeginAnimation(FoldTimeProperty,clock,HandoffBehavior.SnapshotAndReplace);
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private static bool IsInteractive(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase or SeekBar) return true;
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    private void PlayIntro()
    {
        Root.Opacity = 1;
        if (!_motionEnabled) return;
        MoveDisc(true, false);
        MoveDisc(false, true);
    }
}
