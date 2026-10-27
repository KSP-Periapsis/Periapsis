// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>Plume look per propellant family (plan 241). Project choices.</summary>
public enum PlumeStyle
{
    /// <summary>Liquid fuel and oxidizer: orange edge, pale core, shock diamonds at sea level.</summary>
    LiquidFuelOxidizer,
    /// <summary>Solid fuel: dense yellow-white, no diamonds.</summary>
    Solid,
    /// <summary>Liquid fuel alone (a nuclear-thermal engine): pale blue-white.</summary>
    LiquidFuelOnly,
    /// <summary>Xenon (an ion engine): thin, faint blue.</summary>
    Ion,
    /// <summary>Monopropellant: faint white.</summary>
    Monopropellant,
    /// <summary>Air-breathing (intake air): a faint heat shimmer.</summary>
    AirBreathing,
    /// <summary>Plan 357: a jet's afterburner flame (the effect <c>afterburner_flame</c> / <c>afterburner_shock</c>): short, purple-blue, with shock diamonds.</summary>
    AfterburnerFlame,
    /// <summary>Plan 357: the blue shock exhaust (<c>shockExhaust_blue</c>), the dual-mode engine's closed-cycle flame.</summary>
    ShockBlue,
    /// <summary>Plan 357: the red shock exhaust (<c>shockExhaust_red_small</c>), the dual-mode engine's air-breathing flame.</summary>
    ShockRed,
}

/// <summary>
/// The plume's atmospheric regime (plan 251). The look changes continuously with pressure; the regime names which side of
/// <see cref="ExhaustRules.StraightPressureAtm"/> the air is on, the one altitude at which the plume stops being a banded column and starts to bloom.
/// </summary>
public enum PlumeRegime
{
    /// <summary>Above the straight-column pressure: tight, shock diamonds fading in towards sea level.</summary>
    Dense,
    /// <summary>At or below the straight-column pressure: no diamonds, blooming outward, widest in vacuum.</summary>
    Bloom,
}

/// <summary>
/// What one plume looks like this frame (<see cref="ExhaustRules.Evaluate"/>), shared between the heads (plan 277), so both switch
/// regime at the same pressure and size the plume the same way. Lengths are metres; the head only draws them.
/// </summary>
/// <param name="Visible">The plume is drawn (the engine is firing and the throttle is up).</param>
/// <param name="PressureAtm">Ambient pressure clamped to 0..1 (0 in vacuum, 1 at sea level and above).</param>
/// <param name="Spread">Tail radius over nozzle radius: 3.5 in vacuum, 1.08 at the straight-column pressure.</param>
/// <param name="DiamondPressure">0..1, how far above the straight-column pressure the air is.</param>
/// <param name="LengthMetres">Plume length before ground clipping.</param>
/// <param name="Intensity">Brightness multiplier, without flicker.</param>
/// <param name="DiamondStrength">Shock-diamond strength for the shader (zero for styles without diamonds).</param>
/// <param name="Regime">Which side of the straight-column pressure holds.</param>
/// <param name="Expansion">Plan 414: 0..1, how far the plume has over-expanded in thin air (0 for a straight column); the shader softens the fan's edges by it.</param>
public readonly record struct PlumeParameters(
    bool Visible, double PressureAtm, double Spread, double DiamondPressure, double LengthMetres, double Intensity,
    double DiamondStrength, PlumeRegime Regime, double Expansion = 0.0);

/// <summary>
/// Which transforms emit, in which direction, and what each plume looks like (plans 241, 251, 254, 255): pure functions from the
/// snapshot's values (throttle, ambient pressure, height above ground along the axis) to plume parameters. The Unity
/// <c>EngineExhaustEffect</c> and the Godot plume nodes both call them. No engine types.
/// </summary>
public static class ExhaustRules
{
    /// <summary>Ambient pressure, atm, at which the plume is a straight column (no diamonds, no bloom). Project choice.</summary>
    public const double StraightPressureAtm = 0.3;

