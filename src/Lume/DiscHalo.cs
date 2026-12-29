using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lume;

public static class DiscHalo
{
    // Only alpha varies with distance. Reuse this mask across covers and bass pulses.
    public static ImageBrush Mask { get; } = Create();

    private static ImageBrush Create()
    {
        const int size=344;
        var pixels=new uint[size*size];
        for(int y=0;y<size;y++)
        for(int x=0;x<size;x++)
        {
            double u=(2*x+1-size)/(double)size,v=(2*y+1-size)/(double)size;
            double r2=u*u+v*v;
            if(r2>=1)continue;
            // Gaussian falloff with zero value and slope at the outer edge.
            double tail=1-r2*r2*r2;
            double alpha=255*Math.Exp(-4.05*r2)*tail*tail;
            // Fixed interleaved noise in texture space avoids bands without frame-to-frame flicker.
            double noise=52.982*( (.06711056*x+.00583715*y)%1 )%1-.5;
            double amount=Math.Min(5,Math.Min(alpha,255-alpha));
            uint a=(uint)Math.Clamp(Math.Round(alpha+noise*amount),0,255);
            pixels[y*size+x]=a*0x01010101u;
        }
        var bitmap=BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,pixels,size*4);
        bitmap.Freeze();
        var brush=new ImageBrush(bitmap){Stretch=Stretch.Fill};
        brush.Freeze();
        return brush;
    }
}
