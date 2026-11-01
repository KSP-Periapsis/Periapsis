// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

using Math = System.Math;

/// <summary>
/// How the first-person room's gauges read the vessel (plan 786), as pure maths: the needle angle of a dial from its increments table, the three altimeter hands, the lamps of the indicator
/// panel and the smoothing. Our own design (owner, 2026-10-27): ranges, mappings and smoothing are chosen to look right, not taken from the original.
/// </summary>
public static class IvaGaugeRules
{
    /// <summary>A needle's follow rate: the fraction of the remaining gap closed per second is <c>1 - exp(-rate)</c>; 8 settles in about half a second.</summary>
    public const double NeedleRate = 8.0;

    /// <summary>The rate for a hand that should not lag (the altimeter reads a steadily changing value).</summary>
    public const double HandRate = 20.0;

    /// <summary>The scale height of the air, metres, for the atmosphere-depth gauge (a gentle exponential, 1 at sea level and 0 in space).</summary>
    public const double AirScaleHeightMetres = 5600.0;

    /// <summary>Moves <paramref name="current"/> toward <paramref name="target"/> by an exponential step over <paramref name="seconds"/>; frame-rate independent.</summary>
    public static double Follow(double current, double target, double seconds, double rate) =>
        current + (target - current) * (1.0 - Math.Exp(-rate * Math.Max(0.0, seconds)));

    /// <summary>
    /// The needle angle, degrees, for <paramref name="value"/> on a dial whose <paramref name="increments"/> list (angle, reading) ascending: linear between the entries, held at the
    /// last angle beyond the last reading, 0 with an empty table. The sign of the value turns the needle the other way (a vertical-speed dial reads up and down).
    /// </summary>
    public static double NeedleAngle(IReadOnlyList<(double Angle, double Value)> increments, double value)
    {
        if (increments.Count == 0)
            return 0.0;
        var magnitude = Math.Abs(value);
        var angle = increments[increments.Count - 1].Angle;
        if (magnitude <= increments[0].Value)
            angle = increments[0].Angle;
        else
        {
            for (var i = 1; i < increments.Count; i++)
            {
                var (a1, v1) = increments[i];
                if (magnitude > v1)
                    continue;
                var (a0, v0) = increments[i - 1];
                var span = v1 - v0;
                angle = span <= 0.0 ? a1 : a0 + (a1 - a0) * (magnitude - v0) / span;
                break;
            }
        }
        return value < 0.0 ? -angle : angle;
    }

    /// <summary>The three altimeter hands, degrees: the long one turns once per 1 km, the medium once per 10 km, the short once per 100 km.</summary>
    public static (double Long, double Medium, double Short) AltimeterHands(double altitudeMetres) =>
        (Wrap(altitudeMetres / 1000.0 * 360.0), Wrap(altitudeMetres / 10000.0 * 360.0), Wrap(altitudeMetres / 100000.0 * 360.0));

    /// <summary>The compass card's turn, degrees, for a heading in degrees (the card turns the other way so the heading reads at the lubber line).</summary>
    public static double CompassAngle(double headingDegrees) => Wrap(-headingDegrees);

    /// <summary>How much air there is at <paramref name="altitudeMetres"/> above the sea, 1 at the sea level to 0 in space.</summary>
    public static double AtmosphereDepth(double altitudeMetres) => Math.Clamp(Math.Exp(-Math.Max(0.0, altitudeMetres) / AirScaleHeightMetres), 0.0, 1.0);

    /// <summary>
    /// Plan 1110: where an axis indicator's bar stands, -1 to 1, for a commanded attitude rate in rad/s. The held key's rate (45 degrees per second, <c>FlightInputRules.DefaultAttitudeRateRadiansPerSecond</c>)
    /// is full deflection. Positive is the command's own sense (nose down, nose right, right wing down) and moves the bar toward the config's <c>max</c> end [H].
    /// </summary>
    public static double AxisFraction(double rateRadiansPerSecond) =>
        double.IsNaN(rateRadiansPerSecond) ? 0.0 : Math.Clamp(rateRadiansPerSecond / FlightInputRules.DefaultAttitudeRateRadiansPerSecond, -1.0, 1.0);

