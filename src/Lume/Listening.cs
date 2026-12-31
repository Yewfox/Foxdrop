using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lume.Services;

namespace Lume;

public partial class MainWindow
{
    private bool? beatDark;
    private Color BeatTarget()
    {
        if(_settings.BeatColorMode==2)return GlowTint(_settings.BeatColor,Colors.White);
        double width=GlassWidth;
        if(_localControls && width>0 && _sampledPlayer){
            double center=System.Windows.Controls.Canvas.GetLeft(Beat)+Beat.Width*.5;
            beatDark=Interop.BackgroundInk.Choose(_backgroundInk.At(center/width,Beat.Width*.42/width),beatDark);
        }else beatDark=null;
        return Controls.BeatVisual.ResolveColor(_settings.BeatColorMode,beatDark??_resolvedLightInk,_coverPalette.Accent);
    }
    private BeatSpectrum? _spectrum;
    private double _nextBeat,_lastSignal;
    private double _beatTick;
    private long _retrySpectrum;
    private readonly ScaleTransform _breath=new();
    private readonly float[] _bands=new float[BeatSpectrum.Bands];
    private double _bassMotion,_compactInset;
    private bool InstrumentMode=>_settings.LyricsEnabled && _settings.InstrumentBars && _lyricsDocument?.Instrumental==true &&
        (_settings.DockLyricsEnabled || _settings.DesktopLyrics);
    private bool WantsAudio=>WantsGlowBass || InstrumentMode || _settings.BeatRing && _settings.BeatGain>0 ||
        _settings.BassBreath && _settings.BassDepth>0 ||
        _settings.TrebleGlint && _settings.GlintStrength>0;
    private readonly DispatcherTimer _tuckTimer=new(){Interval=TimeSpan.FromMilliseconds(850)};
    private readonly TranslateTransform _tuck=new();
    private bool _tucked,_edgeFold;
    private readonly TranslateTransform _edgeShift=new();
    private Vector _edgeDelta;

