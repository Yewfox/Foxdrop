using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lume.Interop;
using Lume.Services;

namespace Lume;

public partial class MainWindow
{
    private readonly DispatcherTimer _autoFold = new(DispatcherPriority.Background);
    private readonly SolidColorBrush _songInk = new();
    private readonly List<Action> _resetButtons = new();
    private int _spinRate;

    private static DoubleAnimation Tween(double target, int ms, bool spring=false) =>
        new(target,TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction=spring ? new BackEase {Amplitude=.45,EasingMode=EasingMode.EaseOut}
                : new CubicEase {EasingMode=EasingMode.EaseOut}
        };

    private void InitInteractions()
    {
        InitDecorations();
        InitAtmosphere();
        InitImmersion();
        foreach(var button in new ButtonBase[]{PrevButton,PlayButton,NextButton,SettingsButton,FoldButton,StageButton})
            BindMagnet(button);
        GlassHost.MouseEnter+=(_,_)=>_autoFold.Stop();
        GlassHost.MouseLeave+=(_,_)=>ArmFold();
        IsVisibleChanged+=(_,_)=>ArmFold();
        _autoFold.Tick+=(_,_)=>{
            _autoFold.Stop();
            if(_stage!=null || _songHidden || _resting || _edgeFold || !_settings.AutoFold || _discMode || !IsVisible || GlassHost.IsMouseOver) return;
            if(_dragPending || _dragging || _isScrubbing || _contextMenu?.IsOpen==true ||
                _settingsWindow?.IsVisible==true) { ArmFold(); return; }
            SetDiscMode(true);
        };
        ProgressBar.PreviewChanged+=ShowTimePreview;
        TitleText.SizeChanged+=(_,_)=>RefreshTitle();
        TrackPanel.IsVisibleChanged+=(_,_)=>RefreshTitle();
        ConfigureInteractions();
    }

    private void ArmFold()
    {
        _autoFold.Stop();
        if(_stage!=null || _songHidden || _resting || _edgeFold || !_settings.AutoFold || !IsVisible || _discMode || GlassHost.IsMouseOver) return;
        _autoFold.Interval=TimeSpan.FromSeconds(_settings.AutoFoldSeconds);
        _autoFold.Start();
    }

    private void ConfigureInteractions()
    {
        ArmFold();
        ArmQuiet();
        if(!_settings.TuckDisc && !(_settings.Island && _settings.IslandPark && _discMode))RevealEdge();else ArmTuck();
        UpdateRing();
        if(!_settings.EdgeLight)FadePrism();
        _lyricsService.SetCache(_settings.MemoryLyrics);
        _media.SetCoverCache(_settings.MemoryCovers);
        _media.ConfigureFilter(_settings);
        if(!_settings.DiscHint)CloseHint();
        SyncSeekHover();
        ArrangeMusic();
        CoverGroup.ToolTip=_discMode && !_settings.DiscHint?Ui.T("单击固定展开 · 拖动唱片移动"):null;
        ConfigureAtmosphere();
        RefreshAmbient();
        if(!_settings.VolumeWheel) HideVolume();
        if(!_settings.OcclusionSaver) SetCovered(false);
        ConfigureDetail();
        DynamicRecord.Visibility=_settings.RecordMaterial?Visibility.Visible:Visibility.Collapsed;
        ProgressBar.ConfigurePreview(_settings.SeekPreview || _settings.SeekLyrics,_motionEnabled);
        if(!_settings.Magnetic) foreach(var reset in _resetButtons) reset();
        LensEdge.BorderThickness=new Thickness(.8);
        VinylHighlight.Visibility=_settings.VinylLight ? Visibility.Visible : Visibility.Collapsed;
        if(!_settings.SwapDisc) ClearDiscSwap();
        if(!_settings.TrackMotion && !_settings.DirectionSlide) ClearTrackMotion();
        UpdateBudget();
        UpdateSpin(IsVisible && _playback.IsPlaying);
        UpdateAlbumInk();
    }

