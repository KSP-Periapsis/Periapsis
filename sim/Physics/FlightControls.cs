using Periapsis.Sim.Math;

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
    /// Kinematic-only path: apply pitch/yaw/roll rates over <paramref name="deltaTime"/> directly to
    /// <see cref="Attitude"/> as a single body-frame rotation (<see cref="Quat.FromAxisAngle"/> ×
    /// current attitude, then normalize) — no mass, torque, or <see cref="AttitudeState"/> involved.
    /// </summary>
    /// <remarks>
    /// Kept working unchanged (docs/plans/020-vessel-attitude-dynamics-task.md Block 4, "additive,
    /// not a breaking change") for any caller that explicitly wants the old override behaviour with
    /// no attitude dynamics — e.g. <c>Periapsis.Sim.Presentation.DemoFreePlaySession</c>, which never
    /// threads a <see cref="Physics.AttitudeState"/> or a <c>CraftAssembly</c>-derived torque model
    /// through its own step loop and so is exactly this kind of caller, not an oversight left
    /// unmigrated. A caller that <i>does</i> want real attitude dynamics should read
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
