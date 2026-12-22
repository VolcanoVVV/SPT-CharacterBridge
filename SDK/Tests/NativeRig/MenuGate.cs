namespace CharacterBridge.Tests;

// Require a continuously visible menu before starting or resuming the iterator.
internal sealed class MenuGate(long start)
{
    internal enum State { Waiting, Running, TimedOut }
    private long? visibleSince;
    private long nextSearch;
    internal bool SearchDue(long now)
    {
        if (now < nextSearch) return false;
        nextSearch = now + 1000;
        return true;
    }

    internal State Observe(long now, bool visible)
    {
        if (now - start >= 300_000) return State.TimedOut;
        if (!visible)
        {
            visibleSince = null;
            return State.Waiting;
        }
        visibleSince ??= now;
        return now - visibleSince.Value >= 500 ? State.Running : State.Waiting;
    }
}
