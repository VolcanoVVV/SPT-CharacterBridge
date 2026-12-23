using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace CharacterBridge;

// Owned by one enabled session. The worker only touches the managed SPT index and disk.
// Never pass Unity objects across this boundary, including during cancellation.
internal sealed class RoleDiscovery
{
    internal readonly record struct FileStamp(string Path, uint Crc, long Length, long WriteTicks);
    internal readonly record struct Result(FileStamp File, string Problem)
    {
        internal bool Ready => Problem == null;
    }

    private readonly Action<string> log;
    private readonly Func<string, bool> accepts;
    internal int Revision { get; private set; }
    private Dictionary<string, Result> known = new(StringComparer.Ordinal);
    private Task<Dictionary<string, Result>> pending;
    private CancellationTokenSource cancel;
    private int countdown;
    private long due;
    private bool failed;

    internal RoleDiscovery(Action<string> log, Func<string, bool> accepts = null)
    {
        this.log = log;
        this.accepts = accepts ?? RoleKey;
    }

    internal bool HasVerified { get; private set; }
    internal Dictionary<string, Result>.Enumerator Entries() => known.GetEnumerator();

    internal bool TryVerified(string key, out FileStamp file)
    {
        file = default;
        if (!HasVerified || !known.TryGetValue(key, out var row) || !row.Ready) return false;
        file = row.File;
        return true;
    }

    // Recheck the live manifest and the resolved file on both sides of async loading.
    // The manifest CRC covers the raw file and cannot be passed to Unity as a bundle CRC.
    internal static bool StillCurrent(string key, FileStamp expected)
    {
        if (!SptContent.Index.TryGet(key, out var row) || row.Crc != expected.Crc) return false;
        var file = new FileInfo(row.Path());
        return file.FullName == expected.Path && file.Exists && file.Length == expected.Length &&
               file.LastWriteTimeUtc.Ticks == expected.WriteTicks;
    }

    internal void Tick()
    {
        if (pending != null)
        {
            if (!pending.IsCompleted) return;
            try
            {
                var next = pending.GetAwaiter().GetResult();
                bool ready = false;
                bool changed = failed || next.Count != known.Count;
                foreach (var (key, entry) in next)
                {
                    ready |= entry.Ready;
                    if (known.TryGetValue(key, out var previous) && previous == entry) continue;
                    changed = true;
                    log(entry.Ready
                        ? $"Verified {key} CRC={entry.File.Crc:X8} bytes={entry.File.Length}"
                        : $"Skipped {key}: {entry.Problem}");
                }
                foreach (var key in known.Keys)
                    if (!next.ContainsKey(key)) log($"Removed from manifest: {key}");
                if (changed) ++Revision;
                known = next;
                HasVerified = ready;
                failed = false;
            }
            catch (Exception error) { Fail(error); }
            finally
            {
                pending = null;
                cancel.Dispose();
                cancel = null;
                due = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
            }
            return;
        }

        if (countdown-- > 0) return;
        countdown = 59;
        if (Stopwatch.GetTimestamp() < due) return;
        try
        {
            if (known.Count == 0 && SptContent.Index.IsEmpty)
            {
                due = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
                return;
            }
            BeginScan();
        }
        catch (Exception error)
        {
            cancel?.Dispose();
            cancel = null;
            due = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
            Fail(error);
        }
    }

    // Keep the worker closure out of Tick: even an early return inside its scope
    // would allocate the captured variables on empty-manifest polls.
    private void BeginScan()
    {
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        var previous = known;
        pending = Task.Run(() => Scan(previous, token, accepts), token);
    }

    private void Fail(Exception error)
    {
        HasVerified = false;
        if (!failed) log("Manifest unavailable: " + error.GetType().Name);
        failed = true;
    }

    internal void Suspend()
    {
        HasVerified = false;
        // An old scan must never publish after a restart. The token is captured by value.
        if (pending != null)
        {
            cancel.Cancel();
            cancel.Dispose();
            _ = pending.ContinueWith(job => { _ = job.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            pending = null;
            cancel = null;
        }
        ++Revision;
        known = new(StringComparer.Ordinal);
        countdown = 0;
        due = 0;
    }

    internal static Dictionary<string, Result> Scan(Dictionary<string, Result> previous, CancellationToken token,
        Func<string, bool> accepts = null)
    {
        var next = new Dictionary<string, Result>(StringComparer.Ordinal);
        foreach (var row in SptContent.Index.Rows())
        {
            token.ThrowIfCancellationRequested();
            if (!(accepts ?? RoleKey)(row.Key)) continue;
            try
            {
                var file = new FileInfo(row.Path());
                if (!file.Exists || file.Length == 0)
                {
                    next[row.Key] = new(default, "file not yet available");
                    continue;
                }
                var stamp = new FileStamp(file.FullName, row.Crc, file.Length, file.LastWriteTimeUtc.Ticks);
                if (previous.TryGetValue(row.Key, out var cached) && cached.File == stamp)
                {
                    next[row.Key] = cached;
                    continue;
                }
                var crc = CalculateCrc(file.FullName, token);
                file.Refresh();
                if (file.Length != stamp.Length || file.LastWriteTimeUtc.Ticks != stamp.WriteTicks)
                    next[row.Key] = new(default, "file changed during verification");
                else
                    next[row.Key] = new(stamp, crc == row.Crc ? null : "CRC mismatch");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or ArgumentException or NotSupportedException)
            {
                next[row.Key] = new(default, ex.GetType().Name);
            }
        }
        return next;
    }

    internal static bool RoleKey(string key)
    {
        const string prefix = "characterbridge/";
        const string suffix = ".bundle";
        if (!key.StartsWith(prefix, StringComparison.Ordinal) || !key.EndsWith(suffix, StringComparison.Ordinal))
            return false;
        int length = key.Length - prefix.Length - suffix.Length;
        if (length is < 2 or > 30) return false;
        var id = key.AsSpan(prefix.Length, length);
        return char.IsAsciiLetterLower(id[0]) && !id.ContainsAnyExcept("abcdefghijklmnopqrstuvwxyz0123456789");
    }

    // IEEE CRC-32 over raw file bytes, matching SPT's HashUtil (not Unity's decompressed CRC).
    private static readonly uint[] CrcTable = MakeTable();
    private static uint[] MakeTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint c = i;
            for (int bit = 0; bit < 8; bit++) c = (c >> 1) ^ ((c & 1) == 0 ? 0u : 0xEDB88320u);
            table[i] = c;
        }
        return table;
    }

    private static uint CalculateCrc(string path, CancellationToken token)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        var block = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            uint crc = uint.MaxValue;
            int read;
            while ((read = file.Read(block)) > 0)
            {
                token.ThrowIfCancellationRequested();
                for (int i = 0; i < read; i++) crc = CrcTable[(byte)(crc ^ block[i])] ^ (crc >> 8);
            }
            return ~crc;
        }
        finally { ArrayPool<byte>.Shared.Return(block); }
    }
}
