// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Where a compound part (fuel line, strut) reaches (plan 237, docs/01 §12.6.5): the saved <c>PARTDATA</c>
/// <c>pos</c>, <c>rot</c> and <c>dir</c>, all in the part's own local frame, raw as the craft writes them. The
/// renderer lays the part's line from the part origin to <see cref="Position"/>.
/// </summary>
public readonly record struct LinkedMeshAttachment(Vec3 Position, Quat Rotation, Vec3 Direction)
{
    /// <summary>
    /// Read from a craft part, or null when its <c>PARTDATA</c> has no <c>pos</c> or the part is known not to carry a
    /// <c>CModuleLinkedMesh</c>. With no definition at hand a part with a <c>PARTDATA pos</c> is taken as linked.
    /// A missing <c>rot</c> reads as identity and a missing <c>dir</c> as <c>pos</c> normalised.
    /// </summary>
    public static LinkedMeshAttachment? FromCraftPart(CraftPart part, PartDefinition? definition)
    {
        if (definition is not null && !LinkedMeshData.HasLinkedMesh(definition))
            return null;
        var pos = part.LinkedMeshPosition;
        if (pos is null)
            return null;

        var position = new Vec3(pos[0], pos[1], pos[2]);
        var rot = part.LinkedMeshRotation;
        var rotation = rot is null ? Quat.Identity : new Quat(rot[0], rot[1], rot[2], rot[3]);
        var dir = part.LinkedMeshDirection;
        Vec3 direction;
        if (dir is not null)
            direction = new Vec3(dir[0], dir[1], dir[2]);
        else
            direction = position.Magnitude > 1e-12 ? position / position.Magnitude : new Vec3(0, 1, 0);
        return new LinkedMeshAttachment(position, rotation, direction);
    }
}
