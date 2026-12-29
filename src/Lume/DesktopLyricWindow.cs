using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

using Lume.Controls;
using Lume.Interop;
using Lume.Services;

namespace Lume;

internal sealed partial class DesktopLyricWindow : Window
{
    private readonly WidgetSettings _settings;
    private readonly Canvas _canvas=new(){ClipToBounds=true};
    private bool _hasTranslation;
    private readonly System.Windows.Media.Effects.Effect SoftFocus=new System.Windows.Media.Effects.BlurEffect{Radius=1.8};
    private readonly TextBlock _old=new(),_line=new(),_next=new();
    internal bool Following=>IsVisible && _flow.Following;
    private readonly BeatVisual _bars=new(){Width=114,Height=42,Visibility=Visibility.Collapsed,IsHitTestVisible=false};
    internal void Bars(bool show,float[]? bands=null,double pulse=0,double dt=0)
    {
        _bars.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        _canvas.Visibility=show?Visibility.Hidden:Visibility.Visible;
        if(show && bands!=null)_bars.Update(bands,pulse,2,_ink.Color,_ink.Color,dt,1,0);
    }
    private readonly LyricFlow _flow=new();
    private readonly BackgroundInk _probe=new();
    private readonly SolidColorBrush _ink=new(Colors.White);
    private readonly bool _motion=SystemParameters.ClientAreaAnimation && Environment.GetEnvironmentVariable("LUME_DISABLE_MOTION")!="1";
    private LyricsDocument? _doc;
    private int _index=-2;
    private long _nextCheck;
    internal LyricPresence Presence { get; }
    private bool _blocked;
    private IntPtr _hwnd;
    public DesktopLyricWindow(WidgetSettings settings,Action save)
    {
        _settings=settings;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;ShowActivated=false;
        // Keep the drag surface outside the shadow's alpha mask.
        var root=new Grid{Background=new SolidColorBrush(Color.FromArgb(1,0,0,0))};
        root.Children.Add(_canvas);root.Children.Add(_bars);
        Content=new Grid { Children={root} };
        Presence=new LyricPresence(this,root,settings,_motion);
        foreach(var label in new[]{_old,_line,_next})
        {
            label.TextAlignment=TextAlignment.Center;
            label.FontWeight=FontWeights.SemiBold;
            label.Foreground=_ink;
            label.TextTrimming=TextTrimming.CharacterEllipsis;
            label.FontFamily=new FontFamily("Segoe UI Variable Display, Microsoft YaHei UI");
            _canvas.Children.Add(label);
        }
        SourceInitialized+=(_,_)=>{_hwnd=new WindowInteropHelper(this).Handle;if(_settings.DesktopPlacement>=0) Place(_settings.DesktopPlacement);NativeMethods.MakeClickThrough(_hwnd,_settings.DesktopLocked);};
        MouseLeftButtonDown+=(source,e)=>{
            if(_settings.DesktopLocked || e.ButtonState!=MouseButtonState.Pressed)return;
            StopAvoid();
            _moving=true;
            try{DragMove();}catch(InvalidOperationException){return;}finally{_moving=false;}
            if(_settings.StudioSnap){
                var area=SystemParameters.WorkArea;
                Left=MainWindow.Magnet(Left,Width,area.Left,area.Right,out _);
                Top=MainWindow.Magnet(Top,Height,area.Top,area.Bottom,out _);
            }
            _home=_target=Top;
            _settings.DesktopPlacement=-1;
            _settings.DesktopX=Left;_settings.DesktopY=Top;
            _probe.Invalidate();save();
        };
        MouseEnter+=(_,_)=>_probe.Invalidate();
        Closed+=(_,_)=>{StopAvoid();if(_line.Tag is CancellationTokenSource c)c.Cancel();_line.Tag=null;};
        Configure();
    }
    public void Configure()
    {
        StopAvoid();
        var s=_settings;
        var work=SystemParameters.WorkArea;
        Width=Math.Min(work.Width,s.DesktopWidth);
        _line.FontFamily=_old.FontFamily=_next.FontFamily=LyricFlow.Family(s.DesktopFamily);
        _line.FontSize=_old.FontSize=s.DesktopFont;
        _next.FontSize=s.DesktopFont*.72;
        _line.Height=_old.Height=Math.Ceiling(s.DesktopFont*1.52);
        _next.Height=Math.Ceiling(_next.FontSize*1.5);
        _line.Width=_next.Width=Width-16;
        Canvas.SetLeft(_next,8);Canvas.SetTop(_line,3);
        Canvas.SetTop(_next,3+_line.Height+s.DesktopGap);
        Height=_line.Height+6+(s.DesktopDouble?_next.Height+s.DesktopGap:0);
        if(_next.Visibility!=Visibility.Visible && s.DesktopDouble) _next.Opacity=.82;
        _next.Visibility=s.DesktopDouble?Visibility.Visible:Visibility.Collapsed;
        ConfigureRows();
        Topmost=s.DesktopTop;
        _canvas.Opacity=s.DesktopAlpha/100;
        Left=s.DesktopX??work.Left+(work.Width-Width)/2;
        Top=s.DesktopY??work.Bottom-Height-64;
        if(Left+Width<SystemParameters.VirtualScreenLeft+30 || Top+Height<SystemParameters.VirtualScreenTop+30 ||
           Left>SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth-30 ||
           Top>SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-30)
        {Left=work.Left+(work.Width-Width)/2;Top=work.Bottom-Height-64;}
        if(_hwnd!=IntPtr.Zero) NativeMethods.MakeClickThrough(_hwnd,s.DesktopLocked);
        if(_hwnd!=IntPtr.Zero && s.DesktopPlacement>=0) Place(s.DesktopPlacement);
        if(s.RollingLines && _hwnd!=IntPtr.Zero)
        {
            var area=WorkArea();
            Top=Math.Clamp(Top,area.Top,Math.Max(area.Top,area.Bottom-Height));
        }
        _home=_target=Top;_avoidSide=0;
        _canvas.Cursor=s.DesktopLocked?Cursors.Arrow:Cursors.SizeAll;
        _index=-2;_nextCheck=0;_probe.Invalidate();
        RefreshEdge();
    }
    internal void Place(int mode)
    {
        var area=SystemParameters.WorkArea;
        if(_hwnd!=IntPtr.Zero)
        {
            var work=System.Windows.Forms.Screen.FromHandle(_hwnd).WorkingArea;
            var dpi=VisualTreeHelper.GetDpi(this);
            area=new Rect(work.X/dpi.DpiScaleX,work.Y/dpi.DpiScaleY,work.Width/dpi.DpiScaleX,work.Height/dpi.DpiScaleY);
        }
        double y=mode switch { 1=>area.Top+32,2=>area.Top+(area.Height-Height)/2,3=>area.Bottom-Height-32,_=>Top };
        Left=area.Left+(area.Width-Width)/2;
        if(mode!=0) Top=Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-Height));
        StopAvoid();
        if(mode==0 && double.IsFinite(_home))Top=_home;
        _home=_target=Top;
        _settings.DesktopX=Left;
        _settings.DesktopY=Top;
        _probe.Invalidate();
    }
    internal void RefreshEdge()
    {
        var edge=LyricEdge.For(_settings.DesktopInk!=TaskbarInkMode.Auto || _probe.Textured,
            _settings.LyricEdgeStrength,_settings.LyricHalo,_settings.LyricShade?_settings.ShadeLevel:0);
        if(_line.Effect!=edge) _line.Effect=edge;
        var secondary=_settings.FocusDepth&&!_settings.PowerLimited?SoftFocus:edge;
        if(_next.Effect!=secondary)_next.Effect=secondary;
        foreach(var row in _neighbors)if(row.Effect!=secondary)row.Effect=secondary;
    }

    internal void ResumeLyrics()
    {
        // Rebuild the current line even when the song and line number did not change.
        _doc=null;
        _index=-2;
        _nextCheck=0;
        _probe.Invalidate();
        if(IsVisible && _settings.DesktopTop && !_moving)
            NativeMethods.SetWindowPos(_hwnd,NativeMethods.HwndTopmost,0,0,0,0,
                NativeMethods.SwpNoMove|NativeMethods.SwpNoSize|NativeMethods.SwpNoActivate|NativeMethods.SwpNoOwnerZOrder);
    }

    public void Sync(LyricsDocument doc,double seconds,bool playing,MainWindow player)
    {
        long now=Environment.TickCount64;
        if(now>=_nextCheck)
        {
            _nextCheck=now+400;
            _blocked=(_settings.DesktopHideFullscreen && !_settings.GameLyrics) && NativeMethods.IsApplicationFullscreen(Environment.ProcessId)
                && System.Windows.Forms.Screen.FromHandle(NativeMethods.GetForegroundWindow()).DeviceName==
                   System.Windows.Forms.Screen.FromHandle(_hwnd).DeviceName;
            if(!_blocked && IsVisible && _settings.DesktopTop && !_moving)
                NativeMethods.KeepLyricsAboveForeground(_hwnd);
            if(!player.InTransit && !_avoiding && !_settings.DiscMoving && _settings.DesktopInk==TaskbarInkMode.Auto && IsVisible && _probe.Due())
            {
                var origin=PointToScreen(new Point());
                var dpi=VisualTreeHelper.GetDpi(this);
                _probe.ReadLyrics((int)origin.X,(int)origin.Y,(int)(Width*dpi.DpiScaleX),(int)(Height*dpi.DpiScaleY));
            }
            bool dark=_settings.DesktopInk==TaskbarInkMode.DarkText ||
                (_settings.DesktopInk==TaskbarInkMode.Auto && _probe.DarkText==true);
            var color=dark?Color.FromRgb(29,43,64):Color.FromRgb(248,250,255);
            if(_ink.Color!=color) _ink.Color=color;
            RefreshEdge();
        }
        if(!doc.Instrumental)Bars(false);
        if(_blocked){if(IsVisible) Hide();return;}
        if(!_moving && now>=_nextAvoid && (_settings.AvoidPlayer || _target!=_home))
        {
            _nextAvoid=now+(player.InTransit?42:120);
            Avoid(player);
        }
        if((_settings.RollingLines || !_settings.DesktopDouble) && doc.InlineVersion!=null)doc=doc.InlineVersion;
        var snap=doc.SnapshotAt(seconds);
        string current=LyricFlow.Countdown(_settings,doc,snap.Index,seconds)??(LyricFlow.ShowDots(_settings,doc,snap.Index,seconds)
            ? LyricFlow.Dots : snap.Current.Length>0?snap.Current:"♪");
        if(_doc!=doc || _index!=snap.Index || _line.Text!=current)
        {
            bool animate=_motion && playing && IsVisible && doc==_doc && (snap.Index==_index+1 || current==LyricFlow.Dots);
            _doc=doc;_index=snap.Index;
            _hasTranslation=current!=LyricFlow.Dots && doc.Secondary(_index,"").Length>0;
            RefreshEdge();
            if(_settings.RollingLines && _settings.VisibleRows>1)
                ScrollRows(doc,current,animate && current!=LyricFlow.Dots && !_settings.PowerLimited);
            else DockLyricsWindow.TransitionLines(_old,_line,_next,current,current==LyricFlow.Dots?snap.Next:doc.Secondary(_index,snap.Next),animate && !_settings.PowerLimited,_settings.LyricFps,_settings.LineDepth,LyricFlow.LineDuration(doc,_index));
            if(_hasTranslation)_next.Opacity=.98;
            LyricFlow.PreviewSpacing(_next,_settings.DesktopSpacing);
            LyricFlow.StyleLanguage(_next,doc,_index,_settings,_settings.DesktopFont*.72);
            _flow.Prepare(_line,doc,_index,Width-16,8,_settings.WordGlow,_settings.DesktopSpacing,_settings);
        }
        _flow.Update(seconds,_motion);
        if(IsVisible && !_moving && !player.InTransit && !_avoiding && !_settings.DiscMoving)
            _flow.SampleInk(_settings.DesktopInk==TaskbarInkMode.Auto,_next,_neighbors);
        if(!IsVisible)
        {
            Show();
            if(_settings.DesktopTop)NativeMethods.KeepLyricsAboveForeground(_hwnd);
            _probe.Invalidate();
        }
    }
}
