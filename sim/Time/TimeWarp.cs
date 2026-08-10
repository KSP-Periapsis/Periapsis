namespace Periapsis.Sim.Time;

/// <summary>
/// Free-play rails time warp: sim Δt per operator step = <c>dt × rate</c>.
/// Operator control only — not a mission timer. Physics warp is out of scope.
/// </summary>
public static class TimeWarp
{
    /// <summary>Default free-play warp (no dilation).</summary>
    public const double DefaultRate = 1.0;

    /// <summary>Maximum allowed warp rate (guard against overflow / absurd coasts).</summary>
    public const double MaxRate = 1e6;

    /// <summary>
    /// Effective sim-time step for rails advance: <paramref name="dt"/> × <paramref name="warpRate"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">dt ≤ 0, warpRate &lt; 1, or warpRate &gt; MaxRate.</exception>
    public static double EffectiveDeltaTime(double dt, double warpRate)
    {
        if (dt <= 0)
            throw new ArgumentOutOfRangeException(nameof(dt), "dt must be > 0.");
        if (warpRate < 1.0)
            throw new ArgumentOutOfRangeException(nameof(warpRate), "Warp rate must be ≥ 1.");
        if (warpRate > MaxRate)
            throw new ArgumentOutOfRangeException(nameof(warpRate), $"Warp rate must be ≤ {MaxRate}.");

        return dt * warpRate;
    }

    /// <summary>Validate warp without computing product.</summary>
    public static void ValidateRate(double warpRate)
    {
        if (warpRate < 1.0)
            throw new ArgumentOutOfRangeException(nameof(warpRate), "Warp rate must be ≥ 1.");
        if (warpRate > MaxRate)
            throw new ArgumentOutOfRangeException(nameof(warpRate), $"Warp rate must be ≤ {MaxRate}.");
    }
}
