using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lume.Interop;
using Lume.Services;

namespace Lume;

public partial class MainWindow
{
    private readonly TransformGroup _hostTransforms=new();
    private readonly ScaleTransform _stretch=new();
    private long _moveStamp,_directionUntil;
    private int _requestedDirection=1,_songDirection=1;
    private bool _covered;
    private bool? _iconPlaying;
    private readonly DispatcherTimer _volumeTimeout=new(){Interval=TimeSpan.FromMilliseconds(1050)};
    private bool _volumeBusy;
    private int _notches;
    private string _volumeSource="";
    [DllImport("LumeAcrylic.dll",ExactSpelling=true,CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)]
    private static extern float LumeAdjustAppVolume(string exe,float delta);
    private void InitDecorations()
    {
        GlassHost.PreviewMouseWheel+=VolumeWheel;
        GlassHost.MouseEnter+=(_,_)=>SetCovered(false);
        _volumeTimeout.Tick+=(_,_)=>HideVolume();
        _stretch.Changed+=(_,_)=>{ if(_initialized && !_exiting && !_dragging && dockMotion==null) UpdateAcrylicHost(); };
    }
    private void StopDecorations()
    {
        _volumeTimeout.Stop();
        _notches=0;
        ClearDiscSwap();
        UseLyricFrames(false);
    }
    private void RefreshAmbient()
    {
        bool lit=_settings.AmbientLight && CoverImage.Source!=null;
        ApplyGlowMotion();
        if(!lit)return;
        var colors=HaloColors(_settings.DiscGlowColor,_coverPalette);
        var accent=colors.Accent;
        int spread=Math.Max(accent.R,Math.Max(accent.G,accent.B))-Math.Min(accent.R,Math.Min(accent.G,accent.B));
        double power=.4+.6*SmoothStep(8,70,spread);
        AmbientGlow.OpacityMask ??= DiscHalo.Mask;
        _discSurface.Set(colors,126*power,_settings.BlendChanges && _motionEnabled && !_settings.PowerLimited && !_covered);
    }

    private void ChooseDirection(int sign)
    {
        _requestedDirection=sign;_directionUntil=Environment.TickCount64+4500;
    }
    private void ClearDiscSwap()
    {
        if(DiscStack.Tag is CancellationTokenSource pending)pending.Cancel();
        DiscStack.Tag=null;
        DiscFace.RenderTransform=LeavingDisc.RenderTransform=Transform.Identity;
        DiscFace.Opacity=1;
        LeavingDisc.Visibility=Visibility.Collapsed;
        LeavingDisc.Source=null;
        CoverImage.BeginAnimation(OpacityProperty,null);
    }

