using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Input;
using Lume.Services;
using Lume.Interop;
using Screen=System.Windows.Forms.Screen;
namespace Lume;
public partial class MainWindow
{
    Window? quick;
    internal static int VerticalSide(double left,double right,double above,double below,double need)
        =>Math.Max(left,right)>=need||Math.Max(above,below)<195?0:above>below?-1:1;
    bool TryVertical(){
        if(!_settings.FourWays||!CoverGroup.IsLoaded||_fold<.999)return false;
        if(quick!=null)return true;
        var point=CoverGroup.PointToScreen(new Point(CoverGroup.ActualWidth/2,CoverGroup.ActualHeight/2));
        var dpi=VisualTreeHelper.GetDpi(this);
        var area=Screen.FromHandle(_hwnd).WorkingArea;
        int dir=VerticalSide((point.X-area.Left)/dpi.DpiScaleX,(area.Right-point.X)/dpi.DpiScaleX,
            (point.Y-area.Top)/dpi.DpiScaleY,(area.Bottom-point.Y)/dpi.DpiScaleY,(GlassWidth-CoverGroup.Width*.5)*Zoom);
        if(dir==0)return false;
        QuickPanel(false,false,dir);return true;
    }
    internal void QuickPanel(bool radial,bool tray,int dir=0){
        if(quick!=null){quick.Close();return;}
        var dpi=VisualTreeHelper.GetDpi(this);
        var cursor=System.Windows.Forms.Cursor.Position;
        var pt=tray?new Point(cursor.X,cursor.Y):CoverGroup.PointToScreen(new Point(CoverGroup.ActualWidth/2,CoverGroup.ActualHeight/2));
        var work=Screen.FromPoint(new System.Drawing.Point((int)pt.X,(int)pt.Y)).WorkingArea;
        double w=radial?208:dir==0?276:158,h=radial?208:dir==0?140:154;
        var canvas=new Canvas();
        var chrome=new Border{Background=new SolidColorBrush(Color.FromArgb(194,20,25,35)),BorderBrush=new SolidColorBrush(Color.FromArgb(62,255,255,255)),
            BorderThickness=new Thickness(.8),CornerRadius=new CornerRadius(radial?104:26),Child=canvas};
        var popup=quick=new Window{Width=w,Height=h,Topmost=true,ShowInTaskbar=false,ShowActivated=false,AllowsTransparency=true,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent,Content=chrome};
        popup.Left=Math.Clamp(pt.X/dpi.DpiScaleX-w/2,work.Left/dpi.DpiScaleX,Math.Max(work.Left/dpi.DpiScaleX,work.Right/dpi.DpiScaleX-w));
        double y=pt.Y/dpi.DpiScaleY;
        popup.Top=Math.Clamp(y+(radial?-h/2:dir>0?18:-h-18),work.Top/dpi.DpiScaleY,Math.Max(work.Top/dpi.DpiScaleY,work.Bottom/dpi.DpiScaleY-h));
        void Add(FrameworkElement item,double x,double top){Canvas.SetLeft(item,x);Canvas.SetTop(item,top);canvas.Children.Add(item);}
        void ButtonAt(string title,double x,double top,double width,Action action,bool close=false){
            var item=new Border{Width=width,Height=34,CornerRadius=new CornerRadius(17),Background=Brushes.Transparent,Cursor=Cursors.Hand,
                Child=new TextBlock{Text=title,FontSize=13,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            var wash=new SolidColorBrush(Colors.Transparent);item.Background=wash;
            void Set(Color c)=>wash.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(c,TimeSpan.FromMilliseconds(_motionEnabled?150:0)));
            item.MouseEnter+=(_,_)=>Set(Color.FromArgb(50,255,255,255));
            item.MouseLeave+=(_,_)=>Set(Colors.Transparent);
            item.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;if(close)popup.Close();action();};
            Add(item,x-width/2,top);
        }
        if(!radial){
            Add(new TextBlock{Text=_track?.Title??"Foxdrop",Foreground=Brushes.White,FontSize=14,FontWeight=FontWeights.SemiBold,
                Width=w-26,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis},12,18);
        }
        double gap=radial?68:dir==0?75:46;
        double center=w*.5-1;
        double row=radial?86:dir==0?48:57;
        ButtonAt("◀",center-gap,row,42,()=>RunTransport(1));
        ButtonAt("▶Ⅱ",center,row,46,()=>RunTransport(0));
        ButtonAt("▶",center+gap,row,42,()=>RunTransport(2));
        ButtonAt(Ui.T("设置"),radial?center:w*.27,radial?19:h-47,60,OpenSettings,true);
        ButtonAt(tray?Ui.T("显示 / 隐藏"):_discMode?Ui.T("展开"):Ui.T("收起"),radial?center:w*.72,radial?151:h-47,tray?95:60,
            ()=>{if(tray)ToggleVisibilityFromTray();else SetDiscMode(!_discMode);},true);
        var material=new NativeAcrylicBackdrop();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
        long last=Environment.TickCount64;
        timer.Tick+=(_,_)=>{
            if(popup.IsMouseOver||(!tray&&CoverGroup.IsMouseOver)){last=Environment.TickCount64;return;}
            if(Environment.TickCount64-last>(tray?3200:650))popup.Close();
        };
        popup.Closed+=(_,_)=>{timer.Stop();material.Dispose();quick=null;};
        popup.Show();
        IntPtr handle=new WindowInteropHelper(popup).Handle;
        if(material.ReadyForTest&&NativeMethods.GetWindowRect(handle,out var bounds)){
            var scale=VisualTreeHelper.GetDpi(popup).DpiScaleX;
            material.SetMaterial(18,.86,0,false,scale);
            material.Place(bounds.Left,bounds.Top,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top,radial?104:26,scale);
            material.PlaceBelow(handle);
        }
        if(_motionEnabled&&!_settings.PowerLimited){
            var scale=new ScaleTransform();
            chrome.RenderTransform=scale;chrome.RenderTransformOrigin=new Point(.5,radial?.5:dir>0?0:1);
            var rise=new DoubleAnimation(.78,1,TimeSpan.FromMilliseconds(340)){EasingFunction=new BackEase{Amplitude=.42,EasingMode=EasingMode.EaseOut}};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,rise);scale.BeginAnimation(ScaleTransform.ScaleYProperty,rise);
            chrome.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(170)));
        }
        timer.Start();
    }
}
