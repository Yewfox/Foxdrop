using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lume.Interop;

namespace Lume.Controls;

// Measure the visible text once, then share one colour across title, artist and marquee.
internal sealed class TitleContrast
{
    private readonly SolidColorBrush ink=new();
    private static readonly LyricEdge? Edge=LyricEdge.For(true,57);
    private string? text;
    private double size,width;
    private bool? dark;
    private bool mixed;
    internal bool Dark=>dark==true;
    internal bool Mixed=>mixed;

    internal void Clear(TextBlock row,TextBlock? soft=null)
    {
        row.TextEffects=null;
        row.Effect=null;
        if(soft!=null)soft.TextEffects=null;
        text=null;
        dark=null;
    }

    internal void Update(TextBlock row,TextBlock? soft,BackgroundInk probe,double x,double total,
        double clipLeft,double clipRight,bool secondary,bool motion,bool scrollOnly=false,TitleContrast? primary=null)
    {
        if(!double.IsFinite(x+total+clipRight) || total<=0)return;
        bool fresh=text!=row.Text || size!=row.FontSize;
        if(fresh)
        {
            text=row.Text;
            size=row.FontSize;
            var face=new Typeface(row.FontFamily,row.FontStyle,row.FontWeight,row.FontStretch);
            width=new FormattedText(text,CultureInfo.CurrentUICulture,row.FlowDirection,face,size,
                Brushes.White,null,TextOptions.GetTextFormattingMode(row),VisualTreeHelper.GetDpi(row).PixelsPerDip).Width;
            row.TextEffects=new TextEffectCollection{new TextEffect(null,ink,null,0,text.Length)};
            if(soft!=null)soft.TextEffects=row.TextEffects;
        }
        if(!scrollOnly || fresh)
        {
            var a=Math.Max(clipLeft,x);
            var b=Math.Min(clipRight,x+width);
            if(b<=a){if(primary==null)return;b=a;}
            Span<double> samples=stackalloc double[13];
            for(int i=0;i<samples.Length;i++)samples[i]=probe.At((a+(b-a)*(i+.5)/13)/total,1.5/total);
            samples.Sort();
            mixed=samples[11]-samples[1]>.26 || probe.Textured;
            double brightness=(samples[2]+samples[6]*2+samples[10])/4;
            mixed|=primary?.Mixed==true;
            bool next=primary?.Dark??BackgroundInk.Choose(brightness,dark);
            var target=next?(secondary?Color.FromRgb(31,45,62):Color.FromRgb(17,30,47)):
                (secondary?Color.FromRgb(235,241,250):Color.FromRgb(251,252,255));
            if(dark!=next)
            {
                var from=ink.Color;
                ink.Color=target;
                ink.BeginAnimation(SolidColorBrush.ColorProperty,motion && dark.HasValue?
                    new ColorAnimation(from,target,TimeSpan.FromMilliseconds(105)){FillBehavior=FillBehavior.Stop}:null);
                dark=next;
            }
        }
        if(row.Effect!=(mixed?Edge:null))row.Effect=mixed?Edge:null;
    }
}
