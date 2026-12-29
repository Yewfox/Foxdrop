using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lume.Interop;

namespace Lume;

public partial class MainWindow
{
    private delegate void WindowMoveEvent(IntPtr hook,uint kind,IntPtr hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WindowMoveEvent handler,uint process,uint thread,uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
    private readonly DispatcherTimer _dragWatch=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(45)};
    private readonly DispatcherTimer _sleepTimer=new(DispatcherPriority.Background);
    private WindowMoveEvent? _moveHandler;
    private IntPtr _moveHook,_otherWindow;
    private bool _avoiding,_sleeping;
    private long? _pausedAt;
    private double _ringFraction=-1;
    private static readonly DependencyProperty AtmosphereProperty=DependencyProperty.Register(
        "Atmosphere",typeof(double),typeof(MainWindow),new PropertyMetadata(1d,(d,e)=>{
            var player=(MainWindow)d;
            double opacity=(double)e.NewValue;
            player.GlassHost.Opacity=opacity;
            player._acrylicBackdrop?.Fade(opacity);
        }));

    private void InitAtmosphere()
    {
        _moveHandler=WindowMoving;
        _dragWatch.Tick+=(_,_)=>CheckOtherWindow();
        _sleepTimer.Tick+=(_,_)=>UpdateSleep();
        GlassHost.MouseEnter+=(_,_)=>UpdateSleep();
        GlassHost.MouseLeave+=(_,_)=>UpdateSleep();
        CoverGroup.MouseEnter+=(_,_)=>DiscHoverLight();
        CoverGroup.MouseLeave+=(_,_)=>DiscHoverLight();
        IsVisibleChanged+=(_,_)=>ConfigureAtmosphere();
    }

    private void ConfigureAtmosphere()
    {
        if(IsVisible && !_exiting && _settings.SmartAvoid)
        {
            // EVENT_SYSTEM_MOVESIZESTART / END, out of context, ignore this process.
            if(_moveHook==IntPtr.Zero && _moveHandler!=null)
                _moveHook=SetWinEventHook(10,11,IntPtr.Zero,_moveHandler,0,0,2);
        }
        else ReleaseMoveHook();
        UpdateSleep();
        UpdateRing();
        DiscHoverLight();
    }

    private void ReleaseMoveHook()
    {
        if(_moveHook!=IntPtr.Zero) UnhookWinEvent(_moveHook);
        _moveHook=IntPtr.Zero;
        StopAvoidance();
    }

    private void WindowMoving(IntPtr hook,uint kind,IntPtr hwnd,int obj,int child,uint thread,uint time)
    {
        if(hook!=_moveHook || !IsVisible || !_settings.SmartAvoid) return;
        if(kind==11) { StopAvoidance(); return; }
        _otherWindow=hwnd;
        CheckOtherWindow();
        if(_otherWindow!=IntPtr.Zero) _dragWatch.Start();
    }

    private void StopAvoidance()
    {
        _dragWatch.Stop();
        _otherWindow=IntPtr.Zero;
        if(_avoiding){ _avoiding=false; FadePlayer(); }
    }

    private void CheckOtherWindow()
    {
        if(!GlassHost.IsLoaded || !IsVisible || _dragging || !NativeMethods.GetWindowRect(_otherWindow,out var window) ||
           !NativeMethods.GetCursorPos(out var cursor)) { StopAvoidance(); return; }
        Rect clip=GlassClipGeometry.Rect;
        var area=new Rect(GlassHost.PointToScreen(clip.TopLeft),GlassHost.PointToScreen(clip.BottomRight));
        double pad=VisualTreeHelper.GetDpi(this).DpiScaleX*(_avoiding?42:20);
        area.Inflate(pad,pad);
        bool near=area.Contains(new Point(cursor.X,cursor.Y)) ||
            (area.Right>window.Left && area.Bottom>window.Top && area.Left<window.Right && area.Top<window.Bottom);
        if(near==_avoiding) return;
        _avoiding=near;
        FadePlayer();
    }

    private void UpdateSleep()
    {
        _sleepTimer.Stop();
        bool armed=_settings.PauseSleep && _playback.IsPaused && IsVisible && !GlassHost.IsMouseOver && !_exiting;
        if(!armed) _pausedAt=null;
        else _pausedAt??=Environment.TickCount64;
        long remaining=_settings.SleepDelay*1000L-(Environment.TickCount64-_pausedAt.GetValueOrDefault());
        if(armed && remaining>0)
        {
            _sleepTimer.Interval=TimeSpan.FromMilliseconds(remaining);
            _sleepTimer.Start();
        }
        bool sleep=armed && remaining<=0;
        if(sleep==_sleeping) return;
        _sleeping=sleep;
        FadePlayer();
        RefreshTitle();
    }

    private void FadePlayer()
    {
        double to=_avoiding?.19:_sleeping?.54:1;
        if(_motionEnabled)
            BeginAnimation(AtmosphereProperty,Tween(to,_avoiding?185:_sleeping?800:330));
        else { BeginAnimation(AtmosphereProperty,null); SetValue(AtmosphereProperty,to); }
    }

    private void DiscHoverLight()
    {
        bool over=CoverGroup.IsMouseOver;
        void Fade(UIElement layer,double to)
        {
            layer.BeginAnimation(OpacityProperty,_motionEnabled?Tween(to,250):null);
            if(!_motionEnabled) layer.Opacity=to;
        }
        Fade(DiscShimmer,over && _settings.DiscInertia?(_settings.TrebleGlint && _settings.ReflectionPointer && _settings.GlintStrength>0 && _spectrum!=null?.28:.86):0);
        Fade(ProgressArc,over?1:.65);
    }

    private void UpdateRing()
    {
        double length=ProgressBar.DurationSeconds;
        UpdateIslandPause();
        bool nearEnd=_settings.Island && _settings.IslandTail && length>18 && length-ProgressBar.PositionSeconds<=14;
        bool visible=(_settings.DiscProgress || nearEnd) && _fold>.62 && length>0 && _playback.HasSession;
        ProgressArc.StrokeThickness=nearEnd?Math.Max(3.8,_settings.RingWidth):_settings.RingWidth;
        RingHost.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        if(!visible) return;
        RingHost.Opacity=SmoothStep(.62,1,_fold);
        double f=Math.Clamp(ProgressBar.PositionSeconds/length,0,1);
        if(!double.IsFinite(f) || Math.Abs(f-_ringFraction)<.00025) return;
        _ringFraction=f;
        ProgressArc.Data=Arc(f);
    }
    private static Geometry? Arc(double f)
    {
        if(f<=0)return null;
        double a=Math.Min(.99999,f)*Math.Tau;
        var arc=new StreamGeometry();
        using(var ctx=arc.Open())
        {
            ctx.BeginFigure(new Point(50,3.5),false,false);
            ctx.ArcTo(new Point(50+46.5*Math.Sin(a),50-46.5*Math.Cos(a)),new Size(46.5,46.5),0,
                f>.5,SweepDirection.Clockwise,true,false);
        }
        arc.Freeze();
        return arc;
    }
}
