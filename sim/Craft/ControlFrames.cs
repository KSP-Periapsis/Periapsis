// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The control frame of a vessel (plan 089): "control from the command part". Pitch, yaw and roll, the navball and
/// the stability hold all mean "about the pilot's own axes", and the pilot's nose is the command part's forward
/// (its own +Y in body terms), which is body +Z for a VAB rocket but body -Y for an SPH plane.
/// </summary>
/// <remarks>
/// The frame is a body-frame rotation <c>K</c>: the shortest arc from body +Z to the control part's forward. The
/// control law (<c>FlightControls.ControlTorque</c>)
/// is written for "forward is +Z", and is left alone: the wrappers here express its inputs in the control frame
/// (<c>q·K</c>, <c>K⁻¹·ω</c>, mounts/thrusters by <c>K⁻¹</c>, hold by <c>·K</c>) and rotate its vector outputs
/// back by <c>K</c>. One owner for that conversion means the three call sites cannot diverge. Gimbal angles are
/// control-frame angles and are applied about <c>K·X</c> / <c>K·Y</c> by <see cref="PoweredPhysics"/> (its
/// <c>gimbalAxes</c> parameter), so the deflection the law asked for is the one the engine makes.
/// <para>
/// For an identity <c>K</c> (every rocket with an upright pod) the wrappers call the control law directly, so
/// rockets are bit-for-bit unchanged. The class is named <c>ControlFrames</c> (plural) because the session exposes the
/// rotation itself as a property named <c>ControlFrame</c>.
/// </para>
/// </remarks>
public static class ControlFrames
{
    /// <summary>Below this, a rotation counts as identity / a vector as parallel.</summary>
    private const double Epsilon = 1e-9;

    /// <summary>
    /// <c>K</c> for a vessel: the shortest arc from body +Z to the control part's forward in body terms
    /// (<c>PartAxisToBody(LocalPose.Rotation, UnitY)</c>, doc 23 section 2 rule 2). The control part is
    /// the first part in list order (root first) whose definition has a <c>ModuleCommand</c>, else part 0. Identity for
    /// an empty list or a null catalogue lookup that finds nothing.
    /// </summary>
    public static Quat Compute(
        IReadOnlyList<CraftAssemblyPart>? parts,
        IReadOnlyDictionary<string, PartDefinition>? partCatalogue,
        string? controlPartId = null)
    {
        if (parts is null || parts.Count == 0)
            return Quat.Identity;

        var index = ResolveIndex(parts, partCatalogue, controlPartId);
        var forward = CraftAssembly.PartAxisToBody(parts[index].LocalPose.Rotation, Vec3.UnitY);
        return ShortestArc(Vec3.UnitZ, forward);
    }

    /// <summary>
    /// Plan 1380: the index of the control part: the one the player chose (<paramref name="controlPartId"/>, "Control from here")
    /// when it is still in the list, else the first command part in list order, else part 0. A chosen docking port gives its
    /// docking axis (its own +Y, pointing out of the port) as forward, like a pod's.
    /// </summary>
    public static int ResolveIndex(
        IReadOnlyList<CraftAssemblyPart> parts,
        IReadOnlyDictionary<string, PartDefinition>? partCatalogue,
        string? controlPartId)
    {
        var index = 0;
        if (!string.IsNullOrEmpty(controlPartId))
        {
            for (var i = 0; i < parts.Count; i++)
                if (string.Equals(parts[i].PartInstanceId, controlPartId, StringComparison.Ordinal))
                    return i;
        }
        if (partCatalogue is not null)
        {
            for (var i = 0; i < parts.Count; i++)
            {
                if (parts[i].PartName is { } name
                    && partCatalogue.TryGetValue(name, out var def)
                    && CommandModuleData.HasCommandModule(def))
                {
                    index = i;
                    break;
                }
            }
        }

        return index;
    }

