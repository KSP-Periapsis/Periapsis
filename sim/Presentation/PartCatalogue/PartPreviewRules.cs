// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// How the editor's catalogue shows a part (plan 353). Parts stand with their stack axis up, as the assembly building holds them; a part that belongs at the front of a plane, whose
/// face is the point of it, lies along the build axis instead, nose forward, as the spaceplane hangar holds it, so the picture shows the cockpit looking forward and not a cockpit
/// standing on its tail. [H]: the install's config names no such property, so the set is the cockpits, found by name (the stock <c>Mark1Cockpit</c>, <c>mk2Cockpit_Standard</c>,
/// <c>mk2Cockpit_Inline</c>, <c>mk3Cockpit_Shuttle</c>); a mod's part named alike follows.
/// </summary>
public static class PartPreviewRules
{
    /// <summary>True for a part the catalogue picture shows lying nose forward (a cockpit).</summary>
    public static bool LiesNoseForward(PartDefinition part) => part.Name.Contains("cockpit", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Plan 490: the direction, in the part's own frame, of the side of a surface-mounted (radial) part that faces away from the hull it mounts on, or null when the part has no such side to show
    /// (no <c>node_attach</c>, a flat plate such as a wing or a panel, a strut or fuel line). Decided as the surface rule decides which way a part sits on a hull
    /// (<see cref="Periapsis.Sim.Craft.EditorSurfaceAttach.GhostPose"/>): a part whose mesh lies along its surface node's direction (chutes, sensors, batteries) points outward along it, one whose mesh
    /// lies against it points outward the other way. The catalogue picture turns such a part so this side faces the camera, and not the side that mounts against the hull.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="meshCentre">The centre of the part's visible meshes in its own frame.</param>
    /// <param name="meshSize">The size of the box round the part's visible meshes, along its own axes.</param>
    public static Periapsis.Sim.Math.Vec3? OutwardDirection(PartDefinition part, Periapsis.Sim.Math.Vec3 meshCentre, Periapsis.Sim.Math.Vec3 meshSize)
    {
        if (!Periapsis.Sim.Craft.EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out var node) || PartStagingEligibility.IsCompoundPart(part))
            return null;
        if (Periapsis.Sim.Craft.EditorSurfaceAttach.FlatAxisOf(meshSize) >= 0)
            return null;
        var direction = Periapsis.Sim.Craft.EditorPlacement.Direction(node);
        if (direction.SqrMagnitude < 1e-8)
            return null;
        direction = direction.Normalized;
        var offset = meshCentre - Periapsis.Sim.Craft.EditorPlacement.Position(node);
        return offset.SqrMagnitude > 1e-8 && Periapsis.Sim.Math.Vec3.Dot(offset.Normalized, direction) > 0 ? direction : -direction;
    }
}
