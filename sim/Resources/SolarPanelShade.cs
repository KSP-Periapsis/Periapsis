// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Plan 1577: which solar panels of a craft are shaded by the craft's own parts. The original casts a ray from each panel's sun-catching transform toward the star and
/// the panel makes nothing while a part is in the way ("Blocked by &lt;part title&gt;"). No engine physics here (ADR-002).
/// <para>
/// Plan 1677: the parts are tested as their drawn shape, not their drag-cube box. A part with mesh hull points (<see cref="PartHullPoints"/>) is the 26-sided slab
/// hull of its mesh (13 axes of its own frame: the 3 box axes, 6 edge diagonals, 4 corner diagonals; each slab the mesh's least and greatest extent along it, so a round
/// tank is an octagonal prism round its skin, not a square box 0.26 m beyond it); a part without them falls back to its drag box shrunk by <see cref="BoxScale"/>.
/// A panel casts <see cref="SamplesPerPanel"/> rays from a 3 x 3 grid over its own face (its hull's extent across the sun), so a part that covers only a corner of the
/// panel takes only that share of its output: the panel is <see cref="ShadeResult.Blocked"/> only when every ray meets a part, and otherwise makes its
/// <see cref="ShadeResult.LitShare"/> of its power [owner design choice, 2026-11-14: the original is all-or-nothing from one ray; plan 1677 measured the cost].
/// A shape that contains a ray's origin (a part the panel is mounted flush into) never blocks that ray, and the panel's own part never does.
/// </para>
/// </summary>
public static class SolarPanelShade
{
    /// <summary>The share of a drag box's half extents that blocks the sun, for a part with no mesh hull [H].</summary>
    public const double BoxScale = 0.85;

    /// <summary>Rays cast per panel (a 3 x 3 grid over its face).</summary>
    public const int SamplesPerPanel = 9;

    /// <summary>The grid's reach across the panel face, as a share of its half extent (the outer rays sit a little inside the edge).</summary>
    public const double SampleReach = 0.8;

    /// <summary>No panel is shaded.</summary>
    public static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>(StringComparer.Ordinal);

    private static readonly IReadOnlyDictionary<string, double> NoShare = new Dictionary<string, double>(StringComparer.Ordinal);

    /// <summary>Nothing shaded.</summary>
    public static readonly ShadeResult Clear = new(None, NoShare);

    /// <summary>The shade of a craft's panels: the fully blocked ones (panel instance id to the nearest part in the way) and the partly lit ones (panel id to the share of its rays that see the sun, strictly between 0 and 1).</summary>
    public sealed record ShadeResult(IReadOnlyDictionary<string, string> Blocked, IReadOnlyDictionary<string, double> LitShare)
    {
        /// <summary>The share of a panel's output the craft's own parts let through: 0 when blocked, its lit share when partly shaded, else 1.</summary>
        public double ShareOf(string partInstanceId) =>
            Blocked.ContainsKey(partInstanceId) ? 0.0 : LitShare.TryGetValue(partInstanceId, out var s) ? s : 1.0;
    }

    /// <summary>The 13 slab axes in a part's own frame (unit length).</summary>
    private static readonly Vec3[] LocalAxes = MakeAxes();

