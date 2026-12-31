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
    // ──────────────────────────────────────────────────────────────── glass material

    private void ApplyGlassGeometry()
    {
        double tile=CoverGroup.Width;
        double x=Canvas.GetLeft(CoverGroup), y=Canvas.GetTop(CoverGroup);
        Canvas.SetLeft(AmbientGlow,x+tile/2-AmbientGlow.Width/2);
        Canvas.SetTop(AmbientGlow,y+tile/2-AmbientGlow.Height/2);
        ApplyGlowMotion();
        _contentScale.CenterX = _spring.CenterX = x + tile / 2;
        _contentScale.CenterY = _spring.CenterY = y + tile / 2;
        var rect=new Rect(x*_fold,y*_fold,Lerp(GlassWidth,tile,_fold),Lerp(GlassHost.Height,tile,_fold));
        GlassClipGeometry.Rect=rect;
        double r = Math.Min(rect.Height/2,Lerp(GlassRadius,tile/2,_fold));
        if (Density > .001)
        {
            LensEdge.Margin=new Thickness(rect.Left,rect.Top,Math.Max(0,GlassWidth-rect.Right),Math.Max(0,GlassHost.Height-rect.Bottom));
            LensEdge.CornerRadius = new CornerRadius(r);
            RoomRim.Margin=LensEdge.Margin;RoomRim.CornerRadius=LensEdge.CornerRadius;
            ColorWash.Opacity=Density*(1-_fold);
        }
        if(Density<=.001)ColorWash.Opacity=0;
        RoomRim.Visibility=Density>.001 && _settings.RoomLight?Visibility.Visible:Visibility.Collapsed;
        LensEdge.Visibility = Density <= .001 ? Visibility.Collapsed : Visibility.Visible;
        LensEdge.Opacity = Density*(1-_fold);
        ApplyLightStyles();
        if(_settings.PointerGlow)PointerField.ImageSource??=PointerTexture.Shared;
        PointerGlow.Visibility = Density <= .001 || !_settings.PointerGlow ? Visibility.Collapsed : Visibility.Visible;
        GlassClipGeometry.RadiusX = r;
        GlassClipGeometry.RadiusY = r;
        UpdateContour(rect,r);
        if(InkSheen.IsVisible)SyncSheenGeometry();
        UpdateAcrylicHost();
    }

    private void ArrangeMusic()
    {
        double edge = Blend(Math.Max(18, GlassRadius*.58), 16, 28);
        double end = GlassWidth - Blend(Math.Max(18, GlassRadius*.58), 16, 16);
        double start = Blend(92, 76, 68);
        if (_opensLeft)
        {
            end = GlassWidth - start;
            start = edge;
        }
        double space = end - start;
        double side = _pillMix + _bareMix;
        double gap = Lerp(Math.Clamp((space - 48) / 4, 28, 39), 28 + 10 * SmoothStep(186, 286, space), side);
        // Move the transport across first, then lift it into the side column.
        double center = Lerp((start + end) / 2, end - gap - 14, SmoothStep(0, .83, side));
        double idle=(double)GetValue(QuietMixProperty);
        double settle=SmoothStep(0,.83,idle);
        double cy = Lerp(82, 34, SmoothStep(.22, 1, side))+4*settle;
        double crossing = 4 * side * (1 - side);
        void Place(FrameworkElement item, double x, double y)
        {
            Canvas.SetLeft(item, x);
            Canvas.SetTop(item, y);
        }
        Place(PrevButton, center - gap - 13, cy - 13);
        Place(PlayButton, center - 15, cy - 15);
        Place(NextButton, center + gap - 13, cy - 13);
        double textWidth = space - (2 * gap + 34) * SmoothStep(.02, .72, side)*(1-SmoothStep(.57,1,idle));
        double lower=SmoothStep(.38,1,idle)*(1-side)*8;
        double seekPhase=(double)GetValue(SeekRevealProperty);
        bool hideSeek=seekPhase<=0;
        double rail=SmoothStep(.12,1,seekPhase);
        double textOffset=(1-SmoothStep(0,.92,seekPhase))*(_settings.KeepProgressTime?Blend(2,2,3):Blend(4,6,8));
        double freeSpace=(1-SmoothStep(0,.92,seekPhase))*(_settings.KeepProgressTime?.35:1);
        static double TitleUnits(string title){
            double units=0;
            foreach(char c in title){units+=c>255?1:char.IsWhiteSpace(c)?.29:.56;if(units>100)break;}
            return units;
        }
        double density=_settings.FitMetadata?SmoothStep(.85,1.65,TitleUnits(TitleText.Text)*14/Math.Max(40,textWidth)):0;
        double halfGap=freeSpace*Blend(1,1.5,2)+density*.6;
        Place(TitleText, start, Blend(11, 11, 8)+lower+textOffset-halfGap);
        Place(ArtistText, start, Blend(34, 36, 27)+lower+textOffset+halfGap);
        double reveal = (double)GetValue(ActionRevealProperty)*(1-SmoothStep(0,.58,idle));
        Place(Toolbar, start + textWidth - 72, Blend(11, 12, 6) + textOffset - halfGap - 3*(1-reveal));
        Toolbar.Opacity = SmoothStep(.14,1,reveal);
        Toolbar.IsHitTestVisible = reveal > .85;
        double indicator=_settings.BeatRing && _settings.BeatGain>0 && textWidth>=78?(_settings.FitMetadata?32+4*SmoothStep(78,165,textWidth):36):0;
        Beat.Visibility=indicator>0?Visibility.Visible:Visibility.Collapsed;
        // Keep the rhythm aligned with the transport when the time row disappears.
        double dockBeat=side*(1-SmoothStep(0,.92,seekPhase))*(1-SmoothStep(0,.55,reveal));
        TitleText.Width = Math.Max(34, textWidth - Math.Max(76*reveal,indicator*dockBeat));
        Place(Beat,start+textWidth-31,Lerp(Canvas.GetTop(ArtistText)-1,cy-4*settle-Beat.Height*.5,dockBeat));
        ArtistText.Width = Math.Max(34, textWidth-indicator);
        double room = SmoothStep(64, 153, textWidth);
        TitleText.FontSize = _settings.TitleScale/100d*(1-.105*density)*Blend(16.5, 13 + 5 * room, 12.5 + 1.5 * room);
        ArtistText.FontSize = (1-.045*density)*Blend(11.5, 10 + 1.5 * room, 10 + .5 * room);
        if(TitleViewport.Visibility==Visibility.Visible)
        {
            Canvas.SetLeft(TitleViewport,start);
            Canvas.SetTop(TitleViewport,Canvas.GetTop(TitleText));
            TitleViewport.Width=TitleText.Width;
        }

        double left = Lerp(start, 10, _bareMix);
        double right = Lerp(end, start + textWidth, _pillMix);
        if (_opensLeft) right = Lerp(right, GlassWidth - 10, _bareMix);
        double seekY = Blend(58, 74, 51)+lower;
        double timeMix = Blend(SmoothStep(164, 182, space), 1, SmoothStep(96, 126, textWidth));
        _progressAlpha = rail*(1 - SmoothStep(.55, .97, crossing) * .96);
        ProgressBar.IsHitTestVisible=rail>.32 || ProgressBar.IsMouseCaptured;
        bool times = timeMix > 0 && (!hideSeek || _settings.KeepProgressTime);
        var barVisibility=hideSeek?Visibility.Collapsed:Visibility.Visible;
        if(ProgressBar.Visibility!=barVisibility){
            ProgressBar.Visibility=barVisibility;
            if(hideSeek){ProgressBar.CancelPendingSeek();ShowTimePreview(null);}
        }
        _timeAlpha = (_settings.KeepProgressTime?1:rail) * .82 * timeMix * (1 - SmoothStep(.1, .72, crossing));
        DurationText.Visibility = ElapsedText.Visibility = times ? Visibility.Visible : Visibility.Collapsed;
        double timeWidth = Blend(36, 36, 30);
        DurationText.Width = ElapsedText.Width = timeWidth;
        double timeY = Blend(82, 74, 51);
        Place(ElapsedText, left, timeY - 7);
        Place(DurationText, right - timeWidth, timeY - 7);
        double inset = side * (timeWidth + 4) * timeMix;
        Place(ProgressBar, left + inset - 5, seekY - 10);
        ProgressBar.Width = Math.Max(22, right - left - 2 * inset + 10);
        if(_settings.StudioDesigner){
            ShiftItems("Keys",center-gap-13,cy-15,2*gap+26,30,PrevButton,PlayButton,NextButton);
            ShiftItems("Title",start,Canvas.GetTop(TitleText),textWidth,21,TitleText,TitleViewport,Toolbar);
            ShiftItems("Artist",start,Canvas.GetTop(ArtistText),textWidth,17,ArtistText,Beat);
            ShiftItems("Seek",left,seekY-10,right-left,20,ProgressBar);
        }

        StageContent(idle);
    }

    private static readonly DependencyProperty ActionRevealProperty = DependencyProperty.Register(
        "ActionReveal", typeof(double), typeof(MainWindow),
        new PropertyMetadata(0d, (owner, _) => ((MainWindow)owner).ArrangeMusic()));

    private void PresentShape()
    {
        var dpi = PlayerDpi();
        double h = Math.Round(GlassHeight * dpi.DpiScaleY) / dpi.DpiScaleY;
        double yOffset = Math.Round(((104 - h) / 2 + GlassPadding) * dpi.DpiScaleY) / dpi.DpiScaleY;
        GlassHost.Margin = new Thickness(Math.Round(GlassPadding * dpi.DpiScaleX) / dpi.DpiScaleX, yOffset, 0, 0);
        GlassHost.Height = GlassClipRoot.Height = MusicCanvas.Height = TrackPanel.Height = h;
        GlassClipGeometry.Rect = new Rect(0, 0, GlassWidth, h);
        double tile = Blend(66, 54, 48);
        double x = Blend(14, 9, 10);
        double y = (h-tile)*.5 - 11*_bareMix;
        CoverGroup.Width = CoverGroup.Height = tile;
        if (_opensLeft) x = GlassWidth - x - tile;
        Canvas.SetLeft(CoverGroup, x);
        Canvas.SetTop(CoverGroup, y);
        if(_settings.StudioDesigner)ShiftItems("Disc",x,y,tile,tile,CoverGroup);
        CoverViewport.Margin = new Thickness(4);
        double label = tile-8;
        CoverClipGeometry.Rect = new Rect(0, 0, label, label);
        CoverClipGeometry.RadiusX = CoverClipGeometry.RadiusY = label/2;
        CoverRim.CornerRadius = new CornerRadius(tile/2);
        UpdateAlbumInk();
        PlayButton.Background = _playSurface.Brush;
        AmbientGlow.Background=_discSurface.Brush;
        PlayButton.ApplyTemplate();
        if(PlayButton.Template.FindName("Surface",PlayButton) is FrameworkElement glow)glow.RenderTransform=_keyGlowScale;
        _keyPulse=PlayButton.Template.FindName("PulseLight",PlayButton) as Border;
        ApplyGlowMotion();
        AmbientGlow.RenderTransform=_discGlowScale;
        ElapsedText.FontSize = DurationText.FontSize = Blend(9.5, 9.5, 8.5);
        ArrangeMusic();
        UpdateAcrylicTint();
        ApplyGlassGeometry();
    }

    internal void MorphLayout(bool animate)
    {
        if (GlassHost.Tag is CancellationTokenSource previous) previous.Cancel();
        GlassHost.Tag = null;
        double fromPill = _pillMix, fromBare = _bareMix;
        double toPill = Pill ? 1 : 0, toBare = Bare ? 1 : 0;
        double travel = Math.Max(Math.Abs(toPill - fromPill), Math.Abs(toBare - fromBare));
        if (!animate || travel < .001)
        {
            _pillMix = toPill;
            _bareMix = toBare;
            PresentShape();
            return;
        }
        var cancel = new CancellationTokenSource();
        GlassHost.Tag = cancel;
        int duration = (int)((240 + 240 * travel)*100/_settings.MotionSpeed);
        _ = FrameClock.RunAsync(GlassHost, cancel, duration, Math.Min(120, _settings.MotionRate), elapsed =>
        {
            double t = Math.Clamp(elapsed / duration, 0, 1);
            // Critically damped response with a soft landing, reversible from the displayed shape.
            double p = (1 - (1 + 7 * t) * Math.Exp(-7 * t)) / (1 - 8 * Math.Exp(-7));
            _pillMix = Lerp(fromPill, toPill, p);
            _bareMix = Lerp(fromBare, toBare, p);
            PresentShape();
            if (t >= 1) _backgroundInk.Invalidate();
        });
    }

    private void ApplyWidgetLayout(bool morph = false)
    {
        double gw = GlassWidth;
        double prior=WidgetZoom.ScaleX;
        double previousWidth=Root.Width;
        double ww=gw+GlassPadding*2;
        double wh=104+GlassPadding*2;
        bool resize=previousWidth!=ww || prior!=Zoom;
        if(_initialized && resize && double.IsFinite(Left) && double.IsFinite(Top))
        {
            // Keep the record anchored while compact. In the expanded layout
            // preserve the user's nearest edge rather than enlarging off-screen.
            var dpi=VisualTreeHelper.GetDpi(this);
            var work=System.Windows.Forms.Screen.FromHandle(_hwnd).WorkingArea;
            double l=work.Left/dpi.DpiScaleX,r=work.Right/dpi.DpiScaleX;
            double t=work.Top/dpi.DpiScaleY,b=work.Bottom/dpi.DpiScaleY;
            double pad=GlassPadding*Zoom;
            double yPad=(wh-GlassHeight)*Zoom/2;
            double left=Left,top=Top;
            if(_fold>=.999 && _discMode)
            {
                double x=GlassPadding+_spring.CenterX;
                double y=GlassHost.Margin.Top+_spring.CenterY;
                double newX=x+(_opensLeft?ww-previousWidth:0);
                double inset=Math.Min(newX,ww-newX)-GlassPadding;
                double cx=Left+x*prior;
                if(r-l>=2*inset*Zoom)cx=Math.Clamp(cx,l+inset*Zoom,r-inset*Zoom);
                left=cx-newX*Zoom;
                top+=(prior-Zoom)*y;
            }
            else
            {
                bool right=left+previousWidth*prior/2>=(l+r)/2;
                double oldX=right?previousWidth-GlassPadding:GlassPadding;
                double newX=right?ww-GlassPadding:GlassPadding;
                left+=oldX*prior-newX*Zoom;
                double anchor=wh/2;
                if(top+wh*prior/2-t<GlassHeight*prior/2+24)anchor-=GlassHeight/2;
                else if(b-top-wh*prior/2<GlassHeight*prior/2+24)anchor+=GlassHeight/2;
                top+=(prior-Zoom)*anchor;
                left=Math.Clamp(left,l-pad,Math.Max(l-pad,r-ww*Zoom+pad));
            }
            Left=left;
            Top=Math.Clamp(top,t-yPad,Math.Max(t-yPad,b-wh*Zoom+yPad));
        }
        WidgetZoom.ScaleX=WidgetZoom.ScaleY=Zoom;
        _appliedLayout=_settings.Layout;
        _appliedWidth=_settings.WidgetWidth;
        Root.Height=ShadowImage.Height=wh;
        // Keep the transparent HWND large enough for both endpoints. Only the visual scales.
        double envelope=Math.Max(Zoom,_settings.WidgetScale/100d);
        Height=wh*envelope;
        Width=ww*envelope;
        Root.Width = ww;
        ShadowImage.Width = ww;
        GlassHost.Width = gw;
        MusicCanvas.Width = TrackPanel.Width = gw;
        GlassClipRoot.Width = gw;
        MorphLayout(morph);
    }
}
