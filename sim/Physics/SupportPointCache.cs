// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 474: the craft's extreme box corners (the hull the ground contact rests on, <see cref="VesselCollisionShape.SupportPoints"/>) kept between steps, so that a servo that moved a few parts, or a burn that changed the masses, does not
/// scan every corner of every part again.
/// <para>
/// Every counted part's <c>DragCube</c> box gives 8 corners (a part with no cube, one point at its origin), in the assembly frame and before the centre of mass is taken off. For each of the 26 directions of the <c>{-1,0,1}</c> cube the
/// corner with the largest dot product is the support point. The corners are grouped in blocks of <see cref="PartsPerBlock"/> parts and each block keeps its best corner per direction, so a pose change of a few parts measures the
/// blocks they are in (and only those); a mass change measures nothing, because the winning corner does not depend on the centre of mass, which is taken off only when the points are read.
/// </para>
/// <para>
/// The winner of a direction is chosen on the corner's body-frame position before the centre of mass is taken off, the first corner in part order on an exact tie, so the answer depends only on the poses: the same for a cache that was
/// brought along by updates and one built from scratch.
/// </para>
/// </summary>
public sealed class SupportPointCache
{
    /// <summary>How many parts share one block of best corners.</summary>
    public const int PartsPerBlock = 32;

    private static readonly Vec3[] BaseDirections = MakeDirections();

    /// <summary>
    /// Plan 541: with mesh points the 26 directions are joined by 24 steep ones (each body axis, both ways, tilted 17 degrees towards each of the four sides): a flat round base (an engine's skirt) that stands lower than the
    /// parts round it is then held up by a ring of its rim points, not by the two or three the 26 happen to pick (a box's corners were four, which is what kept a rocket standing).
    /// </summary>
    private static readonly Vec3[] MeshDirections = MakeMeshDirections();

    private static Vec3[] MakeMeshDirections()
    {
        var list = new List<Vec3>(BaseDirections);
        for (var axis = 0; axis < 3; axis++)
            foreach (var sign in new[] { -1.0, 1.0 })
                foreach (var (a, b) in new[] { (0.3, 0.0), (-0.3, 0.0), (0.0, 0.3), (0.0, -0.3) })
                {
                    var v = new double[3];
                    v[axis] = sign;
                    v[(axis + 1) % 3] = a;
                    v[(axis + 2) % 3] = b;
                    list.Add(new Vec3(v[0], v[1], v[2]));
                }
        return list.ToArray();
    }

    private readonly Vec3[] Directions;

    private static Vec3[] MakeDirections()
    {
        var list = new List<Vec3>(26);
        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
                for (var dz = -1; dz <= 1; dz++)
                    if (dx != 0 || dy != 0 || dz != 0)
                        list.Add(new Vec3(dx, dy, dz));
        return list.ToArray();
    }

    private readonly IReadOnlyDictionary<string, Data.Parts.DragCube>? _extents;
    private readonly IReadOnlyDictionary<string, Data.Geometry.Vec3d[]>? _hulls;
    private readonly bool[] _counted;
    private readonly int[] _start;
    private readonly Vec3[] _corners;
    private readonly double[] _bestValue;
    private readonly int[] _bestCorner;
    private readonly int _blocks;

    /// <summary>The part list whose poses the corners stand at.</summary>
    public IReadOnlyList<CraftAssemblyPart> Source { get; private set; }

