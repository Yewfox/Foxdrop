using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lume.Controls;
using Lume.Services;

namespace Lume;

internal sealed partial class DesktopLyricWindow
{
    private double _home=double.NaN,_target;
    private long _nextAvoid;
    private bool _moving;
    private readonly List<TextBlock> _neighbors=new();
    private double _pitch;
    private int _above;

    private Rect WorkArea()
    {
        if(_hwnd==IntPtr.Zero)return SystemParameters.WorkArea;
        var r=System.Windows.Forms.Screen.FromHandle(_hwnd).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        return new Rect(r.X/dpi.DpiScaleX,r.Y/dpi.DpiScaleY,r.Width/dpi.DpiScaleX,r.Height/dpi.DpiScaleY);
    }
    bool _avoiding;
    double _avoidTick,_avoidY;
    int _avoidSide;
    private void StopAvoid()
    {
        if(_avoiding)FrameClock.Remove(FollowPlayer);
        _avoiding=false;
        _nextAvoid=0;
    }
    private void FollowPlayer(double now)
    {
        if(!_avoiding)return;
        double dt=Math.Clamp(now-_avoidTick,1,64);
        if(dt<1000d/Math.Clamp(_settings.LyricFps,30,90)-.6)return;
        _avoidTick=now;
        _avoidY+=(_target-_avoidY)*(1-Math.Exp(-dt/56));
        if(!IsVisible || Math.Abs(_avoidY-_target)<.55)
        {
            Top=_target;
            StopAvoid();
            _probe.Invalidate();
        }
        else if(Math.Abs(Top-_avoidY)>.45)Top=_avoidY;
    }
    private void Avoid(MainWindow player)
    {
        double dest=_home;
        if(_settings.AvoidPlayer && player.IsVisible && player.GlassHost.IsLoaded)
        {
            var clip=player.GlassClipGeometry.Rect;
            var dpi=VisualTreeHelper.GetDpi(this);
            var a=player.GlassHost.PointToScreen(clip.TopLeft);
            var b=player.GlassHost.PointToScreen(clip.BottomRight);
            var bounds=new Rect(a.X/dpi.DpiScaleX,a.Y/dpi.DpiScaleY,
                Math.Abs(b.X-a.X)/dpi.DpiScaleX,Math.Abs(b.Y-a.Y)/dpi.DpiScaleY);
            bounds.Inflate(12,12);
            if(bounds.IntersectsWith(new Rect(Left,_home,Width,Height)))
            {
                var work=WorkArea();
                double up=bounds.Top-Height,down=bounds.Bottom;
                // Prefer the current side until there is no more room on it.
                bool above=down+Height>work.Bottom || (up>=work.Top &&
                    (_avoidSide<0 || (_avoidSide==0 && _home-up<down-_home)));
                _avoidSide=above?-1:1;
                dest=Math.Clamp(above?up:down,work.Top,Math.Max(work.Top,work.Bottom-Height));
            }
        }
        if(dest==_home)_avoidSide=0;
        if(Math.Abs(_target-dest)<.5)return;
        _target=dest;
        if(!IsVisible || !_motion || _settings.PowerLimited)
        {
            StopAvoid();Top=dest;_probe.Invalidate();return;
        }
        if(_avoiding)return;
        _avoidY=Top;
        _avoidTick=0;
        _avoiding=true;
        FrameClock.Add(FollowPlayer);
    }
    private void ConfigureRows()
    {
        foreach(var label in _neighbors)label.Visibility=Visibility.Collapsed;
        if(!_settings.RollingLines)return;
        _next.Visibility=Visibility.Collapsed;
        int rows=_settings.VisibleRows;
        _above=(rows-1)/2;
        _pitch=_line.Height+_settings.DesktopGap;
        Height=6+_line.Height+(rows-1)*_pitch;
        Canvas.SetTop(_line,3+_above*_pitch);
        if(rows==1)return;
        while(_neighbors.Count<rows)
        {
            var label=new TextBlock{Foreground=_ink,TextAlignment=TextAlignment.Center,
                FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,
                RenderTransformOrigin=new Point(.5,.5),IsHitTestVisible=false};
            TextOptions.SetTextHintingMode(label,TextHintingMode.Animated);
            _neighbors.Add(label);
            _canvas.Children.Insert(0,label);
        }
    }
    private void ScrollRows(LyricsDocument doc,string current,bool animate)
    {
        if(_line.Tag is CancellationTokenSource previous)previous.Cancel();
        _line.Tag=null;
        string prior=_line.Text;
        _old.Opacity=0;
        _old.TextEffects=null;
        _line.Text=current;
        _line.RenderTransformOrigin=new Point(.5,.5);
        int last=_settings.VisibleRows-1-_above;
        int used=0;
        double y=Canvas.GetTop(_line);
        int ms=(int)Math.Clamp(LyricFlow.LineDuration(doc,_index)*.38,110,420);
        var layers=new List<(TextBlock label,MatrixTransform matrix,int row)>();
        for(int row=-_above-1;row<=last;row++)
        {
            var label=row==0?_line:_neighbors[used++];
            int index=_index+row;
            if(row!=0)
            {
                bool visible=index>=0 && index<doc.Lines.Count && (animate || row>=-_above);
                label.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
                if(!visible)continue;
                label.FontFamily=_line.FontFamily;
                label.FontSize=_line.FontSize;
                label.Width=Width-16;
                label.Height=_line.Height;
                label.Text=animate && row==-1 && _above==0?prior:doc.Lines[index].Text;
                label.Effect=_settings.FocusDepth && !_settings.PowerLimited && label!=_line?SoftFocus:_line.Effect;
                LyricFlow.PreviewSpacing(label,_settings.DesktopSpacing);
                Canvas.SetLeft(label,8);
                Canvas.SetTop(label,y+row*_pitch);
            }
            var matrix=new MatrixTransform();
            label.RenderTransform=matrix;
            layers.Add((label,matrix,row));
        }
        void Frame(double elapsed)
        {
            double t=Math.Clamp(elapsed/ms,0,1);
            double remain=1-t*t*t*(10+t*(-15+6*t));
            foreach(var (label,matrix,row) in layers)
            {
                double distance=Math.Abs(row+remain);
                double scale=1-.22*Math.Min(1,distance)-.085*Math.Max(0,distance-1);
                matrix.Matrix=new Matrix(scale,0,0,scale,0,_pitch*remain);
                double edge=row==last?1-remain:row<-_above?remain:1;
                label.Opacity=edge*Math.Exp(-.31*distance);
                if(t>=1 && row<-_above)label.Visibility=Visibility.Collapsed;
            }
        }
        if(!animate && current!=LyricFlow.Dots){Frame(ms);return;}
        if(!animate)
        {
            Frame(ms);
            if(!_motion || !IsVisible || _settings.PowerLimited)return;
            var fade=new CancellationTokenSource();
            _line.Tag=fade;
            _line.Opacity=0;
            _=FrameClock.RunAsync(_line,fade,180,_settings.LyricFps,elapsed=>{
                double t=Math.Clamp(elapsed/180,0,1);
                _line.Opacity=t*t*(3-2*t);
            });
            return;
        }
        var cancel=new CancellationTokenSource();
        _line.Tag=cancel;
        Frame(0);
        _=FrameClock.RunAsync(_line,cancel,ms,_settings.LyricFps,Frame);
    }
}
