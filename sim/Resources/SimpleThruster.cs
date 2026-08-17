using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Vacuum rocket thruster using propellant mass flow (SI design constants — not stock).
/// <c>F = I_sp · g0 · ṁ</c> with <c>g0 = 9.80665</c> m/s².
/// Direction: fixed inertial unit vector, or prograde from current velocity.
/// </summary>
public sealed class SimpleThruster
{
    public const double StandardGravity = 9.80665;

    public SimpleThruster(
        string propellantName,
        double specificImpulseSeconds,
        double propellantMassFlowKgPerSec,
        Vec3? fixedInertialDirection = null,
        bool aimRadialOut = false)
    {
        if (string.IsNullOrWhiteSpace(propellantName))
            throw new ArgumentException("Propellant name required.", nameof(propellantName));
        if (specificImpulseSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(specificImpulseSeconds));
        if (propellantMassFlowKgPerSec <= 0)
            throw new ArgumentOutOfRangeException(nameof(propellantMassFlowKgPerSec));

        PropellantName = propellantName.Trim();
        SpecificImpulseSeconds = specificImpulseSeconds;
        PropellantMassFlowKgPerSec = propellantMassFlowKgPerSec;
        AimRadialOut = aimRadialOut;
        FixedInertialDirection = aimRadialOut ? null : fixedInertialDirection;
        if (fixedInertialDirection is Vec3 d && d.SqrMagnitude == 0 && !aimRadialOut)
            throw new ArgumentException("Fixed direction must be non-zero.", nameof(fixedInertialDirection));
    }

    public string PropellantName { get; }
    public double SpecificImpulseSeconds { get; }
    public double PropellantMassFlowKgPerSec { get; }

    /// <summary>When set, thrust along this direction (normalized). When null, use prograde at fire time (unless <see cref="AimRadialOut"/>).</summary>
    public Vec3? FixedInertialDirection { get; }

    /// <summary>
    /// When true, thrust along body-relative radial-out (<c>r̂</c>) — free-play surface loft / “up”.
    /// </summary>
    public bool AimRadialOut { get; }

    /// <summary>Thrust force (N) while flowing at the configured mass rate.</summary>
    public double ThrustForceNewtons => SpecificImpulseSeconds * StandardGravity * PropellantMassFlowKgPerSec;

    /// <summary>
    /// Thrust unit vector. When <paramref name="directionOverride"/> is set, that direction
    /// (normalized) wins; otherwise prograde / radial-out / fixed-inertial as configured.
    /// </summary>
    public Vec3 ThrustDirection(StateVector relativeState, Vec3? directionOverride = null)
    {
        if (directionOverride is Vec3 overrideDir)
        {
            if (overrideDir.SqrMagnitude == 0)
                throw new ArgumentException("Thrust direction override must be non-zero.", nameof(directionOverride));
            return overrideDir.Normalized;
        }

        if (AimRadialOut)
        {
            if (relativeState.Position.SqrMagnitude == 0)
                throw new InvalidOperationException("Radial-out thruster requires non-zero position.");
            return relativeState.Position.Normalized;
        }

        if (FixedInertialDirection is Vec3 fixedDir)
            return fixedDir.Normalized;

        var v = relativeState.Velocity;
        if (v.SqrMagnitude == 0)
            throw new InvalidOperationException("Prograde thruster requires non-zero velocity.");
        return v.Normalized;
    }
}
