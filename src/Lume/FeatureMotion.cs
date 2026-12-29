using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Lume.Services;
using Lume.Interop;
namespace Lume;
public partial class MainWindow{
    Window? ribbon;
    Border? ribbonFill;
    TextBlock? ribbonTitle;
    Button? ribbonPlay;
    bool ribbonOpen;
    static DoubleAnimation Soft(double value,int ms)=>new(value,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
    void UpdateRibbon(){
        if(!_settings.StudioRibbon){ribbon?.Close();ribbon=null;return;}
        if(!_playback.HasSession||_track==null||meetingHidden||_hiddenToTray||_resting||_exiting){ribbon?.Hide();return;}
        if(ribbon==null){
            ribbonOpen=false;
            var body=new Border{Background=new SolidColorBrush(Color.FromArgb(239,20,31,34)),CornerRadius=new CornerRadius(0,0,15,15),ClipToBounds=true};
            var root=new Grid();body.Child=root;
            var controls=new DockPanel{Height=39,Margin=new Thickness(14,1,10,4),Opacity=0};
            var win=new Window{Width=330,Height=5,WindowStyle=WindowStyle.None,ShowInTaskbar=false,Topmost=true,ShowActivated=false,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,Content=body};
            ribbon=win;
            Button Key(string label,string hint,RoutedEventHandler handler){
                var b=new Button{Content=label,Width=36,ToolTip=hint,Foreground=Brushes.White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Cursor=Cursors.Hand,FontSize=16};
                b.Click+=handler;DockPanel.SetDock(b,Dock.Right);controls.Children.Add(b);return b;
            }
            Key("›|",Ui.T("下一首"),NextButton_Click);ribbonPlay=Key("▶",Ui.T("播放或暂停"),PlayButton_Click);Key("|‹",Ui.T("上一首"),PrevButton_Click);
            ribbonTitle=new TextBlock{VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Brushes.White,FontSize=13};controls.Children.Add(ribbonTitle);root.Children.Add(controls);
            ribbonFill=new Border{VerticalAlignment=VerticalAlignment.Bottom,Height=3,HorizontalAlignment=HorizontalAlignment.Left,Background=Brushes.Aquamarine};
            root.Children.Add(ribbonFill);
            void Expand(bool open){
                ribbonOpen=open;
                int ms=_settings.PowerLimited||!_motionEnabled?0:open?320:380;
                win.BeginAnimation(HeightProperty,Soft(open?46:5,ms));
                controls.BeginAnimation(OpacityProperty,Soft(open?1:0,ms));
            }
            win.MouseEnter+=(_,_)=>Expand(true);win.MouseLeave+=(_,_)=>Expand(false);
        }
        if(!ribbon.IsVisible){
            var work=SystemParameters.WorkArea;ribbon.Left=work.Left+(work.Width-ribbon.Width)/2;ribbon.Top=work.Top;ribbon.Show();
        }
        if(ribbonOpen){ribbonTitle!.Text=_track.Title+"   "+_track.Artist;ribbonPlay!.Content=_playback.IsPlaying?"Ⅱ":"▶";}
        double progress=ProgressBar.DurationSeconds>0?ProgressBar.PositionSeconds/ProgressBar.DurationSeconds:0;
        ribbonFill!.Width=Math.Clamp(progress,0,1)*ribbon.Width;
    }
    bool? lastAura;
    TrackInfo? auraTrack;
    void RefreshAura(){
        bool light=_settings.StudioCoverLight&&_track?.Art!=null;
        bool alive=light&&_playback.IsPlaying&&_motionEnabled&&!_settings.PowerLimited&&IsVisible&&!_resting&&!_covered&&!_tucked;
        if(lastAura==alive&&auraTrack==(light?_track:null)&&light==(GlowFlow.Background!=null)&&plugin==null)return;
        lastAura=alive;auraTrack=_track;
        GlowFlow.BeginAnimation(OpacityProperty,null);GlowFlow.Opacity=0;GlowFlow.Background=null;
        if(!light){auraTrack=null;
            if(_settings.StudioExtensions&&plugin?.Tint is int rgb){GlowFlow.Background=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));GlowFlow.Opacity=.16;}
            return;
        }
        Color a=_track!.Palette.Accent,b=_track.Palette.Secondary;
        try{
            var art=_track.Art!;
            var tiny=new FormatConvertedBitmap(new TransformedBitmap(art,new ScaleTransform(8d/art.PixelWidth,8d/art.PixelHeight)),PixelFormats.Bgra32,null,0);
            byte[] pix=new byte[tiny.PixelWidth*tiny.PixelHeight*4];tiny.CopyPixels(pix,tiny.PixelWidth*4,0);
            Color Mean(bool left){
                int r=0,g=0,blue=0,n=0;
                for(int j=0;j<pix.Length;j+=4)if((j/4%tiny.PixelWidth<tiny.PixelWidth/2)==left){r+=pix[j+2];g+=pix[j+1];blue+=pix[j];n++;}
                return Color.FromRgb((byte)(r/n),(byte)(g/n),(byte)(blue/n));
            }
            a=Mean(true);b=Mean(false);
        }catch{}
        var brush=new LinearGradientBrush(a,b,15);
        GlowFlow.Background=brush;GlowFlow.Opacity=.19;
        if(alive){
            var motion=new PointAnimation(new Point(.02,.23),new Point(.62,.87),TimeSpan.FromSeconds(7)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
            Timeline.SetDesiredFrameRate(motion,24);brush.BeginAnimation(LinearGradientBrush.StartPointProperty,motion);
        }
    }
    Border? metadataPanel;
    void FlipMetadata(object sender,MouseButtonEventArgs e){
        if(metadataPanel!=null){CloseMetadata();e.Handled=true;return;}
        if(!_settings.StudioFlip||e.ClickCount!=2||_track==null||_fold>.01)return;
        var cursor=e.GetPosition(TrackPanel);
        if(cursor.X<Canvas.GetLeft(TitleText)||cursor.X>Canvas.GetLeft(TitleText)+TitleText.Width||cursor.Y>Canvas.GetTop(TitleText)+25)return;
        e.Handled=true;
        var t=_track;
        string album=string.IsNullOrWhiteSpace(t.Album)?t.Title:t.Album;
        string app=System.IO.Path.GetFileNameWithoutExtension(t.SourceApp);
        if(plugin?.Year is int year&&plugin.Matches(t))app+=" · "+year;else if(MediaService.KnownYear(t) is int releaseYear)app+=" · "+releaseYear;
        var transform=new ScaleTransform(1,.05);
        var label=new TextBlock{Text=album+"\n"+t.Artist+"   ·   "+PlaybackTime.FormatTime(ProgressBar.DurationSeconds)+"   ·   "+app,TextAlignment=TextAlignment.Center,Foreground=Brushes.White,FontSize=13,LineHeight=21,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        var overlay=new Border{Background=new SolidColorBrush(Color.FromArgb(244,21,36,39)),Padding=new Thickness(18,0,18,0),Child=label,RenderTransformOrigin=new Point(.5,.5),RenderTransform=transform};
        metadataPanel=overlay;GlassClipRoot.Children.Add(overlay);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty,Soft(1,_motionEnabled&&!_settings.PowerLimited?290:0));
        _=Expire();
        async Task Expire(){await Task.Delay(4300);if(metadataPanel==overlay)CloseMetadata();}
    }
    void CloseMetadata(){if(metadataPanel!=null)GlassClipRoot.Children.Remove(metadataPanel);metadataPanel=null;}
    double swipeAmount;
    bool swiping;
    bool TrySwipe(Point start,Point p){
        if(!_settings.StudioSwipe||_discMode||scratch)return false;
        if(!swiping){
            if(Math.Abs(p.X-start.X)<3||Math.Abs(p.X-start.X)<Math.Abs(p.Y-start.Y)*1.35)return false;
            _hold.Stop();EndPointerSession();swiping=true;Mouse.Capture(CoverGroup);
            swipeAngle=DiscRotation.Angle;DiscRotation.BeginAnimation(RotateTransform.AngleProperty,null);
        }
        swipeAmount=p.X-start.X;DiscRotation.Angle=swipeAngle+Math.Clamp(swipeAmount,-110,110)*1.4;
        return true;
    }
    double swipeAngle;
    void EndSwipe(bool commit){
        if(!swiping)return;
        swiping=false;pressed=null;if(Mouse.Captured==CoverGroup)Mouse.Capture(null);
        _spinRate=-1;_spinning=false;UpdateSpin(_playback.IsPlaying);
        if(commit&&Math.Abs(swipeAmount)>=32){
            if(swipeAmount<0)NextButton_Click(this,new RoutedEventArgs());else PrevButton_Click(this,new RoutedEventArgs());
        }
        swipeAmount=0;
    }
}