    /// <summary>Builds the corners of <paramref name="parts"/> and the best corner of every block and direction.</summary>
    /// <param name="parts">The craft's parts, assembly frame.</param>
    /// <param name="partExtentsByPartName"><c>DragCube</c> per part name.</param>
    /// <param name="excludedPartNames">Part names that do not count (wheels, legs, launch clamps).</param>
    /// <param name="hullPointsByPartName">Plan 541: the points of each part's drawn mesh (<see cref="Data.Parts.PartHullPoints"/>, same keys as the extents). A part that has them contributes them in place of its box's 8 corners, so a round
    /// part does not stand on a corner beyond its skin; a part without them keeps its box.</param>
    public SupportPointCache(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyDictionary<string, Data.Parts.DragCube>? partExtentsByPartName, ISet<string>? excludedPartNames,
        IReadOnlyDictionary<string, Data.Geometry.Vec3d[]>? hullPointsByPartName = null)
    {
        Source = parts;
        _extents = partExtentsByPartName;
        _hulls = hullPointsByPartName;
        Directions = hullPointsByPartName is { Count: > 0 } ? MeshDirections : BaseDirections;
        _counted = new bool[parts.Count];
        _start = new int[parts.Count + 1];
        var total = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            _counted[i] = !(excludedPartNames is not null && p.PartName is not null && excludedPartNames.Contains(p.PartName));
            _start[i] = total;
            if (_counted[i])
                total += CornerCount(p);
        }
        _start[parts.Count] = total;
        _corners = new Vec3[total];
        _blocks = (parts.Count + PartsPerBlock - 1) / PartsPerBlock;
        _bestValue = new double[_blocks * Directions.Length];
        _bestCorner = new int[_blocks * Directions.Length];
        for (var i = 0; i < parts.Count; i++)
            if (_counted[i])
                FillCorners(i);
        for (var b = 0; b < _blocks; b++)
            RescanBlock(b);
    }

    /// <summary>True when the cache holds no corner (no counted part).</summary>
    public bool IsEmpty => _corners.Length == 0;

    private bool TryHull(CraftAssemblyPart p, out Data.Geometry.Vec3d[] points)
    {
        points = Array.Empty<Data.Geometry.Vec3d>();
        if (_hulls is null || p.PartName is not { } name)
            return false;
        if (!string.IsNullOrWhiteSpace(p.Variant) && _hulls.TryGetValue(Data.Parts.PartExtentKey.Of(name, p.Variant), out var variantPoints) && variantPoints.Length > 0)
        {
            points = variantPoints;
            return true;
        }
        if (_hulls.TryGetValue(name, out var plain) && plain.Length > 0)
        {
            points = plain;
            return true;
        }
        return false;
    }

    private int CornerCount(CraftAssemblyPart p) =>
        TryHull(p, out var hull) ? hull.Length : p.PartName is { } name && _extents is not null && _extents.ContainsKey(name) ? 8 : 1;

    private void FillCorners(int i)
    {
        var p = Source[i];
        var at = _start[i];
        if (TryHull(p, out var hull))
        {
            var rot = p.LocalPose.Rotation;
            // A point of the mesh that lies outside the part's box (a deployed dish, a fairing's whole shell, a leg's foot) is held to the box: the contact never reaches farther than the box did.
            var hasBox = p.PartName is { } boxName && _extents is not null && Data.Parts.PartExtentKey.TryGet(_extents, boxName, p.Variant, out _);
            Data.Parts.DragCube? box = null;
            if (hasBox)
            {
                Data.Parts.PartExtentKey.TryGet(_extents!, p.PartName!, p.Variant, out var found);
                box = found;
            }
            foreach (var h in hull)
            {
                double x = h.X, y = h.Y, z = h.Z;
                if (box is { } b)
                {
                    x = System.Math.Clamp(x, b.Centre.X - b.Extent.X * 0.5, b.Centre.X + b.Extent.X * 0.5);
                    y = System.Math.Clamp(y, b.Centre.Y - b.Extent.Y * 0.5, b.Centre.Y + b.Extent.Y * 0.5);
                    z = System.Math.Clamp(z, b.Centre.Z - b.Extent.Z * 0.5, b.Centre.Z + b.Extent.Z * 0.5);
                }
                _corners[at++] = p.LocalPose.Position + rot.Rotate(new Vec3(x, y, z));
            }
        }
        else if (p.PartName is { } name && _extents is not null && Data.Parts.PartExtentKey.TryGet(_extents, name, p.Variant, out var cube))
        {
            var rot = p.LocalPose.Rotation;
            var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
            var half = new Vec3(cube.Extent.X * 0.5, cube.Extent.Y * 0.5, cube.Extent.Z * 0.5);
            for (var sx = -1; sx <= 1; sx += 2)
                for (var sy = -1; sy <= 1; sy += 2)
                    for (var sz = -1; sz <= 1; sz += 2)
                    {
                        var local = centreLocal + new Vec3(sx * half.X, sy * half.Y, sz * half.Z);
                        _corners[at++] = p.LocalPose.Position + rot.Rotate(local);
                    }
        }
        else
        {
            _corners[at] = p.LocalPose.Position;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    private void RescanBlock(int block)
    {
        var first = _start[System.Math.Min(block * PartsPerBlock, Source.Count)];
        var last = _start[System.Math.Min((block + 1) * PartsPerBlock, Source.Count)];
        for (var d = 0; d < Directions.Length; d++)
        {
            var dir = Directions[d];
            var best = -1;
            var bestDot = 0.0;
            for (var c = first; c < last; c++)
            {
                var dot = Vec3.Dot(CraftAssembly.AssemblyToBodyPosition(_corners[c]), dir);
                if (best < 0 || dot > bestDot)
                {
                    best = c;
                    bestDot = dot;
                }
            }
            _bestCorner[block * Directions.Length + d] = best;
            _bestValue[block * Directions.Length + d] = bestDot;
        }
    }

    /// <summary>
    /// Brings the corners to <paramref name="parts"/>, the same parts in the same order with other poses (<paramref name="posesChanged"/>: the indices whose pose is not the one the cache stands at); measures only the blocks those parts are in.
    /// Changes the cache in place.
    /// </summary>
    public void Update(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<int> posesChanged)
    {
        Source = parts;
        var dirty = new bool[_blocks];
        foreach (var i in posesChanged)
        {
            if (!_counted[i])
                continue;
            FillCorners(i);
            dirty[i / PartsPerBlock] = true;
        }
        for (var b = 0; b < _blocks; b++)
            if (dirty[b])
                RescanBlock(b);
    }

    /// <summary>
    /// The support points relative to <paramref name="centreOfMass"/> (assembly frame), in the vessel body frame, de-duplicated within
    /// <see cref="VesselCollisionShape.SupportPointMergeMetres"/>: what <see cref="VesselCollisionShape.SupportPoints"/> returns for the parts the cache stands at.
    /// </summary>
    public List<Vec3> Points(Vec3 centreOfMass)
    {
        var result = new List<Vec3>();
        if (_corners.Length == 0)
            return result;
        for (var d = 0; d < Directions.Length; d++)
        {
            var best = -1;
            var bestDot = 0.0;
            for (var b = 0; b < _blocks; b++)
            {
                var corner = _bestCorner[b * Directions.Length + d];
                if (corner < 0)
                    continue;
                var dot = _bestValue[b * Directions.Length + d];
                if (best < 0 || dot > bestDot)
                {
                    best = corner;
                    bestDot = dot;
                }
            }
            var point = CraftAssembly.AssemblyToBodyPosition(_corners[best] - centreOfMass);
            var duplicate = false;
            foreach (var existing in result)
                if ((existing - point).Magnitude < VesselCollisionShape.SupportPointMergeMetres)
                {
                    duplicate = true;
                    break;
                }
            if (!duplicate)
                result.Add(point);
        }
        return result;
    }
}
