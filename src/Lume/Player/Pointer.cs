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
    // ──────────────────────────────────────────────────────────────── pointer, dragging, motion

    private void Glass_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (_settings.Locked && !_discMode) return;
        if (IsInteractive(e.OriginalSource as DependencyObject)) return;
        if (e.ButtonState != MouseButtonState.Pressed) return;
        if (!NativeMethods.GetCursorPos(out NativeMethods.POINT cursor)) return;
        BeginPointerSession(new Point(cursor.X, cursor.Y));
    }

    private void Glass_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (!_dragPending && !_dragging) return;
        if((_pendingDragFrame || _dragging) && !_simulatedPointerSession)FlushPointerMove();
        bool pin = _discMode && !_dragging;
        EndPointerSession();
        if(pin) SetDiscMode(false);
        else if(_discMode && !GlassHost.IsMouseOver) _discLeave.Start();
        e.Handled = true;
    }

    private void GlassHost_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if ((_dragPending || _dragging) && !_endingPointerSession) EndPointerSession();
    }

    /// <summary>
    /// Custom drag session: handles the pointer itself so frames can be lensed continuously while
    /// the glass is moving. WDA exclusion is held only for the duration of the gesture.
    /// </summary>
    private void BeginPointerSession(Point cursorPx)
    {
        if (_dragPending || _dragging) return;
        CancelGlide();_glideStamp=Environment.TickCount64;_velocity=default;
        RevealEdge(true);
        _dragSessionGeneration++;
        _dragStartCursorPx = cursorPx;
        _lastDragCursorPx = cursorPx;
        _dragStartLeft = Left;
        _dragStartTop = Top;
        _liveLeftDip = Left;
        _liveTopDip = Top;
        _nextPointerMove=0;
        _dragPending = true;
        _dragging = false;
        _lightX = -0.55;
        _lightY = -0.835;
        Mouse.Capture(GlassHost, CaptureMode.Element);
    }

    private void UpdatePointerSession(Point cursorPx)
    {
        if (!_dragPending && !_dragging) return;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        double dx = (cursorPx.X - _dragStartCursorPx.X) / dpi.DpiScaleX;
        double dy = (cursorPx.Y - _dragStartCursorPx.Y) / dpi.DpiScaleY;
        if (!_dragging)
        {
            if (Math.Sqrt(dx * dx + dy * dy) < 3.0) return;
            if (_settings.Locked) { EndPointerSession(); return; }
            _dragging = true;
            if(dockMotion!=null){
                StopDockMotion();
                _dragStartLeft=Left;_dragStartTop=Top;
            }
            SetCovered(false);
            _backgroundInk.Invalidate();_lastInkProbe=_lastTravelProbe=0;
            _stretch.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            _stretch.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            _moveStamp=Environment.TickCount64;
            _stretch.ScaleX=_stretch.ScaleY=1;
            _dragWorkArea=default;
            StartDragProxy(dpi);
            _followingLight=false;
            FadePrism();
        }

        // The virtual key light follows drag velocity; highlights travel around the silhouette
        // and settle on the leading side of the motion instead of staying glued to one arc.
        double vx = cursorPx.X - _lastDragCursorPx.X;
        double vy = cursorPx.Y - _lastDragCursorPx.Y;
        double length = Math.Sqrt(vx * vx + vy * vy);
        if (length > 0.25)
        {
            _lightX = _lightX * 0.60 + (vx / length) * 0.40;
            _lightY = _lightY * 0.60 + (vy / length) * 0.40;
            double norm = Math.Sqrt(_lightX * _lightX + _lightY * _lightY);
            if (norm > 1e-5)
            {
                _lightX /= norm;
                _lightY /= norm;
            }
        }
        TrackVelocity(vx/dpi.DpiScaleX,vy/dpi.DpiScaleY);
        StretchDrag(vx/dpi.DpiScaleX,vy/dpi.DpiScaleY);
        _lastDragCursorPx = cursorPx;
        MoveDragProxy(_dragStartLeft + dx, _dragStartTop + dy, dpi);
        ProbeTravel();
    }

    private void MoveDragProxy(double leftDip, double topDip, DpiScale dpi)
    {
        BackgroundInk.PrioritizeDrag();
        // Constrain the drag in the same logical coordinates as the glass clip.
        leftDip/=Zoom;
        topDip/=Zoom;
        dpi=PlayerDpi();
        // A docked drag starts below the work area. Snapping to the desktop here
        // teleports the capsule above the taskbar on the very first mouse move.
        bool leavingBar=taskCapsule&&!_discMode&&_dragging;
        if (_settings.EdgeSnap&&!leavingBar) SnapToScreen(ref leftDip,ref topDip,dpi);
        if(_coasting || (_settings.TuckDisc && !_discMode && _fold<.001))
        {
            var center=new System.Drawing.Point(
                (int)((leftDip+GlassHost.Margin.Left+GlassWidth*.5)*dpi.DpiScaleX),
                (int)((topDip+GlassHost.Margin.Top+GlassHost.Height*.5)*dpi.DpiScaleY));
            var bounds=leavingBar?System.Windows.Forms.Screen.FromPoint(center).Bounds:DragWorkArea(center);
            if(bounds.Width/dpi.DpiScaleX>=GlassWidth && bounds.Height/dpi.DpiScaleY>=GlassHost.Height)
            {
                leftDip=Math.Clamp(leftDip+GlassHost.Margin.Left,bounds.Left/dpi.DpiScaleX,bounds.Right/dpi.DpiScaleX-GlassWidth)-GlassHost.Margin.Left;
                topDip=Math.Clamp(topDip+GlassHost.Margin.Top,bounds.Top/dpi.DpiScaleY,bounds.Bottom/dpi.DpiScaleY-GlassHost.Height)-GlassHost.Margin.Top;
            }
        }
        if (_fold >= .999)
        {
            // Reserve the small glass rim during the drag so opening never shifts the record.
            double x = GlassHost.Margin.Left + _spring.CenterX;
            double y = GlassHost.Margin.Top + _spring.CenterY;
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
                (int)((leftDip+x)*dpi.DpiScaleX), (int)((topDip+y)*dpi.DpiScaleY)));
            var area = screen.WorkingArea;
            double padX = Math.Min(_spring.CenterX, GlassWidth-_spring.CenterX);
            double padY = Math.Max(_spring.CenterY, GlassHost.Height-_spring.CenterY);
            if (area.Width > 2*padX*dpi.DpiScaleX && area.Height > 2*padY*dpi.DpiScaleY)
            {
                leftDip = Math.Clamp(leftDip+x, area.Left/dpi.DpiScaleX+padX, area.Right/dpi.DpiScaleX-padX)-x;
                topDip = Math.Clamp(topDip+y, area.Top/dpi.DpiScaleY+padY, area.Bottom/dpi.DpiScaleY-padY)-y;
            }
        }
        leftDip*=Zoom;
        topDip*=Zoom;
        _liveLeftDip = leftDip;
        _liveTopDip = topDip;
        if (_acrylicDrag)
        {
            if(_settings.StudioSnap&&!_coasting&&!leavingBar)SnapPlayer(ref leftDip,ref topDip,dpi);
            // Move both axes together, without changing activation or z-order.
            var scale=VisualTreeHelper.GetDpi(this);
            int x=(int)Math.Round(leftDip*scale.DpiScaleX);
            int y=(int)Math.Round(topDip*scale.DpiScaleY);
            if(!_settings.DiscMoving && _fold<.001 && _entrance>=1 && _acrylicBackdrop?.TryMovePair(_hwnd,x,y,
                (int)Math.Round((GlassHost.Margin.Left+GlassClipGeometry.Rect.Left)*dpi.DpiScaleX),
                (int)Math.Round((GlassHost.Margin.Top+GlassClipGeometry.Rect.Top)*dpi.DpiScaleY))==true)return;
            if(_hwnd==IntPtr.Zero || !NativeMethods.SetWindowPos(_hwnd,IntPtr.Zero,x,y,0,0,
                NativeMethods.SwpNoSize|NativeMethods.SwpNoZOrder|NativeMethods.SwpNoActivate|NativeMethods.SwpNoOwnerZOrder)){
                Left=leftDip;
                Top=topDip;
            }
            UpdateAcrylicHost();
        }
    }

    private void EndPointerSession()
    {
        if (!_dragPending && !_dragging) return;
        _pendingDragFrame=false;
        bool wasDragging = _dragging;
        _dragPending = false;
        _dragging = false;
        _endingPointerSession = true;
        try { if (Mouse.Captured == GlassHost) Mouse.Capture(null); }
        catch (InvalidOperationException) { }
        finally { _endingPointerSession = false; }
        if (wasDragging)
        {
            _acrylicDrag = false;
            SettleDrag();
            _backgroundInk.Invalidate();
            // The last native move can precede WPF's LocationChanged notification.
            if(Math.Abs(Left-_liveLeftDip)>.5 || Math.Abs(Top-_liveTopDip)>.5)
                MoveDockWindow(_liveLeftDip,_liveTopDip,VisualTreeHelper.GetDpi(this));
            FinishMagnet();if(!taskCapsule&&dockMotion==null)SaveScreen();ProbeTravel(true);
            if(!_settings.StudioSnap&&!_settings.StudioMorph&&StartGlide()) { _hasPointerGlass=false;_pointerInside=false;ConcealSettingsAffordance();return; }
            _settings.DisplayHz=LumeMonitorRate(_hwnd);
            if(dockMotion==null)OrientForMonitor();
            ArmTuck();
            UpdateAcrylicHost();
            ScheduleSave();
        }
        _hasPointerGlass = false;
        _pointerInside = false;
        ConcealSettingsAffordance();
    }

    private void StartDragProxy(DpiScale dpi)
    {
        // Native acrylic moves with the ordinary transparent WPF overlay. No frozen bitmap,
        // no layered screenshot proxy, and no CPU render loop are involved in dragging.
        _acrylicDrag = true;
        Opacity = 1;
    }

    private void QueuePointerFrame()
    {
        if(_pointerFrame)return;
        _pointerFrame=true;
        FrameClock.Add(PointerFrame);
    }
    private void FlushPointerMove()
    {
        _pendingDragFrame=false;
        if((_dragPending || _dragging) && NativeMethods.GetCursorPos(out var cursor)){
            var pos=new Point(cursor.X,cursor.Y);
            if(pos!=_lastDragCursorPx)UpdatePointerSession(pos);
        }
    }
    private double _nextPointerMove;
    private void PointerFrame(double now)
    {
        if(_exiting || !IsVisible){_followingLight=_pendingDragFrame=false;}
        if((_pendingDragFrame || (_dragging && !_simulatedPointerSession && IsVisible && !_exiting)) && now>=_nextPointerMove)
        {
            double step=1000d/Math.Clamp(_settings.DisplayHz>0?_settings.DisplayHz:_settings.RefreshRate,60,240);
            _nextPointerMove=now-_nextPointerMove>step?now+step:_nextPointerMove+step;
            FlushPointerMove();
        }
        if(_followingLight && !_dragging && _fold<=.01 && GlassHost.IsMouseOver){
            double dt=Math.Clamp(now-_lightStamp,0,64);
            _lightStamp=now;
            double k=1-Math.Exp(-dt/22);
            _lightPosition+=(_lightTarget-_lightPosition)*k;
            bool arrived=(_lightTarget-_lightPosition).LengthSquared<.04;
            if(arrived)_lightPosition=_lightTarget;
            if(_settings.PointerGlow){
                PositionPointerLight(_lightPosition);
            }
            bool rimMoving=_settings.EdgeLight && FollowEdge(_lightPosition,dt);
            _followingLight=!arrived||rimMoving;
        }else _followingLight=false;
        if(!_pendingDragFrame&&!_followingLight && (!_dragging || _simulatedPointerSession || !IsVisible || _exiting)){
            FrameClock.Remove(PointerFrame);
            _pointerFrame=false;
        }
    }
    // The same light follows the pointer across text, whitespace, and buttons.
    internal void PositionPointerLight(Point point)
    {
        PointerGlowTransform.X=point.X;
        PointerGlowTransform.Y=point.Y;
    }

    private void Glass_MouseMove(object sender, MouseEventArgs e)
    {
        if (_simulatedPointerSession) return;
        if (_dragPending || _dragging){
            _pendingDragFrame=true;
            QueuePointerFrame();
            return;
        }
        RevealSettingsAffordance();
        if (_fold>.01 || Bare || !_motionEnabled || !(_settings.PointerGlow||_settings.EdgeLight))return;
        Point p=e.GetPosition(GlassHost);
        if(!GlassHost.IsMouseOver || p.X<0 || p.Y<0 || p.X>GlassWidth || p.Y>GlassHeight)return;
        if(_hasPointerGlass && p==_lightTarget)return;
        if(!_hasPointerGlass){
            _lightPosition=p;
            if(_settings.PointerGlow)PositionPointerLight(p);
        }
        if(!_followingLight)_lightStamp=System.Diagnostics.Stopwatch.GetTimestamp()*1000d/System.Diagnostics.Stopwatch.Frequency;
        _lightTarget=p;
        _pointerGlassX=p.X;_pointerGlassY=p.Y;
        _hasPointerGlass=_followingLight=true;
        QueuePointerFrame();
        if(!_settings.PointerGlow)return;
        if (!_pointerInside)
        {
            _pointerInside = true;
            PointerGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
            });
        }
    }

    private void Glass_MouseLeave(object sender, MouseEventArgs e)
    {
        if(_discMode && !EdgeCatch.IsMouseOver)
        {
            CloseHint();
            _discHover.Stop();
            _waitForDiscExit=false;
            _discLeave.Stop();
            _discLeave.Start();
        }
        // Moving onto the revealed gear briefly changes the direct mouse-over target.
        // Delay conceal and let Root/button MouseMove cancel it, so the button stays clickable.
        _settingsConcealTimer.Stop();
        _settingsConcealTimer.Start();
        _hasPointerGlass = false;
        if (!_pointerInside) return;
        _pointerInside = false;
        PointerGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
    }

    private void RevealSettingsAffordance()
    {
        if (!_discMode) ShowActions(true);
    }

    private void ConcealSettingsAffordance()
    {
        _settingsConcealTimer.Stop();
        ShowActions(false);
    }

    private void ShowActions(bool show)
    {
        if (_settingsAffordanceShown == show) return;
        _settingsAffordanceShown = show;
        double target = show ? 1 : 0;
        if (show) Toolbar.Visibility = Visibility.Visible;
        if (!_motionEnabled)
        {
            SetValue(ActionRevealProperty, target);
            if (!show) Toolbar.Visibility = Visibility.Collapsed;
            return;
        }
        var animation = new DoubleAnimation((double)GetValue(ActionRevealProperty), target,
            TimeSpan.FromMilliseconds(show ? 380 : 510)) {
            FillBehavior = FillBehavior.Stop
        };
        if (!show) animation.Completed += (_, _) => {
            if (!_settingsAffordanceShown) Toolbar.Visibility = Visibility.Collapsed;
        };
        BeginAnimation(ActionRevealProperty, animation);
        SetValue(ActionRevealProperty, target);
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging || _dragPending || _discMode) return;
        Point p = e.GetPosition(GlassHost);
        if (p.X >= 0 && p.Y >= 0 && p.X <= GlassWidth && p.Y <= GlassHeight)
        {
            _settingsConcealTimer.Stop();
            RevealSettingsAffordance();
        }
    }

    private bool _inertia;
}