    /// <summary>Throttle at or below which a plume is not drawn.</summary>
    public const double MinThrottle = 0.001;

    /// <summary>Nozzle radius from the thrust one nozzle makes, metres: 0.3 m at 200 kN growing with the square root, clamped 0.05 to 1.5.</summary>
    public static double NozzleRadiusMetres(double maxThrustNewtons)
    {
        var kN = SysMath.Max(0.1, maxThrustNewtons / 1000.0);
        return SysMath.Clamp(0.3 * SysMath.Sqrt(kN / 200.0), 0.05, 1.5);
    }

    /// <summary>Which regime holds at an ambient pressure (atm): <see cref="PlumeRegime.Dense"/> above <see cref="StraightPressureAtm"/>.</summary>
    public static PlumeRegime RegimeAt(double ambientPressureAtm) =>
        SysMath.Clamp(ambientPressureAtm, 0.0, 1.0) > StraightPressureAtm ? PlumeRegime.Dense : PlumeRegime.Bloom;

    /// <summary>The plume's parameters for a throttle and ambient pressure (atm).</summary>
    public static PlumeParameters Evaluate(PlumeStyle style, double nozzleRadiusMetres, double throttle, bool firing, double ambientPressureAtm)
    {
        var on = firing && throttle > MinThrottle;
        var p = SysMath.Clamp(ambientPressureAtm, 0.0, 1.0);
        // Three looks (plan 251): sea level is under-expanded (diamonds and rounded cells), around StraightPressureAtm a straight
        // column, below it the plume blooms outward, widest in vacuum.
        var spread = Lerp(3.5, 1.08, SmoothStep(p / StraightPressureAtm));
        var diamondPressure = SmoothStep((p - StraightPressureAtm) / (1.0 - StraightPressureAtm));
        var length = Lerp(18.0, 24.0, p) * nozzleRadiusMetres * (0.4 + 0.6 * throttle);
        // The wide vacuum bloom spreads the same light: brighten it to read against space.
        var vacuumFade = Lerp(2.2, 1.0, SysMath.Sqrt(p));
        var intensity = BaseIntensity(style) * throttle * vacuumFade;
        return new PlumeParameters(on, p, spread, diamondPressure, length, intensity, DiamondStrength(style) * diamondPressure, RegimeAt(p));
    }

    /// <summary>Tail radius over bell radius in vacuum for <see cref="EvaluateFromThrust"/> (plan 322): the one width effect left, a mild bloom. The plume is the bell's width at the exit in every other case.</summary>
    public const double VacuumSpread = 1.2;

    /// <summary>Plume length, metres (plan 322): from the thrust the nozzle makes now (newtons), not from the bell. 0.3 m of radius-equivalent per 200 kN growing with the square root of thrust, times 18 m per metre in vacuum to 24 at sea level.</summary>
    public static double LengthFromThrust(double thrustNewtons, double ambientPressureAtm)
    {
        var p = SysMath.Clamp(ambientPressureAtm, 0.0, 1.0);
        var kN = SysMath.Max(0.0, thrustNewtons) / 1000.0;
        return Lerp(18.0, 24.0, p) * 0.3 * SysMath.Sqrt(kN / 200.0);
    }

    /// <summary>Tail radius over bell radius (plan 322): 1.0 at and above the straight-column pressure, up to <see cref="VacuumSpread"/> in vacuum.</summary>
    public static double SpreadAt(double ambientPressureAtm) =>
        Lerp(VacuumSpread, 1.0, SmoothStep(SysMath.Clamp(ambientPressureAtm, 0.0, 1.0) / StraightPressureAtm));

    // ---- plan 414: plumes expand in thin air, by how well the nozzle suits vacuum ---------------------------------------------------

