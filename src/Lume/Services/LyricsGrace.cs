namespace Lume.Services;

internal sealed class LyricsGrace
{
    private long? deadline;
    public bool Pending => deadline.HasValue;
    public void Begin(long now) => deadline ??= now + 3000;
    public bool Expired(long now) => deadline.HasValue && now >= deadline.Value;
    public void Reset() => deadline = null;
}
