// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Aero;

/// <summary>
/// Plan 1618: each part's aerodynamic force and its moment about the centre of mass, as <see cref="VesselAeroSampler.Sample"/> computed them, written into arrays the
/// caller owns (index = the part's index in the sampled list). The structural stress pass reads them. A session sets <see cref="Ambient"/> on its own thread around the
/// physics advance; every sample on that thread then fills the arrays (the last sample of the step wins), the parallel path's chunks writing disjoint ranges. The vessel's
/// sums are not changed by it. No allocation per sample: the arrays grow only when the part count does.
/// </summary>
public sealed class AeroPartForces
{
    [System.ThreadStatic]
    private static AeroPartForces? _ambient;

    private Vec3[] _force = System.Array.Empty<Vec3>();
    private Vec3[] _torque = System.Array.Empty<Vec3>();

    /// <summary>The sink the samples on this thread fill, or null (the normal case).</summary>
    public static AeroPartForces? Ambient
    {
        get => _ambient;
        set => _ambient = value;
    }

    /// <summary>The number of parts of the last sample.</summary>
    public int Count { get; private set; }

    /// <summary>How many samples have filled the arrays since <see cref="ResetSamples"/>.</summary>
    public int Samples { get; private set; }

    /// <summary>Each part's force, N, in the frame the sample works in (the body frame as the session calls it).</summary>
    public Vec3[] Force => _force;

    /// <summary>Each part's moment about the centre of mass, N m, same frame.</summary>
    public Vec3[] Torque => _torque;

    /// <summary>Makes room for <paramref name="count"/> parts (only a larger list grows the arrays) and clears them. Always true.</summary>
    public bool Prepare(int count)
    {
        if (_force.Length < count)
        {
            _force = new Vec3[count];
            _torque = new Vec3[count];
        }
        else
        {
            System.Array.Clear(_force, 0, count);
            System.Array.Clear(_torque, 0, count);
        }
        Count = count;
        Samples++;
        return true;
    }

    /// <summary>Sets the counter of samples back to zero (before a step).</summary>
    public void ResetSamples() => Samples = 0;

    internal void Set(int index, Vec3 force, Vec3 torque)
    {
        if ((uint)index >= (uint)_force.Length)
            return;
        _force[index] = force;
        _torque[index] = torque;
    }
}