    private void InitListening()
    {
        DiscStack.RenderTransformOrigin=new Point(.5,.5);
        DiscStack.RenderTransform=_breath;
        _hostTransforms.Children.Add(_edgeShift);
        _hostTransforms.Children.Add(_tuck);
        IsVisibleChanged+=(_,_)=>{if(IsVisible)ArmTuck();else _tuckTimer.Stop();};
        _tuckTimer.Tick+=(_,_)=>TuckIfNear();
        GlassHost.MouseLeave+=(_,_)=>{ArmTuck();FadePrism();};
        EdgeCatch.MouseEnter+=(_,_)=>{RevealEdge();QueueDiscPreview();};
        EdgeCatch.MouseLeave+=(_,_)=>{
            if(!_tucked)EdgeCatch.Visibility=Visibility.Collapsed;
            if(!GlassHost.IsMouseOver){_discLeave.Start();ArmTuck();}
        };
        EdgeCatch.MouseLeftButtonDown+=(_,e)=>{SetDiscMode(false);e.Handled=true;};
    }
    private void SyncBeat(bool playing)
    {
        string app=_playback.SourceApp??"";
        bool want=playing && WantsAudio && !_exiting && !_resting && !_covered &&
            !_settings.PowerLimited && _motionEnabled && IsVisible && app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
        if(_spectrum!=null && (!want || _spectrum.Stopped || _spectrum.App!=app))
        {
            FrameClock.Remove(BeatFrame);
            _retrySpectrum=_spectrum.Stopped && _spectrum.App==app?Environment.TickCount64+3500:0;
            _spectrum.Dispose();
            _spectrum=null;
            Beat.Reset();
            _floating?.Bars(false);_dockLyrics?.Bars(false);
            _bassMotion=_compactInset=0;_reflection.Reset();
            _glowBass=0;ApplyGlowMotion();
            void Settle(Animatable element,DependencyProperty property,double to)
            {
                double from=(double)element.GetValue(property);
                element.SetValue(property,to);
                element.BeginAnimation(property,_motionEnabled && IsVisible && !_resting && !_exiting && !_covered && from!=to?
                    new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(195)){
                        EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop}:null);
            }
            Settle(_breath,ScaleTransform.ScaleXProperty,1);
            Settle(_breath,ScaleTransform.ScaleYProperty,1);
            double opacity=AudioGlint.Opacity;
            AudioGlint.Opacity=0;
            AudioGlint.BeginAnimation(OpacityProperty,_motionEnabled && !_resting && IsVisible && !_exiting && opacity>0?
                new DoubleAnimation(opacity,0,TimeSpan.FromMilliseconds(180)){FillBehavior=FillBehavior.Stop}:null);
        }
        if(!want || _spectrum!=null || Environment.TickCount64<_retrySpectrum)return;
        _breath.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        _breath.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        AudioGlint.BeginAnimation(OpacityProperty,null);
        _spectrum=new BeatSpectrum(app);
        _nextBeat=_beatTick=0;
        FrameClock.Add(BeatFrame);
    }
    private void BeatFrame(double now)
    {
        if(_spectrum==null || now+.55<_nextBeat)return;
        double step=1000d/_settings.MotionRate;
        _nextBeat=now-_nextBeat>step?now+step:_nextBeat+step;
        double dt=Math.Clamp(now-_beatTick,1,65);
        _beatTick=now;
        double pulse=_spectrum.Read(_bands,out float low,out float high,out float spark);
        if(InstrumentMode)
        {
            if(_bands.Any(x=>x>.003))_lastSignal=now;
            bool alive=_lastSignal>0 && now-_lastSignal<350;
            if(_dockLyrics?.IsVisible==true)_dockLyrics.Bars(alive,_bands,pulse,dt);
            if(_floating?.IsVisible==true)_floating.Bars(alive,_bands,pulse,dt);
        }
        if(_settings.BeatRing && _settings.BeatGain>0 && _fold<.99)
            Beat.Update(_bands,pulse,_settings.BeatStyle,BeatTarget(),_motionEnabled && !_settings.PowerLimited,dt,_settings.BeatGain*.01,_fold);
        else if(Beat.Opacity>0)Beat.Reset();

        double Smooth(double from,double to,double attack,double release)=>
            from+(to-from)*(1-Math.Exp(-dt/(to>from?attack:release)));
        double depth=_settings.BassBreath?_settings.BassDepth*.01:0;
        // Keep light hits subtle while preserving the configured ceiling.
        double lift=low*(.45+.55*low);
        FollowGlowBass(lift,dt);
        _bassMotion=Smooth(_bassMotion,depth*lift,17,99);
        // Leave headroom inside the compact clip so the outer ring never gets cropped.
        _compactInset=Smooth(_compactInset,depth,76,110);
        double scale=(1+_bassMotion)/(1+_fold*Math.Max(_compactInset,_bassMotion));
        if(Math.Abs(_breath.ScaleX-scale)>.00015)_breath.ScaleX=_breath.ScaleY=scale;

        if(_settings.TrebleGlint && _settings.GlintStrength>0){
            double pointer=0;
            if(_settings.ReflectionPointer && GlassHost.IsMouseOver && DiscStack.ActualWidth>0){
                var p=Mouse.GetPosition(DiscStack);
                double x=2*p.X/DiscStack.ActualWidth-1,y=2*p.Y/DiscStack.ActualWidth-1;
                pointer=Math.Clamp((x-.44*y)*.75,-1,1)*Math.Clamp((3-Math.Sqrt(x*x+y*y))*.65,0,1);
            }
            _reflection.Draw(AudioGlint,GlintAngle,_settings,CoverImage.Source as System.Windows.Media.Imaging.BitmapSource,_coverPalette.Accent,high,spark,dt,pointer);
        }else if(AudioGlint.Opacity!=0){AudioGlint.Opacity=0;_reflection.Reset();}
    }
    readonly Lume.Controls.RecordReflection _reflection=new();
    private void FadePrism()
    {
        if(EdgePrism.Opacity>.001 || EdgePrism.HasAnimatedProperties)
            EdgePrism.BeginAnimation(OpacityProperty,Tween(0,240));
    }
    private bool FollowEdge(Point p,double dt)
    {
        if(!_settings.EdgeLight || Bare || !_motionEnabled || _settings.PowerLimited || _dragging || _fold>.01)return false;
        double r=GlassClipGeometry.RadiusX;
        double dx=Math.Abs(p.X-GlassWidth/2)-GlassWidth/2+r;
        double dy=Math.Abs(p.Y-GlassHost.Height/2)-GlassHost.Height/2+r;
        double depth=r-Math.Min(0,Math.Max(dx,dy))-Math.Sqrt(Math.Pow(Math.Max(0,dx),2)+Math.Pow(Math.Max(0,dy),2));
        double alpha=.54*(1-SmoothStep(0,25,depth));
        double current=EdgePrism.Opacity;
        if(EdgePrism.HasAnimatedProperties)EdgePrism.BeginAnimation(OpacityProperty,null);
        if(alpha<.001 && current<.001){EdgePrism.Opacity=0;return false;}
        PrismBrush.Center=PrismBrush.GradientOrigin=p;
        if(EdgePrism.CornerRadius.TopLeft!=r)EdgePrism.CornerRadius=new CornerRadius(r);
        bool moving=Math.Abs(alpha-current)>.003;
        EdgePrism.Opacity=moving?current+(alpha-current)*(1-Math.Exp(-dt/34)):alpha;
        return moving;
    }
    private void ArmTuck()
    {
        _tuckTimer.Stop();
        bool idle=_settings.Island && _settings.IslandPark && _discMode;
        _tuckTimer.Interval=TimeSpan.FromMilliseconds(idle?12000:850);
        if(taskCapsule || dockMotion!=null || _songHidden || (!idle && !_settings.TuckDisc) || _edgeFold || _resting || _exiting || _dragging || !IsVisible || GlassHost.IsMouseOver || EdgeCatch.IsMouseOver)return;
        _tuckTimer.Start();
    }
    private void RevealEdge(bool instant=false)
    {
        _tuckTimer.Stop();
        if(_edgeFold)
        {
            _edgeFold=false;
            _tucked=false;
            Root.Clip=null;
            if(instant || !EdgeCatch.IsMouseOver)EdgeCatch.Visibility=Visibility.Collapsed;
            MoveDisc(false,!instant && _motionEnabled && IsVisible && !_resting);
            ArmFold();
            ArmQuiet();
            return;
        }
        if(!_tucked && !instant)
        {
            if(!EdgeCatch.IsMouseOver || !_settings.TuckDisc)EdgeCatch.Visibility=Visibility.Collapsed;
            return;
        }
        _tucked=false;
        void Done()
        {
            if(_tucked)return;
            if(instant || !_discMode || !EdgeCatch.IsMouseOver)EdgeCatch.Visibility=Visibility.Collapsed;
            Root.Clip=null;
        }
        if(instant || !_motionEnabled)
        {
            _tuck.BeginAnimation(TranslateTransform.XProperty,null);
            _tuck.BeginAnimation(TranslateTransform.YProperty,null);
            Done();return;
        }
        var x=Tween(0,255);
        x.Completed+=(_,_)=>Done();
        _tuck.BeginAnimation(TranslateTransform.XProperty,x);
        _tuck.BeginAnimation(TranslateTransform.YProperty,Tween(0,255));
    }
    private void TuckIfNear()
    {
        if(taskCapsule||dockMotion!=null){_tuckTimer.Stop();return;}
        _tuckTimer.Stop();
        bool park=_settings.Island && _settings.IslandPark && _discMode;
        if(_songHidden || (!park && !_settings.TuckDisc) || _tucked || !IsVisible || _discPreview || _settings.DiscMoving || (_discMode?_fold<.999:_fold>.001) ||
           _dragging || _dragPending || GlassHost.IsMouseOver || _contextMenu?.IsOpen==true || _resting)return;
        var clip=GlassClipGeometry.Rect;
        clip.Offset(GlassHost.Margin.Left,GlassHost.Margin.Top);
        var origin=Root.PointToScreen(new Point());
        var dpi=PlayerDpi();
        var area=System.Windows.Forms.Screen.FromHandle(_hwnd).WorkingArea;
        var work=new Rect((area.Left-origin.X)/dpi.DpiScaleX,(area.Top-origin.Y)/dpi.DpiScaleY,
            area.Width/dpi.DpiScaleX,area.Height/dpi.DpiScaleY);
        double[] gaps={clip.Left-work.Left,work.Right-clip.Right,clip.Top-work.Top,work.Bottom-clip.Bottom};
        double gap=gaps.Min();
        if(park && gap>22)
        {
            double delta=gaps[0]<gaps[1]?-gaps[0]:gaps[1];
            double start=Left;
            if(!double.IsFinite(start))return;
            if(_motionEnabled && !_settings.PowerLimited)
            {
                var slide=new DoubleAnimation(start,start+delta,TimeSpan.FromMilliseconds(690)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop};
                slide.Completed+=(_,_)=>{if(!_dragging && _discMode && !_exiting)TuckIfNear();};
                Left=start+delta;
                BeginAnimation(LeftProperty,slide);
                return;
            }
            Left=start+delta;
            if(Math.Abs(Left-start)>1)Dispatcher.BeginInvoke(new Action(TuckIfNear));
            return;
        }
        if(gap>22 || gap< -2)return;
        int side=Array.IndexOf(gaps,gap);
        if(!_discMode)
        {
            double tile=CoverGroup.Width;
            var originDisc=new Point(GlassHost.Margin.Left+_spring.CenterX,GlassHost.Margin.Top+_spring.CenterY);
            double cx=Math.Clamp(originDisc.X,work.Left+tile/2,work.Right-tile/2);
            double cy=Math.Clamp(originDisc.Y,work.Top+tile/2,work.Bottom-tile/2);
            if(side==0)cx=work.Left-tile*.02;
            if(side==1)cx=work.Right+tile*.02;
            if(side==2)cy=work.Top-tile*.02;
            if(side==3)cy=work.Bottom+tile*.02;
            _edgeDelta=new Point(cx,cy)-originDisc;
            var target=new Rect(cx-tile/2,cy-tile/2,tile,tile);
            target.Intersect(work);
            EdgeCatch.Width=target.Width;EdgeCatch.Height=target.Height;
            EdgeCatch.Margin=new Thickness(target.Left,target.Top,0,0);
            Root.Clip=new RectangleGeometry(work);
            _edgeFold=_tucked=true;
            _autoFold.Stop();_idleTimer.Stop();
            MoveDisc(true);
            if(_edgeFold)EdgeCatch.Visibility=Visibility.Visible;
            return;
        }
        double offset=(gap+clip.Width*.52)*(side%2==0?-1:1);
        double x=side<2?offset:0,y=side<2?0:offset;
        var zone=clip;
        zone.Offset(x,y);
        zone.Intersect(work);
        if(zone.IsEmpty)return;
        Root.Clip=new RectangleGeometry(work);
        EdgeCatch.Width=zone.Width;EdgeCatch.Height=zone.Height;
        EdgeCatch.Margin=new Thickness(zone.Left,zone.Top,0,0);
        EdgeCatch.Visibility=Visibility.Visible;
        _tucked=true;
        var ease=new SineEase{EasingMode=EasingMode.EaseInOut};
        var duration=TimeSpan.FromMilliseconds(_motionEnabled?440:0);
        _tuck.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(x,duration){EasingFunction=ease});
        _tuck.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(y,duration){EasingFunction=ease});
    }
}
