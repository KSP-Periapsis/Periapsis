// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Plan 1577: which solar panels of a craft are shaded by the craft's own parts. The original casts a ray from each panel's sun-catching transform toward the star and
/// the panel makes nothing while a part is in the way ("Blocked by <part title>"). Here the ray starts at the centre of the panel's box and is tested against the boxes
/// of the other parts (the same <see cref="DragCube"/> boxes the ground contact and the drag occlusion read; no engine physics, ADR-002).
/// <para>
/// <b>[H]</b> what the original ray hits is the part's mesh colliders; a box is a larger body than a cylinder or a truss, so each box is shrunk about its centre by
/// <see cref="BoxScale"/> so a ray that only grazes a round tank's corner is not blocked. A box that contains the ray's origin (a part the panel is mounted flush into) never blocks,
/// and the panel's own part never does. The answer is binary per panel, as the original's is.
/// </para>
/// </summary>
public static class SolarPanelShade
{
    /// <summary>The share of a part box's half extents that blocks the sun [H].</summary>
    public const double BoxScale = 0.85;

    /// <summary>No panel is shaded.</summary>
    public static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>One part's box in the vessel body frame: its centre, three orthonormal axes and half extents; <see cref="Radius"/> bounds it.</summary>
    public readonly struct BodyBox
    {
        public readonly Vec3 Centre, AxisX, AxisY, AxisZ;
        public readonly double HalfX, HalfY, HalfZ, Radius;
        public readonly bool Valid;

        public BodyBox(Vec3 centre, Vec3 ax, Vec3 ay, Vec3 az, double hx, double hy, double hz)
        {
            Centre = centre; AxisX = ax; AxisY = ay; AxisZ = az;
            HalfX = hx; HalfY = hy; HalfZ = hz;
            Radius = System.Math.Sqrt(hx * hx + hy * hy + hz * hz);
            Valid = true;
        }
    }

    /// <summary>The body-frame box of every part (an invalid entry for a part with no box or one in <paramref name="ignoredPartNames"/>), and the part's own origin when it has no box.</summary>
    public static BodyBox[] BuildBoxes(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyDictionary<string, DragCube>? extents, ISet<string>? ignoredPartNames, out Vec3[] origins)
    {
        var boxes = new BodyBox[parts.Count];
        origins = new Vec3[parts.Count];
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            var rot = p.LocalPose.Rotation;
            origins[i] = CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position);
            if (p.PartName is not { } name || extents is null || !PartExtentKey.TryGet(extents, name, p.Variant, p.B9Key, out var cube))
                continue;
            if (ignoredPartNames is not null && ignoredPartNames.Contains(name))
                continue;
            var centre = CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position + rot.Rotate(p.Flipped(new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z))));
            var ax = CraftAssembly.AssemblyToBodyPosition(rot.Rotate(Vec3.UnitX)).Normalized;
            var ay = CraftAssembly.AssemblyToBodyPosition(rot.Rotate(Vec3.UnitY)).Normalized;
            var az = CraftAssembly.AssemblyToBodyPosition(rot.Rotate(Vec3.UnitZ)).Normalized;
            boxes[i] = new BodyBox(centre, ax, ay, az,
                cube.Extent.X * 0.5 * BoxScale, cube.Extent.Y * 0.5 * BoxScale, cube.Extent.Z * 0.5 * BoxScale);
        }
        return boxes;
    }

    /// <summary>
    /// The panels of <paramref name="generators"/> whose ray to the sun meets another part's box, each with the instance id of the nearest part it meets.
    /// </summary>
    /// <param name="parts">The craft's parts.</param>
    /// <param name="generators">The solar panels (<see cref="EcPoolSnapshot.VariableGenerators"/>).</param>
    /// <param name="sunDirectionBodyFrame">Unit direction to the sun in the vessel body frame.</param>
    /// <param name="extents">Part boxes by part name (<c>DragCube</c>); null gives no occluder.</param>
    /// <param name="ignoredPartNames">Parts that never shade (launch clamps).</param>
    public static IReadOnlyDictionary<string, string> Compute(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<EcVariableGenerator> generators, Vec3 sunDirectionBodyFrame,
        IReadOnlyDictionary<string, DragCube>? extents, ISet<string>? ignoredPartNames = null)
    {
        if (generators.Count == 0 || parts.Count < 2 || extents is null)
            return None;
        var boxes = BuildBoxes(parts, extents, ignoredPartNames, out var origins);
        return Compute(parts, generators, sunDirectionBodyFrame, boxes, origins);
    }

    public static IReadOnlyDictionary<string, string> Compute(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<EcVariableGenerator> generators, Vec3 sun, BodyBox[] boxes, Vec3[] origins)
    {
        Dictionary<string, string>? blocked = null;
        var index = new Dictionary<string, int>(parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            if (parts[i].PartInstanceId is { } id)
                index[id] = i;

        for (var g = 0; g < generators.Count; g++)
        {
            var id = generators[g].PartInstanceId;
            if (!index.TryGetValue(id, out var own))
                continue;
            var origin = boxes[own].Valid ? boxes[own].Centre : origins[own];
            var nearest = double.MaxValue;
            var nearestIndex = -1;
            for (var j = 0; j < boxes.Length; j++)
            {
                if (j == own || !boxes[j].Valid)
                    continue;
                if (RayHit(origin, sun, boxes[j]) is { } t && t < nearest)
                {
                    nearest = t;
                    nearestIndex = j;
                }
            }
            if (nearestIndex >= 0 && parts[nearestIndex].PartInstanceId is { } blocker)
                (blocked ??= new Dictionary<string, string>(StringComparer.Ordinal))[id] = blocker;
        }
        return blocked ?? None;
    }

    /// <summary>Distance along the ray at which it enters the box, or null when it misses it or starts inside it.</summary>
    public static double? RayHit(Vec3 origin, Vec3 dir, in BodyBox b)
    {
        var rel = origin - b.Centre;
        // Bounding sphere first: the distance of the centre from the ray.
        var along = -Vec3.Dot(rel, dir);
        if (along < -b.Radius)
            return null;
        var closest = rel + dir * along;
        if (closest.SqrMagnitude > b.Radius * b.Radius)
            return null;

        var tMin = 0.0;
        var tMax = double.MaxValue;
        var inside = true;
        if (!Slab(Vec3.Dot(rel, b.AxisX), Vec3.Dot(dir, b.AxisX), b.HalfX, ref tMin, ref tMax, ref inside)) return null;
        if (!Slab(Vec3.Dot(rel, b.AxisY), Vec3.Dot(dir, b.AxisY), b.HalfY, ref tMin, ref tMax, ref inside)) return null;
        if (!Slab(Vec3.Dot(rel, b.AxisZ), Vec3.Dot(dir, b.AxisZ), b.HalfZ, ref tMin, ref tMax, ref inside)) return null;
        if (inside)
            return null;
        return tMax >= tMin && tMax > 0.0 ? tMin : null;
    }

    private static bool Slab(double d, double v, double half, ref double tMin, ref double tMax, ref bool inside)
    {
        if (System.Math.Abs(d) >= half)
            inside = false;
        if (System.Math.Abs(v) < 1e-12)
            return System.Math.Abs(d) < half;
        var t1 = (-half - d) / v;
        var t2 = (half - d) / v;
        if (t1 > t2)
            (t1, t2) = (t2, t1);
        if (t1 > tMin) tMin = t1;
        if (t2 < tMax) tMax = t2;
        return tMin <= tMax;
    }
}

