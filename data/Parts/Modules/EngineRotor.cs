// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Curves;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1484, made generic by plan 1531: the rotor model of an engine whose rotor speed is its own state (a piston or turboprop engine): the keys a mod's definition writes into the stock engine node it maps to
/// (read into <c>StockEngineSpec.Rpm</c> by the sim), and the two rules of the model.
/// </summary>
public static class EngineRotor
{
    /// <summary>RPM rise per second as a share of the maximum rotor speed.</summary>
    public const string KeyRise = "periapsisRotorRiseRate";

    /// <summary>RPM fall per second with the engine off, as a share of the maximum rotor speed.</summary>
    public const string KeyBrake = "periapsisRotorBrakeRate";

    /// <summary>Extra RPM fall per second at full throttle with the engine off, as a share of the maximum rotor speed.</summary>
    public const string KeyDrain = "periapsisRotorDrainRate";

    /// <summary>The curve node (time = throttle, value) the thrust is multiplied by besides the throttle itself.</summary>
    public const string ThrottleCurveNode = "periapsisRotorThrottleCurve";

    /// <summary>
    /// The RPM share (0..1) after <paramref name="deltaSeconds"/>: it rises at <paramref name="rise"/> a second while the engine runs (<paramref name="fed"/>, 0..1, the share of fuel it received; 1 when fed), falls at
    /// <paramref name="brake"/> + <paramref name="throttle"/> * <paramref name="drain"/> a second otherwise. Linear, clamped to 0..1.
    /// </summary>
    public static double NextRpm(double rpm, bool running, double fed, double throttle, double rise, double brake, double drain, double deltaSeconds)
    {
        var next = running ? rpm + rise * Math.Clamp(fed, 0.0, 1.0) * deltaSeconds : rpm - (brake + Math.Abs(throttle) * drain) * deltaSeconds;
        return Math.Clamp(next, 0.0, 1.0);
    }

    /// <summary>The share of full thrust the engine gives (before the air and speed curves): <c>throttle * throttleCurve(throttle) * rpm</c>.</summary>
    public static double ThrustShare(double rpm, double throttle, HermiteCurve? throttleCurve)
    {
        var t = Math.Clamp(throttle, 0.0, 1.0);
        return rpm * t * (throttleCurve is null ? 1.0 : Math.Max(0.0, throttleCurve.Evaluate(t)));
    }
}
