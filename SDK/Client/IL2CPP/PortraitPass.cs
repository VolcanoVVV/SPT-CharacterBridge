using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {

// Keep host discovery, binding and equipment side effects out of the replay.
// An append writes into the leader's commands, so rollback is camera-wide.
internal interface IPortraitTarget
{
    bool Collect(Camera camera);
    bool Draw(Camera camera, Portrait.Batch batch);
    void Detach(Camera camera);
    void Finish(Camera camera);
    void Fault(Camera camera, Exception error);
}

internal sealed class PortraitPass
{
    readonly List<IPortraitTarget> ready = new();
    readonly List<IPortraitTarget> drawn = new();

    internal void Run<T>(Dictionary<string,T> roles, Camera camera, Portrait.Batch batch,
        Action<Exception> disableSharing) where T : class, IPortraitTarget
    {
        batch?.Reset();
        try
        {
            foreach (var role in roles.Values)
            {
                try { if (role.Collect(camera)) ready.Add(role); }
                catch (Exception error) { role.Fault(camera, error); }
            }
            if (batch != null)
            {
                try
                {
                    foreach (var role in ready)
                        if (role.Draw(camera, batch)) drawn.Add(role);
                }
                catch (Exception error)
                {
                    batch.Reset();
                    drawn.Clear();
                    // Include targets not drawn yet. They may own previous-frame buffers.
                    for (int i = 0; i < ready.Count; ++i)
                    {
                        try { ready[i].Detach(camera); }
                        catch (Exception cleanup)
                        {
                            ready[i].Fault(camera, cleanup);
                            ready[i] = null;
                        }
                    }
                    disableSharing(error);
                    batch = null;
                }
            }
            if (batch == null)
            {
                foreach (var role in ready)
                {
                    if (role == null) continue;
                    try { if (role.Draw(camera, null)) drawn.Add(role); }
                    catch (Exception error) { role.Fault(camera, error); }
                }
            }
            foreach (var role in drawn)
            {
                try { role.Finish(camera); }
                catch (Exception error) { role.Fault(camera, error); }
            }
        }
        finally
        {
            drawn.Clear();
            ready.Clear();
        }
    }
}
}