/// <summary>
/// Plan 1577: the shade of a craft's panels kept between electrical steps, so a ray test is not made for every panel on every step (a physics tick is 10 to 120 Hz; the picture of
/// the shade changes with the craft's turn, not with the tick). One cache belongs to one session.
/// <para>
/// The part boxes are measured once for a part list; the rays are re-cast when the sun direction in the body frame has moved by more than <see cref="DirectionToleranceRadians"/>
/// (about 0.1 degree) or the part list changed, and at most once in <see cref="IntervalSeconds"/> of simulated time (a few Hz) unless the list now holds a different number of parts
/// or there is no answer yet (a stage press, a decoupling or a first call is answered at once).
/// </para>
/// </summary>
public sealed class SolarPanelShadeCache
{
    /// <summary>The least simulated time between two measurements while only the sun direction or the poses changed.</summary>
    public const double IntervalSeconds = 0.25;

    /// <summary>A change of the sun direction smaller than this does not start a measurement.</summary>
    public const double DirectionToleranceRadians = 0.002;

    private IReadOnlyList<CraftAssemblyPart>? _parts;
    private IReadOnlyList<EcVariableGenerator>? _generators;
    private IReadOnlyDictionary<string, DragCube>? _extents;
    private SolarPanelShade.BodyBox[] _boxes = Array.Empty<SolarPanelShade.BodyBox>();
    private Vec3[] _origins = Array.Empty<Vec3>();
    private Vec3 _sun;
    private double _sinceSeconds;
    private bool _measured;
    private IReadOnlyDictionary<string, string> _blocked = SolarPanelShade.None;

    /// <summary>How many times the rays were cast (harness and tests).</summary>
    public int Measurements { get; private set; }

    /// <summary>The panels shaded at the last measurement: panel instance id to the instance id of the part in the way.</summary>
    public IReadOnlyDictionary<string, string> Blocked => _blocked;

    /// <summary>Forgets the answer (a new vessel).</summary>
    public void Reset()
    {
        _parts = null;
        _generators = null;
        _measured = false;
        _blocked = SolarPanelShade.None;
    }

    /// <summary>The shaded panels for this step; measures again only when the rule above says so.</summary>
    public IReadOnlyDictionary<string, string> Update(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<EcVariableGenerator> generators, Vec3 sunDirectionBodyFrame, double deltaSeconds,
        IReadOnlyDictionary<string, DragCube>? extents, ISet<string>? ignoredPartNames)
    {
        if (generators.Count == 0 || extents is null)
        {
            _blocked = SolarPanelShade.None;
            _parts = null;
            _measured = false;
            return _blocked;
        }
        _sinceSeconds += System.Math.Max(0.0, deltaSeconds);
        var structure = !_measured || _parts is null || _parts.Count != parts.Count || !ReferenceEquals(_extents, extents);
        var listChanged = !ReferenceEquals(_parts, parts) || !ReferenceEquals(_generators, generators);
        var moved = Vec3.Dot(_sun, sunDirectionBodyFrame) < System.Math.Cos(DirectionToleranceRadians);
        if (!structure && ((!listChanged && !moved) || _sinceSeconds < IntervalSeconds))
            return _blocked;

        if (structure || !ReferenceEquals(_parts, parts))
        {
            _boxes = SolarPanelShade.BuildBoxes(parts, extents, ignoredPartNames, out _origins);
            _parts = parts;
            _extents = extents;
        }
        _generators = generators;
        _blocked = SolarPanelShade.Compute(parts, generators, sunDirectionBodyFrame, _boxes, _origins);
        _sun = sunDirectionBodyFrame;
        _sinceSeconds = 0.0;
        _measured = true;
        Measurements++;
        return _blocked;
    }
}
