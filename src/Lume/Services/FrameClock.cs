using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lume.Services;

// One compositor callback per UI frame, shared by active transitions and both lyric surfaces.
internal static class FrameClock
{
    private static event Action<double>? Frames;
    internal static double Now=>Stopwatch.GetTimestamp()*1000d/Stopwatch.Frequency;
    // Rendering can pause when all WPF surfaces are covered by a game.
    // One low-rate dispatcher tick also finishes interrupted opacity transitions.
    private static double lastFrame,lastRender;
    internal static bool Stalled=>Frames!=null && lastRender>0 && Now-lastRender>3600;
    private static readonly DispatcherTimer Recovery=new(DispatcherPriority.Background)
        {Interval=TimeSpan.FromMilliseconds(250)};
    static FrameClock()
    {
        Recovery.Tick+=(_,_)=>{if(Now-lastFrame>=210)Dispatch();};
    }
    internal static void Add(Action<double> frame)
    {
        if(Frames==null){lastRender=lastFrame=Now; CompositionTarget.Rendering+=Render;Recovery.Start();}
        Frames+=frame;
    }
    internal static void Remove(Action<double> frame)
    {
        Frames-=frame;
        if(Frames==null){CompositionTarget.Rendering-=Render;Recovery.Stop();}
    }
    private static void Render(object? sender,EventArgs args){lastRender=Now;Dispatch();}
    private static void Dispatch(){lastFrame=Now;Frames?.Invoke(lastFrame);}
    internal static Task RunAsync(FrameworkElement active,CancellationTokenSource cancel,int ms,int fps,Action<double> frame)
    {
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        double started=Now,step=1000d/Math.Clamp(fps,30,240),next=started;
        void Tick(double now)
        {
            bool owns=ReferenceEquals(active.Tag,cancel);
            double elapsed=now-started;
            if(!cancel.IsCancellationRequested && owns && elapsed<ms && active.IsVisible)
            {
                if(now+.6<next)return;
                next=started+(Math.Floor((elapsed+.6)/step)+1)*step;
                frame(elapsed);return;
            }
            Remove(Tick);
            if(owns){active.Tag=null;frame(ms);}
            cancel.Dispose();
            done.TrySetResult();
        }
        Add(Tick);
        return done.Task;
    }
}