    private bool? _detailed;
    private bool? _lean;
    private double _cacheZoom;
    private void ConfigureDetail()
    {
        _media.LeanRendering=_settings.LeanRendering;
        double cacheZoom=Math.Max(1,Math.Ceiling(Zoom*4)/4);
        if(_lean!=_settings.LeanRendering || cacheZoom!=_cacheZoom)
        {
            _cacheZoom=cacheZoom;
            _lean=_settings.LeanRendering;
            Rotor.CacheMode=new BitmapCache{RenderAtScale=Math.Max(_cacheZoom,_settings.LeanRendering?1.25:1.5)};
            _marqueeKey=null;
        }
        if(_detailed!=_settings.VinylDetail)
        {
            _detailed=_settings.VinylDetail;
            VinylSurface.Visibility=_settings.VinylDetail?Visibility.Visible:Visibility.Collapsed;
            PlainHub.Visibility=_settings.VinylDetail?Visibility.Collapsed:Visibility.Visible;
        }
        RefreshTitle();
    }

    private (string text,double size,double width)? _marqueeKey;
    private double _titleLength;
    private int _titleRate;
    internal void RefreshTitle()
    {
        bool enabled=!FrozenPlayer && !_covered && !_sleeping && _settings.ScrollTitle && _motionEnabled && !_settings.PowerLimited &&
            TrackPanel.IsVisible && _fold<.01 && !string.IsNullOrWhiteSpace(TitleText.Text);
        if(!enabled)
        {
            if(_marqueeKey!=null || TitleViewport.Visibility==Visibility.Visible) StopTitle();
            return;
        }
        double width=TitleText.Width;
        var key=(TitleText.Text,TitleText.FontSize,width);
        if(_titleRate!=_settings.MotionRate) { _titleRate=_settings.MotionRate; _marqueeKey=null; }
        if(_marqueeKey==key) return;
        // The toolbar changes only the viewport. Preserve the ribbon's current phase.
        if(_marqueeKey is { } old && old.text==TitleText.Text && old.size==TitleText.FontSize &&
           (_titleLength>width+1)==(TitleViewport.Visibility==Visibility.Visible))
        {
            _marqueeKey=key;
            TitleViewport.Width=width;
            return;
        }
        StopTitle();
        _marqueeKey=key;
        foreach(var copy in new[]{TitleFirst,TitleRepeat,SoftFirst,SoftRepeat})
        {
            copy.Text=TitleText.Text;
            copy.FontFamily=TitleText.FontFamily;
            copy.FontWeight=TitleText.FontWeight;
            copy.FontSize=TitleText.FontSize;
            copy.Foreground=TitleText.Foreground;
        }
        TitleFirst.Measure(new Size(double.PositiveInfinity,TitleText.Height));
        double length=_titleLength=Math.Ceiling(TitleFirst.DesiredSize.Width);
        if(length<=width+1) return;
        double cycle=length+Math.Max(28,TitleText.FontSize*2.3);
        Canvas.SetLeft(TitleFirst,0);
        Canvas.SetLeft(TitleRepeat,cycle);
        TitleViewport.Width=width;
        Canvas.SetLeft(TitleViewport,Canvas.GetLeft(TitleText));
        Canvas.SetTop(TitleViewport,Canvas.GetTop(TitleText));
        Canvas.SetLeft(SoftFirst,0);
        Canvas.SetLeft(SoftRepeat,cycle);
        TitleRibbon.Width=SoftRibbon.Width=SoftGlyphs.Width=cycle+length+4;
        TitleRibbon.Height=SoftRibbon.Height=SoftGlyphs.Height=TitleText.Height;
        // Cache glyphs before translating. Reuse the same transform for the two edge fades.
        if(TitleRibbon.Width<4000)
        {
            TitleRibbon.CacheMode=new BitmapCache { RenderAtScale=Math.Max(1.5,_cacheZoom),SnapsToDevicePixels=false };
            SoftRibbon.CacheMode=new BitmapCache { RenderAtScale=1,SnapsToDevicePixels=false };
        }
        TitleViewport.Visibility=Visibility.Visible;
        TitleText.Visibility=Visibility.Hidden;
        UpdateTitleInk();
        // Keep the first glyph sharp during the hold and at the loop seam.
        double period=2+cycle/29;
        void Edge(GradientStop stop,byte alpha)
        {
            var rest=stop.Color;
            var moving=Color.FromArgb(alpha,255,255,255);
            var fade=new ColorAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever};
            void At(double seconds,Color color)=>fade.KeyFrames.Add(
                new LinearColorKeyFrame(color,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds))));
            At(2,rest);
            At(2.38,moving);
            At(period-.38,moving);
            At(period,rest);
            Timeline.SetDesiredFrameRate(fade,_titleRate);
            stop.BeginAnimation(GradientStop.ColorProperty,fade);
        }
        Edge(TitleEdge,0);
        Edge(TitleFeather,80);
        Edge(TitleBlurEdge,154);
        var scroll=new DoubleAnimationUsingKeyFrames {RepeatBehavior=RepeatBehavior.Forever};
        scroll.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2))));
        scroll.KeyFrames.Add(new SplineDoubleKeyFrame(-cycle,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(period)),
            new KeySpline(.09,0,.91,1)));
        Timeline.SetDesiredFrameRate(scroll,_titleRate);
        TitleShift.BeginAnimation(TranslateTransform.XProperty,scroll);
    }

    private void StopTitle()
    {
        _marqueeKey=null;
        _titleLength=0;
        TitleShift.BeginAnimation(TranslateTransform.XProperty,null);
        TitleEdge.BeginAnimation(GradientStop.ColorProperty,null);
        TitleFeather.BeginAnimation(GradientStop.ColorProperty,null);
        TitleBlurEdge.BeginAnimation(GradientStop.ColorProperty,null);
        TitleRibbon.CacheMode=SoftRibbon.CacheMode=null;
        TitleViewport.Visibility=Visibility.Collapsed;
        TitleText.Visibility=Visibility.Visible;
    }

    private void UpdateBudget()
    {
        bool monitor=_settings.GameLyrics || _settings.FullscreenSaver || _settings.FullRest;
        bool full=(monitor||_settings.AutoScenes) && NativeMethods.IsApplicationFullscreen(Environment.ProcessId);
        RunWorkspace(full);
        bool limited=monitor&&full;
        SetRest(full && _settings.FullRest && !_settings.GameLyrics);
        if(limited!=_settings.PowerLimited)
        {
            _settings.PowerLimited=limited;
            UpdateAcrylicHost();
            _resumeLyrics=true;
            // Switch clocks immediately even if composition has stopped delivering frames.
            if(limited && !_resting)UseLyricFrames(false);
            RefreshTitle();
            UpdateSpin(IsVisible && _playback.IsPlaying);
        }
        var interval=TimeSpan.FromMilliseconds(_resting ? 750 : limited ? 2000 : FrozenPlayer ? 750 : TimelineIntervalMs);
        if(_timelineTimer.Interval!=interval) _timelineTimer.Interval=interval;
        var inkInterval=TimeSpan.FromMilliseconds(_covered ? 400 : limited ? 155 : 85);
        if(_inkTimer.Interval!=inkInterval) _inkTimer.Interval=inkInterval;
    }

    internal static int LyricInterval(WidgetSettings s,bool active,bool timed)
    {
        if(s.PowerLimited) return active ? 100 : 600;
        if(!active && s.IdleSaver) return 500;
        if(s.AdaptiveRate && (!active || !timed)) return active ? 40 : 200;
        return Math.Max(4,(int)Math.Round(1000d/s.LyricFps));
    }

    private void UpdateAlbumInk()
    {
        bool tint=_settings.AlbumAccent && _track?.Art!=null;
        _songInk.Color=tint ? LerpColor(_inkBrush.Color,Palette.Readable(_accentPrimaryCurrent,_inkBrush.Color),.52) : _inkBrush.Color;
        ProgressBar.AccentBrush=_songInk;
        var surface=_localControls && PlayButton.IsLightInk ? Color.FromRgb(32,48,67) : Colors.White;
        var color=tint ? LerpColor(surface,_accentPrimaryCurrent,.7) : surface;
        var secondary=tint?LerpColor(surface,_accentSecondaryCurrent,.7):surface;
        _glowTone=HaloColors(_settings.KeyGlowColor,new(color,secondary));
        if(_settings.CacheKeyLight || _settings.BlendChanges)_playSurface.Set(_glowTone,255,_settings.BlendChanges && _motionEnabled && !_settings.PowerLimited && !_covered);
        _glowBase=Math.Max(36,76*_pillMix+(tint?26:0));
        ApplyGlowMotion();
    }

    private void BindMagnet(ButtonBase button)
    {
        var move=new TranslateTransform();
        var scale=new ScaleTransform();
        var group=new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(move);
        button.RenderTransformOrigin=new Point(.5,.5);
        button.RenderTransform=group;
        bool Enabled()=>_motionEnabled && _settings.Magnetic && !_settings.PowerLimited;
        void Press(double factor)
        {
            int ms=factor<1 ? 90 : 270;
            var animation=Tween(factor,ms,factor==1);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,animation);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,animation);
        }
        double lastX=0,lastY=0;
        void Follow(double x,double y)
        {
            bool home=x==0 && y==0;
            if(home ? lastX==0 && lastY==0 : Math.Abs(lastX-x)+Math.Abs(lastY-y)<.13) return;
            lastX=x; lastY=y;
            move.BeginAnimation(TranslateTransform.XProperty,Tween(x,home?300:125,home));
            move.BeginAnimation(TranslateTransform.YProperty,Tween(y,home?300:125,home));
        }
        void Reset()
        {
            Follow(0,0);
            Press(1);
        }
        _resetButtons.Add(Reset);
        GlassHost.MouseMove+=(_,e)=>{
            if(!Enabled() || !button.IsVisible || !button.IsEnabled || _settings.DiscMoving || _dragging || _isScrubbing || _fold>.01)
            { Follow(0,0); return; }
            var p=e.GetPosition(button);
            double dx=p.X-button.ActualWidth/2+move.X,dy=p.Y-button.ActualHeight/2+move.Y;
            double d=Math.Sqrt(dx*dx+dy*dy);
            double gain=Math.Min(.15,1.85/Math.Max(1,d))*(1-SmoothStep(12,30,d));
            Follow(dx*gain,dy*gain);
        };
        GlassHost.MouseLeave+=(_,_)=>Follow(0,0);
        button.PreviewMouseLeftButtonDown+=(_,_)=>{if(Enabled()) Press(.91);};
        button.PreviewMouseLeftButtonUp+=(_,_)=>{if(Enabled()) Press(1);};
        button.MouseLeave+=(_,_)=>{if(Enabled()) Press(1);};
    }

    internal static double SnapAxis(double origin,double start,double end,double min,double max)
    {
        double near=min+8-start,far=max-8-end;
        double target=Math.Abs(origin-near)<Math.Abs(origin-far)?near:far;
        return Lerp(target,origin,SmoothStep(7,28,Math.Abs(target-origin)));
    }

    private System.Drawing.Rectangle _dragWorkArea;
    private System.Drawing.Rectangle DragWorkArea(System.Drawing.Point point)
    {
        if(!_dragWorkArea.Contains(point))
            _dragWorkArea=System.Windows.Forms.Screen.FromPoint(point).WorkingArea;
        return _dragWorkArea;
    }
    private void SnapToScreen(ref double left,ref double top,DpiScale dpi)
    {
        var clip=GlassClipGeometry.Rect;
        clip.Offset(GlassHost.Margin.Left,GlassHost.Margin.Top);
        var area=DragWorkArea(new System.Drawing.Point(
            (int)((left+clip.Left+clip.Width/2)*dpi.DpiScaleX),
            (int)((top+clip.Top+clip.Height/2)*dpi.DpiScaleY)));
        left=SnapAxis(left,clip.Left,clip.Right,area.Left/dpi.DpiScaleX,area.Right/dpi.DpiScaleX);
        top=SnapAxis(top,clip.Top,clip.Bottom,area.Top/dpi.DpiScaleY,area.Bottom/dpi.DpiScaleY);
    }

    private void ShowTimePreview(double? fraction)
    {
        if(fraction is double f)
        {
            double seconds=f*ProgressBar.DurationSeconds;
            string line=_settings.SeekLyrics && _lyricsDocument is {IsSynced:true,Instrumental:false} doc
                ?doc.SnapshotAt(seconds+(_settings.LyricAdvanceMs+SongOffset())*.001).Current:"";
            PreviewTime.Text=PlaybackTime.FormatTime(seconds)+(string.IsNullOrWhiteSpace(line)?"":"   "+line);
            SeekHint.Width=string.IsNullOrWhiteSpace(line)?60:Math.Min(Math.Max(60,GlassWidth-26),Math.Clamp(64+line.Length*10,96,300));
            double x=Canvas.GetLeft(ProgressBar)+5+f*(ProgressBar.Width-10);
            Canvas.SetLeft(SeekHint,Math.Clamp(x-SeekHint.Width*.5,12,Math.Max(12,GlassWidth-SeekHint.Width-12)));
            Canvas.SetTop(SeekHint,Canvas.GetTop(ProgressBar)-17);
        }
        double target=fraction.HasValue?1:0;
        if(SeekHint.Opacity==target && !SeekHint.HasAnimatedProperties) return;
        if(SeekHint.Tag is double old && old==target) return;
        SeekHint.Tag=target;
        SeekHint.BeginAnimation(OpacityProperty,_motionEnabled?Tween(target,140):null);
        if(!_motionEnabled) SeekHint.Opacity=target;
        var pop=_motionEnabled ? Tween(target>0?1:.86,target>0?230:140,target>0) : null;
        HintScale.BeginAnimation(ScaleTransform.ScaleXProperty,pop);
        HintScale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
    }

    private void ClearTrackMotion()
    {
        CoverScale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        CoverScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        PreviousArt.BeginAnimation(OpacityProperty,null);
        PreviousArt.Source=null;
        foreach(var text in new[]{TitleText,ArtistText,OldTitle,OldArtist})
        {
            text.BeginAnimation(OpacityProperty,null);
            text.RenderTransform=Transform.Identity;
        }
        OldTitle.Text=OldArtist.Text="";
    }

    private void SlideSong(TextBlock current,TextBlock previous)
    {
        double opacity=(double)current.GetAnimationBaseValue(OpacityProperty);
        previous.Text=current.Text;
        previous.Width=current.Width;
        previous.Height=current.Height;
        previous.FontFamily=current.FontFamily;
        previous.FontWeight=current.FontWeight;
        previous.FontSize=current.FontSize;
        previous.Foreground=current.Foreground;
        Canvas.SetLeft(previous,Canvas.GetLeft(current));
        Canvas.SetTop(previous,Canvas.GetTop(current));
        var up=new TranslateTransform();
        var enter=new TranslateTransform(0,7);
        previous.RenderTransform=up;
        current.RenderTransform=enter;
        if(_settings.DirectionSlide)
        {
            enter.Y=0;
            enter.X=24*_songDirection;
            up.BeginAnimation(TranslateTransform.XProperty,Tween(-22*_songDirection,260));
            enter.BeginAnimation(TranslateTransform.XProperty,Tween(0,_settings.BlendChanges?460:410));
        }
        else
        {
            up.BeginAnimation(TranslateTransform.YProperty,Tween(-7,220));
            enter.BeginAnimation(TranslateTransform.YProperty,Tween(0,_settings.BlendChanges?460:340));
        }
        previous.BeginAnimation(OpacityProperty,new DoubleAnimation(current.Opacity,0,TimeSpan.FromMilliseconds(155)));
        current.BeginAnimation(OpacityProperty,new DoubleAnimation(0,opacity,TimeSpan.FromMilliseconds(260)));
    }

    private void TransitionSong(TrackInfo track,bool animate)
    {
        if(!animate || !_motionEnabled || _settings.PowerLimited || _covered)
        { ClearTrackMotion(); ClearDiscSwap(); return; }
        bool different=_track?.Identity!=track.Identity;
        if(different)
        {
            _songDirection=_settings.DirectionSlide && Environment.TickCount64<_directionUntil?_requestedDirection:1;
            _directionUntil=0;
            if(_track!=null && _fold<.99 && (_settings.TrackMotion || _settings.DirectionSlide))
            {
                SlideSong(TitleText,OldTitle);
                SlideSong(ArtistText,OldArtist);
            }
            if(_track!=null && _settings.SwapDisc) ExchangeDisc(_songDirection);
        }
        if(track.Art!=null && CoverImage.Source==null && _settings.SwapDisc && (!different || _track==null))
        {
            CoverImage.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(310)));
            }
    }
}
