using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Lume.Services;

namespace Lume.Controls;

// An angular light field moves over stationary concentric cuts. No layout work per frame.
internal sealed class RecordReflection
{
    readonly ScaleTransform width=new(1,1,.5,.5);
    readonly TranslateTransform offset=new();
    (int style,bool twin,Color color,int amount)? key;
    BitmapSource? cover;
    double luminance=.5,level,spread,hover,velocity,phase,travel=1,previous;
    bool? grooves;
    static readonly Brush smooth=Mask(false),etched=Mask(true);
    static Brush Mask(bool texture){
        var b=new RadialGradientBrush();
        for(int i=0;i<=144;i++){
            double r=i/144d;
            double edge=Math.Clamp((1-r)*11,0,1)*Math.Clamp((r-.08)*3.6,0,1);
            double amplitude=texture?.84+.16*Math.Cos(r*Math.PI*28):1;
            b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(edge*amplitude*255),255,255,255),r));
        }
        b.Freeze();return b;
    }
    internal static BitmapSource Map(int style,bool twin,Color tint,int mix){
        const int n=160;
        var pixels=new byte[n*n*4];
        double band=style switch{0=>.43,1=>.29,2=>.155,_=>.22};
        for(int j=0;j<n;j++){
            double y=(2*j+1d)/n-1;
            double span=style==3?band:band*(.095+Math.Abs(y));
            for(int i=0;i<n;i++){
                double x=(2*i+1d)/n-1;
                double u=x/span;
                double core=Math.Exp(-u*u*(style==2?12:5));
                double glow=Math.Exp(-u*u*1.28);
                double beam=style==3?1:(y<0?1:twin?.58:0)*Math.Clamp(Math.Abs(y)*14,0,1);
                double opacity=beam*(glow*(style==2?.38:.74)+core*(style==2?.62:.26))*Math.Clamp((1-Math.Abs(x))*9,0,1);
                double tintWeight=mix*.01*(1-.9*core);
                int k=(j*n+i)*4;
                pixels[k]=(byte)((255+(tint.B-255)*tintWeight)*opacity);
                pixels[k+1]=(byte)((255+(tint.G-255)*tintWeight)*opacity);
                pixels[k+2]=(byte)((255+(tint.R-255)*tintWeight)*opacity);
                pixels[k+3]=(byte)(255*opacity);
            }
        }
        var result=BitmapSource.Create(n,n,96,96,PixelFormats.Pbgra32,null,pixels,4*n);
        result.Freeze();return result;
    }
    internal void Reset(){level=spread=hover=velocity=previous=0;travel=1;cover=null;luminance=.5;}
    internal void Draw(Ellipse disc,RotateTransform angle,WidgetSettings s,BitmapSource? art,Color color,
        double high,double attack,double dt,double pointer){
        if(!ReferenceEquals(art,cover)){
            cover=art;luminance=Palette.Brightness(art);
        }
        var next=(s.ReflectionStyle,s.ReflectionTwin,color,s.ReflectionTint);
        if(key!=next){
            key=next;
            var transform=new TransformGroup();transform.Children.Add(width);transform.Children.Add(offset);
            disc.Fill=new ImageBrush(Map(next.ReflectionStyle,next.ReflectionTwin,color,s.ReflectionTint)){RelativeTransform=transform};
            travel=1;previous=0;
        }
        if(grooves!=s.ReflectionGrooves){
            grooves=s.ReflectionGrooves;disc.OpacityMask=s.ReflectionGrooves?etched:smooth;
        }
        double signal=s.ReflectionAttacks?.30*high+.87*attack:high;
        double gate=s.ReflectionGate*.01;
        double light=Math.Clamp((signal*s.ReflectionSensitivity*.01-gate)/(1-gate),0,1);
        double Ease(double value,double goal,double ms)=>value+(goal-value)*(1-Math.Exp(-dt/ms));
        level=Ease(level,light,light>level?19:s.ReflectionDecay);
        spread=Ease(spread,level,85);
        hover=Ease(hover,pointer,92);
        velocity=Ease(velocity,light*82,Math.Max(1,s.ReflectionInertia));
        phase=(phase+velocity*dt*.001)%360;
        bool sweep=s.ReflectionStyle==3;
        if(sweep && light>.12 && (previous<=.12 || light-previous>.28) && travel>=.84)travel=0;
        previous=light;
        travel=Math.Min(1,travel+dt/(210+s.ReflectionInertia*.75));
        double envelope=sweep?(travel>=1?0:Math.Pow(Math.Sin(Math.PI*travel),.8)):1;
        double exposure=s.ReflectionExposure?1.25-.76*luminance:1;
        double opacity=Math.Clamp(s.GlintStrength*.01*exposure*level*envelope,0,1);
        if(Math.Abs(disc.Opacity-opacity)>.001 || opacity<.001 && disc.Opacity>0)
            disc.Opacity=opacity<.001?0:opacity;
        if(disc.Opacity==0)return;
        double scale=s.ReflectionWidth*.01*(s.ReflectionSpread?.80+.70*spread:1);
        if(Math.Abs(width.ScaleX-scale)>.002)width.ScaleX=scale;
        double dx=sweep?(travel-.5)*1.15:0;
        if(Math.Abs(offset.X-dx)>.0005)offset.X=dx;
        double degrees=-36+(sweep?0:phase)+hover*29;
        if(Math.Abs(angle.Angle-degrees)>.025)angle.Angle=degrees;
    }
}
