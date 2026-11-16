// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Runtime.CompilerServices;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 499: the parts of a <see cref="PartBlockList"/> in the vessel body frame about a centre of mass, read without copying a part. A part's body-frame rotation does not depend on the centre of mass, so it is
/// made once per block of the assembly list and kept for as long as that block lives (a servo's step replaces only the blocks of the parts it moved, so the blocks it left are not converted again); the position is the
/// assembly position less the centre of mass, through the same basis change, taken when the part is read. A part read is the same bits as the part
/// <c>CraftAssembly.AssemblyToBodyPose(new Pose(position - centreOfMass, rotation))</c> gives (the conversion of the earlier list, which a moving craft rebuilt for every part every step because the centre of mass moved).
/// Read-only, like every part list.
/// </summary>
public sealed class BodyFramePartList : IReadOnlyList<CraftAssemblyPart>
{
    private static readonly ConditionalWeakTable<CraftAssemblyPart[], Quat[]> Rotations = new();

    private readonly PartBlockList _source;
    private readonly Quat[][] _rotations;
    private readonly Vec3 _centreOfMass;

    /// <summary>The body-frame view of <paramref name="source"/> about <paramref name="centreOfMass"/>.</summary>
    public BodyFramePartList(PartBlockList source, Vec3 centreOfMass)
    {
        _source = source;
        _centreOfMass = centreOfMass;
        _rotations = new Quat[source.BlockCount][];
        for (var b = 0; b < _rotations.Length; b++)
        {
            var block = source.BlockAt(b);
            _rotations[b] = Rotations.GetValue(block, static assemblyBlock =>
            {
                var turned = new Quat[assemblyBlock.Length];
                for (var j = 0; j < turned.Length; j++)
                    turned[j] = CraftAssembly.AssemblyToBodyOrientation(assemblyBlock[j].LocalPose.Rotation);
                return turned;
            });
        }
    }

    /// <inheritdoc />
    public int Count => _source.Count;

    /// <inheritdoc />
    public CraftAssemblyPart this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            var b = index / PartBlockList.BlockSize;
            var j = index % PartBlockList.BlockSize;
            return Make(_source.BlockAt(b)[j], _rotations[b][j]);
        }
    }

    private CraftAssemblyPart Make(CraftAssemblyPart part, Quat bodyRotation) => new(
        part.PartInstanceId,
        part.PartName,
        new Pose(CraftAssembly.AssemblyToBodyPosition(part.LocalPose.Position - _centreOfMass), bodyRotation),
        part.MassKg,
        part.Stage,
        part.AftExtentBelowOrigin,
        MirrorAxis: part.MirrorAxis,
        SymmetryGroupId: part.SymmetryGroupId);

    /// <inheritdoc />
    public IEnumerator<CraftAssemblyPart> GetEnumerator()
    {
        for (var b = 0; b < _rotations.Length; b++)
        {
            var block = _source.BlockAt(b);
            var turned = _rotations[b];
            for (var j = 0; j < block.Length; j++)
                yield return Make(block[j], turned[j]);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
