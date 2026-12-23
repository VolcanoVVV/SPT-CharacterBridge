using System;
using System.IO;
using System.Text;

namespace CharacterBridge.Tests;

// The loader truncates LogOutput.log on every launch. The one-shot marker
// doubles as a journal, so a later process cannot replace an earlier result.
internal sealed class ProbeJournal : IDisposable
{
    private readonly StreamWriter output;
    private bool closed;

    internal ProbeJournal(string path, Guid module)
    {
        output = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
            new UTF8Encoding(false)) { AutoFlush = true };
        try { Write($"P4 started module={module:D}"); }
        catch { output.Dispose(); throw; }
    }

    internal void Write(string message)
    {
        if (closed) return;
        output.WriteLine($"{DateTimeOffset.UtcNow:O} {message.Replace("\r", "").Replace("\n", " | ")}");
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        output.Dispose();
    }
}
