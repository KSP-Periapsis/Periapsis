using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Player flight command for one step: throttle, kinematic attitude, body rates, stage pulse.
/// Immutable. Throttle is clamped to [0, 1] on construction.
/// </summary>
/// <remarks>
/// Body axes (right-handed):
/// <list type="bullet">
/// <item>forward (thruster axis) = <c>Attitude.Rotate(+Z)</c></item>
/// <item>up = <c>Attitude.Rotate(+Y)</c></item>
/// <item>right = <c>Attitude.Rotate(+X)</c> = up × forward</item>
/// </list>
/// Body rates (rad/s) are right-handed about those axes. Positive pitch (about +right)
/// from identity takes forward (+Z) toward −Y (nose down).
/// </remarks>
public readonly record struct FlightControls(
    double Throttle,
    Quat Attitude,
    double PitchRate = 0,
    double YawRate = 0,
    double RollRate = 0,
    bool StageRequested = false)
{
    /// <summary>Commanded throttle, always in [0, 1].</summary>
    public double Throttle { get; init; } = Clamp01(Throttle);

    /// <summary>Thruster / nose axis in the same frame as <see cref="Attitude"/>.</summary>
    public Vec3 Forward => Attitude.Rotate(Vec3.UnitZ);

    /// <summary>Body up in the same frame as <see cref="Attitude"/>.</summary>
    public Vec3 Up => Attitude.Rotate(Vec3.UnitY);

    /// <summary>Body right; equals <c>Up × Forward</c> for a right-handed basis.</summary>
    public Vec3 Right => Attitude.Rotate(Vec3.UnitX);

    /// <summary>
    /// A simple proportional (P-only, no I/D term) control torque: <c>gain * (commandedBodyRate −
    /// currentAngularVelocity)</c>, both in body frame. This is the idealized SAS/RCS stand-in
    /// docs/plans/020-vessel-attitude-dynamics.md names explicitly — <b>not</b> a full PID
    /// controller and <b>not</b> a per-thruster/RCS/gimbal torque model (see the plan's Future
    /// Enhancements). <paramref name="gain"/> has units of (moment of inertia)/(time), i.e. it
    /// converts a body-rate error (rad/s) directly into a torque (N·m) once multiplied by
    /// <see cref="MomentOfInertia"/>-scale physics elsewhere — this method itself is agnostic to
    /// that scaling and just returns <c>gain * error</c>, so the caller picks <paramref name="gain"/>
    /// to taste (e.g. tuned so a typical craft's <see cref="MomentOfInertia"/> yields a believable
    /// turn rate).
    /// </summary>
    /// <remarks>
    /// <paramref name="commanded"/>'s <see cref="AttitudeState.AngularVelocity"/> is body frame per
    /// that type's own remarks, and <see cref="PitchRate"/>/<see cref="YawRate"/>/<see cref="RollRate"/>
    /// are the same body-axis rates <see cref="Integrate"/> already treats as a body-frame rotation
    /// (<c>omega = (PitchRate, YawRate, RollRate)</c>) — so both operands of the subtraction below
    /// are already in the same frame with no conversion needed.
    /// </remarks>
    public static Vec3 ControlTorque(FlightControls controls, AttitudeState commanded, double gain)
    {
        var commandedRate = new Vec3(controls.PitchRate, controls.YawRate, controls.RollRate);
        return (commandedRate - commanded.AngularVelocity) * gain;
    }

    /// <summary>
    /// One RCS thruster part reduced to what the torque model needs: where it sits relative to the
    /// vessel centre of mass, how hard it pushes, and what it burns to do so.
    /// </summary>
    /// <param name="ComRelativePosition">
    /// Part position in the body frame, measured <b>from the centre of mass</b> — the same frame and
    /// origin <see cref="MomentOfInertia"/> and <c>VesselAeroSampler</c> use for lever arms.
    /// </param>
    /// <param name="ThrustNewtons">Total thrust the part can produce, in newtons.</param>
    /// <param name="VacuumIspSeconds">Vacuum specific impulse, for the propellant mass flow.</param>
    /// <param name="ResourceName">Propellant resource drained when this thruster fires.</param>
    public readonly record struct RcsThruster(
        Vec3 ComRelativePosition,
        double ThrustNewtons,
        double VacuumIspSeconds,
        string ResourceName);

    /// <summary>
    /// What <see cref="ControlTorque(FlightControls, AttitudeState, double, ReactionWheelData.TorquePerAxis, IReadOnlyList{RcsThruster}?, bool, double)"/>
    /// produced: the torque to apply, and the RCS propellant mass flow that torque costs.
    /// </summary>
    /// <param name="Torque">Body-frame control torque in N·m.</param>
    /// <param name="RcsPropellantMassFlowKgPerSec">
    /// Zero when RCS contributed nothing. The caller drains this over its own timestep.
    /// </param>
    /// <param name="RcsResourceName">Resource to drain; null when no RCS contributed.</param>
    public readonly record struct ControlTorqueResult(
        Vec3 Torque,
        double RcsPropellantMassFlowKgPerSec,
        string? RcsResourceName);

    /// <summary>
    /// Default time constant for the rate controller: the time it would take to null a body-rate
    /// error if the vessel had unlimited torque. Real craft take longer whenever demand saturates
    /// the available capacity, which is the entire point of this method.
    /// </summary>
    public const double DefaultResponseTimeSeconds = 2.0;

    /// <summary>
    /// Real-capacity control torque: converts the commanded body-rate error into the torque actually
    /// needed to null it, then bounds that by what the craft can physically produce — reaction wheels
    /// first (free, capacity-limited), RCS filling whatever demand the wheels cannot meet
    /// (propellant-draining). A craft with neither source gets exactly zero torque, not a fallback
    /// gain: it cannot turn, which is the correct answer.
    /// </summary>
    /// <remarks>
    /// <para><b>Why this is not the <c>gain</c> overload.</b> Demanded torque is
    /// <c>I · ω_error / responseTime</c>, so it carries the vessel's <paramref name="momentOfInertia"/>
    /// explicitly. That matters because the integrator then divides by <c>I</c> again to get angular
    /// acceleration: passing <c>gain = I</c> to the scalar overload (as the first cut of 021d did)
    /// cancels <c>I</c> exactly and reproduces the mass-independent, "on rails" rotation the whole
    /// 021 series set out to remove. Here <c>I</c> survives in the <i>saturation</i> comparison
    /// instead — a heavy craft demands more torque than its wheels can supply and therefore spins up
    /// slowly, while a light probe with the same wheels does not.</para>
    ///
    /// <para><b>Stability assist.</b> With <paramref name="stabilityAssist"/> off (the default, and
    /// the state a craft launches in), torque is produced only on axes the player is actively
    /// commanding; an axis at rest command produces none, whatever the vessel's current rate. With
    /// it on, the same rate-nulling law runs on every axis, which is what holds an attitude against
    /// aerodynamic disturbance. The distinction matters most exactly when the vessel is departing
    /// controlled flight: unconditional damping silently makes every craft immune to flipping.</para>
    ///
    /// <para><b>Blending policy.</b> Reaction wheels are applied first up to their per-axis capacity
    /// because they are free; RCS covers the shortfall because it is not. This is a deliberate
    /// choice, documented here per 021d's Risk/Trade-offs: it makes RCS a supplement that costs
    /// propellant only when the wheels are genuinely saturated, rather than both sources firing
    /// proportionally and draining monopropellant during every small correction.</para>
    ///
    /// <para><b>RCS is idealised per part, not per nozzle.</b> Each part is treated as able to push
    /// in whatever direction best serves the commanded axis, so its contribution about an axis is
    /// <c>thrust × perpendicular distance</c> from that axis. Real per-nozzle firing directions live
    /// in each part's <c>.mu</c> transforms, not its <c>.cfg</c>; resolving them is 021d's named
    /// Future Enhancement, not this method's job. The consequence is that available RCS torque here
    /// is an upper bound on the real figure.</para>
    ///
    /// <para><b>Propellant.</b> Mass flow is the aggregate duty cycle (torque used ÷ torque
    /// available, over all three axes) times the summed thrust of every thruster, divided by
    /// <c>Isp · g₀</c> — the same mass-flow relation <see cref="SimpleThruster"/> uses for main
    /// engines. The caller multiplies by its timestep and drains via
    /// <c>ResourceInventory.Drain</c>.</para>
    /// </remarks>
    /// <param name="momentOfInertia">
    /// Scalar moment of inertia about the centre of mass. Must be &gt; 0 — see
    /// <see cref="MomentOfInertia.Compute(IReadOnlyList{CraftAssemblyPart}, Vec3)"/>, whose
    /// <c>centreOfMass</c> argument must be the assembly-frame CoM and <b>not</b> the vessel's
    /// inertial world position.
    /// </param>
    /// <param name="rcsEnabled">
    /// Player-facing RCS toggle. When false, RCS contributes no torque and burns no propellant.
    /// </param>
    /// <param name="stabilityAssist">
    /// Player-facing SAS toggle. When false, an axis with no commanded rate produces no torque at
    /// all, so the vessel keeps whatever rotation it has and an aerodynamic flip is free to build.
    /// When true, torque is also spent nulling uncommanded rates. See the remarks.
    /// </param>
    public static ControlTorqueResult ControlTorque(
        FlightControls controls,
        AttitudeState current,
        double momentOfInertia,
        ReactionWheelData.TorquePerAxis reactionWheelTorque,
        IReadOnlyList<RcsThruster>? rcsThrusters,
        bool rcsEnabled,
        double responseTimeSeconds = DefaultResponseTimeSeconds,
        bool stabilityAssist = false)
    {
        if (momentOfInertia <= 0)
            throw new ArgumentOutOfRangeException(nameof(momentOfInertia), "Moment of inertia must be > 0.");
        if (responseTimeSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(responseTimeSeconds), "Response time must be > 0.");

        var commandedRate = new Vec3(controls.PitchRate, controls.YawRate, controls.RollRate);
        var omegaError = commandedRate - current.AngularVelocity;

        // Torque that would null the rate error in responseTimeSeconds, if capacity were unlimited.
        var demand = omegaError * (momentOfInertia / responseTimeSeconds);

        // Without stability assist, an uncommanded axis is simply left alone. Damping every axis
        // unconditionally makes the wheels a permanently-engaged SAS: release the controls mid-flip
        // and they immediately spend their full capacity opposing the rotation, so an aerodynamic
        // departure can never build even when aero torque dwarfs them. The player asks for torque;
        // holding attitude against disturbances is what the SAS toggle is for.
        if (!stabilityAssist)
        {
            demand = new Vec3(
                controls.PitchRate == 0 ? 0 : demand.X,
                controls.YawRate == 0 ? 0 : demand.Y,
                controls.RollRate == 0 ? 0 : demand.Z);
        }

        // Reaction wheels first — free, so use everything they have before touching propellant.
        var rw = new Vec3(
            ClampSymmetric(demand.X, reactionWheelTorque.Pitch),
            ClampSymmetric(demand.Y, reactionWheelTorque.Yaw),
            ClampSymmetric(demand.Z, reactionWheelTorque.Roll));

        var shortfall = demand - rw;

        var rcsCapacity = Vec3.Zero;
        var totalRcsThrust = 0.0;
        var ispWeightedThrust = 0.0;
        string? resourceName = null;

        if (rcsEnabled && rcsThrusters is { Count: > 0 })
        {
            double capPitch = 0, capYaw = 0, capRoll = 0;
            foreach (var thruster in rcsThrusters)
            {
                var f = thruster.ThrustNewtons;
                if (f <= 0)
                    continue;
                var r = thruster.ComRelativePosition;

                // Perpendicular distance from each body axis (idealised omnidirectional part).
                capPitch += f * System.Math.Sqrt(r.Y * r.Y + r.Z * r.Z);
                capYaw += f * System.Math.Sqrt(r.X * r.X + r.Z * r.Z);
                capRoll += f * System.Math.Sqrt(r.X * r.X + r.Y * r.Y);

                totalRcsThrust += f;
                ispWeightedThrust += f * (thruster.VacuumIspSeconds > 0
                    ? thruster.VacuumIspSeconds
                    : RcsData.DefaultVacuumIspSeconds);
                resourceName ??= thruster.ResourceName;
            }

            rcsCapacity = new Vec3(capPitch, capYaw, capRoll);
        }

        var rcs = new Vec3(
            ClampSymmetric(shortfall.X, rcsCapacity.X),
            ClampSymmetric(shortfall.Y, rcsCapacity.Y),
            ClampSymmetric(shortfall.Z, rcsCapacity.Z));

        // Aggregate duty cycle across the three axes, for the propellant cost of the RCS share.
        var capacitySum = rcsCapacity.X + rcsCapacity.Y + rcsCapacity.Z;
        var usedSum = System.Math.Abs(rcs.X) + System.Math.Abs(rcs.Y) + System.Math.Abs(rcs.Z);
        var duty = capacitySum > 0 ? System.Math.Min(1.0, usedSum / capacitySum) : 0.0;

        double massFlow = 0;
        if (duty > 0 && totalRcsThrust > 0)
        {
            var meanIsp = ispWeightedThrust / totalRcsThrust;
            massFlow = duty * totalRcsThrust / (meanIsp * SimpleThruster.StandardGravity);
        }

        return new ControlTorqueResult(
            rw + rcs,
            massFlow,
            massFlow > 0 ? resourceName : null);
    }

    /// <summary>Clamp <paramref name="value"/> into [−<paramref name="limit"/>, +<paramref name="limit"/>].</summary>
    private static double ClampSymmetric(double value, double limit)
    {
        if (limit <= 0)
            return 0;
        if (value > limit)
            return limit;
        if (value < -limit)
            return -limit;
        return value;
    }

    /// <summary>
    /// Kinematic-only path: apply pitch/yaw/roll rates over <paramref name="deltaTime"/> directly to
    /// <see cref="Attitude"/> as a single body-frame rotation (<see cref="Quat.FromAxisAngle"/> ×
    /// current attitude, then normalize) — no mass, torque, or <see cref="AttitudeState"/> involved.
    /// </summary>
    /// <remarks>
    /// Kept working unchanged (docs/plans/020-vessel-attitude-dynamics-task.md Block 4, "additive,
    /// not a breaking change") for any caller that explicitly wants the old override behaviour with
    /// no attitude dynamics.
    ///
    /// <para><b>Correction.</b> An earlier revision of this remark named
    /// <c>Periapsis.Sim.Presentation.DemoFreePlaySession</c> as a legitimate example of such a
    /// caller. That was wrong, and the error outlived the change that should have removed it: 021d
    /// migrated that session onto real attitude dynamics but left this call in place beside it, so
    /// the kinematic attitude kept being integrated and kept being the one the presentation layer
    /// rendered — which made every part of 019–021 invisible in the live scene while the tests all
    /// passed. A caller running attitude dynamics must not also call this method.</para>
    ///
    /// A caller that wants real attitude dynamics should read
    /// <see cref="AttitudeState.Orientation"/> as the vessel's actual attitude and use
    /// <see cref="ControlTorque"/> instead of this method to turn <see cref="PitchRate"/>/
    /// <see cref="YawRate"/>/<see cref="RollRate"/> into a torque contribution.
    /// </remarks>
    public static FlightControls Integrate(FlightControls controls, double deltaTime)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (deltaTime == 0)
            return controls;

        var omega = new Vec3(controls.PitchRate, controls.YawRate, controls.RollRate);
        var angle = omega.Magnitude * deltaTime;
        if (angle == 0)
            return controls;

        var dq = Quat.FromAxisAngle(omega, angle);
        return controls with { Attitude = (controls.Attitude * dq).Normalized };
    }

    /// <summary>
    /// Unit quaternion that maps body +Z → <paramref name="worldForward"/> and body +Y
    /// as close as possible to <paramref name="worldUp"/>.
    /// </summary>
    public static Quat LookRotation(Vec3 worldForward, Vec3 worldUp)
    {
        var forward = worldForward.Normalized;
        if (forward.SqrMagnitude == 0)
            return Quat.Identity;

        var right = Vec3.Cross(worldUp, forward);
        if (right.SqrMagnitude < 1e-24)
        {
            var hint = System.Math.Abs(forward.Y) < 0.9 ? Vec3.UnitY : Vec3.UnitX;
            right = Vec3.Cross(hint, forward);
        }

        right = right.Normalized;
        var up = Vec3.Cross(forward, right);
        return FromBasis(right, up, forward);
    }

    /// <summary>
    /// Quaternion whose columns are the images of +X, +Y, +Z (right, up, forward).
    /// </summary>
    private static Quat FromBasis(Vec3 x, Vec3 y, Vec3 z)
    {
        var trace = x.X + y.Y + z.Z;
        if (trace > 0)
        {
            var s = System.Math.Sqrt(trace + 1.0) * 2.0;
            return new Quat((y.Z - z.Y) / s, (z.X - x.Z) / s, (x.Y - y.X) / s, 0.25 * s).Normalized;
        }

        if (x.X > y.Y && x.X > z.Z)
        {
            var s = System.Math.Sqrt(1.0 + x.X - y.Y - z.Z) * 2.0;
            return new Quat(0.25 * s, (x.Y + y.X) / s, (z.X + x.Z) / s, (y.Z - z.Y) / s).Normalized;
        }

        if (y.Y > z.Z)
        {
            var s = System.Math.Sqrt(1.0 + y.Y - x.X - z.Z) * 2.0;
            return new Quat((x.Y + y.X) / s, 0.25 * s, (y.Z + z.Y) / s, (z.X - x.Z) / s).Normalized;
        }

        var sZ = System.Math.Sqrt(1.0 + z.Z - x.X - y.Y) * 2.0;
        return new Quat((z.X + x.Z) / sZ, (y.Z + z.Y) / sZ, 0.25 * sZ, (x.Y - y.X) / sZ).Normalized;
    }

    private static double Clamp01(double value) =>
        value < 0.0 ? 0.0 : value > 1.0 ? 1.0 : value;
}