    /// <summary>What the speed panel shows (plan 1110): the surface speed, the orbital speed, or the speed relative to the target.</summary>
    public enum SpeedMode
    {
        Surface,
        Orbit,
        Target,
    }

    /// <summary>The mode after <paramref name="mode"/> when the panel's button is pressed: surface, orbit, then target when there is one, then surface again.</summary>
    public static SpeedMode NextSpeedMode(SpeedMode mode, in FlightHudSnapshot hud) => mode switch
    {
        SpeedMode.Surface => SpeedMode.Orbit,
        SpeedMode.Orbit => hud.TargetRelativeSpeedMetresPerSecond is not null ? SpeedMode.Target : SpeedMode.Surface,
        _ => SpeedMode.Surface,
    };

    /// <summary>The speed of <paramref name="mode"/> in m/s; a target mode without a target reads the surface speed.</summary>
    public static double SpeedOf(SpeedMode mode, in FlightHudSnapshot hud) => mode switch
    {
        SpeedMode.Orbit => hud.OrbitalSpeedMetresPerSecond,
        SpeedMode.Target when hud.TargetRelativeSpeedMetresPerSecond is { } t => t,
        _ => hud.SurfaceSpeedMetresPerSecond,
    };

    /// <summary>The panel's line: a short mode tag and the speed, in metres per second under 10 km/s and in kilometres per second above, such as <c>SRF 123.4 m/s</c>.</summary>
    public static string SpeedText(SpeedMode mode, in FlightHudSnapshot hud)
    {
        var tag = mode switch { SpeedMode.Orbit => "ORB", SpeedMode.Target when hud.TargetRelativeSpeedMetresPerSecond is not null => "TGT", _ => "SRF" };
        var speed = SpeedOf(mode, hud);
        if (double.IsNaN(speed) || double.IsInfinity(speed))
            return tag + " ---";
        var magnitude = Math.Abs(speed);
        return magnitude >= 10000.0
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:0.00} km/s", tag, speed / 1000.0)
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:0.0} m/s", tag, speed);
    }

    private static double Wrap(double degrees)
    {
        var wrapped = degrees % 360.0;
        return wrapped < 0.0 ? wrapped + 360.0 : wrapped;
    }

    /// <summary>The key names of the indicator panel's lamps, as a prop's config writes them.</summary>
    public static readonly IReadOnlyList<string> IndicatorKeys = new[] { "RCS", "SAS", "Gear", "Oxygen", "KillRot", "MECO", "Stage", "Airlock", "Warn", "Heat", "Fuel", "HighG" };

    /// <summary>
    /// Whether the indicator panel's lamp <paramref name="key"/> is lit. Lamps for what the craft has no system for (breathing air, an airlock, a heat warning) stay dark.
    /// </summary>
    public static bool IndicatorOn(string key, in FlightHudSnapshot hud)
    {
        switch (key)
        {
            case "RCS": return hud.RcsEnabled;
            case "SAS": return hud.StabilityAssistEnabled;
            case "Gear": return hud.GearDown == true;
            case "KillRot": return hud.StabilityAssistEnabled && hud.ActiveHoldMode == Periapsis.Sim.Physics.StabilityHoldMode.Current;
            case "MECO": return hud.Throttle <= 1e-3 && hud.CurrentStageFuelFraction > 0.0;
            case "Stage": return hud.RemainingStageBlockCount > 0 && hud.CurrentStageFuelFraction <= 1e-3;
            case "Warn": return !string.IsNullOrEmpty(hud.ControlLostReason) || hud.GForce > hud.GToleranceG * 0.9 && hud.GToleranceG > 0.0;
            case "Fuel": return hud.CurrentStageFuelFraction < 0.1;
            case "HighG": return hud.GToleranceG > 0.0 && hud.GForce > hud.GToleranceG * 0.6;
            default: return false;
        }
    }
}
