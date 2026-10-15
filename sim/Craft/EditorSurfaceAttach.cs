// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>A point on a parent's surface and the outward normal there, both in the assembly frame.</summary>
public readonly record struct EditorSurfaceHit(Vec3 Point, Vec3 Normal);

/// <summary>
/// Nearest hit of a ray on the parent's drawn mesh (assembly frame): the point and the triangle's geometric normal turned to face the ray's origin.
/// False when the head has no mesh to probe or the ray misses it. Which triangles are probed is the head's business.
/// </summary>
public delegate bool EditorMeshProbe(Vec3 origin, Vec3 direction, out Vec3 point, out Vec3 normal);

/// <summary>
/// Surface-mount rules of the vessel editor (plan 274), in the assembly frame (docs/23 section 1): which parts may mount on which, how a hit on the parent's hull
/// becomes the attach point and normal (mesh refinement, the 8-meridian snap, squaring to the parent's axis) and the pose the in-hand part takes there. The
/// ray itself is the head's: it feeds the rule a hit in the parent's frame. Every function here is invariant under a common rotation of its inputs, so a head
/// that works in a rotated frame (the spaceplane hangar's root) converts its points once at the boundary.
/// </summary>
public static class EditorSurfaceAttach
{
    /// <summary>The largest heading error <see cref="SquareNormalToAxis"/> corrects, in degrees: covers the facet error of a cylinder with 15 or more sides and leaves flat faces alone. [H] our choice.</summary>
    public const double SquareToAxisMaxDegrees = 12.0;

    /// <summary>Meridians the azimuth snap quantises to (8 gives 45 degrees).</summary>
    public const int SnapDivisions = 8;

    /// <summary>How far above the snapped point the re-probe starts, in metres.</summary>
    public const double ReprobeLiftMetres = 5.0;

    /// <summary>
    /// Whether <paramref name="held"/> may mount on <paramref name="parent"/>'s surface, and the nodes the mount uses. The parent accepts surface mounts when its
    /// attach rule position 3 is set; with its own <c>node_attach</c> the full compatibility rule runs, without one only the held part's surface gate (position 1) does
    /// (a synthetic parent node would wrongly trip the placed side's position 1, which a pod fails).
    /// </summary>
    public static bool EvaluateMount(
        PartDefinition held,
        PartDefinition parent,
        out AttachmentNode childNode,
        out AttachmentNode parentNode,
        out string reason)
    {
        parentNode = new AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
        reason = "";
        if (!EditorPlacement.TryGetSurfaceNode(held.GetAttachmentNodes(), out childNode))
        {
            reason = $"{held.Name} has no surface node (node_attach)";
            return false;
        }
        if (!AttachmentCompatibility.AcceptsSurfaceAttachments(parent.AttachRules))
        {
            reason = $"{parent.Name} does not accept surface attachments (attach rules {EditorPlacement.RulesText(parent.AttachRules)})";
            return false;
        }
        if (EditorPlacement.TryGetSurfaceNode(parent.GetAttachmentNodes(), out var own))
        {
            parentNode = own;
            var verdict = AttachmentCompatibility.Evaluate(childNode, held.AttachRules, own, parent.AttachRules);
            if (!verdict.IsLegal)
            {
                reason = EditorPlacement.IllegalReason(verdict, held, childNode, parent, own);
                return false;
            }
            return true;
        }
        if (held.AttachRules is not { Length: >= 5 } rules || !rules[1])
        {
            reason = $"{held.Name} cannot mount on a surface (attach rules {EditorPlacement.RulesText(held.AttachRules)})";
            return false;
        }
        return true;
    }

