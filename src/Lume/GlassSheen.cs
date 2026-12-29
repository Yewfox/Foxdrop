using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lume.Services;

namespace Lume;

internal sealed class GlassSheenEffect : ShaderEffect
{
    private static readonly PixelShader Shader=new()
    {
        UriSource=new Uri("/Foxdrop;component/Controls/GlassSheen.ps",UriKind.Relative)
    };
    private static readonly DependencyProperty InputProperty=
        RegisterPixelShaderSamplerProperty("Input",typeof(GlassSheenEffect),0);
    private static DependencyProperty VectorProperty(string name,int register)=>
        DependencyProperty.Register(name,typeof(Point),typeof(GlassSheenEffect),
            new UIPropertyMetadata(new Point(),PixelShaderConstantCallback(register)));
    private static readonly DependencyProperty SizeProperty=VectorProperty("GlassSize",0);
    private static readonly DependencyProperty ShapeProperty=VectorProperty("Shape",1);
    private static readonly DependencyProperty PhaseProperty=VectorProperty("Phase",2);

    private static readonly DependencyProperty GainProperty=DependencyProperty.Register("Gain",typeof(double),
        typeof(GlassSheenEffect),new UIPropertyMetadata(1d,PixelShaderConstantCallback(3)));
    internal void SetStrength(int percent)=>SetValue(GainProperty,percent*.01);

    internal GlassSheenEffect()
    {
        PixelShader=Shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(SizeProperty);
        UpdateShaderValue(ShapeProperty);
        UpdateShaderValue(PhaseProperty);
        UpdateShaderValue(GainProperty);
    }
    internal void Layout(Rect bounds,double radius,bool fromRight)
    {
        SetValue(SizeProperty,new Point(bounds.Width,bounds.Height));
        SetValue(ShapeProperty,new Point(radius,fromRight?-1:1));
    }
    internal void SetPhase(double travel,double darkInk)=>
        SetValue(PhaseProperty,new Point(travel,darkInk));
}

public partial class MainWindow
{
    private GlassSheenEffect? _sheen;
    private long _sheenCooldown;

    private void SyncSheenGeometry()
    {
        var rect=GlassClipGeometry.Rect;
        InkSheen.Margin=new Thickness(rect.Left,rect.Top,Math.Max(0,GlassWidth-rect.Right),
            Math.Max(0,GlassHost.Height-rect.Bottom));
        _sheen?.Layout(rect,GlassClipGeometry.RadiusX,_opensLeft);
    }

    private void PulseGlass(bool preview=false,bool entrance=false)
    {
        long now=Environment.TickCount64;
        if(_settings.SheenStrength==0 || !_initialized || !_motionEnabled || _exiting || _resting || _hiddenToTray || !IsVisible ||
            (!preview && (!_settings.GlassSheen || _covered || _settings.PowerLimited ||
                _fold>.01 || now<_sheenCooldown)))return;
        StopGlassSheen();
        _sheen??=new GlassSheenEffect();
        SyncSheenGeometry();
        if(entrance)_sheen.Layout(GlassClipGeometry.Rect,GlassClipGeometry.RadiusX,false);
        InkSheen.Effect=_sheen;
        InkSheen.Visibility=Visibility.Visible;
        int ms=_settings.SheenDurationMs;
        _sheen.SetStrength(_settings.SheenStrength);
        _sheenCooldown=now+ms+210;
        var cancel=new CancellationTokenSource();
        InkSheen.Tag=cancel;
        _=FrameClock.RunAsync(InkSheen,cancel,ms,_settings.MotionRate,elapsed=>
        {
            double t=Math.Clamp(elapsed/ms,0,1);
            if(t>=1){StopGlassSheen();return;}
            double travel=.62*t+.38*SmoothStep(0,1,t);
            _sheen.SetPhase(travel,_lightMix);
            InkSheen.Opacity=SmoothStep(0,.17,t)*(1-SmoothStep(.62,1,t));
        });
    }

    private void StopGlassSheen()
    {
        if(InkSheen.Tag is CancellationTokenSource pending)pending.Cancel();
        InkSheen.Tag=null;
        InkSheen.Opacity=0;
        InkSheen.Visibility=Visibility.Collapsed;
        InkSheen.Effect=null;
    }
}