    private static Vec3[] MakeAxes()
    {
        var raw = new[]
        {
            new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1),
            new Vec3(1, 1, 0), new Vec3(1, -1, 0), new Vec3(1, 0, 1), new Vec3(1, 0, -1), new Vec3(0, 1, 1), new Vec3(0, 1, -1),
            new Vec3(1, 1, 1), new Vec3(1, 1, -1), new Vec3(1, -1, 1), new Vec3(1, -1, -1),
        };
        for (var i = 0; i < raw.Length; i++)
            raw[i] = raw[i].Normalized;
        return raw;
    }

    /// <summary>The slabs of a hull point set along <see cref="LocalAxes"/> (min then max per axis), read once per point array.</summary>
    private static readonly ConditionalWeakTable<Vec3d[], double[]> LocalSlabs = new();

    private static double[] SlabsOf(Vec3d[] points) => LocalSlabs.GetValue(points, pts =>
    {
        var n = LocalAxes.Length;
        var s = new double[2 * n];
        for (var k = 0; k < n; k++)
        {
            s[2 * k] = double.MaxValue;
            s[2 * k + 1] = double.MinValue;
        }
        foreach (var p in pts)
            for (var k = 0; k < n; k++)
            {
                var a = LocalAxes[k];
                var d = p.X * a.X + p.Y * a.Y + p.Z * a.Z;
                if (d < s[2 * k]) s[2 * k] = d;
                if (d > s[2 * k + 1]) s[2 * k + 1] = d;
            }
        return s;
    });

    /// <summary>
    /// Every part's shape in the vessel body frame: a set of slabs (unit axis, least and greatest extent along it) and a bounding sphere. Part <c>i</c> has
    /// <see cref="Count"/>[i] slabs starting at <see cref="Start"/>[i]; 0 slabs is a part with no shape (no hull, no box, or one that never shades).
    /// </summary>
    public sealed class Shapes
    {
        public readonly int[] Start, Count;
        public readonly Vec3[] Axis;
        public readonly double[] Lo, Hi;
        public readonly Vec3[] Centre;
        public readonly double[] Radius;
        /// <summary>The part's origin in the body frame (the ray origin of a panel with no shape).</summary>
        public readonly Vec3[] Origin;

        internal Shapes(int parts, int slabs)
        {
            Start = new int[parts];
            Count = new int[parts];
            Centre = new Vec3[parts];
            Radius = new double[parts];
            Origin = new Vec3[parts];
            Axis = new Vec3[slabs];
            Lo = new double[slabs];
            Hi = new double[slabs];
        }

        public bool Valid(int i) => Count[i] > 0;
    }

    /// <summary>The body-frame shape of every part (see <see cref="Shapes"/>).</summary>
    [MethodImpl((MethodImplOptions)512)]
    public static Shapes BuildShapes(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyDictionary<string, DragCube>? extents, ISet<string>? ignoredPartNames,
        IReadOnlyDictionary<string, Vec3d[]>? hulls = null)
    {
        var shapes = new Shapes(parts.Count, parts.Count * LocalAxes.Length);
        var at = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            var rot = p.LocalPose.Rotation;
            var origin = CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position);
            shapes.Origin[i] = origin;
            shapes.Start[i] = at;
            if (p.PartName is not { } name || (ignoredPartNames is not null && ignoredPartNames.Contains(name)))
                continue;
            if (SupportPointCache.TryHullOf(hulls, p, out var points) && points.Length > 0)
            {
                var local = SlabsOf(points);
                // A flipped part's point F·p along axis a is p along F·a (F is a reflection along one axis, its own inverse and transpose). The map to the body frame is linear,
                // so each axis is the same mix of the three mapped basis vectors as of the unit ones.
                var bx = CraftAssembly.AssemblyToBodyPosition(rot.Rotate(p.Flipped(Vec3.UnitX)));
                var by = CraftAssembly.AssemblyToBodyPosition(rot.Rotate(p.Flipped(Vec3.UnitY)));
                var bz = CraftAssembly.AssemblyToBodyPosition(rot.Rotate(p.Flipped(Vec3.UnitZ)));
                for (var k = 0; k < LocalAxes.Length; k++)
                {
                    var a = LocalAxes[k];
                    var axis = bx * a.X + by * a.Y + bz * a.Z;
                    var shift = Vec3.Dot(axis, origin);
                    shapes.Axis[at + k] = axis;
                    shapes.Lo[at + k] = local[2 * k] + shift;
                    shapes.Hi[at + k] = local[2 * k + 1] + shift;
                }
                shapes.Count[i] = LocalAxes.Length;
            }
            else if (extents is not null && PartExtentKey.TryGet(extents, name, p.Variant, p.B9Key, out var cube))
            {
                var centre = CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position + rot.Rotate(p.Flipped(new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z))));
                for (var k = 0; k < 3; k++)
                {
                    var axis = CraftAssembly.AssemblyToBodyPosition(rot.Rotate(LocalAxes[k])).Normalized;
                    var c = Vec3.Dot(axis, centre);
                    var half = (k == 0 ? cube.Extent.X : k == 1 ? cube.Extent.Y : cube.Extent.Z) * 0.5 * BoxScale;
                    shapes.Axis[at + k] = axis;
                    shapes.Lo[at + k] = c - half;
                    shapes.Hi[at + k] = c + half;
                }
                shapes.Count[i] = 3;
            }
            else
                continue;

            // The first three slabs are the part's own box axes: their middle is a centre, their half widths bound the shape.
            var mid = Vec3.Zero;
            var r2 = 0.0;
            for (var k = 0; k < 3; k++)
            {
                mid += shapes.Axis[at + k] * (0.5 * (shapes.Lo[at + k] + shapes.Hi[at + k]));
                var h = 0.5 * (shapes.Hi[at + k] - shapes.Lo[at + k]);
                r2 += h * h;
            }
            shapes.Centre[i] = mid;
            shapes.Radius[i] = System.Math.Sqrt(r2);
            at += shapes.Count[i];
        }
        return shapes;
    }

    /// <summary>The shade of the panels of <paramref name="generators"/> (see <see cref="ShadeResult"/>).</summary>
    /// <param name="parts">The craft's parts.</param>
    /// <param name="generators">The solar panels (<see cref="EcPoolSnapshot.VariableGenerators"/>).</param>
    /// <param name="sunDirectionBodyFrame">Unit direction to the sun in the vessel body frame.</param>
    /// <param name="extents">Part boxes by part name (<c>DragCube</c>), the shape of a part with no hull.</param>
    /// <param name="ignoredPartNames">Parts that never shade (launch clamps).</param>
    /// <param name="hulls">Mesh hull points by part key (<see cref="PartHullPoints"/>); null: boxes only.</param>
    public static ShadeResult Compute(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<EcVariableGenerator> generators, Vec3 sunDirectionBodyFrame,
        IReadOnlyDictionary<string, DragCube>? extents, ISet<string>? ignoredPartNames = null, IReadOnlyDictionary<string, Vec3d[]>? hulls = null)
    {
        if (generators.Count == 0 || parts.Count < 2 || (extents is null && hulls is null))
            return Clear;
        return Compute(parts, generators, sunDirectionBodyFrame, BuildShapes(parts, extents, ignoredPartNames, hulls));
    }

    [MethodImpl((MethodImplOptions)512)]
    public static ShadeResult Compute(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<EcVariableGenerator> generators, Vec3 sun, Shapes shapes)
    {
        Dictionary<string, string>? blocked = null;
        Dictionary<string, double>? lit = null;
        var index = new Dictionary<string, int>(parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            if (parts[i].PartInstanceId is { } id)
                index[id] = i;

        Span<Vec3> origins = stackalloc Vec3[SamplesPerPanel];
        var candidates = new List<int>();
        for (var g = 0; g < generators.Count; g++)
        {
            var id = generators[g].PartInstanceId;
            if (!index.TryGetValue(id, out var own))
                continue;
            var count = SampleOrigins(shapes, own, sun, origins, out var reach);

            // The rays are parallel and within `reach` of the panel's middle: a part whose sphere is farther than that from the middle ray, or wholly behind it, meets none.
            candidates.Clear();
            var mid = origins[0];
            for (var j = 0; j < parts.Count; j++)
            {
                if (j == own || !shapes.Valid(j))
                    continue;
                var rel = shapes.Centre[j] - mid;
                var along = Vec3.Dot(rel, sun);
                var r = shapes.Radius[j] + reach;
                if (along < -r)
                    continue;
                if ((rel - sun * along).SqrMagnitude > r * r)
                    continue;
                candidates.Add(j);
            }

            // A ray is shaded by the first part it meets (any part will do); the nearest is looked for only to name the blocker of a panel no ray of which sees the sun.
            var clear = 0;
            var last = -1;
            for (var s = 0; s < count; s++)
            {
                var hit = false;
                if (last >= 0 && RayHit(origins[s], sun, shapes, last) is not null)
                    hit = true;
                else
                    foreach (var j in candidates)
                        if (j != last && RayHit(origins[s], sun, shapes, j) is not null)
                        {
                            hit = true;
                            last = j;
                            break;
                        }
                if (!hit)
                    clear++;
            }
            if (clear == count)
                continue;
            if (clear == 0)
            {
                var nearest = double.MaxValue;
                var nearestIndex = -1;
                foreach (var j in candidates)
                    if (RayHit(origins[0], sun, shapes, j) is { } t && t < nearest)
                    {
                        nearest = t;
                        nearestIndex = j;
                    }
                if (nearestIndex < 0)
                    nearestIndex = last;
                if (parts[nearestIndex].PartInstanceId is { } blocker)
                    (blocked ??= new Dictionary<string, string>(StringComparer.Ordinal))[id] = blocker;
            }
            else
                (lit ??= new Dictionary<string, double>(StringComparer.Ordinal))[id] = (double)clear / count;
        }
        return blocked is null && lit is null ? Clear : new ShadeResult(blocked ?? None, lit ?? NoShare);
    }

    /// <summary>
    /// The ray origins of a panel: a 3 x 3 grid over its face, the face spanned by the two of its own box axes most across the sun (index 0 is the middle).
    /// <paramref name="reach"/> is how far the outermost origin lies from the middle. A panel with no shape casts its one ray from its origin.
    /// </summary>
    public static int SampleOrigins(Shapes shapes, int panel, Vec3 sun, Span<Vec3> origins, out double reach)
    {
        if (!shapes.Valid(panel))
        {
            origins[0] = shapes.Origin[panel];
            reach = 0.0;
            return 1;
        }
        var at = shapes.Start[panel];
        // The box axis most along the sun is the face's normal; the other two span it.
        var normal = 0;
        var best = -1.0;
        for (var k = 0; k < 3; k++)
        {
            var d = System.Math.Abs(Vec3.Dot(shapes.Axis[at + k], sun));
            if (d > best)
            {
                best = d;
                normal = k;
            }
        }
        var u = at + (normal + 1) % 3;
        var v = at + (normal + 2) % 3;
        var hu = 0.5 * (shapes.Hi[u] - shapes.Lo[u]) * SampleReach;
        var hv = 0.5 * (shapes.Hi[v] - shapes.Lo[v]) * SampleReach;
        var centre = shapes.Centre[panel];
        var n = 0;
        origins[n++] = centre;
        for (var a = -1; a <= 1; a++)
            for (var b = -1; b <= 1; b++)
                if (a != 0 || b != 0)
                    origins[n++] = centre + shapes.Axis[u] * (a * hu) + shapes.Axis[v] * (b * hv);
        reach = System.Math.Sqrt(hu * hu + hv * hv);
        return n;
    }

    /// <summary>Distance along the ray at which it enters part <paramref name="j"/>'s shape, or null when it misses it or starts inside it.</summary>
    public static double? RayHit(Vec3 origin, Vec3 dir, Shapes shapes, int j)
    {
        var tMin = 0.0;
        var tMax = double.MaxValue;
        var inside = true;
        var start = shapes.Start[j];
        var end = start + shapes.Count[j];
        for (var k = start; k < end; k++)
        {
            var axis = shapes.Axis[k];
            if (!Slab(Vec3.Dot(origin, axis), Vec3.Dot(dir, axis), shapes.Lo[k], shapes.Hi[k], ref tMin, ref tMax, ref inside))
                return null;
        }
        if (inside)
            return null;
        return tMax >= tMin && tMax > 0.0 ? tMin : null;
    }

    private static bool Slab(double d, double v, double lo, double hi, ref double tMin, ref double tMax, ref bool inside)
    {
        if (d <= lo || d >= hi)
            inside = false;
        if (System.Math.Abs(v) < 1e-12)
            return d > lo && d < hi;
        var t1 = (lo - d) / v;
        var t2 = (hi - d) / v;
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
/// The part shapes are measured once for a part list; the rays are re-cast when the sun direction in the body frame has moved by more than <see cref="DirectionToleranceRadians"/>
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
    private SolarPanelShade.Shapes? _shapes;
    private Vec3 _sun;
    private double _sinceSeconds;
    private bool _measured;
    private SolarPanelShade.ShadeResult _result = SolarPanelShade.Clear;

    /// <summary>How many times the rays were cast (harness and tests).</summary>
    public int Measurements { get; private set; }

    /// <summary>The panels fully shaded at the last measurement: panel instance id to the instance id of the part in the way.</summary>
    public IReadOnlyDictionary<string, string> Blocked => _result.Blocked;

    /// <summary>The whole answer of the last measurement (blocked and partly lit panels).</summary>
    public SolarPanelShade.ShadeResult Result => _result;

    /// <summary>Forgets the answer (a new vessel).</summary>
    public void Reset()
    {
        _parts = null;
        _generators = null;
        _measured = false;
        _result = SolarPanelShade.Clear;
    }

    /// <summary>The shade for this step; measures again only when the rule above says so.</summary>
    public SolarPanelShade.ShadeResult Update(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<EcVariableGenerator> generators, Vec3 sunDirectionBodyFrame, double deltaSeconds,
        IReadOnlyDictionary<string, DragCube>? extents, ISet<string>? ignoredPartNames, IReadOnlyDictionary<string, Vec3d[]>? hulls = null)
    {
        if (generators.Count == 0 || (extents is null && hulls is null))
        {
            _result = SolarPanelShade.Clear;
            _parts = null;
            _measured = false;
            return _result;
        }
        _sinceSeconds += System.Math.Max(0.0, deltaSeconds);
        var structure = !_measured || _parts is null || _parts.Count != parts.Count || !ReferenceEquals(_extents, extents);
        var listChanged = !ReferenceEquals(_parts, parts) || !ReferenceEquals(_generators, generators);
        var moved = Vec3.Dot(_sun, sunDirectionBodyFrame) < System.Math.Cos(DirectionToleranceRadians);
        if (!structure && ((!listChanged && !moved) || _sinceSeconds < IntervalSeconds))
            return _result;

        if (structure || _shapes is null || !ReferenceEquals(_parts, parts))
        {
            _shapes = SolarPanelShade.BuildShapes(parts, extents, ignoredPartNames, hulls);
            _parts = parts;
            _extents = extents;
        }
        _generators = generators;
        _result = SolarPanelShade.Compute(parts, generators, sunDirectionBodyFrame, _shapes);
        _sun = sunDirectionBodyFrame;
        _sinceSeconds = 0.0;
        _measured = true;
        Measurements++;
        return _result;
    }
}
