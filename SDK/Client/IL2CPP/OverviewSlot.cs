using System;

namespace CharacterBridge;

// The Unity request has no cancellation API. A stale request must drain without
// activating, even when the same view is opened again before loading completes.
internal interface IOverviewLoad : IDisposable
{
    bool IsDone { get; }
    bool Bind();
    bool Update();
}

internal sealed class OverviewSlot : IDisposable
{
    private IOverviewLoad load;
    private bool stale, bound;
    internal bool Busy => load != null;

    internal void Begin(IOverviewLoad request)
    {
        if (Busy) throw new InvalidOperationException("An overview bundle is already in use");
        load = request ?? throw new ArgumentNullException(nameof(request));
        stale = bound = false;
    }

    internal void Tick(bool current)
    {
        if (!Busy) return;
        try
        {
            stale |= !current;
            if (!bound && !load.IsDone) return;
            if (!stale && (bound ? load.Update() : load.Bind()))
            {
                bound = true;
                return;
            }
        }
        catch
        {
            Dispose();
            throw;
        }
        Dispose();
    }

    public void Dispose()
    {
        var owned = load;
        load = null;
        owned?.Dispose();
    }
}
