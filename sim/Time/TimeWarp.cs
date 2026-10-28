// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Time;

/// <summary>
/// Free-play time warp: sim Δt per operator step = <c>dt × rate</c>.
/// Operator control only — not a mission timer.
/// <see cref="Steps"/> through <see cref="PhysicsMaxRate"/> may run the physics engine.
/// Rates above that are linear on-rails Kepler only — no RK4, no thrust.
/// </summary>
public static class TimeWarp
{
    /// <summary>Default free-play warp (no dilation).</summary>
    public const double DefaultRate = 1.0;

    /// <summary>Maximum allowed rails warp rate (guard against overflow / absurd coasts).</summary>
    public const double MaxRate = 1e6;

    /// <summary>Maximum allowed physics warp rate (burns must stay flyable).</summary>
    public const double PhysicsMaxRate = 5.0;

    /// <summary>
    /// Player warp ladder. 1–5 are physics-legal; 10+ are rails-only.
    /// </summary>
    public static readonly double[] Steps =
    {
        1, 2, 3, 4, 5, 10, 20, 50, 100, 200, 500, 1000, 10000, 100000
    };

    /// <summary>True when this rate may integrate physics / burns. 10× and above are rails-only.</summary>
    public static bool AllowsPhysics(double warpRate) =>
        warpRate >= 1.0 && warpRate <= PhysicsMaxRate;

    /// <summary>Index of the nearest <see cref="Steps"/> entry to <paramref name="rate"/>.</summary>
    public static int StepIndex(double rate)
    {
        var best = 0;
        var bestErr = double.MaxValue;
        for (var i = 0; i < Steps.Length; i++)
        {
            var err = System.Math.Abs(Steps[i] - rate);
            if (err < bestErr)
            {
                bestErr = err;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// Effective sim-time step for rails advance: <paramref name="dt"/> × <paramref name="warpRate"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">dt ≤ 0, warpRate &lt; 1, or warpRate &gt; MaxRate.</exception>
    public static double EffectiveDeltaTime(double dt, double warpRate)
    {
        if (dt <= 0)
            throw new ArgumentOutOfRangeException(nameof(dt), "dt must be > 0.");
        ValidateRate(warpRate);

        return dt * warpRate;
    }

    /// <summary>
    /// Effective sim-time step for physics advance: <paramref name="dt"/> × <paramref name="warpRate"/>.
    /// Rate must be in [1, <see cref="PhysicsMaxRate"/>].
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">dt ≤ 0, or warpRate outside [1, PhysicsMaxRate].</exception>
    public static double EffectiveDeltaTimePhysics(double dt, double warpRate)
    {
        if (dt <= 0)
            throw new ArgumentOutOfRangeException(nameof(dt), "dt must be > 0.");
        ValidatePhysicsRate(warpRate);

        return dt * warpRate;
    }

    /// <summary>Validate rails warp without computing product (1 ≤ rate ≤ <see cref="MaxRate"/>).</summary>
    public static void ValidateRate(double warpRate)
    {
        if (warpRate < 1.0)
            throw new ArgumentOutOfRangeException(nameof(warpRate), "Warp rate must be ≥ 1.");
        if (warpRate > MaxRate)
            throw new ArgumentOutOfRangeException(nameof(warpRate), $"Warp rate must be ≤ {MaxRate}.");
    }

    /// <summary>Validate physics warp without computing product (1 ≤ rate ≤ <see cref="PhysicsMaxRate"/>).</summary>
    public static void ValidatePhysicsRate(double warpRate)
    {
        if (warpRate < 1.0)
            throw new ArgumentOutOfRangeException(nameof(warpRate), "Physics warp rate must be ≥ 1.");
        if (warpRate > PhysicsMaxRate)
            throw new ArgumentOutOfRangeException(nameof(warpRate), $"Physics warp rate must be ≤ {PhysicsMaxRate}.");
    }
}
