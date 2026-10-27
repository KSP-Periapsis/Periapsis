// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 476: the sums behind a craft's centre of mass and scalar moment of inertia, kept for blocks of <see cref="BlockSize"/> parts in list order. A pose or a mass that changes for a few parts makes
/// <see cref="Derive"/> sum those parts' blocks again and keep the rest, so a servo that swings 20 of 621 parts costs 20 parts' sums and not 621. The result is defined by the blocks: the centre of mass and the inertia
/// are the block sums added up in block order, so <see cref="CraftAssembly.ComputeCom"/> and <see cref="MomentOfInertia.Compute(IReadOnlyList{CraftAssemblyPart}, Vec3, IReadOnlyDictionary{string, DragCube}?)"/>
/// (which sum the same blocks from scratch) and a <see cref="MassBlocks"/> brought along by <see cref="Derive"/> give the same bits for the same list. The inertia is the expanded form
/// <c>sum m |r|^2 - 2 c . sum m r + |c|^2 sum m</c> per block (the sums do not depend on the centre of mass <c>c</c>, which is what lets a block be kept); against <c>sum m |r - c|^2</c> it differs by rounding only (about 1e-14 of the
/// value for a craft of 30 m).
/// </summary>
public sealed class MassBlocks
{
    /// <summary>Parts per block.</summary>
    public const int BlockSize = 32;

    private struct Block
    {
        public double Mass;             // sum of m over the parts with m > 0
        public Vec3 Weighted;           // sum of MassPoint * m over the same parts
        public Vec3 Positions;          // sum of LocalPose.Position over every part (the centre when no part has a positive mass)
        public double InertiaMass;      // sum of m over the parts with a mass
        public Vec3 First;              // sum of m * MassPoint over the parts with a mass
        public double Second;           // sum of m * |MassPoint|^2
        public double Shape;            // sum of the part-shape terms (1/18 m (a^2 + b^2 + c^2))
    }

    private readonly Block[] _blocks;
    private readonly int _count;

    private MassBlocks(IReadOnlyList<CraftAssemblyPart> source, IReadOnlyDictionary<string, DragCube>? extents, Block[] blocks)
    {
        Source = source;
        Extents = extents;
        _count = source.Count;
        _blocks = blocks;
    }

    /// <summary>The part list these sums are of.</summary>
    public IReadOnlyList<CraftAssemblyPart> Source { get; }

    /// <summary>The part extents the shape terms were taken with.</summary>
    public IReadOnlyDictionary<string, DragCube>? Extents { get; }

    /// <summary>Sums every block of <paramref name="parts"/>.</summary>
    public static MassBlocks Build(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyDictionary<string, DragCube>? extents)
    {
        var blocks = new Block[BlockCount(parts.Count)];
        for (var b = 0; b < blocks.Length; b++)
            blocks[b] = BlockOf(parts, b, extents);
        return new MassBlocks(parts, extents, blocks);
    }

    /// <summary>
    /// The sums of <paramref name="parts"/>, which is <see cref="Source"/> with the parts at <paramref name="changed"/> posed or weighed differently (the same parts in the same order): the blocks that hold none of them are kept.
    /// </summary>
    public MassBlocks Derive(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<int> changed)
    {
        if (parts.Count != _count)
            return Build(parts, Extents);
        var blocks = (Block[])_blocks.Clone();
        var last = -1;
        for (var k = 0; k < changed.Count; k++)
        {
            var b = changed[k] / BlockSize;
            if (b == last)
                continue;
            last = b;
            blocks[b] = BlockOf(parts, b, Extents);
        }
        // A changed list that is not in ascending order revisits blocks; summing a block twice gives the same bits, so correctness does not need the order.
        return new MassBlocks(parts, Extents, blocks);
    }

    /// <summary>The centre of mass, assembly frame: the mass-point weighted mean, or the mean position when no part has a positive mass.</summary>
    public Vec3 CentreOfMass()
    {
        if (_count == 0)
            return Vec3.Zero;
        double mass = 0;
        var weighted = Vec3.Zero;
        var positions = Vec3.Zero;
        for (var b = 0; b < _blocks.Length; b++)
        {
            mass += _blocks[b].Mass;
            weighted += _blocks[b].Weighted;
            positions += _blocks[b].Positions;
        }
        return mass > 0 ? weighted / mass : positions / _count;
    }

