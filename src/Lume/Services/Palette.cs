using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lume.Services;

public readonly record struct AccentPair(Color Accent, Color Secondary)
{
    public static AccentPair Default => new(
        Color.FromRgb(0x7F, 0xE8, 0xFF),
        Color.FromRgb(0xFF, 0xC0, 0x8F));
}

/// <summary>Area-weighted colours from the visible, centre-cropped record label.</summary>
public static class Palette
{
    private sealed record Result(AccentPair Pair,double Brightness=.5);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,Result> Cache=new();

    public static AccentPair FromBitmap(BitmapSource? source)
    {
        if(source==null)return AccentPair.Default;
        return Get(source).Pair;
    }

    static Result Get(BitmapSource source)=>source.IsFrozen?Cache.GetValue(source,static b=>Extract(b)):Extract(source);
    internal static double Brightness(BitmapSource? source)=>source==null?.5:Get(source).Brightness;
    private static Result Extract(BitmapSource source)
    {
        int side=Math.Min(source.PixelWidth,source.PixelHeight);
        if(side<1)return new(CoverColors.Neutral);
        try
        {
            BitmapSource square=source;
            if(source.PixelWidth!=source.PixelHeight)
                square=new CroppedBitmap(source,new System.Windows.Int32Rect(
                    (source.PixelWidth-side)/2,(source.PixelHeight-side)/2,side,side));
            if(side>48)square=new TransformedBitmap(square,new ScaleTransform(48d/side,48d/side));
            if(square.Format!=PixelFormats.Bgra32)
                square=new FormatConvertedBitmap(square,PixelFormats.Bgra32,null,0);
            int w=square.PixelWidth,h=square.PixelHeight;
            var pixels=System.Buffers.ArrayPool<byte>.Shared.Rent(w*h*4);
            try{
                square.CopyPixels(pixels,4*w,0);
                double light=0,total=0;
                for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                    double dx=(2*x+1d)/w-1,dy=(2*y+1d)/h-1;
                    if(dx*dx+dy*dy>1)continue;
                    int i=4*(y*w+x);
                    total+=pixels[i+3];light+=pixels[i+3]*(.213*pixels[i+2]+.715*pixels[i+1]+.072*pixels[i]);
                }
                return new(CoverColors.Analyze(pixels,w,h),total>0?light/(total*255):.5);
            }finally{System.Buffers.ArrayPool<byte>.Shared.Return(pixels);}
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {return new(CoverColors.Neutral);}
    }

    // Preserve contrast for foreground text without recolouring the ambient light.
    internal static Color Readable(Color color,Color ink)
    {
        double luma=.2126*color.R+.7152*color.G+.0722*color.B;
        double mix=ink.R>128 ? Math.Max(0,172-luma)/Math.Max(1,255-luma)
                             : Math.Max(0,luma-105)/Math.Max(1,luma);
        byte Blend(byte v)=>(byte)Math.Round(v*(1-mix)+(ink.R>128?255:0)*mix);
        return Color.FromRgb(Blend(color.R),Blend(color.G),Blend(color.B));
    }

    public static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);
}
