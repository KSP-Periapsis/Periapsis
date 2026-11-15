// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1696: the flight HUD's continuous readouts drawn between the last two physics ticks, as the picture is (<see cref="DemoFreePlaySession.RenderBlendAlpha"/>).
/// A readout that changes every tick (altitudes, speeds, the apsides, the remaining burn Δv and its countdown) is interpolated; a value that names what the readout is
/// (the situation, the target, the selected node, whether a burn is on, the view frame) is taken from the later tick, and a readout that exists on one tick only
/// (an apoapsis that appears or vanishes, a target lost) is taken from the later tick too. Attitude and the navball vectors are not blended here: the navball smooths its
/// own orientation (<see cref="NavballSmoother"/>). Pure: two snapshots and an alpha in, one snapshot out.
/// </summary>
public static class FlightHudBlend
{
    /// <summary>
    /// The snapshot to draw at <paramref name="alpha"/> (0 = <paramref name="earlier"/>, 1 = <paramref name="later"/>). The later one unchanged at alpha 1 or when the two are not
    /// the same readout (a different situation, target, node or burn state, or a view-frame change).
    /// </summary>
    public static FlightHudSnapshot Blend(in FlightHudSnapshot earlier, in FlightHudSnapshot later, double alpha)
    {
        if (double.IsNaN(alpha) || alpha >= 1.0 || !SameReadout(earlier, later))
            return later;
        var t = System.Math.Clamp(alpha, 0.0, 1.0);
        return later with
        {
            RadarAltitudeMetres = Lerp(earlier.RadarAltitudeMetres, later.RadarAltitudeMetres, t),
            SeaLevelAltitudeMetres = Lerp(earlier.SeaLevelAltitudeMetres, later.SeaLevelAltitudeMetres, t),
            AboveTerrainMetres = Lerp(earlier.AboveTerrainMetres, later.AboveTerrainMetres, t),
            SurfaceSpeedMetresPerSecond = Lerp(earlier.SurfaceSpeedMetresPerSecond, later.SurfaceSpeedMetresPerSecond, t),
            VerticalSpeedMetresPerSecond = Lerp(earlier.VerticalSpeedMetresPerSecond, later.VerticalSpeedMetresPerSecond, t),
            OrbitalSpeedMetresPerSecond = Lerp(earlier.OrbitalSpeedMetresPerSecond, later.OrbitalSpeedMetresPerSecond, t),
            PeriapsisAltitudeMetres = Lerp(earlier.PeriapsisAltitudeMetres, later.PeriapsisAltitudeMetres, t),
            ApoapsisAltitudeMetres = LerpNullable(earlier.ApoapsisAltitudeMetres, later.ApoapsisAltitudeMetres, t),
            TargetRelativeSpeedMetresPerSecond = LerpNullable(earlier.TargetRelativeSpeedMetresPerSecond, later.TargetRelativeSpeedMetresPerSecond, t),
            TargetDistanceMetres = LerpNullable(earlier.TargetDistanceMetres, later.TargetDistanceMetres, t),
            CraftTotalDeltaV = Lerp(earlier.CraftTotalDeltaV, later.CraftTotalDeltaV, t),
            ManoeuvreNodeRemainingDeltaV = LerpNullable(earlier.ManoeuvreNodeRemainingDeltaV, later.ManoeuvreNodeRemainingDeltaV, t),
            BurnRemainingDeltaV = LerpNullable(earlier.BurnRemainingDeltaV, later.BurnRemainingDeltaV, t),
            BurnCountdownSeconds = LerpNullable(earlier.BurnCountdownSeconds, later.BurnCountdownSeconds, t),
            LandingSeconds = LerpNullable(earlier.LandingSeconds, later.LandingSeconds, t),
        };
    }

    /// <summary>
    /// True when the two snapshots show the same readout and only its numbers moved: the same situation, view frame, target kind, selected node, burn state and
    /// escape state. A stage press changes the stack and the mass, which the later tick shows whole.
    /// </summary>
    public static bool SameReadout(in FlightHudSnapshot earlier, in FlightHudSnapshot later) =>
        earlier.Situation == later.Situation
        && earlier.EffectiveViewMode == later.EffectiveViewMode
        && earlier.TargetKind == later.TargetKind
        && earlier.Escaping == later.Escaping
        && earlier.ManoeuvreNodeSelectedIndex == later.ManoeuvreNodeSelectedIndex
        && earlier.BurnActive == later.BurnActive
        && earlier.BurnStagingRequired == later.BurnStagingRequired;

    private static double Lerp(double a, double b, double t)
    {
        if (double.IsNaN(a) || double.IsNaN(b) || double.IsInfinity(a) || double.IsInfinity(b))
            return b;
        return a + (b - a) * t;
    }

    private static double? LerpNullable(double? a, double? b, double t) =>
        a is { } x && b is { } y ? Lerp(x, y, t) : b;
}
