using System;
using System.Collections.Generic;

namespace CharacterBridge.Tests;

// One failed pilot must not discard the other pilot's diagnostics. Disposing
// the outer iterator also disposes the active pilot without starting the next.
internal static class ProbeBatch
{
    internal static IEnumerable<int> Run(string[] pilots, string stage, Func<string, IEnumerable<int>> exercise,
        Action<string> log, Action<string> fail)
    {
        int failures = 0;
        foreach (var pilot in pilots)
        {
            using var steps = exercise(pilot).GetEnumerator();
            while (true)
            {
                try { if (!steps.MoveNext()) break; }
                catch (Exception e)
                {
                    failures++;
                    fail($"P4 FAIL {stage} {pilot} {e}");
                    break;
                }
                yield return steps.Current;
            }
            yield return 0;
        }
        if (failures == 0) log("P4 PASS " + stage);
        else fail($"P4 incomplete {stage}, failures={failures}");
    }
}
