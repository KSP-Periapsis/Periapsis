// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1738: the horizontal direction a control part faces, which a rover drives along (W) and steers ahead/behind by.
/// </summary>
/// <remarks>
/// The facing is read from the part's own data, never from the craft's frame:
/// <list type="bullet">
/// <item><b>A command part</b> (a pod, a cabin, a probe core; a <c>ModuleCommand</c>): the part's own +Z. Every stock command part's default
/// control point (the one <c>defaultControlPointDisplayName</c> names: "Up" or "Default") carries no orientation, so the reference frame is
/// the part's own, and its forward is the +Z of that frame (the window side of a Mk1 lander can, <c>landerCabinSmall</c>). The other control points
/// turn that frame by their <c>orientation</c> (<c>forward</c> = 90,0,0; <c>reverse</c> = 0,0,180); the session uses the default one, which is the only
/// one the flight can be started from (no control-point choice is kept in the save).</item>
/// <item><b>A docking port</b> (<c>ModuleDockingNode</c>): the out-of-port direction of its docking node (the referenced stack node's axis,
/// <see cref="DockingNodeData.FromConfig"/>), which is the port's face. A port with no such reference uses its own +Y, the stock ports' stack top.</item>
/// <item><b>Anything else</b>: no facing (the drive keeps its rule).</item>
/// </list>
/// The facing is then mapped into the body frame like any part axis (<see cref="CraftAssembly.PartAxisToBody"/>). A facing that is (near)
/// vertical has no horizontal direction to drive along, and the caller keeps its previous rule.
/// </remarks>
public static class DriveFacing
{
    /// <summary>A horizontal part of the facing shorter than this (unit vector) counts as vertical: the caller falls back to its old rule.</summary>
    public const double NearVerticalMagnitude = 0.1;

    /// <summary>The part-frame axis a control part faces, or null when it declares none.</summary>
    public static Vec3? PartFacingAxis(PartDefinition definition)
    {
        if (CommandModuleData.HasCommandModule(definition))
            return Vec3.UnitZ;
        if (DockingNodeData.IsDockingPart(definition))
        {
            if (DockingNodeData.FromConfig(definition) is { } node)
            {
                var axis = new Vec3(node.Axis.X, node.Axis.Y, node.Axis.Z);
                if (axis.SqrMagnitude > 1e-12)
                    return axis.Normalized;
            }
            return Vec3.UnitY;
        }
        return null;
    }

    /// <summary>The control part's facing in the body frame (unit), or null when it has none.</summary>
    public static Vec3? BodyFacing(CraftAssemblyPart part, PartDefinition definition)
    {
        if (PartFacingAxis(definition) is not { } axis)
            return null;
        return CraftAssembly.PartAxisToBody(part.LocalPose.Rotation, axis).Normalized;
    }

    /// <summary>
    /// The horizontal (projected off <paramref name="axis"/>) unit direction of <paramref name="facing"/>, or null when it is (near) vertical
    /// relative to <paramref name="axis"/> (a wheel's suspension axis, or the vessel's ahead axis).
    /// </summary>
    public static Vec3? HorizontalAlong(Vec3? facing, Vec3 axis)
    {
        if (facing is not { } f)
            return null;
        var projected = f - axis * Vec3.Dot(f, axis);
        return projected.SqrMagnitude < NearVerticalMagnitude * NearVerticalMagnitude ? null : projected.Normalized;
    }
}
