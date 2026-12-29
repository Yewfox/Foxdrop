using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lume.Interop;
using Lume.Services;

namespace Lume;

internal sealed class LyricFlyout : Window
{
    private readonly TextBlock[] _rows=new TextBlock[3];
    private readonly ImageBrush _art=new(){Stretch=Stretch.UniformToFill};
    private readonly Border _surface;
    private readonly ScaleTransform _scale=new();
    private NativeAcrylicBackdrop? _glass;
    private IntPtr _handle;
    private bool _open;
    private double _reveal;
    private bool _motion;
    private int _x,_y,_w,_h;
    public LyricFlyout()
    {
        WindowStyle=WindowStyle.None;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        ShowActivated=false;
        ShowInTaskbar=false;
        Topmost=true;
        ResizeMode=ResizeMode.NoResize;
        IsHitTestVisible=false;
        Width=420; Height=132;
        var grid=new Grid{Margin=new Thickness(15)};
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(100)});
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border{Background=_art,CornerRadius=new CornerRadius(14),Width=84,Height=84,HorizontalAlignment=HorizontalAlignment.Left});
        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        Grid.SetColumn(stack,1);grid.Children.Add(stack);
        for(int i=0;i<3;i++)
        {
            _rows[i]=new TextBlock{FontSize=i==1?17:13,Foreground=Brushes.White,Opacity=i==1?1:.65,
                FontWeight=i==1?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(0,4,0,4),
                TextTrimming=TextTrimming.CharacterEllipsis,Height=i==1?26:20};
            stack.Children.Add(_rows[i]);
        }
        _surface=new Border{CornerRadius=new CornerRadius(26),Background=new SolidColorBrush(Color.FromArgb(70,12,20,32)),
            BorderBrush=new SolidColorBrush(Color.FromArgb(50,255,255,255)),BorderThickness=new Thickness(1),Child=grid,
            RenderTransform=_scale,RenderTransformOrigin=new Point(.5,1)};
        Content=_surface;
        SourceInitialized+=(_,_)=>{
            _handle=new WindowInteropHelper(this).Handle;
            NativeMethods.MakeClickThrough(_handle);
            _glass=new NativeAcrylicBackdrop();
        };
        Closed+=(_,_)=>{if(Tag is CancellationTokenSource c)c.Cancel();Tag=null;_glass?.Dispose();};
    }
    public bool ContainsPixel(int x,int y)=>_open && x>=_x && x<_x+_w && y>=_y && y<=_y+_h+18;
    public void Present(LyricsDocument doc,int index,ImageSource? art,int cx,int top,bool motion)
    {
        for(int i=0;i<3;i++)
        {
            int n=index+i-1;
            string text=n>=0 && n<doc.Lines.Count?doc.Lines[n].Text:i==1?"♪":"";
            if(_rows[i].Text!=text) _rows[i].Text=text;
        }
        if(!ReferenceEquals(_art.ImageSource,art)) _art.ImageSource=art;
        var dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
        int w=(int)Math.Round(Width*dpi), h=(int)Math.Round(Height*dpi);
        int x=Math.Clamp(cx-w/2,8,Math.Max(8,NativeMethods.GetSystemMetrics(0)-w-8));
        int y=top-h-8;
        if(_open && x==_x && y==_y) return;
        _x=x;_y=y;_w=w;_h=h;
        Left=x/dpi;Top=y/dpi;
        if(!IsVisible){ Opacity=0; Show(); }
        _motion=motion;
        _open=true;
        Reveal(true);
    }
    private void Reveal(bool show)
    {
        if(Tag is CancellationTokenSource prior) prior.Cancel();
        Tag=null;
        double from=_reveal;
        double target=show?1:0;
        var dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
        int duration=show?280:170;
        void Draw(double elapsed)
        {
            double t=Math.Clamp(elapsed/duration,0,1);
            double k=_reveal=from+(target-from)*(1-Math.Pow(1-t,3));
            if(!show && t>=1){_glass?.Hide();Hide();return;}
            _scale.ScaleX=.88+.12*k;
            _scale.ScaleY=.45+.55*k;
            Opacity=k;
            int w=(int)Math.Round(_w*_scale.ScaleX),h=(int)Math.Round(_h*_scale.ScaleY);
            _glass?.SetMaterial(25*k,1,0,false,dpi,false,1,1-.34*k);
            _glass?.Place(_x+(_w-w)/2,_y+_h-h,w,h,26,dpi);
            _glass?.PlaceBelow(_handle);
            if(t==0 || t>=1) _glass?.PlaceBelow(_handle);
        }
        if(!_motion){Draw(duration);return;}
        Draw(0);
        var c=new CancellationTokenSource();
        Tag=c;
        _=FrameClock.RunAsync(this,c,duration,90,Draw);
    }
    public void Dismiss()
    {
        if(!_open)return;
        _open=false;
        Reveal(false);
    }
}
