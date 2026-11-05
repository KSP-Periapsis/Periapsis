// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Presentation;

using Math = System.Math; // inside the namespace so it wins over the Periapsis.Sim.Math namespace

/// <summary>
/// Plan 1485: the state of the world before the last physics tick (the universal time, every body centre, every vessel's inertial position and attitude), kept so a frame drawn
/// between two ticks can show the blend of the two instead of the latest tick. The session fills it at the head of each tick (<see cref="Capture"/>); the adapter reads it in
/// <see cref="SimPresentationAdapter.Capture"/>. Interpolation, never extrapolation: it adds up to one tick of latency and never overshoots a landing or a collision.
/// <para>
/// A vessel that is not the same one as in the sample (a stage with a new primary, an EVA, a vessel switch, a vessel destroyed so the list shifted) or has moved further than any
/// real tick could move it (a teleport) is drawn at its current pose. When the primary is such a vessel nothing is blended: the whole frame is the current state.
/// </para>
/// </summary>
public sealed class PoseBlend
{
    /// <summary>No real step moves a vessel in the inertial frame further than this per second of sim time (the fastest heliocentric orbit is under 60 km/s).</summary>
    private const double MaxSpeedMetresPerSecond = 60_000.0;

    private const double MinJumpMetres = 50.0;

    private Vec3[] _bodyCentres = Array.Empty<Vec3>();
    private int _bodyCount;
    private Vec3[] _positions = Array.Empty<Vec3>();
    private Quat[] _attitudes = Array.Empty<Quat>();
    private bool[] _hasAttitude = Array.Empty<bool>();
    private string?[] _names = Array.Empty<string?>();
    private int _vesselCount;

    /// <summary>Universal time of the sample.</summary>
    public double UniversalTime { get; private set; }

    /// <summary>True once a sample was taken and not <see cref="Invalidate"/>d.</summary>
    public bool Valid { get; private set; }

    /// <summary>Forgets the sample: the next frame is drawn at the current state (a teleport the session knows of).</summary>
    public void Invalidate() => Valid = false;

    /// <summary>Takes the world's present state as the sample (call at the head of a tick, before anything moves).</summary>
    public void Capture(SimWorld world, Quat? primaryAttitude, int primaryVesselIndex)
    {
        UniversalTime = world.UniversalTime;
        _bodyCount = world.Bodies.Count;
        if (_bodyCentres.Length < _bodyCount)
            _bodyCentres = new Vec3[_bodyCount];
        for (var i = 0; i < _bodyCount; i++)
            _bodyCentres[i] = world.BodyPositions.TryGetValue(world.Bodies[i].Id, out var centre) ? centre : Vec3.Zero;

        _vesselCount = world.Vessels.Count;
        if (_positions.Length < _vesselCount)
        {
            _positions = new Vec3[_vesselCount];
            _attitudes = new Quat[_vesselCount];
            _hasAttitude = new bool[_vesselCount];
            _names = new string?[_vesselCount];
        }
        for (var i = 0; i < _vesselCount; i++)
        {
            var entry = world.Vessels[i];
            _names[i] = entry.Vessel.Name;
            _positions[i] = SimPresentationAdapter.VesselInertialPosition(world, entry.Vessel);
            if (i == primaryVesselIndex && primaryAttitude is { } attitude)
            {
                _attitudes[i] = attitude;
                _hasAttitude[i] = true;
            }
            else if (entry.Attitude is { } stored)
            {
                _attitudes[i] = stored;
                _hasAttitude[i] = true;
            }
            else
                _hasAttitude[i] = false;
        }
        Valid = true;
    }

    /// <summary>True when the sample is of the same world shape as <paramref name="world"/> and the primary can be blended (same vessel, plausible move, time moved on).</summary>
    internal bool CanBlend(SimWorld world, int primaryVesselIndex)
    {
        if (!Valid || _bodyCount != world.Bodies.Count || _vesselCount != world.Vessels.Count)
            return false;
        if (world.UniversalTime <= UniversalTime || primaryVesselIndex < 0 || primaryVesselIndex >= _vesselCount)
            return false;
        return VesselMatches(world, primaryVesselIndex, SimPresentationAdapter.VesselInertialPosition(world, world.Vessels[primaryVesselIndex].Vessel));
    }

    /// <summary>True when vessel <paramref name="index"/> is the one that was sampled and has not jumped (its current inertial position is <paramref name="now"/>).</summary>
    internal bool VesselMatches(SimWorld world, int index, Vec3 now)
    {
        if (index >= _vesselCount || !string.Equals(_names[index], world.Vessels[index].Vessel.Name, StringComparison.Ordinal))
            return false;
        var bound = MinJumpMetres + MaxSpeedMetresPerSecond * (world.UniversalTime - UniversalTime);
        return (now - _positions[index]).SqrMagnitude <= bound * bound;
    }

    internal Vec3 PreviousPosition(int index) => _positions[index];

    internal bool TryPreviousAttitude(int index, out Quat attitude)
    {
        attitude = _attitudes[index];
        return _hasAttitude[index];
    }

    internal Vec3 PreviousBodyCentre(int bodyIndex) => _bodyCentres[bodyIndex];

    /// <summary>Linear blend of two positions at <paramref name="alpha"/> (0 gives <paramref name="previous"/>, 1 gives <paramref name="current"/>).</summary>
    internal static Vec3 Lerp(Vec3 previous, Vec3 current, double alpha) => previous + (current - previous) * alpha;
}
