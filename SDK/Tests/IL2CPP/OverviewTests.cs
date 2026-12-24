using CharacterBridge;

internal static class OverviewTests
{
    private sealed class Load : IOverviewLoad
    {
        public bool IsDone { get; set; }
        public bool Accept = true;
        public bool Throw;
        public int Binds, Updates, Releases;
        public bool Bind()
        {
            Binds++;
            if (Throw) throw new InvalidDataException();
            return Accept;
        }
        public bool Update()
        {
            Updates++;
            if (Throw) throw new InvalidOperationException();
            return Accept;
        }
        public void Dispose() => Releases++;
    }

    private static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Overview lifetime");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private static void Update(OverviewSlot slot)
    {
        for (int i = 0; i < 10000; ++i) slot.Tick(true);
    }

    internal static void Run()
    {
        var readiness = new RoleReadiness();
        Check(readiness.BlocksNative && !readiness.Ready && readiness.State == RoleReadyState.Loading);
        readiness.MarkBound();
        Check(readiness.BlocksNative && readiness.State == RoleReadyState.Bound);
        readiness.MarkReady();
        Check(!readiness.BlocksNative && readiness.Ready);
        readiness.MarkFailed();
        Check(readiness.State == RoleReadyState.Failed && !readiness.BlocksNative);
        readiness.Retire();
        Check(readiness.State == RoleReadyState.Retired);
        Console.WriteLine("PASS role readiness state transitions");

        var demand = new OverviewDemand();
        var file = new RoleDiscovery.FileStamp("pilot", 7, 123, 456);
        long now = 0;
        foreach (int delay in new[] { 1000, 2000, 4000, 8000, 8000 })
        {
            Check(demand.Allow("pilot", file, now));
            demand.Incomplete(now);
            now += delay;
            Check(!demand.Allow("pilot", file, now - 1));
        }
        demand.Reject();
        Check(!demand.Allow("pilot", file, now + 60000));
        Check(demand.Allow("pilot", file with { Crc = 123 }, now));
        demand.Reject();
        Check(demand.Allow("other", file, now));
        demand.Reject();
        demand.Clear();
        Check(demand.Allow("other", file, now));
        var profile = new Profile { id = "Pilot", selectors = ["Pilot_bottom", "Pilot_top", "Pilot_head"] };
        OverviewDemand.Validate("Pilot", profile);
        foreach (string[] bad in new string[][] { ["Pilot_top"], ["Pilot_bottom", "Pilot_top", "foreign_head"],
                                                  ["Pilot_head", "Pilot_head", "Pilot_bottom"] })
        {
            profile.selectors = bad;
            try { OverviewDemand.Validate("Pilot", profile); }
            catch (InvalidDataException) { continue; }
            throw new Exception("Unrelated overview selectors accepted");
        }
        Console.WriteLine("PASS overview retry delay, rejection isolation and host selector ownership");
        using var slot = new OverviewSlot();
        var cancelled = new Load();
        slot.Begin(cancelled);
        slot.Tick(true);
        slot.Tick(false);
        Check(slot.Busy && cancelled.Binds == 0 && cancelled.Releases == 0);
        cancelled.IsDone = true;
        slot.Tick(true);
        Check(!slot.Busy && cancelled.Binds == 0 && cancelled.Releases == 1);

        var ready = new Load { IsDone = true };
        slot.Begin(ready);
        slot.Tick(true);
        slot.Tick(true);
        Update(slot);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Update(slot);
        Check(before == GC.GetAllocatedBytesForCurrentThread());
        slot.Tick(false);
        slot.Dispose();
        Check(!slot.Busy && ready.Binds == 1 && ready.Updates == 20001 && ready.Releases == 1);

        foreach (bool binding in new[] { true, false })
        foreach (bool throws in new[] { true, false })
        {
            var bad = new Load { IsDone = true };
            slot.Begin(bad);
            if (!binding) slot.Tick(true);
            bad.Accept = false;
            bad.Throw = throws;
            bool failed = false;
            try { slot.Tick(true); }
            catch (InvalidDataException) when (binding) { failed = true; }
            catch (InvalidOperationException) when (!binding) { failed = true; }
            Check(failed == throws && !slot.Busy && bad.Releases == 1);
        }
        var pending = new Load();
        slot.Begin(pending);
        slot.Dispose();
        slot.Dispose();
        Check(pending.Binds == 0 && pending.Releases == 1);
        Console.WriteLine("PASS overview stale completion, restore, errors, 10000 steady ticks 0 B");
    }
}
