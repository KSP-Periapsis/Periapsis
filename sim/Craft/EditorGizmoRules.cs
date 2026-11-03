// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The offset gizmo's rules (plan 276), shared by the Unity and Godot editors; the heads only draw the arrows and rings, pick one and hand the cursor rays over. Everything is in the
/// <b>assembly frame</b> (docs/23): a head converts its rays and its camera's forward and right into it first. A move drag slides the part along one axis, along the part's own axes by default
/// (plan 1433; the assembly's X, Y and -Z, the back arrow reaching toward the viewer, when the toggle is on absolute); a rotate drag turns it about one of its own current axes about a pivot, in steps of
/// <see cref="RotationSnapDegrees"/> while snapping is on, and a move is clamped by the draft (<see cref="EditorAssemblyDraft.OffsetLimitMetres"/>). The maths is the Unity gizmo's, moved here
/// unchanged: a plane through the drag axis that faces the camera, the ray's meeting with it projected onto the axis, and the grab offset subtracted.
/// </summary>
public static class EditorGizmoRules
{
    /// <summary>A full circle in 24 snapped steps: fine enough not to feel coarse, coarse enough to be a deliberate snap.</summary>
    public const double RotationSnapDegrees = 360.0 / 24.0;

    /// <summary>The drag axis of a move arrow (0 X, 1 Y, 2 Z) in the assembly frame. Z points to -Z, toward the viewer.</summary>
    public static Vec3 MoveAxis(int axis) => axis switch
    {
        0 => Vec3.UnitX,
        1 => Vec3.UnitY,
        _ => -Vec3.UnitZ,
    };

    /// <summary>Plan 1433: the drag axis of a move arrow for a part turned by <paramref name="rotation"/>: its own axes (Z the back arrow, own -Z) when <paramref name="local"/>, else <see cref="MoveAxis(int)"/>.</summary>
    public static Vec3 MoveAxis(Quat rotation, int axis, bool local) => local ? rotation.Rotate(MoveAxis(axis)) : MoveAxis(axis);

    /// <summary>The axis a rotate ring turns about (0 X, 1 Y, 2 Z): the part's own axis in the assembly frame.</summary>
    public static Vec3 RingAxis(Quat rotation, int axis) => rotation.Rotate(AssemblyAxis(axis));

    /// <summary>Plan 1433: the ring's axis, the part's own (default) or the assembly's when <paramref name="local"/> is false.</summary>
    public static Vec3 RingAxis(Quat rotation, int axis, bool local) => local ? RingAxis(rotation, axis) : AssemblyAxis(axis);

    private static Vec3 AssemblyAxis(int axis) => axis switch
    {
        0 => Vec3.UnitX,
        1 => Vec3.UnitY,
        _ => Vec3.UnitZ,
    };

    /// <summary>The meeting of a ray with a plane through <paramref name="point"/> with the given normal, or null when parallel or behind the origin (the ray must meet it ahead).</summary>
    public static Vec3? RayPlane(Vec3 rayOrigin, Vec3 rayDirection, Vec3 point, Vec3 normal)
    {
        var denominator = Vec3.Dot(normal, rayDirection);
        if (System.Math.Abs(denominator) < 1e-9)
            return null;
        var t = Vec3.Dot(normal, point - rayOrigin) / denominator;
        return t > 0 ? rayOrigin + rayDirection * t : null;
    }

    /// <summary>
    /// The point on the line through <paramref name="origin"/> along <paramref name="axis"/> that the ray points at: the ray meets the plane that holds the axis and faces the camera
    /// (normal axis x (cameraForward x axis)), and the hit is projected onto the axis. A ray that misses the plane gives the origin.
    /// </summary>
    public static Vec3 ProjectOntoAxis(Vec3 rayOrigin, Vec3 rayDirection, Vec3 origin, Vec3 axis, Vec3 cameraForward)
    {
        var normal = Vec3.Cross(axis, Vec3.Cross(cameraForward, axis));
        if (normal.SqrMagnitude < 1e-8)
            normal = Vec3.Cross(axis, Vec3.UnitY);
        if (normal.SqrMagnitude < 1e-8)
            normal = Vec3.Cross(axis, Vec3.UnitX);
        if (RayPlane(rayOrigin, rayDirection, origin, normal.Normalized) is not { } hit)
            return origin;
        return origin + axis * Vec3.Dot(hit - origin, axis);
    }

