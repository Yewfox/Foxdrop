using System.Windows.Threading;

namespace Lume.Services;

[Flags]
internal enum MediaUpdate { Session=1, Track=2, Playback=4, Timeline=8 }

// A burst from SMTC needs one UI dispatch. Do not debounce by time: a seek should
// be visible on the next dispatcher turn even if a thumbnail is still downloading.
internal sealed class MediaUpdates(Dispatcher dispatcher,Action<MediaUpdate> apply)
{
    int pending;
    internal void Request(MediaUpdate changes)
    {
        if(Interlocked.Or(ref pending,(int)changes)!=0)return;
        dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(Drain));
    }
    void Drain()=>apply((MediaUpdate)Interlocked.Exchange(ref pending,0));
}
