// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>The long axis of a linked-mesh line mesh: which local axis (0 X, 1 Y, 2 Z), which way it points, and its reach.</summary>
/// <param name="Axis">0, 1 or 2.</param>
/// <param name="Sign">+1 when the mesh extends further on the positive side of the axis, else -1.</param>
/// <param name="FarDistance">Reach of the mesh along the axis from the line's own origin, in the line's unscaled local units.</param>
public readonly record struct LinkedLineAxis(int Axis, double Sign, double FarDistance);

/// <summary>A line's local pose: position, rotation and scale in its parent's local axes.</summary>
public readonly record struct LinkedLinePose(Vec3 Position, Quat Rotation, Vec3 Scale);

/// <summary>
/// The stretch and aim maths of a compound part's line (fuel line, strut), plan 237 moved here by plan 265. The model is
/// authored in a rest pose: a mesh about one unit long starting at its own origin. A head measures the mesh bounds and the
/// attach points in the line parent's local axes (the model's own Unity-authored numbers) and this rule says how to turn
/// and stretch the line so its far end meets the target. [H] as plan 237.
/// </summary>
public static class LinkedMeshPose
{
    /// <summary>A line shorter than this (metres) is a zero-length strut: its mesh collapses to nothing.</summary>
    public const double ZeroLength = 1e-3;

    /// <summary>
    /// The long axis and reach of the line mesh from its bounds in the line's own (unscaled) local space. Null when the mesh has no
    /// reach or the line's scale along the axis is zero.
    /// </summary>
    public static LinkedLineAxis? LongAxis(Vec3 boundsMin, Vec3 boundsMax, Vec3 lineScale)
    {
        var ex = (boundsMax.X - boundsMin.X) * SysMath.Abs(lineScale.X);
        var ey = (boundsMax.Y - boundsMin.Y) * SysMath.Abs(lineScale.Y);
        var ez = (boundsMax.Z - boundsMin.Z) * SysMath.Abs(lineScale.Z);
        var axis = ex >= ey && ex >= ez ? 0 : ey >= ez ? 1 : 2;
        var lo = Component(boundsMin, axis);
        var hi = Component(boundsMax, axis);
        var sign = SysMath.Abs(hi) >= SysMath.Abs(lo) ? 1.0 : -1.0;
        var far = SysMath.Max(SysMath.Abs(lo), SysMath.Abs(hi));
        if (far <= 1e-6 || SysMath.Abs(Component(lineScale, axis)) <= 1e-9)
            return null;
        return new LinkedLineAxis(axis, sign, far);
    }

    /// <summary>
    /// The line's pose from <paramref name="from"/> (the part origin) to <paramref name="to"/> (the link's far end), both in the line
    /// parent's local axes. The line turns so its long axis runs along the span and stretches so its far end meets
    /// <paramref name="to"/>; a span under <see cref="ZeroLength"/> collapses the mesh.
    /// </summary>
    public static LinkedLinePose Line(Vec3 from, Vec3 to, Quat restRotation, Vec3 restScale, LinkedLineAxis axis)
    {
        var span = to - from;
        var length = span.Magnitude;
        var restAxisScale = Component(restScale, axis.Axis);
        if (length < ZeroLength)
            return new LinkedLinePose(from, restRotation, WithComponent(restScale, axis.Axis, restAxisScale * 1e-4));

        var axisLocal = WithComponent(Vec3.Zero, axis.Axis, axis.Sign);
        var restAxis = restRotation.Rotate(axisLocal);
        var rotation = (FromToRotation(restAxis, span / length) * restRotation).Normalized;
        var scale = WithComponent(restScale, axis.Axis, restAxisScale * length / (axis.FarDistance * SysMath.Abs(restAxisScale)));
        return new LinkedLinePose(from, rotation, scale);
    }

    /// <summary>The target anchor's local rotation: the link's rotation <paramref name="link"/> seen from its parent.</summary>
    public static Quat TargetAnchorRotation(Quat parentRotationInPart, Quat link) => (parentRotationInPart.Inverse * link).Normalized;

    /// <summary>The shortest rotation taking unit vector <paramref name="from"/> to unit vector <paramref name="to"/>.</summary>
    public static Quat FromToRotation(Vec3 from, Vec3 to)
    {
        var f = from.Normalized;
        var t = to.Normalized;
        var dot = Vec3.Dot(f, t);
        if (dot > 1.0 - 1e-12)
            return Quat.Identity;
        if (dot < -1.0 + 1e-12)
        {
            var helper = SysMath.Abs(f.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY;
            return Quat.FromAxisAngle(Vec3.Cross(f, helper).Normalized, SysMath.PI);
        }
        var c = Vec3.Cross(f, t);
        return new Quat(c.X, c.Y, c.Z, 1.0 + dot).Normalized;
    }

    /// <summary>Component 0, 1 or 2 of a vector.</summary>
    public static double Component(Vec3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

    private static Vec3 WithComponent(Vec3 v, int axis, double value) =>
        axis == 0 ? new Vec3(value, v.Y, v.Z) : axis == 1 ? new Vec3(v.X, value, v.Z) : new Vec3(v.X, v.Y, value);
}
