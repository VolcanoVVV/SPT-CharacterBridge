using System.Runtime.CompilerServices;
using CharacterBridge;
using UnityEngine;

internal static class PortraitPassTests
{
    sealed class Target : IPortraitTarget
    {
        public bool Reject, BrokenBind, BrokenDraw, BrokenCleanup, BrokenShared;
        public int Begins, Shared, Private, Detached, Ends, Errors;
        public bool Collect(Camera camera)
        {
            Begins++;
            if (BrokenBind) throw new InvalidOperationException("bind");
            return !Reject;
        }
        public bool Draw(Camera camera, Portrait.Batch batch)
        {
            if (batch == null) Private++;
            else { Shared++; batch.Active++; }
            if (BrokenDraw || (BrokenShared && batch != null)) throw new InvalidOperationException("append");
            return true;
        }
        public void Finish(Camera camera) => Ends++;
        public void Detach(Camera camera)
        {
            Detached++;
            if (BrokenCleanup) throw new InvalidOperationException("detach");
        }
        public void Fault(Camera camera, Exception error) => Errors++;
    }

    static void Require(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        // The native PlaneBuffer is unused here. Actual command buffers run in PreviewStageTests.
        var batch = (Portrait.Batch)RuntimeHelpers.GetUninitializedObject(typeof(Portrait.Batch));
        var pass = new PortraitPass();
        var leader = new Target();
        var append = new Target { BrokenShared = true };
        var late = new Target();
        var roles = new Dictionary<string,Target> {
            ["leader"] = leader, ["append"] = append, ["late"] = late,
            ["hidden"] = new() { Reject = true }, ["invalid"] = new() { BrokenBind = true },
            ["cleanup"] = new() { BrokenCleanup = true }, ["bad"] = new() { BrokenDraw = true }
        };
        int failures = 0;
        Action<Exception> fallback = error => {
            Require(error.Message == "append" && batch.Active == 0, "Partial batch retained");
            Require(roles["late"].Detached == 1 && leader.Private == 0, "Replay before rollback");
            failures++;
        };
        pass.Run(roles, null, batch, fallback);
        foreach (var actor in new[] { leader, append, late })
            Require(actor.Begins == 1 && actor.Detached == 1 && actor.Private == 1 && actor.Ends == 1 &&
                actor.Errors == 0, "Bad replay or duplicate fitting");
        Require(failures == 1 && late.Shared == 0 && roles["cleanup"].Errors == 1 &&
            roles["cleanup"].Private == 0 && roles["bad"].Errors == 1 && roles["bad"].Ends == 0 &&
            roles["invalid"].Errors == 1 && roles["hidden"].Private == 0, "Fault isolation");
        roles.Clear();
        roles.Add("leader", leader);
        pass.Run(roles, null, null, fallback);
        Require(leader.Private == 2 && leader.Ends == 2 && append.Ends == 1, "Stale participant");
        for (int i = 0; i < 100; i++) pass.Run(roles, null, batch, fallback);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) pass.Run(roles, null, batch, fallback);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Require(leader.Shared == 1101 && leader.Ends == 1102 && failures == 1 && bytes == 0,
            $"Portrait steady path allocated {bytes} bytes or missed draw");
        Console.WriteLine("PASS Portrait rollback, independent replay, fault isolation and 1000 passes at 0 B");
    }
}