    /// <summary>The scalar moment of inertia about <paramref name="centreOfMass"/> (see <see cref="MomentOfInertia"/>).</summary>
    public double Inertia(Vec3 centreOfMass)
    {
        double sum = 0, shape = 0;
        var centreSqr = centreOfMass.SqrMagnitude;
        for (var b = 0; b < _blocks.Length; b++)
        {
            sum += InertiaOfBlock(_blocks[b], centreOfMass, centreSqr);
            shape += _blocks[b].Shape;
        }
        return sum + shape;
    }

    // ── from scratch, no allocation (the pure functions the session's cache must equal) ─────────────

    /// <summary>The centre of mass of <paramref name="parts"/> from scratch; the same bits as <see cref="CentreOfMass"/> of <see cref="Build"/>.</summary>
    public static Vec3 CentreOfMassOf(IReadOnlyList<CraftAssemblyPart> parts)
    {
        var count = parts.Count;
        if (count == 0)
            return Vec3.Zero;
        double mass = 0;
        var weighted = Vec3.Zero;
        var positions = Vec3.Zero;
        for (var start = 0; start < count; start += BlockSize)
        {
            double blockMass = 0;
            var blockWeighted = Vec3.Zero;
            var blockPositions = Vec3.Zero;
            var end = System.Math.Min(count, start + BlockSize);
            for (var i = start; i < end; i++)
            {
                var p = parts[i];
                blockPositions += p.LocalPose.Position;
                if (p.MassKg is double m && m > 0)
                {
                    blockMass += m;
                    blockWeighted += p.MassPoint * m;
                }
            }
            mass += blockMass;
            weighted += blockWeighted;
            positions += blockPositions;
        }
        return mass > 0 ? weighted / mass : positions / count;
    }

    /// <summary>The inertia of <paramref name="parts"/> about <paramref name="centreOfMass"/> from scratch; the same bits as <see cref="Inertia"/> of <see cref="Build"/>.</summary>
    public static double InertiaOf(IReadOnlyList<CraftAssemblyPart> parts, Vec3 centreOfMass, IReadOnlyDictionary<string, DragCube>? extents)
    {
        double sum = 0, shape = 0;
        var centreSqr = centreOfMass.SqrMagnitude;
        var count = parts.Count;
        for (var b = 0; b < BlockCount(count); b++)
        {
            var block = BlockOf(parts, b, extents);
            sum += InertiaOfBlock(block, centreOfMass, centreSqr);
            shape += block.Shape;
        }
        return sum + shape;
    }

    private static int BlockCount(int count) => (count + BlockSize - 1) / BlockSize;

    private static double InertiaOfBlock(in Block block, Vec3 centreOfMass, double centreSqr) =>
        block.Second - 2.0 * Vec3.Dot(centreOfMass, block.First) + centreSqr * block.InertiaMass;

    private static Block BlockOf(IReadOnlyList<CraftAssemblyPart> parts, int block, IReadOnlyDictionary<string, DragCube>? extents)
    {
        var s = new Block { Weighted = Vec3.Zero, Positions = Vec3.Zero, First = Vec3.Zero };
        var start = block * BlockSize;
        var end = System.Math.Min(parts.Count, start + BlockSize);
        for (var i = start; i < end; i++)
        {
            var p = parts[i];
            s.Positions += p.LocalPose.Position;
            if (p.MassKg is not double m)
                continue;
            var point = p.MassPoint;
            if (m > 0)
            {
                s.Mass += m;
                s.Weighted += point * m;
            }
            s.InertiaMass += m;
            s.First += point * m;
            s.Second += m * point.SqrMagnitude;
            if (extents is not null && p.PartName is not null && Data.Parts.PartExtentKey.TryGet(extents, p.PartName, p.Variant, p.B9Key, out var cube))
            {
                var ext = cube.Extent;
                s.Shape += (1.0 / 18.0) * m * (ext.X * ext.X + ext.Y * ext.Y + ext.Z * ext.Z);
            }
        }
        return s;
    }
}