    // Rasterize only this small WPF visual, once per change. An interrupted swap
    // starts with the visible composite, including the exact angle and highlights.
    private BitmapSource CaptureDisc(double size,double pad)
    {
        double span=size+2*pad;
        int pixels=(int)Math.Ceiling(span*Math.Max(1.5,PlayerDpi().DpiScaleX));
        var image=new RenderTargetBitmap(pixels,pixels,96,96,PixelFormats.Pbgra32);
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen())
        {
            var brush=new VisualBrush(DiscStack){
                AutoLayoutContent=false,ViewboxUnits=BrushMappingMode.Absolute,
                Viewbox=new Rect(-pad,-pad,span,span),Stretch=Stretch.Fill
            };
            dc.DrawRectangle(brush,null,new Rect(0,0,pixels,pixels));
        }
        image.Render(drawing);
        image.Freeze();
        return image;
    }

    private void ExchangeDisc(int sign)
    {
        double size=DiscStack.ActualWidth;
        if(!DiscStack.IsVisible || size<1 || !DiscStack.IsArrangeValid)
        { ClearDiscSwap();return; }
        double pad=Math.Ceiling(size*.30);
        var prior=CaptureDisc(size,pad);
        ClearDiscSwap();
        LeavingDisc.Margin=new Thickness(-pad);
        LeavingDisc.Source=prior;
        LeavingDisc.Visibility=Visibility.Visible;
        var outgoing=new MatrixTransform();
        var incoming=new MatrixTransform();
        LeavingDisc.RenderTransform=outgoing;
        DiscFace.RenderTransform=incoming;
        var token=new CancellationTokenSource();
        DiscStack.Tag=token;
        int duration=74000/_settings.MotionSpeed;
        static Matrix Pose(double scale,double degrees,double x,double y)
        {
            double radians=degrees*Math.PI/180;
            double c=scale*Math.Cos(radians),s=scale*Math.Sin(radians);
            return new Matrix(c,s,-s,c,x,y);
        }
        void Frame(double elapsed)
        {
            double t=Math.Clamp(elapsed/duration,0,1);
            double room=1-.76*SmoothStep(.05,.98,_fold);
            double leave=SmoothStep(0,.76,t);
            double enter=SmoothStep(.10,.83,t);
            double arc=4*enter*(1-enter);
            double settle=SmoothStep(.58,.79,t)*(1-SmoothStep(.79,1,t));
            double travel=size*room*sign;
            outgoing.Matrix=Pose(1-.29*leave,sign*11*leave,
                -travel*.26*leave,size*room*.082*leave);
            LeavingDisc.Opacity=1-SmoothStep(.28,.71,t);
            incoming.Matrix=Pose(.81+.19*enter+.018*settle*room,
                sign*(-14*(1-enter)+.75*settle),
                travel*(.49*(1-enter)-.018*settle),-size*room*(.085*arc+.025*(1-enter)));
            DiscFace.Opacity=SmoothStep(.11,.51,t);
            if(t>=1)
            {
                LeavingDisc.Visibility=Visibility.Collapsed;
                LeavingDisc.Source=null;
                DiscFace.RenderTransform=LeavingDisc.RenderTransform=Transform.Identity;
            }
        }
        Frame(0);
        _=FrameClock.RunAsync(DiscStack,token,duration,_settings.MotionRate,Frame);
    }
    private void MorphPlay(bool play)
    {
        if(_iconPlaying==play)return;
        bool animate=_iconPlaying.HasValue && _motionEnabled && _settings.MorphIcon && !_settings.PowerLimited && !_covered && _fold<.9;
        _iconPlaying=play;
        Geometry final=play?_iconPause:_iconPlay;
        if(!animate){PlayButton.Icon=final;return;}
        var shape=new PathGeometry{FillRule=FillRule.Nonzero};
        var triangle=new[]{new Point(3,1),new Point(9,4.5),new Point(9,11.5),new Point(3,15),
            new Point(9,4.5),new Point(15,8),new Point(15,8),new Point(9,11.5)};
        var bars=new[]{new Point(2,0),new Point(6,0),new Point(6,16),new Point(2,16),
            new Point(10,0),new Point(14,0),new Point(14,16),new Point(10,16)};
        for(int n=0;n<2;n++)
        {
            var figure=new PathFigure{IsClosed=true};
            shape.Figures.Add(figure);
            for(int j=0;j<4;j++)
            {
                int i=n*4+j;
                var point=new PointAnimation(play?triangle[i]:bars[i],play?bars[i]:triangle[i],TimeSpan.FromMilliseconds(250))
                    {EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
                if(i==7)point.Completed+=(_,_)=>{if(ReferenceEquals(PlayButton.Icon,shape))PlayButton.Icon=final;};
                if(j==0)figure.BeginAnimation(PathFigure.StartPointProperty,point);
                else {var line=new LineSegment();figure.Segments.Add(line);line.BeginAnimation(LineSegment.PointProperty,point);}
            }
        }
        PlayButton.Icon=shape;
    }
    private void StretchDrag(double dx,double dy)
    {
        if(!_settings.LiquidDrag || !_motionEnabled || _settings.PowerLimited || _settings.DiscMoving)return;
        // Keep a stable shape for each direction. Rebuilding a layered WPF surface
        // for every subpixel velocity change can stall native window movement.
        long now=Environment.TickCount64;
        double ax=Math.Abs(dx),ay=Math.Abs(dy);
        bool first=_stretch.ScaleX==1 && _stretch.ScaleY==1;
        if(!first && (now-_moveStamp<180 || ax+ay<5))return;
        bool horizontal=first?ax>=ay:(_stretch.ScaleX>1?ax*1.9>=ay:ax>ay*1.9);
        if(!first && horizontal==(_stretch.ScaleX>1))return;
        _moveStamp=now;
        _stretch.CenterX=GlassClipGeometry.Rect.Left+GlassClipGeometry.Rect.Width/2;
        _stretch.CenterY=GlassClipGeometry.Rect.Top+GlassClipGeometry.Rect.Height/2;
        _stretch.ScaleX=horizontal?1.006:.997;
        _stretch.ScaleY=horizontal?.995:1.012;
    }
    private void SettleDrag()
    {
        void Return(DependencyProperty property,double current)
        {
            _stretch.BeginAnimation(property,null);
            _stretch.SetValue(property,1d);
            if(Math.Abs(current-1)<.0001 || !_motionEnabled)return;
            var ease=Tween(1,370,true);ease.From=current;ease.FillBehavior=FillBehavior.Stop;
            _stretch.BeginAnimation(property,ease);
        }
        Return(ScaleTransform.ScaleXProperty,_stretch.ScaleX);
        Return(ScaleTransform.ScaleYProperty,_stretch.ScaleY);
    }
    private async void VolumeWheel(object sender,MouseWheelEventArgs e)
    {
        if(!(_settings.StudioWheel||(_settings.VolumeWheel&&CoverGroup.IsMouseOver)) || !_playback.HasSession || _dragging || e.Delta==0)return;
        string source=_playback.SourceApp;
        string exe=Path.GetFileName(source).ToLowerInvariant() switch {
            "chrome" or "google chrome"=>"chrome.exe","msedge" or "microsoft.microsoftedge.stable"=>"msedge.exe",
            "cloudmusic" or "netease.cloudmusic"=>"cloudmusic.exe",var name=>name};
        if(!exe.EndsWith(".exe",StringComparison.Ordinal))
        {
            VolumeArc.Data=null;
            VolumeNumber.Text="—";
            VolumeBadge.Visibility=Visibility.Visible;
            VolumeBadge.BeginAnimation(OpacityProperty,Tween(1,115));
            _volumeTimeout.Stop();_volumeTimeout.Start();
            return;
        }
        e.Handled=true;
        if(_volumeSource!=source){_notches=0;_volumeSource=source;}
        _notches+=e.Delta;
        if(_volumeBusy)return;
        _volumeBusy=true;
        try
        {
            while(Math.Abs(_notches)>=120 && (_settings.VolumeWheel||_settings.StudioWheel) && !_exiting && _playback.SourceApp==source)
            {
                int steps=_notches/120;_notches%=120;
                float level=await Task.Run(()=>LumeAdjustAppVolume(exe,steps*.02f));
                if(_exiting || !(_settings.VolumeWheel||_settings.StudioWheel) || source!=_playback.SourceApp)break;
                if(level>=0){gainSource=source;lastGain=level;CancelFade(false);}
                VolumeNumber.Text=level<0?"—":$"{level*100:0}%";
                VolumeArc.Data=Arc(level);if(level>=0)Toast(Ui.T("音量  ")+VolumeNumber.Text);
                VolumeBadge.Visibility=Visibility.Visible;
                VolumeBadge.BeginAnimation(OpacityProperty,Tween(1,115));
                _volumeTimeout.Stop();_volumeTimeout.Start();
            }
        }
        finally{_volumeBusy=false;}
    }
    private void HideVolume()
    {
        _volumeTimeout.Stop();
        if(VolumeBadge.Visibility!=Visibility.Visible)return;
        var fade=Tween(0,240);
        fade.Completed+=(_,_)=>{if(VolumeBadge.Opacity<.001)VolumeBadge.Visibility=Visibility.Collapsed;};
        VolumeBadge.BeginAnimation(OpacityProperty,fade);
    }
    private bool _lyricFrames;
    private double _nextLyricFrame;
    private void UseLyricFrames(bool enabled)
    {
        enabled&=IsLoaded && !_exiting;
        if(_lyricFrames==enabled)return;
        _lyricFrames=enabled;
        if(enabled){_lyricsClockTimer.Stop();_nextLyricFrame=0;FrameClock.Add(LyricFrame);}
        else {FrameClock.Remove(LyricFrame);if(!_exiting && IsLoaded)_lyricsClockTimer.Start();}
    }
    private void LyricFrame(double now)
    {
        if(!_lyricFrames || now+.65<_nextLyricFrame)return;
        double step=1000d/_settings.LyricFps;
        _nextLyricFrame=now-_nextLyricFrame>step?now+step:_nextLyricFrame+step;
        TickLyricsClock();
    }
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] private static extern int ExtendedStyle(IntPtr hwnd,int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int length);
    private bool Obscured()
    {
        if(!_settings.OcclusionSaver || _dragging || _settings.DiscMoving || !IsVisible || !GlassHost.IsLoaded || GlassHost.IsMouseOver)return false;
        var rect=GlassClipGeometry.Rect;
        Point a=GlassHost.PointToScreen(rect.TopLeft),b=GlassHost.PointToScreen(rect.BottomRight);
        IntPtr h=_hwnd;
        for(int i=0;i<64 && (h=GetWindow(h,3))!=IntPtr.Zero;i++)
        {
            if(!IsWindowVisible(h) || IsIconic(h) || !NativeMethods.GetWindowRect(h,out var r) ||
               r.Left+6>a.X || r.Top+6>a.Y || r.Right-6<b.X || r.Bottom-6<b.Y ||
               (ExtendedStyle(h,-20)&0x80020)!=0)continue;
            NativeMethods.GetWindowThreadProcessId(h,out var pid);
            if(pid!=Environment.ProcessId && DwmGetWindowAttribute(h,14,out int cloaked,4)==0 && cloaked==0)return true;
        }
        return false;
    }
    private void SetCovered(bool covered)
    {
        if(_covered==covered)return;
        _covered=covered;
        RefreshTitle();UpdateSpin(IsVisible && _playback.IsPlaying);
    }
}
