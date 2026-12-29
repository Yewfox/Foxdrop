using System.Windows;
using System.Windows.Media;
using Lume.Services;

namespace Lume.Controls;

// A small player indicator in the artist row, entirely outside the record.
public sealed class BeatVisual : FrameworkElement
{

    readonly double[] bands=new double[BeatSpectrum.Bands];
    readonly double[] painted=new double[BeatSpectrum.Bands];
    double paintedPulse;
    readonly SolidColorBrush ink=new(Colors.White);
    readonly Pen pen;
    int style;
    double envelope;
    internal double Pulse {get;private set;}
    public BeatVisual()
    {
        pen=new Pen(ink,1.7){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
    }
    internal void Reset(){Array.Clear(bands);Opacity=Pulse=envelope=0;}
    internal void Update(float[] sample,double transient,int mode,Color accent,Color text,double dt,double gain,double compact)
    {

        double attack=1-Math.Exp(-dt/19),decay=1-Math.Exp(-dt/85);
        double energy=0;
        // Gain controls the range of the motion, not where it clips.
        double range=Math.Sqrt(gain/2.5);
        for(int i=0;i<bands.Length;i++)
        {
            double target=range*Math.Tanh(1.52*sample[i]);
            bands[i]+=(target-bands[i])*(target>bands[i]?attack:decay);
            energy=Math.Max(energy,bands[i]);
        }
        double hit=range*transient;
        envelope+=(hit-envelope)*(hit>envelope?attack:decay);
        Pulse=envelope*.85+.15*bands[0];
        bool changed=style!=mode || Opacity==0 || (mode==0 && Math.Abs(Pulse-paintedPulse)>.009);
        for(int i=0;!changed && i<(mode==0?2:7);i++)
            changed=Math.Abs(bands[i]-painted[i])>.009;
        style=mode;
        var color=Color.FromRgb((byte)(text.R*.78+accent.R*.22),(byte)(text.G*.78+accent.G*.22),
            (byte)(text.B*.78+accent.B*.22));
        if(ink.Color!=color)ink.Color=color;
        double opacity=Math.Min(.96,energy*5)*(1-Math.Clamp(compact*2.3,0,1));
        if(opacity<.01){if(Opacity!=0)Opacity=0;return;}
        if(Math.Abs(Opacity-opacity)>.003)Opacity=opacity;
        if(changed)InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if(ActualWidth<8 || Opacity<.01)return;
        bands.CopyTo(painted,0);
        paintedPulse=Pulse;
        double mid=ActualHeight*.5;
        if(style==0)
        {
            // Three nested soft taps share the same detected transient.
            for(int i=-1;i<=1;i++)
            {
                double energy=i==0?Pulse:bands[i<0?0:1]*.48;
                double r=1.5+energy*1.5;
                dc.DrawRoundedRectangle(ink,null,new Rect(ActualWidth*.5+i*7-r,mid-r-energy*3,
                    r*2,2*(r+energy*3)),r,r);
            }
            return;
        }
        double step=(ActualWidth-4)/6;
        if(style==2)
        {
            for(int i=0;i<7;i++)
            {
                double h=1.1+bands[i]*(mid-1.3);
                dc.DrawRoundedRectangle(ink,null,new Rect(2+step*i-1.24,mid-h,2.48,2*h),1.24,1.24);
            }
            return;
        }
        var curve=new StreamGeometry();
        using(var g=curve.Open())
        {
            g.BeginFigure(new Point(1,mid),false,false);
            double dx=(ActualWidth-2)/8,last=mid;
            for(int i=0;i<8;i++)
            {
                double y=i==7?mid:mid+(i%2==0?-1:1)*bands[i]*(mid-1);
                double x=1+i*dx;
                g.BezierTo(new Point(x+dx*.48,last),new Point(x+dx*.52,y),new Point(x+dx,y),true,true);
                last=y;
            }
        }
        curve.Freeze();
        dc.DrawGeometry(null,pen,curve);
    }
}
