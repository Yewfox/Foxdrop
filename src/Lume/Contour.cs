using System.Windows;
using System.Windows.Media;
namespace Lume;
internal static class Contour
{
    // Superelliptic quadrants have zero curvature where they join straight sides.
    static readonly Point[] unit=Enumerable.Range(0,80).Select(i=>{
        double a=(i/20)*Math.PI/2+(i%20)*Math.PI/38;
        double Shape(double x)=>Math.CopySign(Math.Pow(Math.Abs(x),2/2.45),x);
        return new Point(Shape(Math.Cos(a)),Shape(Math.Sin(a)));
    }).ToArray();
    internal static Point[] Corners(double width,double height,double r){
        r=Math.Clamp(r,0,Math.Min(width,height)/2);
        var result=new Point[80];
        for(int i=0;i<80;i++){
            double x=i/20 is 0 or 3 ? width-r:r;
            double y=i/20 is 0 or 1 ? height-r:r;
            result[i]=new Point(x+r*unit[i].X,y+r*unit[i].Y);
        }
        return result;
    }
}
public partial class MainWindow
{
    (double,double,double) curveSize;
    StreamGeometry? outline;
    bool UseCurve=>_settings.ContinuousCorners && _fold<.001 && Density>.001 && GlassClipGeometry.RadiusX>2;
    void UpdateContour(Rect rect,double radius){
        bool curve=UseCurve;
        if(curve && (outline==null || curveSize!=(rect.Width,rect.Height,radius))){
            curveSize=(rect.Width,rect.Height,radius);
            var p=Contour.Corners(rect.Width,rect.Height,radius);
            var path=new StreamGeometry();
            using(var ctx=path.Open()){ctx.BeginFigure(p[0],true,true);ctx.PolyLineTo(p[1..],true,true);}
            path.Freeze();outline=path;
        }
        GlassHost.Clip=curve?outline:GlassClipGeometry;
        CurveRim.Visibility=curve&&LensEdge.Visibility==Visibility.Visible?Visibility.Visible:Visibility.Collapsed;
        CurveLight.Visibility=curve&&_settings.RoomLight?Visibility.Visible:Visibility.Collapsed;
        if(curve){
            RoomRim.Visibility=Visibility.Collapsed;
            CurveLight.Data=outline;
            CurveRim.Data=outline;CurveRim.Stroke=LensEdge.BorderBrush;
            CurveRim.StrokeThickness=LensEdge.BorderThickness.Left*1.6;
            CurveRim.Opacity=Density;
            LensEdge.Opacity=0;
        }
    }
}