    /// <summary>The position along an axis through <paramref name="origin"/> the ray points at (metres from the origin).</summary>
    public static double AxisParameter(Vec3 rayOrigin, Vec3 rayDirection, Vec3 origin, Vec3 axis, Vec3 cameraForward) =>
        Vec3.Dot(ProjectOntoAxis(rayOrigin, rayDirection, origin, axis, cameraForward) - origin, axis);

    /// <summary>
    /// The vector from the pivot to where the ray meets the ring's plane (normal <paramref name="axis"/>, through the pivot), in that plane. A miss gives the camera's right projected
    /// into the plane, so the drag still has a start.
    /// </summary>
    public static Vec3 RingVector(Vec3 rayOrigin, Vec3 rayDirection, Vec3 pivot, Vec3 axis, Vec3 cameraRight)
    {
        var onPlane = RayPlane(rayOrigin, rayDirection, pivot, axis) is { } hit ? hit - pivot : cameraRight;
        return onPlane - axis * Vec3.Dot(onPlane, axis);
    }

    /// <summary>The signed angle in degrees from one vector to another about an axis (0 when either is zero).</summary>
    public static double SignedAngleDegrees(Vec3 from, Vec3 to, Vec3 axis)
    {
        var lengths = System.Math.Sqrt(from.SqrMagnitude * to.SqrMagnitude);
        if (lengths < 1e-15)
            return 0;
        var cosine = System.Math.Clamp(Vec3.Dot(from, to) / lengths, -1.0, 1.0);
        var angle = System.Math.Acos(cosine) * 180.0 / System.Math.PI;
        return Vec3.Dot(axis, Vec3.Cross(from, to)) < 0 ? -angle : angle;
    }

    /// <summary>An angle rounded to the nearest multiple of <paramref name="step"/> degrees (halves go to the even multiple).</summary>
    public static double Snap(double degrees, double step) => System.Math.Round(degrees / step, MidpointRounding.ToEven) * step;

    /// <summary>
    /// The rotation pivot: the node the part is attached to its parent by, so the joint stays put and the part swings about it. <paramref name="nodeLocal"/> is that node in the part's own
    /// frame (null for the root part or an unknown node: the part's own origin).
    /// </summary>
    public static Vec3 RotationPivot(Pose partPose, Vec3? nodeLocal) => nodeLocal is { } node ? partPose.TransformPoint(node) : partPose.Position;

    /// <summary>The position in the part's own frame of the attach node it joins its parent by (<see cref="EditorAssemblyDraftEntry.ChildNodeKey"/>), or null.</summary>
    public static Vec3? ChildNodeLocal(EditorAssemblyDraftEntry entry, PartDefinition? definition)
    {
        if (definition is null || string.IsNullOrEmpty(entry.ChildNodeKey))
            return null;
        foreach (var node in EditorPlacement.BoundTo(definition, entry).GetAttachmentNodes()) // plan 380: the variant's node (plan 753: and the mount layout's)
        {
            if (string.Equals(node.Key, entry.ChildNodeKey, StringComparison.Ordinal))
                return EditorPlacement.Position(node);
        }
        return null;
    }
}

/// <summary>
/// One gizmo drag on a draft (plan 276): begun on a handle, updated with the cursor ray each frame (the draft goes back to its pose at the start and takes the whole delta again, so the
/// part never drifts), cancelled to restore it. The stored result is what <see cref="EditorAssemblyDraft.TryApplyLocalDelta"/> leaves: the part's subtree and its symmetry set follow.
/// </summary>
public sealed class EditorGizmoDrag
{
    private readonly EditorAssemblyDraft _draft;
    private readonly string _entryId;
    private readonly bool _rotate;
    private readonly int _axis;
    private readonly Pose _start;
    private readonly Vec3 _pivot;
    private readonly Vec3 _dragAxis;
    private readonly EditorAssemblyDraftEntry[] _baseline;
    private readonly double _grab;
    private readonly Vec3 _startVector;

    private EditorGizmoDrag(EditorAssemblyDraft draft, string entryId, bool rotate, int axis, Pose start, Vec3 pivot, Vec3 dragAxis, EditorAssemblyDraftEntry[] baseline, double grab, Vec3 startVector)
    {
        _draft = draft;
        _entryId = entryId;
        _rotate = rotate;
        _axis = axis;
        _start = start;
        _pivot = pivot;
        _dragAxis = dragAxis;
        _baseline = baseline;
        _grab = grab;
        _startVector = startVector;
    }

