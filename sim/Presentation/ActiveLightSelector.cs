// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using SysMath = System.Math;
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

/// <summary>One part light the selector may make a real light (plan 373).</summary>
/// <param name="Energy">The light's brightness now (its lit energy times its fade level); a light that is off has 0 and is never selected.</param>
/// <param name="Range">The light's range, metres.</param>
/// <param name="DistanceMetres">The distance from the camera to the light, metres.</param>
public readonly record struct LightCandidate(double Energy, double Range, double DistanceMetres);

/// <summary>
/// Chooses which of the lit part lights are real lights this frame when there are more than the "Maximum active lights" setting allows (plan 373): a
/// craft with forty lamps would otherwise light the scene with forty lights, and the cost of a frame grows with every one that reaches a surface. A light that
/// is not chosen keeps its glow (the lens and the flare) and only loses the light it throws.
/// <para>
/// <b>Score.</b> Brightness over distance, <c>Energy * Range / (Range + Distance)</c>: a bright lamp beats a dim one at the same distance, a near lamp beats a far one of
/// the same brightness, and a lamp whose range is short stops mattering sooner than one that reaches a kilometre. [H: the shape is chosen, the owner's wording was
/// "the nearest or brightest relative to the camera".]
/// </para>
/// <para>
/// <b>Hysteresis.</b> A light that is already real keeps its place until another light scores <see cref="KeepFactor"/> times higher than it does (the real ones are
/// ranked with their score multiplied by the factor). Without it two lamps of equal score swap every frame as the camera moves past the line between them, and the
/// lit ground flickers; with it a swap happens once, when one lamp has clearly won.
/// </para>
/// </summary>
public static class ActiveLightSelector
{
    /// <summary>How much better a light must score than a real one to take its place: a real light's score counts this many times.</summary>
    public const double KeepFactor = 1.3;

    /// <summary>The score of a candidate (0 for a light that is off).</summary>
    public static double Score(in LightCandidate light)
    {
        if (light.Energy <= 0.0 || light.Range <= 0.0)
            return 0.0;
        return light.Energy * light.Range / (light.Range + SysMath.Max(0.0, light.DistanceMetres));
    }

    /// <summary>
    /// Fills <paramref name="real"/> (one flag per candidate) with the choice. <paramref name="real"/> holds the previous frame's choice on entry (a light that was real is
    /// favoured) and the new one on exit; an array of the wrong length is treated as "none was real".
    /// </summary>
    /// <param name="lights">The candidates.</param>
    /// <param name="max">The most real lights; below 1 is 1.</param>
    /// <param name="real">The previous choice in, the new choice out. Same length as <paramref name="lights"/>.</param>
    /// <returns>How many lights changed state (the harness counts flicker with it).</returns>
    public static int Select(IReadOnlyList<LightCandidate> lights, int max, bool[] real)
    {
        if (lights is null)
            throw new ArgumentNullException(nameof(lights));
        if (real is null || real.Length != lights.Count)
            throw new ArgumentException("real must have one flag per candidate", nameof(real));
        max = SysMath.Max(1, max);
        var scores = new double[lights.Count];
        for (var i = 0; i < scores.Length; i++)
            scores[i] = Score(lights[i]);

        var order = new int[scores.Length];
        for (var i = 0; i < order.Length; i++)
            order[i] = i;
        // Held lights rank with the keep factor; ties fall to the lower index so the choice never depends on sort stability.
        Array.Sort(order, (a, b) =>
        {
            var sa = scores[a] * (real[a] ? KeepFactor : 1.0);
            var sb = scores[b] * (real[b] ? KeepFactor : 1.0);
            var c = sb.CompareTo(sa);
            return c != 0 ? c : a.CompareTo(b);
        });

        var changed = 0;
        var chosen = new bool[scores.Length];
        for (var rank = 0; rank < order.Length && rank < max; rank++)
        {
            if (scores[order[rank]] > 0.0)
                chosen[order[rank]] = true;
        }
        for (var i = 0; i < chosen.Length; i++)
        {
            if (chosen[i] != real[i])
                changed++;
            real[i] = chosen[i];
        }
        return changed;
    }

    /// <summary>One step of a light's fade: <paramref name="level"/> moves toward 1 (on) or 0 (off) at <paramref name="speedPerSecond"/> full brightnesses a second (infinity jumps).</summary>
    public static double Fade(double level, bool on, double speedPerSecond, double deltaSeconds)
    {
        var target = on ? 1.0 : 0.0;
        if (double.IsPositiveInfinity(speedPerSecond))
            return target;
        var step = SysMath.Max(0.0, speedPerSecond) * SysMath.Max(0.0, deltaSeconds);
        return level < target ? SysMath.Min(target, level + step) : SysMath.Max(target, level - step);
    }
}