    /// <summary>Plan 414: the vacuum-to-sea-level Isp ratio at which a nozzle counts as fully vacuum-optimised (ln scale; the Terrier and Poodle are about 4).</summary>
    public const double VacuumOptimisedIspRatio = 3.5;

    /// <summary>Plan 414: tail radius over bell radius in vacuum for a sea-level-optimised nozzle (the Reliant, Swivel, Mainsail): a wide fan. Project choice from the owner's reference picture.</summary>
    public const double SeaLevelNozzleVacuumSpread = 8.0;

    /// <summary>Plan 436: the ambient pressure, atm, at which the fan is fully open (about 48 km); the opening follows the logarithm of the pressure from the nozzle's exit pressure down to here.</summary>
    public const double FullExpansionPressureAtm = 0.001;

    /// <summary>Plan 436: shapes the log-pressure fraction so the plume stays narrow through the lower atmosphere and opens fast above about 20-30 km (owner, tuned by eye).</summary>
    public const double ExpansionCurveExponent = 1.5;

    /// <summary>Plan 414: the same for a vacuum-optimised nozzle (the Terrier, Poodle): a modest fan.</summary>
    public const double VacuumNozzleVacuumSpread = 1.8;

    /// <summary>Plan 414: the exit pressure, atm, of a sea-level-optimised nozzle (matched to sea level); the plume begins to over-expand below it.</summary>
    public const double SeaLevelNozzleExitAtm = 1.0;

    /// <summary>Plan 414: the exit pressure, atm, of a vacuum-optimised nozzle: it stays straight until the air is this thin.</summary>
    public const double VacuumNozzleExitAtm = 0.02;

    /// <summary>The optimisation used when the engine's curve is missing: halfway.</summary>
    public const double DefaultNozzleOptimisation = 0.5;

