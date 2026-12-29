using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Lume.Controls;

// Work on the existing glyph alpha, including the live transforms of individual words.
internal sealed class LyricEdge : ShaderEffect
{
    private static readonly PixelShader Shader = new()
    {
        UriSource = new Uri("/Foxdrop;component/Controls/LyricEdge.ps", UriKind.Relative)
    };
    private static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(LyricEdge), 0, SamplingMode.Bilinear);
    private static readonly DependencyProperty InkProperty =
        DependencyProperty.Register("Ink",typeof(double),typeof(LyricEdge),
            new UIPropertyMetadata(0d,PixelShaderConstantCallback(1)));

    private static readonly DependencyProperty HaloProperty =
        DependencyProperty.Register("Halo",typeof(double),typeof(LyricEdge),
            new UIPropertyMetadata(0d,PixelShaderConstantCallback(2)));

    private static readonly DependencyProperty ShadeProperty =
        DependencyProperty.Register("Shade",typeof(double),typeof(LyricEdge),
            new UIPropertyMetadata(0d,PixelShaderConstantCallback(3)));

    private LyricEdge(double ink, bool halo,double shade)
    {
        PixelShader = Shader;
        DdxUvDdyUvRegisterIndex = 0;
        PaddingLeft = PaddingRight = PaddingTop = PaddingBottom = halo ? 4 : 2;
        SetValue(HaloProperty,halo ? .23 : 0d);
        UpdateShaderValue(HaloProperty);
        SetValue(ShadeProperty,shade*.0038);
        UpdateShaderValue(ShadeProperty);
        SetValue(InkProperty, ink);
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(InkProperty);
        Freeze();
    }

    // Frozen effects can be shared by both rows. Only keep the most recent slider value.
    private static readonly LyricEdge?[] Cache = new LyricEdge?[8];
    private static double cachedShade;
    private static int cachedStrength = -1;
    public static LyricEdge? For(bool textured, int strength, bool halo=false,double shade=0)
    {
        strength = Math.Clamp(strength,0,100);
        if (strength == 0 && !halo && shade<=0) return null;
        if (cachedStrength != strength)
        {
            Array.Clear(Cache);
            cachedStrength = strength;
        }
        int index = (textured ? 1 : 0) + (halo ? 2 : 0);
        if(shade>0)
        {
            if(cachedShade!=shade){Array.Clear(Cache,4,4);cachedShade=shade;}
            index+=4;
        }
        double alpha=strength*(textured?.0064:.0044);
        return Cache[index] ??= new LyricEdge(alpha,halo,shade);
    }
}
