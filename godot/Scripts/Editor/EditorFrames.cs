// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The vessel editor's frames (plan 274, read docs/23 sections 1 and 1.2 first). The shared placement rules work in the <b>assembly frame</b>: the numbers a
/// <c>.craft</c> stores, with the part meshes in the numbers of the <c>.mu</c> file (stack along +Y). The Unity editor draws those numbers as they are in a
/// left-handed world, under a presentation root that is the identity in the assembly building and a quarter turn about X in the spaceplane hangar, so the craft lies
/// along the floor. This head draws the same picture mirrored once, by <c>S = diag(-1, 1, 1)</c>, into its right-handed world: Godot world = S · root · assembly.
/// Nothing else is mirrored, and it is the same mirror the model import already takes (<see cref="GodotFrames.ModelBasis"/> = M·S), so a part is drawn with
/// <c>basis = (S·R(q)·S) · M⁻¹</c> and <c>origin = S · p</c>: a mesh vertex <c>F·m</c> lands at <c>S · (p + R(q)·m)</c>.
/// </summary>
public sealed class EditorFrames
{
    private static readonly Basis Mirror = Basis.FromScale(new Vector3(-1, 1, 1));

    /// <summary>The rotation of the presentation root: the identity in the assembly building, +90 degrees about X in the spaceplane hangar (the Unity head's root; the shared <c>EditorFacilityFrame</c>, which also maps craft files to the draft, plan 299).</summary>
    private static readonly Quat SphRoot = Periapsis.Sim.Craft.EditorFacilityFrame.SphRoot;

    /// <summary>The building the frames are for.</summary>
    public EditorFacility Facility { get; }

    /// <summary>The presentation root's rotation (assembly to the Unity-numbered world).</summary>
    public Quat Root { get; }

    /// <summary>
    /// Where the assembly origin is in the Godot world: a fixed lift, so a craft that hangs below its root pod stands above the floor. With the building's interior it is the
    /// build volume's centre height above the floor (plan 276, the shared <c>EditorInteriorLayout</c>'s anchor).
    /// </summary>
    public Vector3 Origin { get; private set; }

    /// <summary>Moves the assembly origin to a height above the floor (the interior's anchor). Everything drawn from these frames must be posed again.</summary>
    public void SetOriginHeight(double height) => Origin = new Vector3(Origin.X, height, Origin.Z);

    public EditorFrames(EditorFacility facility, Vector3 origin)
    {
        Facility = facility;
        Origin = origin;
        Root = facility == EditorFacility.SPH ? SphRoot : Quat.Identity;
    }

    /// <summary>An assembly-frame point in the Godot world.</summary>
    public Vector3 ToGodot(Vec3 assembly)
    {
        var w = Root.Rotate(assembly);
        return Origin + new Vector3(-w.X, w.Y, w.Z);
    }

    /// <summary>A Godot world point in the assembly frame.</summary>
    public Vec3 ToAssembly(Vector3 world)
    {
        var u = world - Origin;
        return Root.Inverse.Rotate(new Vec3(-u.X, u.Y, u.Z));
    }

    /// <summary>An assembly-frame direction in the Godot world.</summary>
    public Vector3 DirectionToGodot(Vec3 assembly)
    {
        var w = Root.Rotate(assembly);
        return new Vector3(-w.X, w.Y, w.Z);
    }

    /// <summary>A Godot world direction in the assembly frame.</summary>
    public Vec3 DirectionToAssembly(Vector3 world) => Root.Inverse.Rotate(new Vec3(-world.X, world.Y, world.Z));

    /// <summary>
    /// The transform of a part's holder node (its model hangs below it in the import's own numbers) for an assembly pose: basis (S·R(q)·S)·M⁻¹, origin S·root·p.
    /// </summary>
    public Transform3D PartTransform(Pose pose)
    {
        var world = Root * pose.Rotation;
        // S R(q) S is the rotation with the quaternion (x, -y, -z, w).
        var turned = new Quaternion(world.X, -world.Y, -world.Z, world.W);
        var basis = new Basis(turned) * GodotFrames.SimBasis.Inverse();
        return new Transform3D(basis, ToGodot(pose.Position));
    }

    /// <summary>
    /// Plan 638: <see cref="PartTransform(Pose)"/> for a flipped part (a Radial twin: the model drawn negated along its own axis <paramref name="flipAxis"/>, 0 to 2; -1: not flipped), the
    /// holder's basis scaled to a determinant of -1 (<see cref="GodotFrames.FlippedPartTransform"/>).
    /// </summary>
    public Transform3D PartTransform(Pose pose, int flipAxis)
    {
        var transform = PartTransform(pose);
        return flipAxis is >= 0 and <= 2 ? GodotFrames.FlippedPartTransform(transform, flipAxis) : transform;
    }

    /// <summary>The assembly-frame direction that is up in the hangar.</summary>
    public Vec3 Up => Root.Inverse.Rotate(Vec3.UnitY);

    /// <summary>
    /// Plan 754: the ghost no longer slides on this plane (it slides on the one that faces the camera through the root, <c>EditorPlacementController.FreeHoverPosition</c>); the harness
    /// uses it for its front view, which looks along it. The normal of the plane the ghost used to slide in, in the assembly frame. It must contain the build axis (assembly +Y as the root
    /// carries it) and the hangar's vertical, so it is their cross product: the locked-out axis is the one a part is never slid along. In the assembly building those
    /// two coincide and world Z (the front-on view) is taken; in the hangar the root lays the craft along Z and the plane is the one across X.
    /// </summary>
    public Vec3 PlaneNormal
    {
        get
        {
            var buildAxis = Root.Rotate(Vec3.UnitY);
            var normal = Vec3.Cross(buildAxis, Vec3.UnitY);
            var worldNormal = normal.SqrMagnitude < 1e-6 ? Vec3.UnitZ : normal.Normalized;
            return Root.Inverse.Rotate(worldNormal);
        }
    }
}
