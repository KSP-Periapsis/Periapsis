// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>One gimbal transform's pose delta: the local rotation to compose after the transform's rest rotation.</summary>
/// <param name="TransformName">The model transform the part definition names.</param>
/// <param name="Rotation">Delta in the model's own authored (Unity) local axes: <c>rest * Rotation</c>.</param>
public readonly record struct GimbalPoseDelta(string TransformName, Quat Rotation);

/// <summary>
/// One wheel's pose deltas, in the model's authored local axes. A null transform name means the part has no such transform.
/// </summary>
/// <param name="SteeringTransformName">Steering hinge, or null.</param>
/// <param name="SteeringRotation">Turn about the hinge's local Y, composed after its rest rotation.</param>
/// <param name="SpinTransformName">Spin axle (the wheel transform), or null.</param>
/// <param name="SpinRotation">Roll about the axle's local X, composed after its rest rotation.</param>
/// <param name="SuspensionTransformName">Suspension strut, or null.</param>
/// <param name="SuspensionTravelMetres">Compression in vessel metres, clamped to [0, suspension distance]. The strut moves that far along its local -Y; converting metres to the strut parent's local units is the head's job (it knows the scales).</param>
public readonly record struct WheelPoseDelta(
    string? SteeringTransformName, Quat SteeringRotation,
    string? SpinTransformName, Quat SpinRotation,
    string? SuspensionTransformName, double SuspensionTravelMetres);

/// <summary>One control surface's pose delta (plan 282): the local rotation to compose after the hinge transform's rest rotation.</summary>
/// <param name="TransformName">The deflecting model transform.</param>
/// <param name="Rotation">Delta in the model's own authored (Unity) local axes: <c>rest * Rotation</c>, a turn about the hinge axis.</param>
public readonly record struct ControlSurfacePoseDelta(string TransformName, Quat Rotation);

/// <summary>
/// Pose rules for the animated transforms of a part model (plan 264, 282): gimbal nozzles, wheels and control surfaces. Pure functions from the part
/// definition and the part's snapshot values to deltas in the <c>.mu</c> model's own local axes (the numbers as authored, before
/// any head's frame conversion), the same model-space precedent as <see cref="ClipPose"/>. A head composes each delta onto the
/// rest pose it captured from its own imported hierarchy.
/// </summary>
public static class PartPoseRules
{
    /// <summary>
    /// Gimbal deltas for every gimbal transform of a part: the command clamped to the part's range per axis, pitch about local X
    /// and yaw about local Y (<c>Euler(pitch, yaw, 0)</c>, that is yaw applied after pitch).
    /// </summary>
    public static IReadOnlyList<GimbalPoseDelta> Gimbal(IReadOnlyList<GimbalSpec> gimbals, double pitchRadians, double yawRadians)
    {
        var result = new List<GimbalPoseDelta>(gimbals.Count);
        foreach (var gimbal in gimbals)
        {
            if (string.IsNullOrEmpty(gimbal.GimbalTransformName))
                continue;
            var pitchRange = gimbal.PitchDegrees * SysMath.PI / 180.0; // plan 2112: each axis has its own range
            var yawRange = gimbal.YawDegrees * SysMath.PI / 180.0;
            var pitch = SysMath.Clamp(pitchRadians, -pitchRange, pitchRange);
            var yaw = SysMath.Clamp(yawRadians, -yawRange, yawRange);
            result.Add(new GimbalPoseDelta(gimbal.GimbalTransformName, EulerXY(pitch, yaw)));
        }
        return result;
    }

