// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Diagnostics;

/// <summary>
/// Plan 618: laps of a loop that runs thousands of times a frame (one per part). <see cref="FrameProfiler.Lap"/> does six dictionary updates by name, which is more than the
/// work between two laps of a part; this keeps one number per named slot and gives the totals to the profiler once per <see cref="Flush"/>.
/// Off (profiling not running) a lap is the same one comparison as <see cref="FrameProfiler.Lap"/>.
/// </summary>
public sealed class LapSet
{
    private readonly string[] _names;
    private readonly double[] _ms;
    private readonly int[] _calls;

    /// <summary>A set with one slot per name; a slot is the index in <paramref name="names"/>.</summary>
    public LapSet(params string[] names)
    {
        _names = names;
        _ms = new double[names.Length];
        _calls = new int[names.Length];
    }

    /// <summary>Adds the time since <paramref name="since"/> to slot <paramref name="slot"/> and restarts the lap (nothing while profiling is off, <paramref name="since"/> 0).</summary>
    public void Lap(int slot, ref long since)
    {
        if (since == 0)
            return;
        var now = FrameProfiler.Stamp();
        _ms[slot] += FrameProfiler.Between(since, now);
        _calls[slot]++;
        since = now;
    }

    /// <summary>Gives the totals to <see cref="FrameProfiler"/> (one call each) and starts again from zero.</summary>
    public void Flush()
    {
        if (!FrameProfiler.Enabled)
            return;
        for (var i = 0; i < _names.Length; i++)
        {
            if (_calls[i] == 0)
                continue;
            FrameProfiler.Add(_names[i], _ms[i], _calls[i]);
            _ms[i] = 0;
            _calls[i] = 0;
        }
    }
}
