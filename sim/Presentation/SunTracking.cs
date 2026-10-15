// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The sun tracking maths of a deployed solar panel (plan 074 Block D, moved here by plan 265): which turn about the pivot's own
/// axis brings the facing axis closest to the sun, and how far the pivot may turn in one frame. Every vector is in the model's own
/// authored (Unity) axes, the numbers the pivot's rest rotation is in, so the Unity and Godot heads feed the same rule.
/// </summary>
public static class SunTracking
{
    /// <summary>Our choice for the panel tracking rate (rad/s) when the config names none. [H]</summary>
    public const double DefaultPanelTrackingRate = 0.5;

    /// <summary>
    /// The angle about <paramref name="axisLocal"/> that brings <paramref name="facingAxisLocal"/> closest to the sun, measured in the
    /// pivot's clip-posed frame (tracking angle zero); null when the sun or the facing axis lies along the axis (no defined turn).
    /// </summary>
    /// <param name="sunInParent">Direction to the sun in the pivot parent's local axes (rotation only).</param>
    /// <param name="pivotClipRotation">The pivot's local rotation as the clip poses it.</param>
    /// <param name="axisLocal">The pivot's local axis tracking turns about.</param>
    /// <param name="facingAxisLocal">The pivot's local axis that should face the sun.</param>
    public static double? TargetAngle(Vec3 sunInParent, Quat pivotClipRotation, Vec3 axisLocal, Vec3 facingAxisLocal)
    {
        var sunLocal = pivotClipRotation.Inverse.Rotate(sunInParent.Normalized);
        var axis = axisLocal.Normalized;
        var sunPlane = sunLocal - axis * Vec3.Dot(sunLocal, axis);
        var facePlane = facingAxisLocal - axis * Vec3.Dot(facingAxisLocal, axis);
        if (sunPlane.SqrMagnitude <= 1e-8 || facePlane.SqrMagnitude <= 1e-8)
            return null;
        return SignedAngle(facePlane, sunPlane, axis);
    }

    /// <summary>Signed angle from <paramref name="from"/> to <paramref name="to"/> about <paramref name="axis"/>, radians.</summary>
    public static double SignedAngle(Vec3 from, Vec3 to, Vec3 axis)
    {
        var f = from.Normalized;
        var t = to.Normalized;
        var angle = SysMath.Acos(SysMath.Clamp(Vec3.Dot(f, t), -1.0, 1.0));
        return Vec3.Dot(axis, Vec3.Cross(f, t)) < 0.0 ? -angle : angle;
    }

    /// <summary>Wrap an angle to [-pi, pi].</summary>
    public static double WrapPi(double a)
    {
        while (a > SysMath.PI) a -= 2 * SysMath.PI;
        while (a < -SysMath.PI) a += 2 * SysMath.PI;
        return a;
    }

    /// <summary>One frame of turning from <paramref name="current"/> toward <paramref name="target"/>, at most <paramref name="maxStep"/> radians, the short way round.</summary>
    public static double StepToward(double current, double target, double maxStep)
    {
        var delta = WrapPi(target - current);
        return SysMath.Abs(delta) <= maxStep ? target : WrapPi(current + SysMath.Sign(delta) * maxStep);
    }

    /// <summary>Angle in degrees between the facing direction and the sun, both in one frame; NaN for a zero vector.</summary>
    public static double ErrorDegrees(Vec3 facing, Vec3 sun)
    {
        if (sun.SqrMagnitude < 1e-12 || facing.SqrMagnitude < 1e-12)
            return double.NaN;
        return SysMath.Acos(SysMath.Clamp(Vec3.Dot(facing.Normalized, sun.Normalized), -1.0, 1.0)) * 180.0 / SysMath.PI;
    }

    /// <summary>
    /// The smallest sun error a one-axis pivot can reach: the angle between the sun and the plane the pivot axis is the normal of
    /// (the facing axis turns in that plane). Degrees.
    /// </summary>
    public static double FloorDegrees(Vec3 pivotAxisWorld, Vec3 sun)
    {
        if (sun.SqrMagnitude < 1e-12 || pivotAxisWorld.SqrMagnitude < 1e-12)
            return double.NaN;
        var s = SysMath.Abs(Vec3.Dot(pivotAxisWorld.Normalized, sun.Normalized));
        return SysMath.Asin(SysMath.Clamp(s, 0.0, 1.0)) * 180.0 / SysMath.PI;
    }
}
