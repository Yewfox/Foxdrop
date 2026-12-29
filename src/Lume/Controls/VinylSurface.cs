using System.Windows;
using System.Windows.Media;

namespace Lume.Controls;

// Static concentric cuts stay fixed while the artwork and specular layer rotate independently.
public sealed class VinylSurface : FrameworkElement
{
    private static readonly Pen Groove=new(new SolidColorBrush(Color.FromArgb(61,218,230,245)),.38);
    private static readonly Pen Cut=new(new SolidColorBrush(Color.FromArgb(106,5,8,14)),.48);
    private static readonly LinearGradientBrush Steel=new(new GradientStopCollection {
        new(Color.FromRgb(61,67,75),0), new(Colors.White,.3), new(Color.FromRgb(112,125,140),.54),
        new(Color.FromRgb(225,231,238),.8), new(Color.FromRgb(61,66,74),1) },38);
    static VinylSurface() { Groove.Freeze(); Cut.Freeze(); Steel.Freeze(); }

    protected override void OnRender(DrawingContext dc)
    {
        double r=Math.Min(ActualWidth,ActualHeight)/2;
        if(r<8) return;
        var pivot=new Point(ActualWidth/2,ActualHeight/2);
        double band=r*.24;
        var lacquer=new Pen(new SolidColorBrush(Color.FromArgb(146,9,12,18)),band);
        dc.DrawEllipse(null,lacquer,pivot,r-band/2-.6,r-band/2-.6);
        for(double d=1;d<band+.3;d+=.78)
        {
            dc.DrawEllipse(null,Groove,pivot,r-d,r-d);
            dc.DrawEllipse(null,Cut,pivot,r-d-.4,r-d-.4);
        }
        dc.DrawEllipse(Steel,Cut,pivot,3.25,3.25);
        dc.DrawEllipse(Brushes.Black,Groove,pivot,1.6,1.6);
    }
}
