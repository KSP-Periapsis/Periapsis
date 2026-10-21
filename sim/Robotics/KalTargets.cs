// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// The names a saved <c>AXIS</c> gives the field it drives (plan 459). <c>[C]</c> from the install's 8 saved KAL modules (24 axes): <c>deployAngle</c> (16, on blades), <c>rpmLimit</c> (6, on rotors), <c>servoMotorLimit</c> (2, on
/// rotors, a percent). <c>[H]</c> for the others: the position servos' own config keys (<c>targetAngle</c>, <c>targetExtension</c>), <c>traverseVelocity</c> and the three switches, which are the saved names of the same
/// settings on a servo module (plan 432), since no stock KAL drives them.
/// </summary>
public static class KalAxisNames
{
    public const string TargetAngle = "targetAngle";
    public const string TargetExtension = "targetExtension";
    public const string RpmLimit = "rpmLimit";
    public const string TorqueLimit = "servoMotorLimit";
    public const string DeployAngle = "deployAngle";
    public const string Speed = "traverseVelocity";
    public const string Locked = "servoIsLocked";
    public const string Motor = "servoMotorIsEngaged";
    public const string Inverted = "servoIsInverted";

    /// <summary>The axis name of <paramref name="field"/> on a part of <paramref name="targetKind"/> (null: not a servo, a blade).</summary>
    public static string For(KalField field, RoboticKind? targetKind) => field switch
    {
        KalField.Target => targetKind switch { RoboticKind.Rotor => RpmLimit, RoboticKind.Piston => TargetExtension, _ => TargetAngle },
        KalField.Speed => Speed,
        KalField.TorqueLimit => TorqueLimit,
        KalField.DeployAngle => DeployAngle,
        KalField.Locked => Locked,
        KalField.Motor => Motor,
        _ => Inverted,
    };

    /// <summary>The field an axis name stands for, false for a name this build does not drive.</summary>
    public static bool TryField(string? axisName, out KalField field)
    {
        switch (axisName)
        {
            case TargetAngle or TargetExtension or RpmLimit:
                field = KalField.Target;
                return true;
            case Speed:
                field = KalField.Speed;
                return true;
            case TorqueLimit:
                field = KalField.TorqueLimit;
                return true;
            case DeployAngle:
                field = KalField.DeployAngle;
                return true;
            case Locked:
                field = KalField.Locked;
                return true;
            case Motor:
                field = KalField.Motor;
                return true;
            case Inverted:
                field = KalField.Inverted;
                return true;
        }
        field = KalField.Target;
        return false;
    }
}
