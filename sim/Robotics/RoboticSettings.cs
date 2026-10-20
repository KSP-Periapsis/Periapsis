// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Robotics;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// What a player sets on one servo or rotor (plan 432, robotics step 2): the launch values of the editor's part window, kept in <see cref="Craft.PartLaunchSettings.Robotics"/> and written to the
/// <c>.craft</c>. Every field is an override over the part config (null: the config's own value), so a part nobody touched has no settings and a craft written before this plan loads and saves
/// unchanged. Units are the config's: degrees and degrees per second for a hinge and rotation servo, metres and metres per second for a piston; for a rotor <see cref="Target"/> is the rpm to spin up to.
/// What each field does is <c>[H]</c> until the owner reads the shipped part windows (roadmap section 7); the field names the file carries are <c>[H]</c> too (<see cref="RoboticFieldNames"/>).
/// </summary>
public sealed record RoboticSettings
{
    /// <summary>The position the servo is set to (the part's own <c>targetAngle</c> or <c>targetExtension</c> when null). A rotor: the rpm target.</summary>
    public double? Target { get; init; }

    /// <summary>The traverse speed, clamped to the config's <c>traverseVelocityLimits</c> (null: <see cref="ServoMotion.DefaultSpeedFraction"/> of the largest).</summary>
    public double? Speed { get; init; }

    /// <summary>The travel the servo keeps to, inside the hard limits (null: the config's soft limits).</summary>
    public double? SoftMin { get; init; }

    public double? SoftMax { get; init; }

    /// <summary>A locked servo cannot move and is rigid to the craft; a locked rotor is braked.</summary>
    public bool Locked { get; init; }

    /// <summary>The motor is engaged (the default). With it off the servo holds where it is.</summary>
    public bool MotorOn { get; init; } = true;

    /// <summary>The direction is reversed: the servo moves toward the target's mirror image inside its travel; a rotor spins the other way.</summary>
    public bool Inverted { get; init; }

    /// <summary>The drive spring and damper, as multiples of the config's own (null: 1 times, the config's). Kept and saved; used by robotics step 5.</summary>
    public double? Spring { get; init; }

    public double? Damping { get; init; }

    /// <summary>How far one increment or decrement action moves the target (null: <see cref="ServoMotion.DefaultIncrement"/>).</summary>
    public double? Increment { get; init; }

    /// <summary>A rotor's share of its motor output the player allows, 0 to 1 (null: all). Kept and saved; used by robotics step 6.</summary>
    public double? TorqueLimit { get; init; }

    /// <summary>plan 458 (robotics step 6): a rotor's blade pitch as a share of the blades' own control range, -1 to 1 (null: <see cref="RotorConstants.DefaultPitch"/>). <c>[H]</c>: the pitch is the rotor's (every blade it carries), where the step doc puts it on each blade.</summary>
    public double? Pitch { get; init; }

    /// <summary>The module's fields and child nodes this plan does not understand, kept as config text and written back as read (so a craft from the original game loses nothing it did not teach us).</summary>
    public string? Extra { get; init; }

    /// <summary>True when nothing differs from the part's own config: no module needs writing.</summary>
    public bool IsDefault =>
        Target is null && Speed is null && SoftMin is null && SoftMax is null && !Locked && MotorOn && !Inverted
        && Spring is null && Damping is null && Increment is null && TorqueLimit is null && Pitch is null && string.IsNullOrEmpty(Extra);

    /// <summary>The same settings with the target changed.</summary>
    public RoboticSettings WithTarget(double? target) => this with { Target = target };

    /// <summary>
    /// The same settings with every value that equals the part config's own dropped (so an untouched servo is <see cref="IsDefault"/> however it got there): the target and soft limits at the config's, the drive
    /// multipliers at the config's, a full torque limit.
    /// </summary>
    public RoboticSettings NormalisedFor(RoboticServoSpec spec)
    {
        Guard.ThrowIfNull(spec);
        const double eps = 1e-9;
        static bool Same(double? a, double? b) => a is { } x && b is { } y && System.Math.Abs(x - y) < eps;
        return this with
        {
            Target = Same(Target, spec.DefaultTarget) ? null : Target,
            SoftMin = Same(SoftMin, spec.SoftMin) ? null : SoftMin,
            SoftMax = Same(SoftMax, spec.SoftMax) ? null : SoftMax,
            Spring = Same(Spring, spec.SpringMultiplier) ? null : Spring,
            Damping = Same(Damping, spec.DampingMultiplier) ? null : Damping,
            TorqueLimit = TorqueLimit is >= 1.0 - eps ? null : TorqueLimit,
            Pitch = Pitch is { } p && System.Math.Abs(p - RotorConstants.DefaultPitch) < eps ? null : Pitch,
        };
    }

