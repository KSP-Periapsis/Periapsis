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

    /// <summary>
    /// The largest angle, in degrees, between a hit normal's heading around the parent's axis and the radial direction from the axis to the hit for the hit to count as on a
    /// round hull (plan 353). Beyond it the surface is flat or an edge (a wing's face or trailing edge) and neither the meridian snap nor the squaring applies: they would move the
    /// point to another face of the part. Wide enough for the facet error of an 8-sided hull (22.5 degrees). [H] our choice.
    /// </summary>
    public const double RoundHullMaxHeadingDegrees = 25.0;

    /// <summary>How far above the snapped point the re-probe starts, in metres.</summary>
    public const double ReprobeLiftMetres = 5.0;

    /// <summary>
    /// Plan 1432: parts that accept surface-mounted parts although their config's attach rule position 3 (allowSrfAttach) is 0: the micronode (<c>structuralMiniNode</c>, rules 1,0,1,0,0).
    /// OWNER DESIGN CHOICE (2026-11-03), improving on the original game, not original behaviour. The install files are untouched; no other part's rules change.
    /// </summary>
    public static readonly IReadOnlySet<string> SurfaceAcceptOverrides = new HashSet<string>(StringComparer.Ordinal) { "structuralMiniNode" };

    /// <summary>Plan 1432: whether <paramref name="parent"/> accepts surface mounts: its attach rule position 3, or the owner override <see cref="SurfaceAcceptOverrides"/>.</summary>
    public static bool AcceptsSurfaceMounts(PartDefinition parent) =>
        SurfaceAcceptOverrides.Contains(parent.Name) || AttachmentCompatibility.AcceptsSurfaceAttachments(parent.AttachRules);

    /// <summary>
    /// Plan 1430: the open lattice parts (girder segments and adapter, the octagonal and cubic octagonal struts) whose drawn mesh is bars with gaps, so a surface-pick ray goes through
    /// to whatever is behind. A named list because the share of the box a mesh covers is only known in the head, and the install's set of such parts is small and fixed. [H] our choice (owner, 2026-11-03).
    /// </summary>
    public static readonly IReadOnlySet<string> OpenLatticeParts = new HashSet<string>(StringComparer.Ordinal)
    {
        "trussPiece1x", "trussPiece3x", "trussAdapter", "strutOcto", "strutCube",
    };

    /// <summary>Plan 1430 (and 1280): true when the surface pick tests this part against the box round its meshes as well as against the meshes: a decoupler or clamp (mesh open where the player aims) or an open lattice part.</summary>
    public static bool UsesBoxPick(string partName, bool isDecouplerOrClamp) => isDecouplerOrClamp || OpenLatticeParts.Contains(partName);

    /// <summary>Plan 1434: how much nearer (metres) the box face of a box-picked part must be than a drawn hit on that same part for the box face to win. A strut's own surface lies a few centimetres inside the box face; a strut of the far side lies a part's width behind it.</summary>
    public const double BoxFaceMarginMetres = 0.1;

    /// <summary>
    /// Plan 1434: whether a ray's hit on a box-picked part's box (<paramref name="boxDistance"/>) is the surface aimed at, given the nearest drawn hit so far (<paramref name="bestDistance"/>, infinity when none).
    /// On another part's drawn hit the box wins when it is nearer; on the same part's own drawn hit (<paramref name="drawnHitIsThisPart"/>) it wins only when it is nearer by <see cref="BoxFaceMarginMetres"/>, so aiming
    /// at a near strut keeps the strut's surface and aiming through a gap at a strut of the far side lies on the near box face instead.
    /// </summary>
    public static bool BoxFaceBeatsDrawnHit(double boxDistance, double bestDistance, bool drawnHitIsThisPart) =>
        boxDistance < (drawnHitIsThisPart ? bestDistance - BoxFaceMarginMetres : bestDistance);

    /// <summary>Plan 1280: the first hit of a ray (origin <paramref name="o"/>, direction <paramref name="d"/>, a part's own frame) on the box of centre <paramref name="c"/> and full size <paramref name="s"/>: distance and the face's outward normal. A ray that starts inside misses.</summary>
    public static bool RayBox(Vec3 o, Vec3 d, Vec3 c, Vec3 s, out double t, out Vec3 normal)
    {
        t = 0;
        normal = default;
        double tNear = double.NegativeInfinity, tFar = double.PositiveInfinity;
        var axisHit = -1;
        var sign = 1.0;
        for (var a = 0; a < 3; a++)
        {
            var oa = a == 0 ? o.X : a == 1 ? o.Y : o.Z;
            var da = a == 0 ? d.X : a == 1 ? d.Y : d.Z;
            var ca = a == 0 ? c.X : a == 1 ? c.Y : c.Z;
            var ha = (a == 0 ? s.X : a == 1 ? s.Y : s.Z) / 2.0;
            if (System.Math.Abs(da) < 1e-12)
            {
                if (oa < ca - ha || oa > ca + ha)
                    return false;
                continue;
            }
            var t1 = (ca - ha - oa) / da;
            var t2 = (ca + ha - oa) / da;
            var enter = System.Math.Min(t1, t2);
            if (enter > tNear)
            {
                tNear = enter;
                axisHit = a;
                sign = da > 0 ? -1.0 : 1.0;
            }
            tFar = System.Math.Min(tFar, System.Math.Max(t1, t2));
        }
        if (tNear > tFar || tNear <= 0 || axisHit < 0)
            return false;
        t = tNear;
        normal = axisHit == 0 ? new Vec3(sign, 0, 0) : axisHit == 1 ? new Vec3(0, sign, 0) : new Vec3(0, 0, sign);
        return true;
    }

    /// <summary>The farthest a re-probe may move the snapped point, in metres (plan 557). [H] our choice: a slope's change under a snap is millimetres.</summary>
    public const double ReprobeMaxShiftMetres = 0.1;

    /// <summary>
    /// Whether <paramref name="held"/> may mount on <paramref name="parent"/>'s surface, and the nodes the mount uses. The parent accepts surface mounts when its
    /// attach rule position 3 is set, and the held part's surface gate (position 1) is set. The parent's own position 1 never counts (plan 809), with or without its own <c>node_attach</c>.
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
        if (!AcceptsSurfaceMounts(parent))
        {
            reason = $"{parent.Name} does not accept surface attachments (attach rules {EditorPlacement.RulesText(parent.AttachRules)})";
            return false;
        }
        if (EditorPlacement.TryGetSurfaceNode(parent.GetAttachmentNodes(), out var own))
        {
            // Plan 809: the parent's own node_attach is the node it mounts itself by, not the one the held part mates: the receiving side is position 3 (checked above). Running
            // Evaluate would read the parent's position 1 (may itself be surface-mounted) as if it were mated, and refused every part on a battery (Z-200: 1,0,1,1,0 with a node_attach).
            parentNode = own;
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
        var onRoundHull = IsOnRoundHull(parentPose, point, normal);
        if (!snap && onRoundHull)
        {
            // Plan 754: free, the part still faces straight out of a round hull. The mesh's facet normal is up to half a facet off the radial direction (15 degrees on a 12-sided tank), more than the
            // squaring below corrects, so a part laid on a tank's side with the angle snap off leaned by that much (plan 655 did this for the snap branch only). The point stays where the cursor is.
            normal = SquareNormalToAxis(parentPose, point, normal, 180.0);
        }
        if (snap && onRoundHull)
        {
            (point, normal) = SnapToMeridian(parentPose, point, normal);
            // Plan 557: the re-probe only refines the slope under the snapped point; a hit far from it is another face (a cap's outside seen from above the hollow of a service
            // bay: the inner floor and roof, whose normals lie along the axis, were thrown onto the shell's outer face) and is ignored.
            if (probe is not null && probe(point + normal * ReprobeLiftMetres, -normal, out var snapPoint, out var snapNormal)
                && (snapPoint - point).Magnitude <= ReprobeMaxShiftMetres)
            {
                point = snapPoint;
                normal = snapNormal;
            }
            // Plan 655: on the meridian the normal is the true radial direction (the slope along the axis kept). The re-probe's normal is a facet's: up to half a facet (15 degrees on a
            // 12-sided tank) off the radial one, more than the squaring below corrects, so a part snapped to a meridian leaned by that much instead of facing straight out.
            normal = SquareNormalToAxis(parentPose, point, normal, 180.0);
        }
        normal = SquareNormalToAxis(parentPose, point, normal);
        return new EditorSurfaceHit(point, normal);
    }

    /// <summary>
    /// Whether a hit is on a round hull about the parent's axis: an end cap (the normal along the axis) or a side whose normal heads the way the point lies from the axis.
    /// A flat face or an edge of a wing (its normal is across the axis, not away from it) is not, and keeps its own point and normal (plan 353: the snap used to turn the
    /// normal to the radial direction and re-probe along it, which landed a part aimed at a wing's face on its edge).
    /// </summary>
    public static bool IsOnRoundHull(Pose parentPose, Vec3 point, Vec3 normal)
    {
        var axis = parentPose.Rotation.Rotate(Vec3.UnitY);
        var heading = normal - axis * Vec3.Dot(normal, axis);
        if (heading.SqrMagnitude < 1e-8)
            return true;
        var fromAxis = point - parentPose.Position;
        var radial = fromAxis - axis * Vec3.Dot(fromAxis, axis);
        if (radial.SqrMagnitude < 1e-8)
            return true;
        return AngleDegrees(heading, radial) <= RoundHullMaxHeadingDegrees;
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
    public static Vec3 SquareNormalToAxis(Pose parentPose, Vec3 point, Vec3 normal, double maxDegrees = SquareToAxisMaxDegrees)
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
        if (AngleDegrees(heading, radial) > maxDegrees)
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
    /// <param name="flush">Plan 353: set when both parts are flat plates (a control surface on a wing's edge, a panel on a wing): the part's thin axis (its own local axis, positive sense) and the parent's thin axis in the assembly frame. The roll about the node axis is then chosen so the two thin axes agree, which lays the part flush with the parent's plane instead of turned across it.</param>
    public static Pose GhostPose(Pose parentPose, EditorSurfaceHit hit, AttachmentNode childNode, Vec3? meshCentreLocal, double rollDegrees, Quat tilt, (Vec3 ChildThinLocal, Vec3 ParentThinWorld)? flush = null, Quat? worldTurn = null)
    {
        var normal = hit.Normal.SqrMagnitude > 1e-8 ? hit.Normal.Normalized : Vec3.UnitY;
        var childLocal = new Vec3(childNode.PosX, childNode.PosY, childNode.PosZ);
        var childDir = new Vec3(childNode.DirX, childNode.DirY, childNode.DirZ).Normalized;
        var parentUp = parentPose.Rotation.Rotate(Vec3.UnitY);
        var parentForward = parentPose.Rotation.Rotate(Vec3.UnitZ);

        var targetDir = -normal;
        // Plan 353: the mesh lies "along the node" when its centre is on the node's direction side of the NODE (not of the part's origin: a fuselage's surface node sits on
        // its hull, 0.625 m from the origin, pointing at the centre; measured from the origin the centre is ambiguous and the part was put inside its parent).
        if (meshCentreLocal is { } centre && (centre - childLocal).SqrMagnitude > 1e-8 && Vec3.Dot((centre - childLocal).Normalized, childDir) > 0)
            targetDir = normal;

        // Plan 633: a node direction within about 3 degrees of the part's own Y (the LY-01 gear's (0.011, 1, 0), a rounding of the config) leaves only the numerical dust of Y as a projection: that
        // dust pointed along -X and put the gear's axle along the fuselage (its wheel rolling sideways). Such a node falls back to Z, as an exact Y node does.
        var partRef = ProjectOnPlane(Vec3.UnitY, childDir);
        if (partRef.SqrMagnitude < 2.5e-3)
            partRef = ProjectOnPlane(Vec3.UnitZ, childDir);
        var worldRef = ProjectOnPlane(parentUp, targetDir);
        if (worldRef.SqrMagnitude < 1e-6)
            worldRef = ProjectOnPlane(parentForward, targetDir);
        var baseRot = LookRotation(targetDir, worldRef) * LookRotation(childDir, partRef).Inverse;
        if (flush is { } align)
        {
            baseRot = FlushRoll(baseRot, targetDir, align.ChildThinLocal, align.ParentThinWorld);
            // On an edge (the normal lies in the plate's plane) the part's body goes out of the edge: its centre, seen from the node and projected into its own plate, onto the normal.
            // A control surface is hinged on its leading edge with its span along the node's direction, so the node's direction cannot say which way it points; the body can.
            if (meshCentreLocal is { } body && System.Math.Abs(Vec3.Dot(normal, align.ParentThinWorld.Normalized)) < 0.2)
            {
                var offset = ProjectOnPlane(body - childLocal, align.ChildThinLocal);
                if (offset.SqrMagnitude > 0.0025)
                    baseRot = FlushEdgeRotation(align.ChildThinLocal, align.ParentThinWorld, offset, normal);
            }
        }
        var frameUp = worldRef.SqrMagnitude > 1e-6 ? ProjectOnPlane(worldRef, normal) : ProjectOnPlane(parentForward, normal);
        var surfaceFrame = LookRotation(normal, frameUp);
        var tilted = surfaceFrame * tilt * surfaceFrame.Inverse;
        var rotation = (Quat.FromAxisAngle(normal, rollDegrees * System.Math.PI / 180.0) * tilted * baseRot).Normalized;
        // Plan 585: a turn about the hit point in world axes (a gear's default lean toward the floor), applied after everything else so the player's keys still work from it.
        if (worldTurn is { } turn)
            rotation = (turn * rotation).Normalized;
        return new Pose(hit.Point - rotation.Rotate(childLocal), rotation);
    }

    /// <summary>The flat-plate ratio: a part whose thinnest side is under this fraction of its middle side counts as a plate (a wing, a control surface, a panel). [H] our choice (stock wings are about 0.1).</summary>
    public const double FlatPlateRatio = 0.4;

    /// <summary>
    /// A hit on a flat plate's bevelled edge: the part's own normal there leans between the plate's face and its edge (a wing's trailing edge is 45 degrees), and a part laid on it
    /// tilts the same way ("odd angles", plan 353). When the normal is more than about 37 degrees off the plate's face direction it is replaced by its in-plane component, the
    /// direction straight out of the edge; a face hit (normal near the thin axis) and a normal with nothing in-plane are left alone.
    /// </summary>
    public static Vec3 FlattenEdgeNormal(Vec3 normal, Vec3 thinAxis)
    {
        if (thinAxis.SqrMagnitude < 1e-12 || normal.SqrMagnitude < 1e-12)
            return normal;
        var t = thinAxis.Normalized;
        var n = normal.Normalized;
        var along = Vec3.Dot(n, t);
        if (System.Math.Abs(along) >= EdgeFaceDot)
            return normal;
        var inPlane = n - t * along;
        return inPlane.SqrMagnitude < 0.04 ? normal : inPlane.Normalized;
    }

    /// <summary>A hit normal whose dot with a plate's thin axis is at least this is the plate's face, not its edge (cosine of 14 degrees; plan 665: it was 37 degrees, and the swept wing's trailing bevel leans only 32 degrees from the face, so it counted as a face and an elevon stood off it). Flat stock wing faces measure 0.98 to 1.0. [H] our choice.</summary>
    public const double EdgeFaceDot = 0.97;

    /// <summary>The index (0 to 2) of the thin axis of a part whose box is <paramref name="size"/>, or -1 when it is not a flat plate (<see cref="FlatPlateRatio"/>).</summary>
    public static int FlatAxisOf(Vec3 size)
    {
        double[] e = { System.Math.Abs(size.X), System.Math.Abs(size.Y), System.Math.Abs(size.Z) };
        var thin = e[0] <= e[1] && e[0] <= e[2] ? 0 : e[1] <= e[2] ? 1 : 2;
        var others = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            if (i != thin)
                others.Add(e[i]);
        }
        others.Sort();
        return e[thin] < FlatPlateRatio * others[0] ? thin : -1;
    }

    /// <summary>The rotation that takes a plate's thin axis (<paramref name="childThinLocal"/>) onto the parent's and the part's body direction (<paramref name="bodyOffsetLocal"/>, in the plate's plane) onto the edge's outward <paramref name="normal"/> projected into the parent's plane.</summary>
    public static Quat FlushEdgeRotation(Vec3 childThinLocal, Vec3 parentThinWorld, Vec3 bodyOffsetLocal, Vec3 normal)
    {
        var worldOut = ProjectOnPlane(normal, parentThinWorld);
        if (worldOut.SqrMagnitude < 1e-8)
            worldOut = ProjectOnPlane(Vec3.UnitY, parentThinWorld);
        var local = LookRotation(childThinLocal, ProjectOnPlane(bodyOffsetLocal, childThinLocal));
        var world = LookRotation(parentThinWorld, worldOut);
        return (world * local.Inverse).Normalized;
    }

    /// <summary>Turns <paramref name="rotation"/> about <paramref name="nodeAxis"/> (which keeps the node's direction) until the part's thin axis agrees with the parent's, as seen along the node axis. Skipped when either thin axis lies along the node axis.</summary>
    public static Quat FlushRoll(Quat rotation, Vec3 nodeAxis, Vec3 childThinLocal, Vec3 parentThinWorld)
    {
        var axis = nodeAxis.Normalized;
        var a = ProjectOnPlane(rotation.Rotate(childThinLocal), axis);
        var b = ProjectOnPlane(parentThinWorld, axis);
        if (a.SqrMagnitude < 1e-6 || b.SqrMagnitude < 1e-6)
            return rotation;
        a = a.Normalized;
        b = b.Normalized;
        var angle = System.Math.Atan2(Vec3.Dot(axis, Vec3.Cross(a, b)), Vec3.Dot(a, b));
        return (Quat.FromAxisAngle(axis, angle) * rotation).Normalized;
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