    /// <summary>True for a rotate drag.</summary>
    public bool IsRotate => _rotate;

    /// <summary>The handle's axis index (0 X, 1 Y, 2 Z).</summary>
    public int Axis => _axis;

    /// <summary>The drag line (move) or the ring's axis (rotate), assembly frame.</summary>
    public Vec3 DragAxis => _dragAxis;

    /// <summary>The pivot a rotate turns about (the part's position for a move).</summary>
    public Vec3 Pivot => _pivot;

    /// <summary>The angle the last <see cref="Update"/> applied, in degrees (rotate), or the distance dragged along the axis, in metres, before the clamp (move).</summary>
    public double Amount { get; private set; }

    /// <summary>
    /// Begins a drag of the entry on a handle. <paramref name="rayOrigin"/> and <paramref name="rayDirection"/> are the cursor ray at the press, <paramref name="cameraForward"/> and
    /// <paramref name="cameraRight"/> the camera's axes, all in the assembly frame. <paramref name="pivotNodeLocal"/> is the node a rotation swings about (see
    /// <see cref="EditorGizmoRules.RotationPivot"/>). Null when the entry is unknown or is not connected to the root (a parked part cannot be moved).
    /// </summary>
    public static EditorGizmoDrag? Begin(
        EditorAssemblyDraft draft, string entryId, bool rotate, int axis, Vec3 rayOrigin, Vec3 rayDirection, Vec3 cameraForward, Vec3 cameraRight, Vec3? pivotNodeLocal, bool local = true)
    {
        if (!draft.TryGetEntry(entryId, out var entry) || !draft.IsConnectedToRoot(entryId))
            return null;
        var baseline = new EditorAssemblyDraftEntry[draft.Entries.Count];
        for (var i = 0; i < baseline.Length; i++)
            baseline[i] = draft.Entries[i];
        var start = entry.AssemblyPose;
        if (rotate)
        {
            var pivot = EditorGizmoRules.RotationPivot(start, pivotNodeLocal);
            var ringAxis = EditorGizmoRules.RingAxis(start.Rotation, axis, local);
            var vector = EditorGizmoRules.RingVector(rayOrigin, rayDirection, pivot, ringAxis, cameraRight);
            return new EditorGizmoDrag(draft, entryId, true, axis, start, pivot, ringAxis, baseline, 0, vector);
        }
        var moveAxis = EditorGizmoRules.MoveAxis(start.Rotation, axis, local);
        var grab = EditorGizmoRules.AxisParameter(rayOrigin, rayDirection, start.Position, moveAxis, cameraForward);
        return new EditorGizmoDrag(draft, entryId, false, axis, start, start.Position, moveAxis, baseline, grab, default);
    }

    /// <summary>
    /// Applies the drag for the cursor's current ray: back to the start poses, then the delta through the draft (a move is clamped to the offset limit). With
    /// <paramref name="snapRotation"/> a rotation is rounded to <see cref="EditorGizmoRules.RotationSnapDegrees"/>. Returns false when the draft refused the delta.
    /// </summary>
    public bool Update(Vec3 rayOrigin, Vec3 rayDirection, Vec3 cameraForward, Vec3 cameraRight, bool snapRotation)
    {
        Pose desired;
        if (_rotate)
        {
            var now = EditorGizmoRules.RingVector(rayOrigin, rayDirection, _pivot, _dragAxis, _startVector);
            var angle = EditorGizmoRules.SignedAngleDegrees(_startVector, now, _dragAxis);
            if (snapRotation)
                angle = EditorGizmoRules.Snap(angle, EditorGizmoRules.RotationSnapDegrees);
            Amount = angle;
            var turn = Quat.FromAxisAngle(_dragAxis, angle * System.Math.PI / 180.0);
            desired = new Pose(_pivot + turn.Rotate(_start.Position - _pivot), turn * _start.Rotation);
        }
        else
        {
            var t = EditorGizmoRules.AxisParameter(rayOrigin, rayDirection, _start.Position, _dragAxis, cameraForward) - _grab;
            Amount = t;
            desired = new Pose(_start.Position + _dragAxis * t, _start.Rotation);
        }
        _draft.ResetAssemblyPoses(_baseline);
        return _draft.TryApplyLocalDelta(_entryId, _start.Inverse.Compose(desired), clampTranslation: !_rotate);
    }

    /// <summary>Puts every pose back to what it was at the press.</summary>
    public void Cancel() => _draft.ResetAssemblyPoses(_baseline);
}