    /// <summary>A short description for logs and tests.</summary>
    public override string ToString()
    {
        var ci = CultureInfo.InvariantCulture;
        return $"target={Target?.ToString(ci)} speed={Speed?.ToString(ci)} soft=({SoftMin?.ToString(ci)},{SoftMax?.ToString(ci)}) locked={Locked} motor={MotorOn} inverted={Inverted}";
    }
}

/// <summary>
/// The names of the fields a servo module saves (plan 432, robotics step 2). <b>All <c>[H]</c>:</b> the install holds no craft or save with a robotic part (0 of 220 <c>.craft</c>), so the file's own names are not in its bytes.
/// Where the part config has a key for the value (<c>targetAngle</c>, <c>targetExtension</c>, <c>softMinMaxAngles</c>, <c>softMinMaxExtension</c>, the drive multipliers) the config's own name is used, the likeliest guess; the rest are
/// descriptive names of ours. One table, so an owner sample changes one file.
/// </summary>
public static class RoboticFieldNames
{
    public const string TargetAngle = "targetAngle";
    public const string TargetExtension = "targetExtension";
    public const string TargetRpm = "targetRpm";

    /// <summary>
    /// plan 458: the names the install's own crafts use for a rotor (6 crafts, 18 saved <c>ModuleRoboticServoRotor</c> modules, <c>[C]</c>): <c>rpmLimit</c> is the rpm the player set (460 on all 18), <c>servoMotorLimit</c> the torque share
    /// in percent (100, and 10 on two rotor engines), <c>rotateCounterClockwise</c> the direction; <c>servoIsLocked</c> and <c>servoMotorIsEngaged</c> (ours below were the same guess) are the brake and the motor. A rotor saves under
    /// these; <c>brakePercentage</c>, <c>servoMotorSize</c>, <c>ratcheted</c>, <c>lockPartOnPowerLoss</c>, <c>launchPosition</c> and the rest are kept as extras.
    /// </summary>
    public const string RotorRpm = "rpmLimit";
    public const string RotorTorquePercent = "servoMotorLimit";
    public const string RotorCounterClockwise = "rotateCounterClockwise";
    public const string TraverseVelocity = "traverseVelocity";
    public const string SoftAngles = "softMinMaxAngles";
    public const string SoftExtension = "softMinMaxExtension";
    public const string Locked = "servoIsLocked";
    public const string MotorEngaged = "servoMotorIsEngaged";
    public const string Inverted = "servoIsInverted";
    public const string DriveSpring = "driveSpringMutliplier";
    public const string DriveDamping = "driveDampingMutliplier";
    public const string PositionSpring = "positionSpringMutliplier";
    public const string PositionDamping = "positionDampingMutliplier";
    public const string Increment = "incrementStep";
    public const string TorqueLimit = "torqueLimit";
    public const string BladePitch = "bladePitch";

    /// <summary>The module's own <c>ACTIONS</c> child belongs to the action groups (plan 375), not to these settings.</summary>
    public const string ActionsNode = "ACTIONS";

    /// <summary>The key a servo of this kind saves its target under.</summary>
    public static string TargetKey(RoboticKind kind) => kind switch
    {
        RoboticKind.Piston => TargetExtension,
        RoboticKind.Rotor => RotorRpm,
        _ => TargetAngle,
    };

    /// <summary>The key a servo of this kind saves its soft limits under (a rotor has none).</summary>
    public static string SoftKey(RoboticKind kind) => kind == RoboticKind.Piston ? SoftExtension : SoftAngles;

    /// <summary>The keys the reader takes for <paramref name="kind"/>; every other pair and node of a saved module is kept as extra.</summary>
    public static bool IsKnown(RoboticKind kind, string key) =>
        key is "name" or TraverseVelocity or Locked or MotorEngaged or Increment or BladePitch
        || (kind == RoboticKind.Rotor ? key is RotorTorquePercent or RotorCounterClockwise or Inverted or TorqueLimit or TargetRpm : key is Inverted or TorqueLimit)
        || key == TargetKey(kind)
        || (kind != RoboticKind.Rotor && key == SoftKey(kind))
        || (kind == RoboticKind.Piston ? key is PositionSpring or PositionDamping : key is DriveSpring or DriveDamping);
}
