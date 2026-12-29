using System.Windows;
using System.Windows.Media;
using Lume.Services;

namespace Lume.Controls;

// The outer layer owns the directional fade. Inner lyric canvases keep their
// own opacity, scroll masks, glyph colours and line-change animations.
internal sealed class LyricPresence
{
    private readonly FrameworkElement layer;
    private readonly WidgetSettings settings;
    private readonly bool motion;
    private readonly LinearGradientBrush wipe=new();
    private readonly GradientStop solid=new(Colors.White,0);
    private readonly GradientStop clear=new(Colors.Transparent,1);

    internal LyricPresence(Window window,FrameworkElement surface,WidgetSettings options,bool enabled,bool isDock=false)
    {
        layer=surface;
        settings=options;
        motion=enabled;
        dock=isDock;
        wipe.StartPoint=new Point(0,.5);
        wipe.EndPoint=new Point(1,.5);
        wipe.GradientStops.Add(solid);
        wipe.GradientStops.Add(clear);
        window.IsVisibleChanged+=(_,e)=>
        {
            if((bool)e.NewValue)Enter();
            else { Cancel(); IsLeaving=false; Paint(1); }
        };
    }

    private void Cancel()
    {
        if(layer.Tag is CancellationTokenSource old)old.Cancel();
        layer.Tag=null;
    }

    private readonly bool dock;
    private double amount=1;
    internal bool IsLeaving { get; private set; }

    internal void Enter()=>Animate(true,null);
    internal void Exit(Action done)=>Animate(false,done);
    internal void Preview()=>Exit(Enter);

    private void Animate(bool show,Action? done)
    {
        double start=show && !IsLeaving?0:amount;
        double end=show?1:0;
        Cancel();
        IsLeaving=!show;
        int full=dock?(show?settings.DockRevealDurationMs:settings.DockRetractDurationMs)
                     :(show?settings.DesktopRevealDurationMs:settings.DesktopRetractDurationMs);
        int duration=(int)Math.Round(full*Math.Abs(end-start));
        void Finish()
        {
            Paint(end);
            IsLeaving=false;
            done?.Invoke();
        }
        if(!motion || settings.PowerLimited || duration==0 || !layer.IsVisible)
        {
            Finish();
            return;
        }
        var cancel=new CancellationTokenSource();
        layer.Tag=cancel;
        Paint(start);
        _=FrameClock.RunAsync(layer,cancel,duration,settings.MotionRate,elapsed=>
        {
            if(elapsed>=duration){Finish();return;}
            double t=Math.Clamp(elapsed/duration,0,1);
            Paint(start+(end-start)*(show?1-Math.Pow(1-t,3):t*t*(3-2*t)));
        });
    }

    private void Paint(double amount)
    {
        this.amount=amount;
        if(amount>=1)
        {
            layer.Opacity=1;
            layer.OpacityMask=null;
            return;
        }
        // Broad feathering also gives short centred lines a gradual transition.
        solid.Offset=amount*1.6-.6;
        clear.Offset=amount*1.6;
        if(layer.OpacityMask!=wipe)layer.OpacityMask=wipe;
        layer.Opacity=amount*(2-amount);
    }
}
