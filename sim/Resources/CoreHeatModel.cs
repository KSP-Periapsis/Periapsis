// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Sim.Curves;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Plan 394: the core temperature of a drill or ore processor, and its thermal efficiency. A cold converter makes little; it warms toward its
/// <c>CoreTempGoal</c> while it runs and cools back toward the part's own temperature when it stops (docs/25 §2 and §4.2).
/// <para>
/// All of the dynamics are [H]: the install gives the goal, the shutdown temperature and the efficiency curve, and does not give the warm-up
/// time. The core relaxes exponentially, with <see cref="WarmSeconds"/> while it heats and <see cref="CoolSeconds"/> while it cools, toward the
/// larger of the goal and the part's temperature while the module runs and toward the part's temperature otherwise. A researcher reading of a
/// drill's core temperature against time would replace both constants.
/// </para>
/// </summary>
public static class CoreHeatModel
{
    /// <summary>Seconds for the core to close 63 % of the gap to its goal while a module runs [H].</summary>
    public const double WarmSeconds = 20.0;

    /// <summary>Seconds for the core to close 63 % of the gap to the part's temperature once nothing runs [H].</summary>
    public const double CoolSeconds = 60.0;

    /// <summary>A core within this many kelvin of its part's temperature counts as settled (the session drops its state).</summary>
    public const double SettledKelvin = 0.5;

    private static readonly ConditionalWeakTable<IReadOnlyList<Keyframe>, HermiteCurve> Curves = new();

    /// <summary>The core's temperature after <paramref name="deltaTime"/> seconds. <paramref name="running"/> means a module of the part runs.</summary>
    public static double Step(double coreKelvin, double partKelvin, double goalKelvin, bool running, double deltaTime)
    {
        if (deltaTime <= 0)
            return coreKelvin;
        var target = running ? System.Math.Max(goalKelvin, partKelvin) : partKelvin;
        var tau = target > coreKelvin ? WarmSeconds : CoolSeconds;
        return coreKelvin + (target - coreKelvin) * (1.0 - System.Math.Exp(-deltaTime / tau));
    }

    /// <summary>
    /// The thermal efficiency at a core temperature: the module's curve clamped to 0..1, or 1 when the module names no curve (a fuel cell).
    /// </summary>
    public static double Efficiency(IReadOnlyList<Keyframe>? curve, double coreKelvin)
    {
        if (curve is null || curve.Count == 0)
            return 1.0;
        var hermite = Curves.GetValue(curve, k => new HermiteCurve(k));
        return System.Math.Clamp(hermite.Evaluate(coreKelvin), 0.0, 1.0);
    }
}
