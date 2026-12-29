using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Lume;

internal static class PointerTexture
{
    internal static readonly BitmapSource Shared=Create();

    // Bake once. Sub-level dithering breaks up the rings of a low-alpha gradient.
    private static BitmapSource Create()
    {
        const int size=208;
        var pixels=new uint[size*size];
        var random=new Random(73);
        for(int y=0;y<size;y++)
        for(int x=0;x<size;x++)
        {
            double u=(2*x+1-size)/(double)size,v=(2*y+1-size)/(double)size;
            double r2=u*u+v*v;
            if(r2>=1)continue;
            double a=75*Math.Exp(-2*r2)*(1-r2)*(1-r2);
            uint alpha=(uint)(a+random.NextDouble());
            pixels[y*size+x]=alpha*0x01010101u;
        }
        var bitmap=BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,pixels,size*4);
        bitmap.Freeze();
        return bitmap;
    }
}