    /// <summary>
    /// Plan 282: gimbal deltas that turn the nozzle about the <b>vessel's</b> pitch and yaw axes, whatever way the part and its model are turned. The sim deflects the thrust
    /// by <c>R(yaw axis, yaw) * R(pitch axis, pitch)</c> in the control frame; the model's own numbers are the craft file's, one reflection away from the sim's body frame, and a
    /// rotation carried across a reflection turns about the carried axis by the opposite angle. So the node turns about each control axis as it lies in the node's own frame
    /// (<paramref name="axes"/> through the part-to-node rotation of <see cref="ModelFrames"/>), by minus the angle. The older <see cref="Gimbal(IReadOnlyList{GimbalSpec}, double, double)"/>
    /// turned about the node's own X and Y, which is the vessel's pitch and yaw only for an engine mounted unturned (and drew a radial engine's swing sideways).
    /// A gimbal transform missing from <paramref name="partToNode"/>, or zero <paramref name="axes"/>, keeps the older rule.
    /// </summary>
    /// <param name="partToNode">Per gimbal transform name, the rotation from the part's model-root frame into that transform's local frame.</param>
    public static IReadOnlyList<GimbalPoseDelta> Gimbal(
        IReadOnlyList<GimbalSpec> gimbals, double pitchRadians, double yawRadians, PartControlAxes axes, IReadOnlyDictionary<string, Quat> partToNode)
    {
        if (axes.Pitch.SqrMagnitude < 0.5 || axes.Yaw.SqrMagnitude < 0.5)
            return Gimbal(gimbals, pitchRadians, yawRadians);
        var result = new List<GimbalPoseDelta>(gimbals.Count);
        foreach (var gimbal in gimbals)
        {
            if (string.IsNullOrEmpty(gimbal.GimbalTransformName))
                continue;
            var pitchRange = gimbal.PitchDegrees * SysMath.PI / 180.0; // plan 2112: each axis has its own range
            var yawRange = gimbal.YawDegrees * SysMath.PI / 180.0;
            var pitch = SysMath.Clamp(pitchRadians, -pitchRange, pitchRange);
            var yaw = SysMath.Clamp(yawRadians, -yawRange, yawRange);
            if (!partToNode.TryGetValue(gimbal.GimbalTransformName, out var toNode))
            {
                result.Add(new GimbalPoseDelta(gimbal.GimbalTransformName, EulerXY(pitch, yaw)));
                continue;
            }
            var pitchAxis = toNode.Rotate(axes.Pitch).Normalized;
            var yawAxis = toNode.Rotate(axes.Yaw).Normalized;
            result.Add(new GimbalPoseDelta(
                gimbal.GimbalTransformName,
                Quat.FromAxisAngle(yawAxis, -yaw) * Quat.FromAxisAngle(pitchAxis, -pitch)));
        }
        return result;
    }

    /// <summary>Wheel deltas from the part's own snapshot values (steering and spin angles in radians, compression in metres).</summary>
    public static WheelPoseDelta Wheel(WheelSpec wheel, double steeringRadians, double spinRadians, double compressionMetres)
    {
        var travel = SysMath.Clamp(compressionMetres, 0.0, SysMath.Max(0.0, wheel.SuspensionDistanceMetres));
        return new WheelPoseDelta(
            NullIfEmpty(wheel.SteeringTransformName), Quat.FromAxisAngle(Vec3.UnitY, steeringRadians),
            // Plan 1484: a mapped wheel's mesh can turn about its own Z, by a share of the true roll (WheelModelKeys).
            NullIfEmpty(wheel.WheelName), Quat.FromAxisAngle(wheel.SpinAboutZ ? Vec3.UnitZ : Vec3.UnitX, spinRadians * wheel.SpinScale),
            NullIfEmpty(wheel.SuspensionTransformName), travel);
    }

    /// <summary>
    /// The control-surface delta (plan 282): the sim's deflection (<see cref="RenderPartSnapshot.ControlSurfaceDeflectionRadians"/>, an angle-of-attack
    /// offset) as a turn about the hinge axis of <see cref="ControlSurfaceHinges"/>, signed so the surface tilts the way the lift change says
    /// (positive: the trailing edge toward the lift normal's negative side). <paramref name="forwardPart"/> is the vessel's forward direction in the part's
    /// model-root frame (<see cref="RenderPartSnapshot.ControlSurfaceForwardPart"/>).
    /// </summary>
    public static ControlSurfacePoseDelta ControlSurface(ControlSurfaceHinge hinge, double deflectionRadians, Vec3 forwardPart) =>
        new(hinge.TransformName, Quat.FromAxisAngle(hinge.AxisLocal, ControlSurfaceHinges.AngleAboutHinge(hinge, deflectionRadians, forwardPart)));

    /// <summary>Euler(x, y, 0) as a rotation: about local Y by <paramref name="y"/> after about local X by <paramref name="x"/>.</summary>
    public static Quat EulerXY(double x, double y) =>
        Quat.FromAxisAngle(Vec3.UnitY, y) * Quat.FromAxisAngle(Vec3.UnitX, x);

    private static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
}
