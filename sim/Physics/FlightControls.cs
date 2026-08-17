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
    /// Apply pitch/yaw/roll rates over <paramref name="deltaTime"/> as a single body-frame
    /// rotation (<see cref="Quat.FromAxisAngle"/> × current attitude, then normalize).
    /// </summary>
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
