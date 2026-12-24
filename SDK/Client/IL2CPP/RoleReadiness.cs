namespace CharacterBridge
{

// The native host may render while a verified role bundle is still loading.
// Keep this state explicit so camera code can block the host only during the
// short replacement window and restore it after a failed or stale request.
internal enum RoleReadyState
{
    Loading,
    Bound,
    Ready,
    Failed,
    Retired
}

internal sealed class RoleReadiness
{
    internal RoleReadyState State { get; private set; } = RoleReadyState.Loading;
    internal bool BlocksNative => State is RoleReadyState.Loading or RoleReadyState.Bound;
    internal bool Ready => State == RoleReadyState.Ready;

    internal void MarkBound()
    {
        if (State == RoleReadyState.Loading) State = RoleReadyState.Bound;
    }

    internal void MarkReady()
    {
        if (State is RoleReadyState.Loading or RoleReadyState.Bound) State = RoleReadyState.Ready;
    }

    internal void MarkFailed()
    {
        if (State != RoleReadyState.Retired) State = RoleReadyState.Failed;
    }

    internal void Retire()
    {
        State = RoleReadyState.Retired;
    }
}
}
