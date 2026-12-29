using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lume.Services;

namespace Lume.Controls;

// One mask for brightness, one smooth colour axis. Bass changes opacity, never the hue.
internal sealed class HaloBrush
{
    internal LinearGradientBrush Brush {get;}=new(Colors.Transparent,Colors.Transparent,new Point(.26,.5),new Point(.74,.5));
    internal void Set(AccentPair pair,double strength,bool animate=false)
    {
        var alpha=(byte)Math.Clamp(Math.Round(strength),0,255);
        SetStop(Brush.GradientStops[0],Palette.WithAlpha(pair.Accent,alpha),animate);
        SetStop(Brush.GradientStops[1],Palette.WithAlpha(pair.Secondary,alpha),animate);
    }
    static void SetStop(GradientStop stop,Color target,bool animate)
    {
        var property=GradientStop.ColorProperty;
        if(stop.HasAnimatedProperties?(Color)stop.GetAnimationBaseValue(property)==target:stop.Color==target)return;
        Color from=stop.Color;
        if(stop.HasAnimatedProperties)stop.BeginAnimation(property,null);
        stop.Color=target;
        if(animate && from.A>0)
            stop.BeginAnimation(property,new ColorAnimation(from,target,TimeSpan.FromMilliseconds(460))
                {FillBehavior=FillBehavior.Stop,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
    }
}
