// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 575 (owner decision): the jetpack builds up while a key is held. A tap gives <see cref="StartFraction"/> of the thrust, a hold climbs to full over
/// <see cref="RampSeconds"/>, and releasing (or reversing) drops it at once. Per axis (translation and rotation). Both numbers are our own tuning [H].
/// </summary>
public struct EvaJetpackRamp
{
    /// <summary>Fraction of full thrust at the instant a key goes down. [H]</summary>
    public const double StartFraction = 0.2;

    /// <summary>Seconds of holding from <see cref="StartFraction"/> to full thrust. [H]</summary>
    public const double RampSeconds = 0.75;

    private double _forward, _turn, _right, _up, _pitch, _roll;

    /// <summary>The thrust fraction after holding for <paramref name="heldSeconds"/>.</summary>
    public static double Fraction(double heldSeconds) =>
        System.Math.Min(1.0, StartFraction + (1.0 - StartFraction) * System.Math.Max(heldSeconds, 0.0) / RampSeconds);

    /// <summary>Scales each pressed axis of <paramref name="input"/> by its ramp and advances the holds by <paramref name="dt"/>; a released axis restarts.</summary>
    public EvaInput Apply(EvaInput input, double dt)
    {
        var f = Axis(input.Forward, ref _forward, dt);
        var t = Axis(input.Turn, ref _turn, dt);
        var r = Axis(input.Right, ref _right, dt);
        var u = Axis(input.Up, ref _up, dt);
        var p = Axis(input.Pitch, ref _pitch, dt);
        var l = Axis(input.Roll, ref _roll, dt);
        return input with { Forward = f, Turn = t, Right = r, Up = u, Pitch = p, Roll = l };
    }

    // The hold is stored signed: the sign is the key's direction, so reversing restarts the ramp.
    private static double Axis(double value, ref double hold, double dt)
    {
        if (System.Math.Abs(value) < 1e-9)
        {
            hold = 0;
            return 0;
        }
        var sign = value > 0 ? 1.0 : -1.0;
        var seconds = hold * sign > 0 ? System.Math.Abs(hold) : 0.0;
        hold = sign * (seconds + dt);
        return value * Fraction(seconds);
    }
}
