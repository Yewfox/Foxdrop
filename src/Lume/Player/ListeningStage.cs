using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lume.Interop;
using Lume.Services;

namespace Lume;

public partial class MainWindow
{
    private ListeningStage? _stage;
    private static string StageLabel => Ui.IsEnglish ? "Full screen  ·  F11" : "全屏播放  ·  F11";
    private void Stage_Click(object sender,RoutedEventArgs e)=>OpenStage();
    private void OpenStage()
    {
        if(_stage!=null){_stage.Activate();return;}
        var window=new ListeningStage(this);
        _stage=window;
        double previous=Opacity;
        window.Closed+=(_,_)=>{
            _stage=null;
            if(_exiting)return;
            Opacity=previous;
            UpdateAcrylicHost();
            RepairLayer();
            RefreshDockConfiguration(false);
            TickLyricsClock();
        };
        window.Obscured=()=>{if(_stage==window){Opacity=0;UpdateAcrylicHost();}};
        window.Returning=()=>{Opacity=previous;UpdateAcrylicHost();};
        window.Show();
        _floating?.Hide();
        _dockLyrics?.SetHostAvailable(false);
        if(_track!=null && !_lyricsLoading && _lyricsDocument==null)
            _=LoadLyricsForTrackAsync(_track,false);
    }

    internal sealed class ListeningStage : Window
    {
        readonly MainWindow host;
        internal Action? Obscured,Returning;
        long missingSince;

