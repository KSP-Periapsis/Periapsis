// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Engine spool (plan 092). An engine's output fraction (0..1) follows its target as a first-order lag: each step
/// closes the gap by <c>1 - exp(-rate * dt)</c>, with <c>rate</c> the <c>engineAccelerationSpeed</c> key when rising
/// and <c>engineDecelerationSpeed</c> when falling. The keys are <c>[C]</c> (18 and 7 of 60 engine modules); that they
/// are rates of a lag rather than linear ramps is <c>[H]</c>, chosen not measured. A missing key means instant in that
/// direction. Pure, so it is unit-tested against the closed form.
/// </summary>
public static class EngineSpool
{
    /// <summary>
    /// The output fraction after <paramref name="deltaTimeSeconds"/>. The closed form is exact for any step length, so
    /// the result does not depend on how a span is cut into steps.
    /// </summary>
    /// <param name="current">Output fraction now.</param>
    /// <param name="target">Where it is heading (throttle times thrust limit, 0 when shut down or unfed).</param>
    /// <param name="accelerationRate">Rate (1/s) when <paramref name="target"/> is above <paramref name="current"/>; null = instant.</param>
    /// <param name="decelerationRate">Rate (1/s) when below; null = instant.</param>
    public static double Next(
        double current, double target, double? accelerationRate, double? decelerationRate, double deltaTimeSeconds)
    {
        if (target > current)
            return Approach(current, target, accelerationRate, deltaTimeSeconds);
        if (target < current)
            return Approach(current, target, decelerationRate, deltaTimeSeconds);
        return target;
    }

    private static double Approach(double current, double target, double? rate, double deltaTimeSeconds)
    {
        if (rate is not { } r || r <= 0 || double.IsInfinity(r))
            return target;
        if (deltaTimeSeconds <= 0)
            return current;
        return current + (target - current) * (1.0 - System.Math.Exp(-r * deltaTimeSeconds));
    }
}
