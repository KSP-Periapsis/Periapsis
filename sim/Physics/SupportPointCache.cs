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
/// corner with the largest dot product is the support point. The corners of a part are scanned once, for its best corner per direction (plan 618), and the parts are grouped in blocks of <see cref="PartsPerBlock"/> parts, each block keeping
/// its best corner per direction among its parts' bests, so a pose change of a few parts measures those parts and the blocks they are in (and only those); a mass change measures nothing, because the winning corner does not depend on the
/// centre of mass, which is taken off only when the points are read.
/// </para>
/// <para>
/// The winner of a direction is chosen on the corner's body-frame position before the centre of mass is taken off, the first corner in part order on an exact tie, so the answer depends only on the poses: the same for a cache that was
/// brought along by updates and one built from scratch. (The first best of each part, then the first best of the parts in order, is the first best of all the corners in order: the same winner as one scan of every corner.)
/// </para>
/// <para>
/// Plan 618: a cache built from the one before it (a stage press takes parts away, and with the mesh points of plan 541 a part has hundreds of corners, so scanning all of them again for each of the 50 directions took 40 to 80 ms on the
/// 600-part benchmark craft) takes the per-part bests of each part that is still there with the same name, variant and pose, and scans the corners of the others.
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

    /// <summary>The best corner of each part and direction (index part * directions + direction), and its dot product before the centre of mass is taken off; unused for a part that is not counted.</summary>
    private readonly Vec3[] _partCorner;
    private readonly double[] _partValue;

    /// <summary>The best corner of each block and direction, its value, and whether the block has one.</summary>
    private readonly Vec3[] _blockCorner;
    private readonly double[] _blockValue;
    private readonly bool[] _blockHas;
    private readonly int _blocks;

    private Vec3[] _scratch = new Vec3[64];
    private Vec3[] _scratchBody = new Vec3[64];

    /// <summary>The part list whose poses the corners stand at.</summary>
    public IReadOnlyList<CraftAssemblyPart> Source { get; private set; }

    /// <summary>Builds the corners of <paramref name="parts"/> and the best corner of every block and direction.</summary>
    /// <param name="parts">The craft's parts, assembly frame.</param>
    /// <param name="partExtentsByPartName"><c>DragCube</c> per part name.</param>
    /// <param name="excludedPartNames">Part names that do not count (wheels, legs, launch clamps).</param>
    /// <param name="hullPointsByPartName">Plan 541: the points of each part's drawn mesh (<see cref="Data.Parts.PartHullPoints"/>, same keys as the extents). A part that has them contributes them in place of its box's 8 corners, so a round
    /// part does not stand on a corner beyond its skin; a part without them keeps its box.</param>
    /// <param name="previous">Plan 618: a cache built for the same extents and mesh points (another list of the same craft: a stage press, a decoupling); the parts of it that are in <paramref name="parts"/> with the same name, variant and pose
    /// (bit for bit) and the same counting take its per-part bests.</param>
    public SupportPointCache(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyDictionary<string, Data.Parts.DragCube>? partExtentsByPartName, ISet<string>? excludedPartNames,
        IReadOnlyDictionary<string, Data.Geometry.Vec3d[]>? hullPointsByPartName = null, SupportPointCache? previous = null)
    {
        Source = parts;
        _extents = partExtentsByPartName;
        _hulls = hullPointsByPartName;
        Directions = hullPointsByPartName is { Count: > 0 } ? MeshDirections : BaseDirections;
        _counted = new bool[parts.Count];
        _partCorner = new Vec3[parts.Count * Directions.Length];
        _partValue = new double[parts.Count * Directions.Length];
        _blocks = (parts.Count + PartsPerBlock - 1) / PartsPerBlock;
        _blockCorner = new Vec3[_blocks * Directions.Length];
        _blockValue = new double[_blocks * Directions.Length];
        _blockHas = new bool[_blocks * Directions.Length];

        Dictionary<string, int>? previousIndexById = null;
        var usable = previous is not null && ReferenceEquals(previous._extents, _extents) && ReferenceEquals(previous._hulls, _hulls) && previous.Directions.Length == Directions.Length;
        if (usable)
        {
            previousIndexById = new Dictionary<string, int>(previous!.Source.Count, StringComparer.Ordinal);
            for (var j = 0; j < previous.Source.Count; j++)
                if (previous.Source[j].PartInstanceId is { } id)
                    previousIndexById[id] = j;
        }

        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            _counted[i] = !(excludedPartNames is not null && p.PartName is not null && excludedPartNames.Contains(p.PartName));
            if (!_counted[i])
                continue;
            if (previousIndexById is not null && p.PartInstanceId is { } pid && previousIndexById.TryGetValue(pid, out var j)
                && previous!._counted[j] && SamePart(previous.Source[j], p))
            {
                Array.Copy(previous._partCorner, j * Directions.Length, _partCorner, i * Directions.Length, Directions.Length);
                Array.Copy(previous._partValue, j * Directions.Length, _partValue, i * Directions.Length, Directions.Length);
                continue;
            }
            MeasurePart(i);
        }
        for (var b = 0; b < _blocks; b++)
            RescanBlock(b);
    }

    private static bool SamePart(CraftAssemblyPart a, CraftAssemblyPart b) =>
        string.Equals(a.PartName, b.PartName, StringComparison.Ordinal) && string.Equals(a.Variant, b.Variant, StringComparison.Ordinal) && string.Equals(a.B9Key, b.B9Key, StringComparison.Ordinal) && a.MirrorAxis == b.MirrorAxis
        && SameBits(a.LocalPose.Position.X, b.LocalPose.Position.X) && SameBits(a.LocalPose.Position.Y, b.LocalPose.Position.Y) && SameBits(a.LocalPose.Position.Z, b.LocalPose.Position.Z)
        && SameBits(a.LocalPose.Rotation.X, b.LocalPose.Rotation.X) && SameBits(a.LocalPose.Rotation.Y, b.LocalPose.Rotation.Y)
        && SameBits(a.LocalPose.Rotation.Z, b.LocalPose.Rotation.Z) && SameBits(a.LocalPose.Rotation.W, b.LocalPose.Rotation.W);

    /// <summary>True when two numbers are the same bits (the cache reuses a part's measurement only when its pose is exactly what was measured).</summary>
    private static bool SameBits(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    /// <summary>True when the cache holds no corner (no counted part).</summary>
    public bool IsEmpty
    {
        get
        {
            for (var i = 0; i < _blockHas.Length; i++)
                if (_blockHas[i])
                    return false;
            return true;
        }
    }

    private bool TryHull(CraftAssemblyPart p, out Data.Geometry.Vec3d[] points) => TryHullOf(_hulls, p, out points);

    /// <summary>The hull points of a part for its variant and B9 subtypes (the most specific entry <paramref name="hulls"/> has); false when it has none.</summary>
    public static bool TryHullOf(IReadOnlyDictionary<string, Data.Geometry.Vec3d[]>? hulls, CraftAssemblyPart p, out Data.Geometry.Vec3d[] points)
    {
        var _hulls = hulls;
        points = Array.Empty<Data.Geometry.Vec3d>();
        if (_hulls is null || p.PartName is not { } name)
            return false;
        // Plan 679: the points of the objects the part's saved B9 subtypes show (with its variant's, else alone).
        if (p.B9Key is { } b9)
        {
            if (!string.IsNullOrWhiteSpace(p.Variant) && _hulls.TryGetValue(Data.Parts.PartExtentKey.Of(name, p.Variant, b9), out var b9VariantPoints) && b9VariantPoints.Length > 0)
            {
                points = b9VariantPoints;
                return true;
            }
            if (_hulls.TryGetValue(Data.Parts.PartExtentKey.Of(name, null, b9), out var b9Points) && b9Points.Length > 0)
            {
                points = b9Points;
                return true;
            }
        }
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

    /// <summary>Writes the corners of part <paramref name="i"/> into the scratch buffer and returns how many.</summary>
    private int FillCorners(int i)
    {
        var p = Source[i];
        var count = CornerCount(p);
        if (_scratch.Length < count)
            _scratch = new Vec3[System.Math.Max(count, _scratch.Length * 2)];
        var at = 0;
        if (TryHull(p, out var hull))
        {
            var rot = p.LocalPose.Rotation;
            // A point of the mesh that lies outside the part's box (a deployed dish, a fairing's whole shell, a leg's foot) is held to the box: the contact never reaches farther than the box did.
            var hasBox = p.PartName is { } boxName && _extents is not null && Data.Parts.PartExtentKey.TryGet(_extents, boxName, p.Variant, p.B9Key, out _);
            Data.Parts.DragCube? box = null;
            if (hasBox)
            {
                Data.Parts.PartExtentKey.TryGet(_extents!, p.PartName!, p.Variant, p.B9Key, out var found);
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
                _scratch[at++] = p.LocalPose.Position + rot.Rotate(p.Flipped(new Vec3(x, y, z)));
            }
        }
        else if (p.PartName is { } name && _extents is not null && Data.Parts.PartExtentKey.TryGet(_extents, name, p.Variant, p.B9Key, out var cube))
        {
            var rot = p.LocalPose.Rotation;
            var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
            var half = new Vec3(cube.Extent.X * 0.5, cube.Extent.Y * 0.5, cube.Extent.Z * 0.5);
            for (var sx = -1; sx <= 1; sx += 2)
                for (var sy = -1; sy <= 1; sy += 2)
                    for (var sz = -1; sz <= 1; sz += 2)
                    {
                        var local = centreLocal + new Vec3(sx * half.X, sy * half.Y, sz * half.Z);
                        _scratch[at++] = p.LocalPose.Position + rot.Rotate(p.Flipped(local));
                    }
        }
        else
        {
            _scratch[at++] = p.LocalPose.Position;
        }
        return at;
    }

    /// <summary>Finds the best corner of part <paramref name="i"/> for each direction (the first of equals, in corner order).</summary>
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    private void MeasurePart(int i)
    {
        var count = FillCorners(i);
        // The body frame of each corner once, not once for each of the directions.
        if (_scratchBody.Length < count)
            _scratchBody = new Vec3[_scratch.Length];
        for (var c = 0; c < count; c++)
            _scratchBody[c] = CraftAssembly.AssemblyToBodyPosition(_scratch[c]);
        var corners = _scratchBody;
        for (var d = 0; d < Directions.Length; d++)
        {
            var dir = Directions[d];
            var best = -1;
            var bestDot = 0.0;
            for (var c = 0; c < count; c++)
            {
                var dot = Vec3.Dot(corners[c], dir);
                if (best < 0 || dot > bestDot)
                {
                    best = c;
                    bestDot = dot;
                }
            }
            // The corner is kept in the assembly frame (the centre of mass is taken off in it).
            _partCorner[i * Directions.Length + d] = _scratch[best];
            _partValue[i * Directions.Length + d] = bestDot;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    private void RescanBlock(int block)
    {
        var first = System.Math.Min(block * PartsPerBlock, Source.Count);
        var last = System.Math.Min((block + 1) * PartsPerBlock, Source.Count);
        for (var d = 0; d < Directions.Length; d++)
        {
            var has = false;
            var bestDot = 0.0;
            var bestCorner = default(Vec3);
            for (var i = first; i < last; i++)
            {
                if (!_counted[i])
                    continue;
                var dot = _partValue[i * Directions.Length + d];
                if (!has || dot > bestDot)
                {
                    has = true;
                    bestDot = dot;
                    bestCorner = _partCorner[i * Directions.Length + d];
                }
            }
            _blockHas[block * Directions.Length + d] = has;
            _blockValue[block * Directions.Length + d] = bestDot;
            _blockCorner[block * Directions.Length + d] = bestCorner;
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
            MeasurePart(i);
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
        if (IsEmpty)
            return result;
        for (var d = 0; d < Directions.Length; d++)
        {
            var has = false;
            var bestDot = 0.0;
            var bestCorner = default(Vec3);
            for (var b = 0; b < _blocks; b++)
            {
                if (!_blockHas[b * Directions.Length + d])
                    continue;
                var dot = _blockValue[b * Directions.Length + d];
                if (!has || dot > bestDot)
                {
                    has = true;
                    bestDot = dot;
                    bestCorner = _blockCorner[b * Directions.Length + d];
                }
            }
            var point = CraftAssembly.AssemblyToBodyPosition(bestCorner - centreOfMass);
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