    /// <summary>
    /// Shortest-arc rotation taking direction <paramref name="from"/> onto <paramref name="to"/>. Identity when they
    /// are parallel (within ~1e-9); 180 degrees about body +X when they are antiparallel, where every perpendicular
    /// axis is equally short and +X is the one doc 23's plane example uses.
    /// </summary>
    public static Quat ShortestArc(Vec3 from, Vec3 to)
    {
        var f = from.Normalized;
        var t = to.Normalized;
        var cross = Vec3.Cross(f, t);
        var dot = Vec3.Dot(f, t);
        var sin = cross.Magnitude;
        if (sin < Epsilon)
            return dot > 0 ? Quat.Identity : Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI);
        return Quat.FromAxisAngle(cross, System.Math.Atan2(sin, dot));
    }

    /// <summary>True when <paramref name="k"/> is the identity rotation (within rounding).</summary>
    public static bool IsIdentity(Quat k) =>
        System.Math.Abs(k.X) < Epsilon && System.Math.Abs(k.Y) < Epsilon && System.Math.Abs(k.Z) < Epsilon;

    /// <summary>
    /// The full real-capacity control law in the control frame. Same arguments and result as
    /// <c>FlightControls.ControlTorque</c>
    /// with <paramref name="k"/> in front. <paramref name="holdAttitude"/> is the BODY-frame hold the session keeps; it
    /// is converted here, once, and nowhere else. The result's torque components are body frame; the gimbal angles stay
    /// control-frame (apply them about <c>K·X</c>/<c>K·Y</c>).
    /// </summary>
    public static FlightControls.ControlTorqueResult ControlTorqueInFrame(
        Quat k,
        FlightControls controls,
        AttitudeState current,
        double momentOfInertia,
        ReactionWheelData.TorquePerAxis reactionWheelTorque,
        IReadOnlyList<FlightControls.RcsThruster>? rcsThrusters,
        bool rcsEnabled,
        double responseTimeSeconds = FlightControls.DefaultResponseTimeSeconds,
        bool stabilityAssist = false,
        IReadOnlyList<FlightControls.GimbalMount>? gimbalMounts = null,
        double throttle = 1.0,
        Quat? holdAttitude = null,
        bool isGroundedAndWheeled = false,
        Vec3 surfaceAuthority = default,
        Vec3 assistTrim = default,
        ControlHandover? handover = null,
        double deltaTime = 0)
    {
        if (IsIdentity(k))
            return FlightControls.ControlTorque(
                controls, current, momentOfInertia, reactionWheelTorque, rcsThrusters, rcsEnabled,
                responseTimeSeconds, stabilityAssist, gimbalMounts, throttle, holdAttitude, isGroundedAndWheeled,
                surfaceAuthority, assistTrim, handover, deltaTime);

        var kInv = k.Inverse;
        var result = FlightControls.ControlTorque(
            controls,
            ToControlFrame(k, current),
            momentOfInertia,
            reactionWheelTorque,
            ThrustersToControlFrame(rcsThrusters, kInv),
            rcsEnabled,
            responseTimeSeconds,
            stabilityAssist,
            MountsToControlFrame(gimbalMounts, kInv),
            throttle,
            holdAttitude is { } hold ? (hold * k).Normalized : null,
            isGroundedAndWheeled,
            surfaceAuthority,
            assistTrim,
            handover,
            deltaTime);

        return result with
        {
            Torque = k.Rotate(result.Torque),
            ReactionWheelTorque = k.Rotate(result.ReactionWheelTorque),
            GimbalTorque = k.Rotate(result.GimbalTorque),
            RcsTorque = k.Rotate(result.RcsTorque),
            ResidualTranslationForce = k.Rotate(result.ResidualTranslationForce),
            // SurfaceCommand stays control frame (per-axis fractions); the credited torque goes back to body like the rest.
            // surfaceAuthority is control frame, per axis.
            SurfaceTorque = k.Rotate(result.SurfaceTorque),
        };
    }

    /// <summary>
    /// The scalar-gain idealised-SAS control law in the control frame (the legacy overload): commanded pitch/yaw/roll
    /// rates are control-frame rates, the returned torque is body frame.
    /// </summary>
    public static Vec3 ControlTorqueInFrame(
        Quat k, FlightControls controls, AttitudeState current, double gain, bool isGroundedAndWheeled = false)
    {
        if (IsIdentity(k))
            return FlightControls.ControlTorque(controls, current, gain, isGroundedAndWheeled);
        return k.Rotate(FlightControls.ControlTorque(controls, ToControlFrame(k, current), gain, isGroundedAndWheeled));
    }

    /// <summary>
    /// RCS translation in the control frame: <c>TranslateForward</c> pushes along the control part's forward. The
    /// world force is frame independent; the body-frame force and the coupled torque are rotated back by
    /// <paramref name="k"/>.
    /// </summary>
    public static FlightControls.RcsTranslationResult TranslationForceInFrame(
        Quat k,
        FlightControls controls,
        IReadOnlyList<FlightControls.RcsThruster>? thrusters,
        bool rcsEnabled,
        Quat orientation)
    {
        if (IsIdentity(k))
            return FlightControls.TranslationForce(controls, thrusters, rcsEnabled, orientation);

        var result = FlightControls.TranslationForce(
            controls, ThrustersToControlFrame(thrusters, k.Inverse), rcsEnabled, (orientation * k).Normalized);
        return result with
        {
            BodyForce = k.Rotate(result.BodyForce),
            CoupledTorque = k.Rotate(result.CoupledTorque),
        };
    }

    /// <summary>An attitude state seen from the control frame: orientation <c>q·K</c>, angular velocity <c>K⁻¹·ω</c>.</summary>
    public static AttitudeState ToControlFrame(Quat k, AttitudeState state) =>
        new((state.Orientation * k).Normalized, k.Inverse.Rotate(state.AngularVelocity));

    private static IReadOnlyList<FlightControls.RcsThruster>? ThrustersToControlFrame(
        IReadOnlyList<FlightControls.RcsThruster>? thrusters, Quat kInv)
    {
        if (thrusters is null)
            return null;
        var converted = new FlightControls.RcsThruster[thrusters.Count];
        for (var i = 0; i < thrusters.Count; i++)
        {
            var t = thrusters[i];
            // A zero direction (the omnidirectional fallback) stays zero under rotation.
            converted[i] = t with
            {
                ComRelativePosition = kInv.Rotate(t.ComRelativePosition),
                Direction = kInv.Rotate(t.Direction),
            };
        }
        return converted;
    }

    private static IReadOnlyList<FlightControls.GimbalMount>? MountsToControlFrame(
        IReadOnlyList<FlightControls.GimbalMount>? mounts, Quat kInv)
    {
        if (mounts is null)
            return null;
        var converted = new FlightControls.GimbalMount[mounts.Count];
        for (var i = 0; i < mounts.Count; i++)
            converted[i] = mounts[i] with { ComRelativePosition = kInv.Rotate(mounts[i].ComRelativePosition) };
        return converted;
    }
}