    /// <summary>
    /// Plan 414: vacuum Isp over sea-level Isp from the first engine module's <c>atmosphereCurve</c> (the keys at pressure 0 and 1), or 0 when either is missing or not positive.
    /// </summary>
    public static double IspRatio(PartDefinition? definition)
    {
        if (definition?.SourceNode is null)
            return 0.0;
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!IsEngineModule(child))
                continue;
            double vacuum = 0.0, sea = 0.0;
            foreach (var curve in child.Nodes)
            {
                if (curve.Name != "atmosphereCurve")
                    continue;
                foreach (var key in curve.GetValues("key"))
                {
                    var parts = key.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2 || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var isp))
                        continue;
                    if (parts[0] == "0")
                        vacuum = isp;
                    else if (parts[0] == "1")
                        sea = isp;
                }
                break;
            }
            return vacuum > 0.0 && sea > 0.0 ? vacuum / sea : 0.0;
        }
        return 0.0;
    }

    /// <summary>
    /// Plan 414: how vacuum-suited a nozzle is, 0 (sea-level-optimised: vacuum Isp barely above sea-level Isp) to 1 (vacuum-optimised: a ratio of
    /// <see cref="VacuumOptimisedIspRatio"/> or more), on a log scale of <see cref="IspRatio"/>. A ratio of 0 (no curve) gives <see cref="DefaultNozzleOptimisation"/>.
    /// </summary>
    public static double NozzleOptimisation(double ispRatio) =>
        ispRatio <= 0.0 ? DefaultNozzleOptimisation : SysMath.Clamp(SysMath.Log(SysMath.Max(1.0, ispRatio)) / SysMath.Log(VacuumOptimisedIspRatio), 0.0, 1.0);

    /// <summary>Plan 414: the nozzle's exit pressure, atm: log-interpolated from the sea-level to the vacuum nozzle's.</summary>
    public static double NozzleExitPressureAtm(double optimisation) =>
        SysMath.Exp(Lerp(SysMath.Log(SeaLevelNozzleExitAtm), SysMath.Log(VacuumNozzleExitAtm), optimisation));

    /// <summary>
    /// Plan 414: how far the plume has over-expanded, 0 (ambient at or above the nozzle's exit pressure: a straight column) to 1 (vacuum): <c>1 - p / exit pressure</c>.
    /// </summary>
    public static double Expansion(double ambientPressureAtm, double optimisation)
    {
        // Plan 436: the fraction of the way, in log pressure, from the nozzle's exit pressure down to FullExpansionPressureAtm, then curved.
        var exit = NozzleExitPressureAtm(optimisation);
        var p = SysMath.Max(ambientPressureAtm, FullExpansionPressureAtm);
        if (p >= exit)
            return 0.0;
        var t = SysMath.Log(exit / p) / SysMath.Log(exit / FullExpansionPressureAtm);
        return SysMath.Pow(SysMath.Clamp(t, 0.0, 1.0), ExpansionCurveExponent);
    }

    /// <summary>Plan 414: tail radius over bell radius at an ambient pressure for a nozzle of this optimisation: 1 when not expanded, up to the nozzle's vacuum spread.</summary>
    public static double ExpandedSpread(double ambientPressureAtm, double optimisation) =>
        1.0 + (Lerp(SeaLevelNozzleVacuumSpread, VacuumNozzleVacuumSpread, optimisation) - 1.0) * Expansion(ambientPressureAtm, optimisation);

    /// <summary>
    /// The plume of plan 322: the width is the bell exit (the head draws radius = bell exit, constant; only <see cref="PlumeParameters.Spread"/>
    /// blooms it a little in vacuum), the length comes from the thrust the nozzle makes at this throttle (<see cref="LengthFromThrust"/> of
    /// <paramref name="maxThrustNewtons"/> times <paramref name="throttle"/>). Regime, diamonds and intensity are as <see cref="Evaluate"/>.
    /// Plan 414: with a <paramref name="nozzleOptimisation"/> (<see cref="NozzleOptimisation"/>) the plume over-expands in thin air by it instead of the mild plan 322 bloom.
    /// </summary>
    public static PlumeParameters EvaluateFromThrust(PlumeStyle style, double maxThrustNewtons, double throttle, bool firing, double ambientPressureAtm, double? nozzleOptimisation = null)
    {
        var on = firing && throttle > MinThrottle;
        var p = SysMath.Clamp(ambientPressureAtm, 0.0, 1.0);
        var diamondPressure = SmoothStep((p - StraightPressureAtm) / (1.0 - StraightPressureAtm));
        var length = LengthFromThrust(maxThrustNewtons * SysMath.Clamp(throttle, 0.0, 1.0), p);
        var vacuumFade = Lerp(2.2, 1.0, SysMath.Sqrt(p));
        var intensity = BaseIntensity(style) * throttle * vacuumFade;
        // Plan 414: a nozzle with a known optimisation expands by it; without one (a flame the effects define, the legacy callers) the plan 322 bloom.
        if (nozzleOptimisation is { } optimisation)
            return new PlumeParameters(on, p, ExpandedSpread(p, optimisation), diamondPressure, length, intensity, DiamondStrength(style) * diamondPressure, RegimeAt(p), Expansion(p, optimisation));
        return new PlumeParameters(on, p, SpreadAt(p), diamondPressure, length, intensity, DiamondStrength(style) * diamondPressure, RegimeAt(p));
    }

    /// <summary>
    /// Plan 357: <see cref="EvaluateFromThrust"/> for a flame the engine's effects define: the length scaled by the style (<see cref="EngineEffects.LengthScale"/>),
    /// the brightness by the effect's emission at this throttle, hidden while that emission is zero (the afterburner flame starts at 16 percent throttle).
    /// </summary>
    public static PlumeParameters EvaluateFlame(PlumeStyle style, double maxThrustNewtons, double throttle, bool firing, double ambientPressureAtm, double emission)
    {
        var p = EvaluateFromThrust(style, maxThrustNewtons, throttle, firing, ambientPressureAtm);
        return p with
        {
            Visible = p.Visible && emission > 0.001,
            LengthMetres = p.LengthMetres * EngineEffects.LengthScale(style),
            Intensity = p.Intensity * SysMath.Min(1.0, SysMath.Max(0.0, emission)),
        };
    }

    /// <summary>Slow shimmer multiplier for the intensity at a time, seconds (plan 250).</summary>
    public static double Flicker(double timeSeconds) =>
        1.0 + 0.04 * SysMath.Sin(timeSeconds * 37.0) + 0.03 * SysMath.Sin(timeSeconds * 23.0);

    /// <summary>
    /// Plume length after the ground (plan 255): the first non-vessel surface along the exhaust shortens it, but never below two
    /// nozzle radii, so the plume does not vanish into the pad. <paramref name="distanceToGround"/> is metres from the bell exit
    /// along the exhaust to that surface, or infinity when nothing is hit.
    /// </summary>
    public static double ClipToGround(double lengthMetres, double nozzleRadiusMetres, double distanceToGround) =>
        SysMath.Min(lengthMetres, SysMath.Max(distanceToGround, 2.0 * nozzleRadiusMetres));

    /// <summary>
    /// Distance along the exhaust to a flat ground <paramref name="heightAboveGroundMetres"/> below the bell exit:
    /// height over the cosine of the angle between the exhaust and straight down. Infinity when the exhaust points level or up.
    /// </summary>
    public static double DistanceToGroundAlongAxis(double heightAboveGroundMetres, double cosineToDown) =>
        cosineToDown < 0.05 ? double.PositiveInfinity : SysMath.Max(0.0, heightAboveGroundMetres) / cosineToDown;

    /// <summary>Plan 377: a solid booster's flame is much brighter than a liquid engine's (0.22): an intense, near-white core.</summary>
    public const double SolidIntensity = 1.8;

    /// <summary>Base brightness per style (plans 241 and 250).</summary>
    public static double BaseIntensity(PlumeStyle style) => style switch
    {
        PlumeStyle.Solid => SolidIntensity,
        PlumeStyle.Ion => 0.5,
        PlumeStyle.Monopropellant => 0.35,
        PlumeStyle.AirBreathing => 0.25,
        PlumeStyle.AfterburnerFlame => 1.0,
        PlumeStyle.ShockBlue => 0.9,
        PlumeStyle.ShockRed => 0.9,
        _ => 0.22,
    };

    /// <summary>Shock-diamond strength per style: liquid-fuel styles only.</summary>
    public static double DiamondStrength(PlumeStyle style) =>
        style == PlumeStyle.LiquidFuelOxidizer || style == PlumeStyle.LiquidFuelOnly ? 1.5
        : style == PlumeStyle.AfterburnerFlame || style == PlumeStyle.ShockBlue ? 1.0 : 0.0;

    /// <summary>Core and edge colours (RGB, 0..1) per style.</summary>
    public static ((double R, double G, double B) Core, (double R, double G, double B) Edge) Colours(PlumeStyle style) => style switch
    {
        PlumeStyle.Solid => ((1.0, 0.99, 0.93), (1.0, 0.72, 0.38)),
        PlumeStyle.LiquidFuelOnly => ((0.85, 0.92, 1.0), (0.4, 0.6, 1.0)),
        PlumeStyle.Ion => ((0.6, 0.8, 1.0), (0.15, 0.35, 1.0)),
        PlumeStyle.Monopropellant => ((0.95, 0.95, 1.0), (0.6, 0.65, 0.7)),
        PlumeStyle.AirBreathing => ((1.0, 0.8, 0.6), (0.5, 0.3, 0.2)),
        PlumeStyle.AfterburnerFlame => ((0.55, 0.35, 1.0), (0.35, 0.08, 1.0)),
        PlumeStyle.ShockBlue => ((0.5, 0.65, 1.0), (0.18, 0.32, 1.0)),
        PlumeStyle.ShockRed => ((1.0, 0.65, 0.45), (1.0, 0.22, 0.06)),
        _ => ((1.0, 0.85, 0.6), (1.0, 0.45, 0.12)),
    };

    /// <summary>Plan 385: the rim of a bell is the vertices within this fraction of the depth of the deepest one, but not under <see cref="RimWindowMinMetres"/> or over <see cref="RimWindowMaxMetres"/>.</summary>
    /// <summary>Plan 694: the window is at most 4 cm (it was 10): the Mainsail's bell has a lug 6 to 25 cm behind its mouth that is 1.109 m from the axis while the mouth is 0.85 m, and the 10 cm window read the lug (the flame was 1.3 times the drawn bell).</summary>
    public const double RimWindowFraction = 0.1, RimWindowMinMetres = 0.02, RimWindowMaxMetres = 0.04;

    /// <summary>Plan 518: how far above the thrust transform the lowest vertex of a bell may be for the transform to count as sitting at the bell's lip. Plan 694: 0.7 m (it was 0.15): the large engines' thrust transforms sit up to 0.65 m below the bell, and the flame started there, detached from the bell.</summary>
    public const double MouthToleranceMetres = 0.7;

    /// <summary>
    /// Where the bell ends, from model vertices (plans 241, 322, 385): how far below the thrust transform, along the exhaust axis, the lowest vertex near the
    /// axis sits, and the bell exit radius: the widest reach of the vertices in the last tenth of that depth (the rim; plan 385. Before it was the widest vertex anywhere below the
    /// thrust transform, which on a part with a mounting flange below it was the flange). A vertex further from the axis than twice the thrust-based radius (at least 0.6 m: a tank, a fairing) is ignored; the
    /// caller leaves out the vertices that are nearer another nozzle's axis. False when no vertex lies below the thrust transform or the widest is under 40 percent of the thrust-based radius.
    /// </summary>
    /// <param name="vertices">Each model vertex as (metres below the thrust transform along the exhaust axis, metres from the axis).</param>
    /// <param name="thrustRadiusMetres">The thrust-based nozzle radius.</param>
    /// <param name="widestAnywhere">Diagnostic: the pre-plan-385 rule (the widest vertex anywhere below the transform), for the before pictures.</param>
    public static bool TryMeasureBellExit(IReadOnlyList<(double Below, double Lateral)> vertices, double thrustRadiusMetres,
        out double exitOffsetMetres, out double exitRadiusMetres, bool widestAnywhere = false, double minReachMetres = 0.6)
    {
        exitOffsetMetres = 0.0;
        exitRadiusMetres = 0.0;
        // Plan 699: minReachMetres is how far from the axis a vertex may be and still count; the afterburning turbofan's nacelle is 0.625 m from its axis, over the 0.6 default,
        // so its bell end (1 m below the smoke point) was ignored and the flame started on the ring 0.25 m below the smoke point, 0.75 m inside the nacelle.
        var reach = SysMath.Max(minReachMetres, 2.0 * thrustRadiusMetres);
        var maxBelow = 0.0;
        foreach (var (below, lateral) in vertices)
        {
            if (below <= 0.0 || lateral > reach)
                continue;
            maxBelow = SysMath.Max(maxBelow, below);
        }
        // Plan 385: the exit is the rim, the vertices in the last tenth of the depth (2 to 10 cm). The widest vertex anywhere below the thrust transform was the width of the engine's own
        // mounting flange on a part whose thrust transform sits high in the model (the Swivel read 0.47 m against a bell of 0.32; the Reliant 0.47 against 0.42).
        var rimFrom = widestAnywhere ? 0.0 : maxBelow - SysMath.Min(RimWindowMaxMetres, SysMath.Max(RimWindowMinMetres, RimWindowFraction * maxBelow));
        var radius = 0.0;
        foreach (var (below, lateral) in vertices)
        {
            if (below <= 0.0 || lateral > reach || below < rimFrom)
                continue;
            radius = SysMath.Max(radius, lateral);
        }
        // Plan 518: a thrust transform that sits at the bell's own lip (the Poodle-class engine's single bell: its lowest vertices are a few centimetres above the transform) has no vertex below it,
        // and the plume took the thrust-based radius (0.34 m against a 0.5 m bell). The lowest vertices within MouthToleranceMetres above the transform are the rim then; the plume starts at the transform.
        // Plan 694: also when the only vertices below the transform are thin stubs (a gimbal rod, a nozzle throat), so the bell is measured at its own lowest ring, and with no flare test: the booster
        // nozzles sit under a body wider than the bell, which the flare test refused (their flames started 0.1 to 0.64 m under the bell).
        var minRimRadius = 0.4 * thrustRadiusMetres;
        if (!widestAnywhere && (maxBelow < 0.01 || radius < minRimRadius))
        {
            var deepest = double.NegativeInfinity;
            foreach (var (below, lateral) in vertices)
            {
                if (lateral <= reach && lateral >= minRimRadius)
                    deepest = SysMath.Max(deepest, below);
            }
            if (deepest > -MouthToleranceMetres && deepest <= 0.01)
            {
                var mouthRadius = 0.0;
                foreach (var (below, lateral) in vertices)
                {
                    if (lateral <= reach && lateral >= minRimRadius && below >= deepest - RimWindowMaxMetres)
                        mouthRadius = SysMath.Max(mouthRadius, lateral);
                }
                if (mouthRadius >= 0.02)
                {
                    // Plan 694: the plume starts at the bell's lowest vertex, above the transform when the bell ends above it (the transform's own place when it is within 2 cm).
                    exitOffsetMetres = deepest < -0.02 ? deepest : 0.0;
                    exitRadiusMetres = mouthRadius;
                    return true;
                }
            }
        }
        // A rim under 40 percent of the thrust-based radius is a throat or a lip stub, not the bell (the thrust transform sits at the very end of the model).
        if (maxBelow < 0.01 || radius < 0.02 || radius < 0.4 * thrustRadiusMetres)
            return false;
        exitOffsetMetres = maxBelow;
        exitRadiusMetres = radius;
        return true;
    }

    /// <summary>
    /// Plan 385 (diagnostic): the model's profile below one thrust transform: the deepest vertex (metres below it) and, in <paramref name="bins"/> equal slices of that depth,
    /// the widest lateral reach of the vertices in each slice (0 for an empty slice). The census prints it to compare the measured bell with the drawn nozzle.
    /// </summary>
    public static double[] BellProfile(IReadOnlyList<(double Below, double Lateral)> vertices, int bins, out double depthMetres)
    {
        depthMetres = 0.0;
        foreach (var (below, _) in vertices)
            depthMetres = SysMath.Max(depthMetres, below);
        var profile = new double[SysMath.Max(1, bins)];
        if (depthMetres <= 1e-6)
            return profile;
        foreach (var (below, lateral) in vertices)
        {
            if (below <= 0.0)
                continue;
            var slice = SysMath.Min(profile.Length - 1, (int)(below / depthMetres * profile.Length));
            profile[slice] = SysMath.Max(profile[slice], lateral);
        }
        return profile;
    }

    /// <summary>
    /// Plan 597 (owner design choice, 2026-10-24, realism over the original): the engines modelled after real hydrogen-and-oxygen engines draw the hydrolox plume (faint blue-violet,
    /// no soot, a small bright core, shock diamonds at sea level). Our own table, by part name (the "Poodle" in both generations, the "Skiff", the "Rhino", the "Vector"); no config is edited.
    /// </summary>
    public static readonly IReadOnlyCollection<string> HydroloxPartNames = new[]
    {
        "liquidEngine2-2_v2", "liquidEngine2-2", "LiquidEngineRE-I2", "Size3AdvancedEngine", "SSME",
    };

    /// <summary>True when the part is one of <see cref="HydroloxPartNames"/>.</summary>
    public static bool IsHydrolox(PartDefinition? definition)
    {
        if (definition is null)
            return false;
        foreach (var name in HydroloxPartNames)
        {
            if (string.Equals(name, definition.Name, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Plan 597: the hydrolox plume's core and edge colours (a pale white-blue and a blue-violet).</summary>
    public static readonly ((double R, double G, double B) Core, (double R, double G, double B) Edge) HydroloxColours = ((0.7, 0.8, 1.0), (0.36, 0.34, 1.0));

    /// <summary>The plume style from the first engine module's propellant names (plan 241).</summary>
    public static PlumeStyle StyleOf(PartDefinition? definition)
    {
        if (definition?.SourceNode is null)
            return PlumeStyle.LiquidFuelOxidizer;
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!IsEngineModule(child))
                continue;
            bool lf = false, ox = false, solid = false, xenon = false, mono = false, air = false;
            foreach (var prop in child.Nodes)
            {
                if (prop.Name != "PROPELLANT")
                    continue;
                var names = prop.GetValues("name");
                if (names.Count == 0)
                    continue;
                switch (names[0].Trim())
                {
                    case "LiquidFuel": lf = true; break;
                    case "Oxidizer": ox = true; break;
                    case "SolidFuel": solid = true; break;
                    case "XenonGas": xenon = true; break;
                    case "MonoPropellant": mono = true; break;
                    case "IntakeAir": air = true; break;
                }
            }
            if (solid) return PlumeStyle.Solid;
            if (xenon) return PlumeStyle.Ion;
            if (air) return PlumeStyle.AirBreathing;
            if (mono) return PlumeStyle.Monopropellant;
            if (lf && !ox) return PlumeStyle.LiquidFuelOnly;
            return PlumeStyle.LiquidFuelOxidizer;
        }
        return PlumeStyle.LiquidFuelOxidizer;
    }

    /// <summary>True when the part definition has a <c>ModuleEngines</c> or <c>ModuleEnginesFX</c> module.</summary>
    public static bool HasEngineModule(PartDefinition? definition)
    {
        if (definition?.SourceNode is null)
            return false;
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (IsEngineModule(child))
                return true;
        }
        return false;
    }

    /// <summary>The first engine module's <c>thrustVectorTransformName</c>, or null: the transform each nozzle emits from.</summary>
    public static string? ThrustVectorTransformName(PartDefinition? definition)
    {
        if (definition?.SourceNode is null)
            return null;
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!IsEngineModule(child))
                continue;
            var values = child.GetValues("thrustVectorTransformName");
            return values.Count > 0 && !string.IsNullOrEmpty(values[0]) ? values[0].Trim() : null;
        }
        return null;
    }

    /// <summary>The first engine module's positive <c>maxThrust</c>, in kilonewtons as the config states it; 0 when none.</summary>
    public static double MaxThrustKilonewtons(PartDefinition? definition)
    {
        if (definition?.SourceNode is null)
            return 0.0;
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!IsEngineModule(child))
                continue;
            var values = child.GetValues("maxThrust");
            if (values.Count > 0 && double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var thrust) && thrust > 0)
                return thrust;
        }
        return 0.0;
    }

    private static bool IsEngineModule(ConfigNode node)
    {
        if (node.Name != "MODULE")
            return false;
        var names = node.GetValues("name");
        if (names.Count == 0)
            return false;
        var name = names[0].Trim();
        return name == "ModuleEngines" || name == "ModuleEnginesFX";
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * SysMath.Clamp(t, 0.0, 1.0);

    private static double SmoothStep(double x)
    {
        var t = SysMath.Clamp(x, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
