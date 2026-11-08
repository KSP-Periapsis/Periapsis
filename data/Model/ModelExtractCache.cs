// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Concurrent;

namespace Periapsis.Data.Model;

/// <summary>
/// A cache of extracted part models for the length of one session build (plan 420). The ladder boxes, the hatches and the three RCS reads (directions, positions, paths) each read the same
/// <c>.mu</c> files and extracted each one again: a model that carries a hatch and a ladder was read twice, an RCS part three times more. While at least one build is between
/// <see cref="Begin"/> and <see cref="End"/> an extraction is kept and shared by all of them (they may run on threads of their own); the last <see cref="End"/> drops it all, so nothing is held
/// between loads. A file is looked up by its path, size and write time, so a model changed on disk is read again. An extraction is read-only to its users.
/// </summary>
public static class ModelExtractCache
{
    private static readonly ConcurrentDictionary<(string Path, long Length, long Ticks), Lazy<ModelExtract>> Entries = new();
    private static readonly object Gate = new();
    private static int _users;

    /// <summary>A session build starts: extractions are kept from now until the matching <see cref="End"/>.</summary>
    public static void Begin()
    {
        lock (Gate)
            _users++;
    }

    /// <summary>A session build is over; the cache is emptied when none is left.</summary>
    public static void End()
    {
        lock (Gate)
        {
            if (_users > 0)
                _users--;
            if (_users == 0)
                Entries.Clear();
        }
    }

    /// <summary>The extraction of <paramref name="path"/>: the kept one when a build is running and the file is the same, else a new read (kept when a build is running). Throws as <see cref="MuMeshExtractor.ExtractFile"/> does.</summary>
    public static ModelExtract ExtractFile(string path)
    {
        bool caching;
        lock (Gate)
            caching = _users > 0;
        if (!caching)
            return Timed(path);
        var info = new FileInfo(path);
        var key = (path, info.Exists ? info.Length : -1L, info.Exists ? info.LastWriteTimeUtc.Ticks : 0L);
        var entry = Entries.GetOrAdd(key, _ => new Lazy<ModelExtract>(() => Timed(path), LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            return entry.Value;
        }
        catch
        {
            // A file that does not extract is not kept as a failure: the next caller reads it again and gets the same exception.
            Entries.TryRemove(key, out _);
            throw;
        }
    }

    private static long _reads;
    private static long _readTicks;

    private static ModelExtract Timed(string path)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            return MuMeshExtractor.ExtractFile(path).WithoutRootRotation(); // plan 1588: a part model; every reader of this cache is a part reader
        }
        finally
        {
            Interlocked.Increment(ref _reads);
            Interlocked.Add(ref _readTicks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
        }
    }

    /// <summary>Plan 1505: the files read and decoded so far in this process and the thread time all those reads took together, ms (a load's log line reads it).</summary>
    public static (long Reads, double ThreadMs) ReadStats => (Interlocked.Read(ref _reads), Interlocked.Read(ref _readTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);

    /// <summary>Models kept now (the tests read it).</summary>
    public static int Count => Entries.Count;
}
