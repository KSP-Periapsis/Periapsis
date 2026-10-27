// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Model;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The look of engine and heat glow (plan 690). Owner design, 2026-10-27: glow is visual, so it is tuned to look good and is not measured against the
/// original. Every number that shapes it is here and nowhere else: how fast an engine warms up and cools down, where a part's heat glow starts, the colour
/// ramp of the glow the project gives a part whose model has no glow clip, and the fan's spin.
/// </summary>
public static class GlowDesign
{
    // ---- lag (owner design) ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Warm-up: the time constant of a rising glow is the config's own time constant (<c>1 / (responseSpeed * 60)</c>, 16.7 s for the stock 0.001) times this, so the
    /// stock 0.001 warms up with a time constant of 2.5 s: visibly orange after about 3 s at full throttle and fully lit after about 8 s. Owner design.
    /// </summary>
    public const double WarmUpScale = 0.15;

    /// <summary>Cool-down: the same, for a falling glow. 0.4 gives a time constant of 6.7 s for the stock 0.001: still faintly red after 10 s, dark after about 25 s. Owner design.</summary>
    public const double CoolDownScale = 0.4;

    /// <summary>A time constant is never scaled below this (seconds), or below the config's own when that is already shorter (the Ion engine's 0.5 is near instant). Owner design.</summary>
    public const double MinTimeConstantSeconds = 0.3;

    /// <summary>The <c>responseSpeed</c> a glow channel's lag runs at: the config's, with the design's warm-up and cool-down scales.</summary>
    public static double EffectiveSpeed(double responseSpeed, bool rising)
    {
        if (responseSpeed <= 0.0)
            return responseSpeed;
        var raw = 1.0 / (responseSpeed * PartGlow.TicksPerSecond);
        var tau = SysMath.Max(raw * (rising ? WarmUpScale : CoolDownScale), SysMath.Min(raw, MinTimeConstantSeconds));
        return 1.0 / (tau * PartGlow.TicksPerSecond);
    }

    // ---- heat (owner design) -----------------------------------------------------------------------------------------------

    /// <summary>The temperature over the limit at which a heat glow starts; it is full at the limit. Near the limit only, so a part that is merely warm does not glow. Owner design.</summary>
    public const double HeatGlowStartRatio = 0.6;

    // ---- the glow the project gives a part whose model has none (owner design) --------------------------------------------------

    /// <summary>The name of the synthetic clip of the project's own glow.</summary>
    public const string OwnClipName = "periapsis-own-glow";

    /// <summary>Of the part's height, the lowest part is its nozzle region (an engine's own glow is drawn on the meshes whose centre lies in it). Owner design.</summary>
    public const double NozzleRegionFraction = 0.4;

    /// <summary>The emission energy a head gives the own glow's surfaces: the models' emissive masks are dim, and the glow should read against a bright plume. Owner design.</summary>
    public const double OwnEmissionEnergy = 3.0;

    /// <summary>The colour of the glow at clip position 0, 0.1, 0.3, 0.55, 0.8 and 1: black, a first red, deep orange-red, orange, yellow, hot white-yellow. The low end is lifted so a cooling engine still reads. Owner design.</summary>
    public static readonly (double Position, double R, double G, double B)[] OwnRamp =
    {
        (0.0, 0.0, 0.0, 0.0),
        (0.1, 0.35, 0.03, 0.0),
        (0.3, 0.70, 0.12, 0.01),
        (0.55, 0.95, 0.30, 0.04),
        (0.8, 1.0, 0.50, 0.10),
        (1.0, 1.0, 0.72, 0.30),
    };

    /// <summary>The synthetic clip of the own glow: three colour curves (<c>_EmissiveColor</c>) on the owner object, one second long, along <see cref="OwnRamp"/>.</summary>
    public static AnimationClip OwnClip()
    {
        var curves = new List<AnimationCurve>(3);
        string[] suffix = { ".r", ".g", ".b" };
        for (var channel = 0; channel < 3; channel++)
        {
            var keys = new AnimationKeyframe[OwnRamp.Length];
            for (var i = 0; i < OwnRamp.Length; i++)
            {
                double V(int index) => channel == 0 ? OwnRamp[index].R : channel == 1 ? OwnRamp[index].G : OwnRamp[index].B;
                var previous = SysMath.Max(i - 1, 0);
                var next = SysMath.Min(i + 1, OwnRamp.Length - 1);
                var span = OwnRamp[next].Position - OwnRamp[previous].Position;
                var slope = span > 0 ? (V(next) - V(previous)) / span : 0.0;
                keys[i] = new AnimationKeyframe((float)OwnRamp[i].Position, (float)V(i), (float)slope, (float)slope, 0);
            }
            curves.Add(new AnimationCurve(string.Empty, PartGlow.EmissiveProperty + suffix[channel], keys, AnimationCurveKind.Material));
        }
        return new AnimationClip(OwnClipName, curves);
    }

    // ---- the fan's spin (owner design) -------------------------------------------------------------------------------------

    /// <summary>The clip loops a spinning fan turns at full throttle (the clip is one turn of the fan): 2.5 a second reads as a fast fan, not a blur. Owner design.</summary>
    public const double FanSpinLoopsPerSecondAtFull = 2.5;

    /// <summary>A running engine's fan turns at least this fraction of full speed (it idles, it does not stop). Owner design.</summary>
    public const double FanSpinIdleFraction = 0.2;

    /// <summary>The fan speeds up with this time constant (seconds). Owner design.</summary>
    public const double FanSpinUpSeconds = 1.5;

    /// <summary>The fan slows down after cut-off with this time constant (seconds): it keeps turning for a few seconds. Owner design.</summary>
    public const double FanSpinDownSeconds = 4.0;
}