    /// <summary>
    /// The attach point and normal for a ray that hit the parent. The collider's point and normal are replaced by the drawn mesh's when the same ray hits it
    /// (the collider is a coarse stand-in: a pod's is a cylinder, its mesh a cone); with <paramref name="snap"/> the azimuth is quantised to
    /// <see cref="SnapDivisions"/> meridians and the mesh re-probed inward along the snapped normal so a slope keeps its slope; the normal is then squared to the
    /// parent's axis (a faceted mesh's triangle normal is off the true outward direction by up to half a facet).
    /// </summary>
    /// <param name="parentPose">The parent's pose in the assembly frame (its local +Y is the stack axis).</param>
    /// <param name="colliderPoint">Where the ray hit the collider.</param>
    /// <param name="colliderNormal">The collider's normal there (zero is read as up).</param>
    /// <param name="rayOrigin">The ray's origin.</param>
    /// <param name="rayDirection">The ray's direction.</param>
    /// <param name="snap">Whether the azimuth snap is on.</param>
    /// <param name="probe">The head's mesh probe, or null for none.</param>
    public static EditorSurfaceHit Resolve(
        Pose parentPose,
        Vec3 colliderPoint,
        Vec3 colliderNormal,
        Vec3 rayOrigin,
        Vec3 rayDirection,
        bool snap,
        EditorMeshProbe? probe)
    {
        var point = colliderPoint;
        var normal = colliderNormal.SqrMagnitude > 1e-8 ? colliderNormal.Normalized : Vec3.UnitY;
        if (probe is not null && probe(rayOrigin, rayDirection, out var meshPoint, out var meshNormal))
        {
            point = meshPoint;
            normal = meshNormal;
        }
        if (snap)
        {
            (point, normal) = SnapToMeridian(parentPose, point, normal);
            if (probe is not null && probe(point + normal * ReprobeLiftMetres, -normal, out var snapPoint, out var snapNormal))
            {
                point = snapPoint;
                normal = snapNormal;
            }
        }
        normal = SquareNormalToAxis(parentPose, point, normal);
        return new EditorSurfaceHit(point, normal);
    }

    /// <summary>
    /// Quantises the hit's azimuth around the parent's axis to <see cref="SnapDivisions"/> meridians (zero meridian: the parent's local +X), keeping height and
    /// radius, and replaces the normal's heading by the snapped radial direction while keeping its slope along the axis.
    /// </summary>
    public static (Vec3 Point, Vec3 Normal) SnapToMeridian(Pose parentPose, Vec3 point, Vec3 normal)
    {
        var axis = parentPose.Rotation.Rotate(Vec3.UnitY);
        var snapped = EditorSymmetry.SnapAroundCylinder(point, parentPose.Position, axis, parentPose.Rotation.Rotate(Vec3.UnitX), SnapDivisions);
        var radial = snapped.Radial;
        if (radial.SqrMagnitude <= 1e-16)
            return (snapped.Position, normal);
        // Keep the normal's slope along the part axis (a cone's surface tilts), only its heading snaps.
        var radialDir = radial.Normalized;
        var axial = Vec3.Dot(normal, axis);
        var horizontal = System.Math.Sqrt(System.Math.Max(0.0, 1.0 - axial * axial));
        return (snapped.Position, (radialDir * horizontal + axis * axial).Normalized);
    }

    /// <summary>
    /// Replaces the normal's heading around the parent's axis with the true radial direction from that axis out to <paramref name="point"/>, keeping the
    /// normal's slope along the axis. On a cylinder side this is exactly square to the radius; on an end cap the normal stays along the axis; on a cone the part
    /// still lies against the slope. A flat face whose normal is more than <see cref="SquareToAxisMaxDegrees"/> from the radial direction is left alone.
    /// </summary>
    public static Vec3 SquareNormalToAxis(Pose parentPose, Vec3 point, Vec3 normal)
    {
        var axis = parentPose.Rotation.Rotate(Vec3.UnitY);
        var fromAxis = point - parentPose.Position;
        var radial = fromAxis - axis * Vec3.Dot(fromAxis, axis);
        if (radial.SqrMagnitude < 1e-8)
            return normal;
        var axial = Vec3.Dot(normal, axis);
        var heading = normal - axis * axial;
        if (heading.SqrMagnitude < 1e-8)
            return normal;
        if (AngleDegrees(heading, radial) > SquareToAxisMaxDegrees)
            return normal;
        var horizontal = System.Math.Sqrt(System.Math.Max(0.0, 1.0 - axial * axial));
        return (radial.Normalized * horizontal + axis * axial).Normalized;
    }

