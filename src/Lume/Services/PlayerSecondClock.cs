using System.Diagnostics;

namespace Lume.Services;

// The player reports whole seconds. Timestamp the transition between observations,
// not every poll of the same number. Publish both fields as one immutable sample.
internal sealed class PlayerSecondClock
{
    internal sealed record Anchor(double Seconds, long Stamp);
    private volatile Anchor _sample = new(-1, 0);
    public Anchor Sample => _sample;
    private int _second = -1;
    private long _lastPoll;
    private bool _playing;

    public void Reset()
    {
        if (_second < 0) return;
        _second = -1;
        _sample = new(-1, 0);
    }

    public void Observe(int second, bool playing, long now)
    {
        long gap = now - _lastPoll;
        bool continuous = _second >= 0 && gap >= 0 && gap < Stopwatch.Frequency;
        if (continuous && playing && _playing && second == _second + 1)
        {
            long observed=now-gap/2;
            long predicted=_sample.Stamp+(long)((second-_sample.Seconds)*Stopwatch.Frequency);
            // Integrate the uncertainty of a whole-second label instead of jumping to
            // a new phase on every poll. Keep the edge inside the observed interval.
            long edge=Math.Clamp(predicted+(observed-predicted)/5,_lastPoll,now);
            _sample=new(second,edge);
        }
        else if (!continuous || second != _second)
            _sample = new(second, now);
        else if (!playing || !_playing)
        {
            double fraction = _playing ? (now - _sample.Stamp) / (double)Stopwatch.Frequency : 0;
            _sample = new(Math.Clamp(_sample.Seconds + fraction, second, second + .999), now);
        }

        _playing = playing;
        _second = second;
        _lastPoll = now;
    }
}