        readonly DispatcherTimer clock=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(65)};
        readonly Grid surface=new(){Background=new SolidColorBrush(Color.FromRgb(15,19,28)),ClipToBounds=true};
        readonly Grid skies=new(){IsHitTestVisible=false};
        readonly Canvas scene=new(){Width=1600,Height=900};
        readonly Canvas tools=new(){Width=1600,Height=900};
        readonly Grid sleeve=new(){Width=448,Height=448};
        readonly Canvas info=new(){Width=460,Height=92};
        readonly Canvas transport=new(){Width=320,Height=72};
        readonly Grid lyrics=new(){Width=730,Height=644,ClipToBounds=true};
        readonly Canvas bar=new(){Background=Brushes.Transparent,Height=38};
        readonly Border rail=new(){Height=4,CornerRadius=new(2),Background=White(.26)};
        readonly Border fill=new(){Height=4,CornerRadius=new(2),Background=Brushes.White};
        readonly Border dot=new(){Width=10,Height=10,CornerRadius=new(5),Background=Brushes.White};
        readonly TextBlock title,artist,elapsed,total,play,mode,photo,reset;
        readonly bool motion;
        readonly string prefs=System.IO.Path.Combine(AppPaths.StateDirectory,"listening-stage.txt");
        static string T(string zh,string en)=>Ui.IsEnglish?en:zh;
        bool wasLoading,pure,leaving,quiet,choosing,ready;
        long lastInput=Environment.TickCount64;
        TrackInfo? song;
        BitmapSource? local,original;
        int artVersion;
        sealed record DriftAxis(TranslateTransform Shift,DependencyProperty Axis,double Distance,int Seconds);
        readonly List<DriftAxis> lights=new();
        readonly System.Diagnostics.Stopwatch phase=new();
        bool running;
        bool playing;
        readonly int displayWidth;
        string path="";
        int generation;
        double width,duration;
        LyricsDocument? document;
        int current=int.MinValue;
        readonly Dictionary<int,TextBlock> rows=new();
        static Brush White(double a)=>new SolidColorBrush(Color.FromArgb((byte)(255*a),255,255,255));
        static V Put<V>(Canvas c,V v,double x,double y) where V:FrameworkElement
        {
            c.Children.Add(v);Canvas.SetLeft(v,x);Canvas.SetTop(v,y);return v;
        }
        static TextBlock Label(Canvas c,string text,double x,double y,double size,double alpha=1,bool bold=false)
            =>Put(c,new TextBlock{Text=text,FontSize=size,Foreground=White(alpha),
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis},x,y);
        TextBlock ActionLabel(Canvas c,string icon,string tip,double x,double y,double size,Action click,bool symbol=true)
        {
            var b=Label(c,icon,x,y,size);
            if(symbol)b.FontFamily=new FontFamily("Segoe MDL2 Assets");
            b.Padding=new Thickness(12);b.Background=Brushes.Transparent;b.ToolTip=tip;b.Cursor=Cursors.Hand;
            b.Opacity=.88;b.RenderTransformOrigin=new Point(.5,.5);
            var scale=new ScaleTransform();b.RenderTransform=scale;
            void Hover(double s){Animate(scale,ScaleTransform.ScaleXProperty,s,180);Animate(scale,ScaleTransform.ScaleYProperty,s,180);}
            b.MouseEnter+=(_,_)=>{Hover(1.08);b.Opacity=1;};
            b.MouseLeave+=(_,_)=>{Hover(1);b.Opacity=.88;};
            b.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Hover(.96);};
            b.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;Hover(1.08);click();};
            return b;
        }
        void Animate(Animatable target,DependencyProperty property,double end,int ms)
        {
            double start=(double)target.GetValue(property);
            target.BeginAnimation(property,null);
            target.SetValue(property,end);
            if(motion&&ms>0){
                var tween=TweenTo(start,end,ms);
                if(leaving)tween.EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut};
                target.BeginAnimation(property,tween);
            }
        }
        static DoubleAnimation TweenTo(double start,double end,int ms)=>new(start,end,TimeSpan.FromMilliseconds(ms)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
        void Fade(UIElement element,double end,int ms,double? from=null,Action? done=null)
        {
            double start=from??element.Opacity;
            element.BeginAnimation(OpacityProperty,null);element.Opacity=end;
            if(!motion||ms<=0){done?.Invoke();return;}
            var a=TweenTo(start,end,ms);
            if(end==0)a.EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut};
            if(done!=null)a.Completed+=(_,_)=>done();
            element.BeginAnimation(OpacityProperty,a);
        }
        void Move(FrameworkElement item,double x,double y,double scale,int ms)
        {
            if(item.RenderTransform is not TransformGroup group || group.IsFrozen){
                item.RenderTransform=new TransformGroup{Children={new ScaleTransform(scale,scale),new TranslateTransform(x,y)}};
                return;
            }
            var s=(ScaleTransform)group.Children[0];
            var t=(TranslateTransform)group.Children[1];
            Animate(s,ScaleTransform.ScaleXProperty,scale,ms);
            Animate(s,ScaleTransform.ScaleYProperty,scale,ms);
            Animate(t,TranslateTransform.XProperty,x,ms);
            Animate(t,TranslateTransform.YProperty,y,ms);
        }

        internal ListeningStage(MainWindow main,bool preview=false)
        {
            displayWidth=System.Windows.Forms.Screen.FromHandle(main._hwnd).Bounds.Width;
            host=main;motion=main._motionEnabled && SystemParameters.ClientAreaAnimation;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;Title="Foxdrop";
            Background=surface.Background;FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
            Width=1280;Height=720;WindowStartupLocation=WindowStartupLocation.Manual;
            Content=surface;surface.Children.Add(skies);
            surface.Children.Add(new Viewbox{Child=scene,Stretch=Stretch.Uniform});
            Put(scene,sleeve,0,0);Put(scene,info,0,0);Put(scene,lyrics,0,0);Put(scene,tools,0,0);
            title=Label(info,"",0,0,32,1,true);title.Width=450;
            artist=Label(info,"",1,50,22,.72);artist.Width=450;
            var brand=Label(tools,"Foxdrop",53,35,24,1,true);
            brand.Inlines.Add(new System.Windows.Documents.Run("."){Foreground=new SolidColorBrush(Color.FromRgb(240,131,77))});
            mode=ActionLabel(tools,"",T("切换模式  M","Switch mode  M"),1330,29,18,Switch,false);
            ActionLabel(tools,"\uE73F",T("退出全屏  Esc","Exit full screen  Esc"),1502,30,22,Leave);
            photo=ActionLabel(tools,"\uEB9F",T("选择本地背景","Choose background"),1246,31,21,Pick);
            reset=ActionLabel(tools,"\uE72C",T("恢复唱片封面","Restore album cover"),1182,31,21,()=>SetPicture(""));
            Put(tools,transport,0,0);
            ActionLabel(transport,"\uE892",T("上一首","Previous"),31,10,26,Previous);
            play=ActionLabel(transport,"\uE768",T("播放或暂停","Play or pause"),128,2,40,Toggle);
            ActionLabel(transport,"\uE893",T("下一首","Next"),240,10,26,Next);
            Put(tools,bar,0,0);Put(bar,rail,0,17);Put(bar,fill,0,17);Put(bar,dot,-5,14);
            elapsed=Label(bar,"",0,35,16,.72);total=Label(bar,"",0,35,16,.72);
            total.Width=96;total.TextAlignment=TextAlignment.Right;
            bar.MouseLeftButtonDown+=(_,e)=>{if(bar.IsEnabled){bar.CaptureMouse();Scrub(e);}};
            bar.MouseMove+=(_,e)=>{if(bar.IsMouseCaptured)Scrub(e);};
            bar.MouseLeftButtonUp+=(_,e)=>{
                if(!bar.IsMouseCaptured)return;
                bar.ReleaseMouseCapture();
                if(duration>0 && host.InteractiveTimeline)Seek(e.GetPosition(bar).X/width);
            };
            if(!preview)try{
                var data=File.ReadAllLines(prefs);
                pure=data.ElementAtOrDefault(0)=="lyrics";
                if(data.ElementAtOrDefault(1) is {Length:>0} file)SetPicture(file);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            LayoutStage(0);
            if(preview)return;
            if(motion)Opacity=0;

            var screen=System.Windows.Forms.Screen.FromHandle(host._hwnd);
            void Fit(){
                var b=screen.Bounds;
                NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(-1),b.Left,b.Top,b.Width,b.Height,0x10);
            }
            SourceInitialized+=(_,_)=>Fit();
            Activated+=(_,_)=>Topmost=true;
            Deactivated+=(_,_)=>{if(!choosing)Topmost=false;};
            Loaded+=(_,_)=>{
                Fit();Activate();Tick();clock.Start();
                if(motion){
                    scene.UpdateLayout();
                    FoldToRecord(0);
                    Move(sleeve,pure?68:186,pure?731:112,pure?.176:1,660);
                    Fade(lyrics,1,720,0);
                    Fade(info,1,620,0);
                    Fade(tools,1,650,0);
                    Fade(this,1,430,0,()=>Obscured?.Invoke());
                }else Dispatcher.InvokeAsync(()=>Obscured?.Invoke());
            };
            clock.Tick+=(_,_)=>Tick();
            Closed+=(_,_)=>{clock.Stop();generation++;artVersion++;StopLights();};
            PreviewMouseMove+=(_,_)=>Wake();
            PreviewMouseDown+=(_,_)=>Wake();
            PreviewKeyDown+=(_,e)=>{
                e.Handled=true;
                if(leaving)return;
                Wake();
                switch(e.Key){
                    case Key.Escape:case Key.F11:Leave();break;
                    case Key.Space:if(!e.IsRepeat)Toggle();break;
                    case Key.M:if(!e.IsRepeat)Switch();break;
                    case Key.Left:if(!e.IsRepeat)Previous();break;
                    case Key.Right:if(!e.IsRepeat)Next();break;
                    default:e.Handled=false;break;
                }
            };
        }
        void Previous()=>host.PrevButton_Click(this,new RoutedEventArgs());
        void Next()=>host.NextButton_Click(this,new RoutedEventArgs());
        void Toggle()=>host.PlayButton_Click(this,new RoutedEventArgs());
        void FoldToRecord(int ms){
            if(host.IsVisible && host.CoverGroup.ActualWidth>0 && scene.ActualWidth>0){
                var origin=scene.PointFromScreen(host.CoverGroup.PointToScreen(new Point(0,0)));
                var edge=scene.PointFromScreen(host.CoverGroup.PointToScreen(new Point(host.CoverGroup.ActualWidth,0)));
                Move(sleeve,origin.X,origin.Y,Math.Clamp((edge.X-origin.X)/448,.04,.5),ms);
            }
        }
        void Leave(){
            if(leaving)return;
            leaving=true;clock.Stop();StopLights();artVersion++;generation++;
            Returning?.Invoke();
            FoldToRecord(430);
            Fade(tools,0,200);Fade(lyrics,0,240);Fade(info,0,200);
            if(motion){
                var finish=new DoubleAnimation(Opacity,0,TimeSpan.FromMilliseconds(450)){
                    EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseIn}};
                finish.Completed+=(_,_)=>Close();
                BeginAnimation(OpacityProperty,finish);
            }else Close();
        }
        void Wake(){
            lastInput=Environment.TickCount64;
            if(!quiet)return;
            quiet=false;Cursor=null;tools.IsHitTestVisible=true;Fade(tools,1,220);
        }
        void Seek(double fraction)=>host.ProgressBar_SeekRequested(null,Math.Clamp(fraction,0,1));
        void Scrub(MouseEventArgs e)=>Progress(Math.Clamp(e.GetPosition(bar).X/width,0,1)*duration,false);
        void Progress(double time,bool smooth){
            var p=duration>0?Math.Clamp(time/duration,0,1):0;
            var x=width*p;
            if(smooth && motion && x>fill.Width && x-fill.Width<5){
                fill.BeginAnimation(WidthProperty,new DoubleAnimation(fill.Width,x,TimeSpan.FromMilliseconds(70)));
                dot.BeginAnimation(Canvas.LeftProperty,new DoubleAnimation(Canvas.GetLeft(dot),x-5,TimeSpan.FromMilliseconds(70)));
            }else{
                fill.BeginAnimation(WidthProperty,null);dot.BeginAnimation(Canvas.LeftProperty,null);
                fill.Width=x;Canvas.SetLeft(dot,x-5);
            }
            elapsed.Text=PlaybackTime.FormatTime(time);
            total.Text=PlaybackTime.FormatTime(duration);
        }
        void Save(){
            try{Directory.CreateDirectory(AppPaths.StateDirectory);File.WriteAllLines(prefs,new[]{pure?"lyrics":"classic",path});}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void Pick(){
            choosing=true;
            try{
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="PNG, JPEG, BMP|*.jpg;*.jpeg;*.png;*.bmp",CheckFileExists=true};
                if(picker.ShowDialog(this)==true)SetPicture(picker.FileName);
            }finally{choosing=false;Wake();}
        }
        async void SetPicture(string file){
            int pending=++generation;
            try{
                var art=file.Length==0?null:await Task.Run(()=>{
                    if(!System.IO.Path.IsPathFullyQualified(file)||new Uri(file).IsUnc)throw new IOException();
                    using var input=File.OpenRead(file);
                    return DecodeFull(input,Math.Clamp(displayWidth,1920,4096));
                });
                Dispatcher.Invoke(()=>{
                    if(pending!=generation)return;
                    path=file;local=art;Save();Backdrop();Buttons();
                });
            }catch(Exception ex){
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.Invoke(()=>{
                    if(pending!=generation)return;
                    AppLog.Info("Stage background: "+ex.GetType().Name);
                    if(IsLoaded && IsVisible)MessageBox.Show(this,T("图片无法打开，已保留当前背景。","Could not load image. Your background is unchanged."),"Foxdrop");
                });
            }
        }
        void Switch(){pure=!pure;Save();LayoutStage(540);Backdrop();}
        void Buttons(){
            mode.Text=pure?T("经典沉浸","Classic"):T("纯享歌词","Lyrics only");
            photo.Visibility=pure?Visibility.Visible:Visibility.Collapsed;
            reset.Visibility=pure && local!=null?Visibility.Visible:Visibility.Collapsed;
        }
        internal void PreviewMode(bool lyricsOnly){pure=lyricsOnly;ready=false;LayoutStage(0);}
        void LayoutStage(int ms){
            Buttons();
            Move(sleeve,pure?68:186,pure?731:112,pure?.176:1,ms);
            Move(info,pure?164:186,pure?735:589,pure?.77:1,ms);
            Move(transport,pure?640:250,pure?735:766,1,ms);
            width=pure?1464:448;bar.Width=rail.Width=width;Canvas.SetLeft(total,width-96);
            Move(bar,pure?68:186,pure?817:683,1,0);
            Move(lyrics,pure?140:777,pure?98:128,1,ms);
            lyrics.Width=pure?1320:730;
            if(ms>0){Fade(bar,1,470,0);Fade(lyrics,1,560,.08);}
            rows.Clear();lyrics.Children.Clear();current=int.MinValue;
            if(ready && IsLoaded){Wake();Tick();}
        }
        void Cross(Grid target,FrameworkElement next,int ms){
            // Keep the visible blend intact when another cover arrives mid-transition.
            if(target.Children.Count==0){target.Children.Add(next);return;}
            while(target.Children.Count>=4)target.Children.RemoveAt(1);
            target.Children.Add(next);
            Fade(next,1,ms,0,()=>{
                int index=target.Children.IndexOf(next);
                if(index>0)target.Children.RemoveRange(0,index);
            });
        }
        // Read dimensions first. Never turn a tiny thumbnail into a fake HD source.
        static BitmapSource DecodeFull(Stream stream,int limit)
        {
            int w,h;
            {
                // Leave the input open for the actual decode.
                var header=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                w=header.PixelWidth;h=header.PixelHeight;
            }
            if(w<1 || h<1 || (long)w*h>120000000)throw new InvalidDataException();
            stream.Position=0;
            var image=new BitmapImage();
            image.BeginInit();image.StreamSource=stream;
            image.CacheOption=BitmapCacheOption.OnLoad;
            if(Math.Max(w,h)>limit){
                if(w>=h)image.DecodePixelWidth=limit;
                else image.DecodePixelHeight=limit;
            }
            image.EndInit();
            var pixels=new WriteableBitmap(image);pixels.Freeze();return pixels;
        }
        async void UpgradeCover(byte[] bytes,Border card,int request)
        {
            try{
                var full=await Task.Run(()=>{
                    using var input=new MemoryStream(bytes,false);
                    return DecodeFull(input,Math.Clamp(displayWidth,1600,2560));
                });
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.Invoke(()=>{
                    if(request!=artVersion || leaving || song?.Art is not {} thumb)return;
                    original=full;
                    if(full.PixelWidth>thumb.PixelWidth){
                        var detail=new Border{CornerRadius=card.CornerRadius,
                            Background=new ImageBrush(full){Stretch=Stretch.UniformToFill}};
                        card.Child=detail;
                        Fade(detail,1,295,0,()=>{
                            card.Background=detail.Background;card.Child=null;
                        });
                    }
                    if(pure && local==null && (full.PixelWidth>thumb.PixelWidth || !Usable(full)))Backdrop();
                });
            }catch(Exception ex){AppLog.Info("Full cover: "+ex.GetType().Name);}
        }
        bool Usable(BitmapSource picture)=>picture.PixelWidth>=Math.Clamp(displayWidth*.45,640,1080)
            && picture.PixelHeight>=Math.Clamp(displayWidth*.24,360,640);
        void StopLights(){
            StopMotion();lights.Clear();
        }
        void StopMotion(){
            if(!running)return;
            phase.Stop();
            foreach(var axis in lights){
                double value=(double)axis.Shift.GetValue(axis.Axis);
                axis.Shift.BeginAnimation(axis.Axis,null);
                axis.Shift.SetValue(axis.Axis,value);
            }
            running=false;
        }
        void RunLights(){
            bool play=playing && !leaving && IsVisible && IsActive && WindowState!=WindowState.Minimized && lights.Count>0;
            if(play==running)return;
            if(!play){StopMotion();return;}
            running=true;
            var elapsed=phase.Elapsed;
            phase.Start();
            foreach(var axis in lights){
                var wave=new DoubleAnimation(0,axis.Distance,TimeSpan.FromSeconds(axis.Seconds)){
                    BeginTime=-elapsed,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},
                    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
                Timeline.SetDesiredFrameRate(wave,24);
                axis.Shift.BeginAnimation(axis.Axis,wave);
            }
        }
        void Drift(TranslateTransform shift,DependencyProperty axis,double distance,int seconds){
            if(!motion || RenderCapability.Tier==0)return;
            lights.Add(new(shift,axis,distance,seconds));
            var at=phase.Elapsed.TotalSeconds/seconds;
            shift.SetValue(axis,distance*(1-Math.Cos(Math.PI*at))*.5);
        }
        void Backdrop(){
            StopLights();
            var pair=song?.Art==null?AccentPair.Default:song.Palette;
            var sky=new Grid{Background=new SolidColorBrush(Color.FromRgb(14,17,26))};
            var picture=pure?local??original??song?.Art:null;
            bool show=picture!=null && (local!=null || Usable(picture));
            if(show){
                var photoLayer=new Border{Background=new ImageBrush(picture!){Stretch=Stretch.UniformToFill}};
                RenderOptions.SetBitmapScalingMode(photoLayer,BitmapScalingMode.HighQuality);
                sky.Children.Add(photoLayer);
                sky.Children.Add(new Border{Background=new LinearGradientBrush(Color.FromArgb(92,6,8,14),Color.FromArgb(178,5,8,15),90)});
            }
            void Pool(Color color,double x,double y,double dx,double dy,double alpha,int seconds){
                var shift=new TranslateTransform();
                var light=new RadialGradientBrush(color,Color.FromArgb(0,color.R,color.G,color.B)){
                    Center=new Point(x,y),GradientOrigin=new Point(x,y),RadiusX=.70,RadiusY=.98,RelativeTransform=shift};
                sky.Children.Add(new Border{Background=light,Opacity=alpha});
                Drift(shift,TranslateTransform.XProperty,dx,seconds);
                Drift(shift,TranslateTransform.YProperty,dy,seconds+4);
            }
            Pool(pair.Accent,.10,.08,.48,.50,show?.24:.65,13);
            Pool(pair.Secondary,.91,.92,-.37,-.66,show?.19:.46,17);
            Pool(pair.Accent,.76,.05,-.62,.78,show?.09:.26,22);
            sky.Children.Add(new Border{Background=new LinearGradientBrush(Color.FromArgb(0,7,10,18),
                Color.FromArgb(show?(byte)80:(byte)98,7,10,18),pure?90:0)});
            RunLights();
            Cross(skies,sky,950);
        }
        void Record(TrackInfo? next){
            bool changed=song?.Identity!=next?.Identity;
            if(ready && changed){
                var ghost=new Canvas{Width=460,Height=92,RenderTransform=info.RenderTransform.CloneCurrentValue(),IsHitTestVisible=false};
                Label(ghost,title.Text,0,0,32,1,true).Width=450;
                Label(ghost,artist.Text,1,50,22,.72).Width=450;
                scene.Children.Add(ghost);
                Move(ghost,pure?164:186,pure?719:569,pure?.77:1,300);
                Fade(ghost,0,220,info.Opacity,()=>scene.Children.Remove(ghost));
            }
            song=next;
            original=null;
            int version=++artVersion;
            title.Text=next?.Title??T("未在播放","Nothing playing");
            artist.Text=next?.Artist??"Foxdrop";
            var card=new Border{CornerRadius=new(26),Background=next?.Art is {} art?
                new ImageBrush(art){Stretch=Stretch.UniformToFill}:new LinearGradientBrush(Color.FromRgb(80,113,127),Color.FromRgb(23,29,42),60),
                BorderThickness=new Thickness(1),BorderBrush=White(.14)};
            if(next?.Art==null)card.Child=new TextBlock{Text="♫",FontSize=124,Foreground=White(.68),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            if(changed && motion){
                card.RenderTransformOrigin=new Point(.5,.5);
                var zoom=new ScaleTransform(1.055,1.055);card.RenderTransform=zoom;
                Animate(zoom,ScaleTransform.ScaleXProperty,1,740);
                Animate(zoom,ScaleTransform.ScaleYProperty,1,740);
                sleeve.Clip=new RectangleGeometry(new Rect(0,0,448,448),26,26);
            }
            RenderOptions.SetBitmapScalingMode(card,BitmapScalingMode.HighQuality);
            Cross(sleeve,card,580);
            if(next?.Art is {} thumb && host._media.StageSource(thumb) is {} encoded)
                UpgradeCover(encoded,card,version);
            Backdrop();
            if(changed){
                Move(info,pure?164:186,pure?752:607,pure?.77:1,0);
                Move(info,pure?164:186,pure?735:589,pure?.77:1,500);
                Fade(info,1,500,0);
            }
        }
        void Tick(){
            if(host._track==null && song!=null){
                if(missingSince==0)missingSince=Environment.TickCount64;
                if(Environment.TickCount64-missingSince<650)return;
            }else missingSince=0;
            var pos=host._timeline is {} timeline?MediaService.EffectiveSeconds(timeline,host._playback,DateTimeOffset.UtcNow):0;
            Present(host._track,host._lyricsDocument,host.PositionForLyrics(),pos,host.CurrentTrackDuration(),host._playback.IsPlaying);
            if(!quiet && !choosing && !bar.IsMouseCaptured && Environment.TickCount64-lastInput>3400){
                quiet=true;tools.IsHitTestVisible=false;Fade(tools,0,550);Cursor=Cursors.None;
            }
        }
        internal void Present(TrackInfo? track,LyricsDocument? doc,double at,double pos,double length,bool playing){
            this.playing=playing;
            RunLights();
            if(!ready || track!=song){
                bar.ReleaseMouseCapture();Record(track);ready=true;
                current=int.MinValue;
            }
            duration=length;
            if(bar.IsMouseCaptured && (length<=0 || !host.InteractiveTimeline))bar.ReleaseMouseCapture();
            bar.IsEnabled=length>0 && host.InteractiveTimeline;
            bar.Cursor=bar.IsEnabled?Cursors.Hand:Cursors.Arrow;
            if(!bar.IsMouseCaptured && !quiet)Progress(pos,playing);
            play.Text=playing?"\uE769":"\uE768";
            int line=doc is {Lines.Count:>0}?Math.Max(0,doc.SnapshotAt(at).Index):-1;
            if(current==line && document==doc && (line>=0 || wasLoading==host._lyricsLoading))return;
            wasLoading=host._lyricsLoading;
            bool forward=document==doc && current>=0 && Math.Abs(line-current)==1;
            int prior=current;
            document=doc;current=line;
            int ms=forward?470:340;
            if(doc!=null && line>=0 && line+1<doc.Lines.Count)
                ms=(int)Math.Clamp((doc.Lines[line+1].Time.TotalSeconds-at)*720,135,ms);
            foreach(var kv in rows.ToArray()){
                if(forward && Math.Abs(kv.Key-line)<=(pure?2:3))continue;
                rows.Remove(kv.Key);
                var gone=kv.Value;gone.IsHitTestVisible=false;
                Fade(gone,0,forward?180:130,null,()=>lyrics.Children.Remove(gone));
            }
            int radius=pure?2:3;
            double stride=pure?122:93;
            for(int d=-radius;d<=radius;d++){
                int i=line+d;
                if(line<0?d!=0:i<0 || i>=doc!.Lines.Count)continue;
                if(!rows.TryGetValue(i,out var b)){
                    string text=line>=0?doc!.Lines[i].Text:doc?.Instrumental==true?T("纯音乐，请欣赏","Instrumental"):
                        host._lyricsLoading?T("正在加载歌词…","Loading lyrics…"):T("暂无歌词","No lyrics available");
                    b=new TextBlock{Text=text,FontSize=pure?56:44,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,
                        TextAlignment=pure?TextAlignment.Center:TextAlignment.Left,TextWrapping=TextWrapping.Wrap,
                        TextTrimming=TextTrimming.CharacterEllipsis,LineHeight=pure?67:51,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                        MaxHeight=pure?134:102,VerticalAlignment=VerticalAlignment.Center,Opacity=0,
                        RenderTransformOrigin=new Point(pure?.5:0,.5)};
                    b.Measure(new Size(lyrics.Width,double.PositiveInfinity));
                    if(b.DesiredSize.Height>b.LineHeight+1){b.FontSize*=.78;b.LineHeight*=.79;b.MaxHeight=b.LineHeight*2;}
                    if(line>=0 && doc!.IsSynced && host.InteractiveTimeline){
                        double time=doc.Lines[i].Time.TotalSeconds;
                        b.Cursor=Cursors.Hand;
                        b.MouseLeftButtonUp+=(_,_)=>{if(duration>0 && host.InteractiveTimeline)Seek(time/duration);};
                    }
                    lyrics.Children.Add(b);rows[i]=b;
                    Move(b,0,(d+(forward?line-prior:0))*stride,.84,0);
                }
                var dist=Math.Abs(d);
                Move(b,0,d*stride,d==0?1:.84,ms);
                Fade(b,dist switch{0=>1,1=>.57,2=>.31,_=>.14},ms);
            }
        }
    }
}
