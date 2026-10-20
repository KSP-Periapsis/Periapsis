// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// The pose of a servo's moving side (plan 432, robotics step 4): one pure function, used by the editor preview, the sim and the heads. The model is drawn at <see cref="RoboticServoSpec.AuthoredCoordinate"/>; at another
/// coordinate the moving side is turned (hinge, rotation servo) about the joint's pivot and axis, or slid (piston) along the axis, by the difference. A positive difference turns right-handed about the axis (<c>[P]</c>
/// for the three hinges whose axis comes from their nodes: checked against their drag cubes, <c>docs/39</c>; <c>[H]</c> for the others) and slides along it.
/// </summary>
public static class ServoPose
{
    /// <summary>The coordinate difference in radians (angular servo) or metres (piston).</summary>
    public static double Delta(RoboticServoSpec spec, double fromCoordinate, double toCoordinate) =>
        spec.IsLinear ? toCoordinate - fromCoordinate : (toCoordinate - fromCoordinate) * System.Math.PI / 180.0;

    /// <summary>The joint's pivot and unit axis in the frame of the part pose <paramref name="servo"/> sits at (the assembly frame for a list pose).</summary>
    public static (Vec3 Pivot, Vec3 Axis) JointInFrame(Pose servo, RoboticJointGeometry geometry)
    {
        var pivot = servo.TransformPoint(new Vec3(geometry.Pivot.X, geometry.Pivot.Y, geometry.Pivot.Z));
        var axis = servo.Rotation.Rotate(new Vec3(geometry.Axis.X, geometry.Axis.Y, geometry.Axis.Z)).Normalized;
        return (pivot, axis);
    }

    /// <summary>
    /// A pose carried by the joint: turned by <paramref name="delta"/> radians about the axis through <paramref name="pivot"/> (or moved along the axis by <paramref name="delta"/> metres when
    /// <paramref name="linear"/>). Position and orientation both follow, so a whole subtree moves rigidly.
    /// </summary>
    public static Pose Carry(Pose part, Vec3 pivot, Vec3 axis, bool linear, double delta)
    {
        if (linear)
            return new Pose(part.Position + axis * delta, part.Rotation);
        var turn = Quat.FromAxisAngle(axis, delta);
        return new Pose(pivot + turn.Rotate(part.Position - pivot), (turn * part.Rotation).Normalized);
    }

    /// <summary>
    /// The local pose of the servo's own moving node relative to the part frame, at <paramref name="coordinate"/> (what the head sets on the model's <c>TopJoint</c> object, in the part's frame): identity at the
    /// authored coordinate. Position is the node's displacement of its origin (the pivot for a turn); a turn also rotates the node about the pivot.
    /// </summary>
    public static Pose JointLocal(RoboticServoSpec spec, RoboticJointGeometry geometry, double coordinate)
    {
        var delta = Delta(spec, spec.AuthoredCoordinate, coordinate);
        var pivot = new Vec3(geometry.Pivot.X, geometry.Pivot.Y, geometry.Pivot.Z);
        var axis = new Vec3(geometry.Axis.X, geometry.Axis.Y, geometry.Axis.Z).Normalized;
        return Carry(Pose.Identity, pivot, axis, spec.IsLinear, delta);
    }

    /// <summary>The coordinate of a servo's travel fraction clamped to its hard limits (a coordinate cannot leave the mechanical travel).</summary>
    public static double ClampToHard(RoboticServoSpec spec, double coordinate) =>
        System.Math.Clamp(coordinate, spec.HardMin ?? double.NegativeInfinity, spec.HardMax ?? double.PositiveInfinity);
}