    /// <summary>
    /// The pose the in-hand part takes on the surface, rebuilt from scratch each time so nothing drifts: the held node's direction goes onto the normal (or
    /// against it, see <paramref name="meshCentreLocal"/>) and the part's own up, projected off the node axis, onto the parent's axis projected into the surface
    /// plane, so moving round a pod or tank only changes heading, never tilt. Roll turns about the normal; tilt is a rotation in the surface frame (z = normal,
    /// y = the parent's axis projected onto the surface).
    /// </summary>
    /// <param name="parentPose">The parent's pose in the assembly frame.</param>
    /// <param name="hit">The attach point and normal.</param>
    /// <param name="childNode">The held part's own surface node.</param>
    /// <param name="meshCentreLocal">The centre of the held part's visible meshes in its own frame, or null when unknown. A part whose mesh lies along +node_attach (chutes, sensors, batteries) is aligned with its node on +normal so the mesh points outward; one whose mesh lies against it (decouplers, fins, panels, struts) with the node on -normal.</param>
    /// <param name="rollDegrees">Roll about the normal.</param>
    /// <param name="tilt">Tilt in the surface frame (identity for none).</param>
    public static Pose GhostPose(Pose parentPose, EditorSurfaceHit hit, AttachmentNode childNode, Vec3? meshCentreLocal, double rollDegrees, Quat tilt)
    {
        var normal = hit.Normal.SqrMagnitude > 1e-8 ? hit.Normal.Normalized : Vec3.UnitY;
        var childLocal = new Vec3(childNode.PosX, childNode.PosY, childNode.PosZ);
        var childDir = new Vec3(childNode.DirX, childNode.DirY, childNode.DirZ).Normalized;
        var parentUp = parentPose.Rotation.Rotate(Vec3.UnitY);
        var parentForward = parentPose.Rotation.Rotate(Vec3.UnitZ);

        var targetDir = -normal;
        if (meshCentreLocal is { } centre && centre.SqrMagnitude > 1e-8 && Vec3.Dot(centre.Normalized, childDir) > 0)
            targetDir = normal;

        var partRef = ProjectOnPlane(Vec3.UnitY, childDir);
        if (partRef.SqrMagnitude < 1e-6)
            partRef = ProjectOnPlane(Vec3.UnitZ, childDir);
        var worldRef = ProjectOnPlane(parentUp, targetDir);
        if (worldRef.SqrMagnitude < 1e-6)
            worldRef = ProjectOnPlane(parentForward, targetDir);
        var baseRot = LookRotation(targetDir, worldRef) * LookRotation(childDir, partRef).Inverse;
        var frameUp = worldRef.SqrMagnitude > 1e-6 ? ProjectOnPlane(worldRef, normal) : ProjectOnPlane(parentForward, normal);
        var surfaceFrame = LookRotation(normal, frameUp);
        var tilted = surfaceFrame * tilt * surfaceFrame.Inverse;
        var rotation = (Quat.FromAxisAngle(normal, rollDegrees * System.Math.PI / 180.0) * tilted * baseRot).Normalized;
        return new Pose(hit.Point - rotation.Rotate(childLocal), rotation);
    }

    /// <summary>
    /// The rotation taking +Z onto <paramref name="forward"/> and +Y as near <paramref name="up"/> as the first allows (a proper rotation; the same construction
    /// the Unity head's <c>Quaternion.LookRotation</c> uses, so the numbers agree).
    /// </summary>
    public static Quat LookRotation(Vec3 forward, Vec3 up)
    {
        var z = forward.SqrMagnitude < 1e-16 ? Vec3.UnitZ : forward.Normalized;
        var x = Vec3.Cross(up, z);
        if (x.SqrMagnitude < 1e-12)
        {
            x = Vec3.Cross(Vec3.UnitY, z);
            if (x.SqrMagnitude < 1e-12)
                x = Vec3.Cross(Vec3.UnitX, z);
        }
        x = x.Normalized;
        var y = Vec3.Cross(z, x);
        return EditorSymmetry.FromBasis(x, y, z);
    }

    /// <summary><paramref name="v"/> with its component along <paramref name="planeNormal"/> removed.</summary>
    public static Vec3 ProjectOnPlane(Vec3 v, Vec3 planeNormal)
    {
        var n = planeNormal.SqrMagnitude < 1e-16 ? planeNormal : planeNormal.Normalized;
        return v - n * Vec3.Dot(v, n);
    }

    private static double AngleDegrees(Vec3 a, Vec3 b)
    {
        var d = Vec3.Dot(a.Normalized, b.Normalized);
        return System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, d))) * 180.0 / System.Math.PI;
    }
}
