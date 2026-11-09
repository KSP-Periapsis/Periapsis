// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Flight HUD text and selection rules (plan 266), shared by the Unity <c>FlightHud</c> and the Godot readouts: which speed a view
/// mode shows and how it is tagged, the situation line, mode names, durations and number formatting. Numbers use the invariant
/// culture (thousands separator ',', decimal '.').
/// </summary>
public static class HudText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The speed the active view mode shows: surface speed in Surface/Rover, target-relative (else orbital) in Docking, orbital otherwise.</summary>
    public static double SpeedForMode(in FlightHudSnapshot snapshot)
    {
        switch (snapshot.EffectiveViewMode)
        {
            case FlightViewMode.Surface:
            case FlightViewMode.Rover:
                return snapshot.SurfaceSpeedMetresPerSecond;
            case FlightViewMode.Docking:
                return snapshot.TargetRelativeSpeedMetresPerSecond ?? snapshot.OrbitalSpeedMetresPerSecond;
            default:
                return snapshot.OrbitalSpeedMetresPerSecond;
        }
    }

    /// <summary>Short tag of the speed frame: "srf", "tgt" or "obt".</summary>
    public static string SpeedTag(FlightViewMode mode)
    {
        switch (mode)
        {
            case FlightViewMode.Surface:
            case FlightViewMode.Rover:
                return Txt.Get("#PERI_hudt_tag_srf");
            case FlightViewMode.Docking:
                return Txt.Get("#PERI_hudt_tag_tgt");
            default:
                return Txt.Get("#PERI_hudt_tag_obt");
        }
    }

    /// <summary>Caption above the big speed value: "SURFACE VELOCITY", "TARGET VELOCITY" or "ORBITAL VELOCITY".</summary>
    public static string SpeedCaption(FlightViewMode mode)
    {
        switch (mode)
        {
            case FlightViewMode.Surface:
            case FlightViewMode.Rover:
                return Txt.Get("#PERI_hudt_cap_surface");
            case FlightViewMode.Docking:
                return Txt.Get("#PERI_hudt_cap_target");
            default:
                return Txt.Get("#PERI_hudt_cap_orbital");
        }
    }

    /// <summary>The one-line speed, "v 12.3 srf".</summary>
    public static string SpeedLine(in FlightHudSnapshot snapshot) =>
        string.Format(Inv, "v {0:F1} {1}", Rounded(SpeedForMode(snapshot), 1), SpeedTag(snapshot.EffectiveViewMode));

    /// <summary>
    /// The altitude line: "alt 120 m  asl 133 m" when radar and sea-level differ by more than half a metre, else "alt 13.71 m"
    /// (sea level, two decimals).
    /// </summary>
    public static string AltitudeLine(in FlightHudSnapshot snapshot)
    {
        var diff = System.Math.Abs(snapshot.RadarAltitudeMetres - snapshot.SeaLevelAltitudeMetres);
        return diff > 0.5
            ? string.Format(Inv, "alt {0:F0} m  asl {1:F0} m", Rounded(snapshot.RadarAltitudeMetres, 0), Rounded(snapshot.SeaLevelAltitudeMetres, 0))
            : string.Format(Inv, "alt {0:F2} m", Rounded(snapshot.SeaLevelAltitudeMetres, 2));
    }

    /// <summary>"1,850 m/s": whole metres per second with thousands separators from 100 m/s up, one decimal below.</summary>
    public static string FormatSpeed(double metresPerSecond) =>
        System.Math.Abs(metresPerSecond) >= 100.0
            ? Rounded(metresPerSecond, 0).ToString("#,##0", Inv) + " m/s"
            : Rounded(metresPerSecond, 1).ToString("#,##0.0", Inv) + " m/s";

    /// <summary>
    /// Plan 327: the value rounded to <paramref name="decimals"/> places, with a result of zero always positive. A number format prints the sign of a negative value that rounds
    /// to zero ("-0.0": a vertical speed of -0.03 m/s flickering against 0.0), so every readout rounds first and the minus appears only from the first non-zero digit (-0.1).
    /// </summary>
    public static double Rounded(double value, int decimals) =>
        System.Math.Round(value, decimals, MidpointRounding.AwayFromZero) + 0.0;

    /// <summary>"12,345 m" below 100 km, "123.4 km" from there up. The threshold is applied to the rounded metres, so 99,999.6 m reads "100.0 km", never "100,000 m" (plan 296).</summary>
    public static string FormatDistance(double metres)
    {
        // Plan 707: "21.78 Mm" from 10,000 km, "12.35 Gm" from 10,000 Mm.
        var abs = System.Math.Round(System.Math.Abs(metres));
        if (abs >= 9_999_995_000.0) return Rounded(metres / 1.0e9, 2).ToString("#,##0.00", Inv) + " Gm";
        if (abs >= 9_999_950.0) return Rounded(metres / 1.0e6, 2).ToString("#,##0.00", Inv) + " Mm";
        if (abs >= 100000.0) return Rounded(metres / 1000.0, 1).ToString("#,##0.0", Inv) + " km";
        return Rounded(metres, 0).ToString("#,##0", Inv) + " m";
    }

    /// <summary>
    /// Plan 600: the situation line in the words science uses ("Landed, Grasslands", "Flying low over Shores", "In space low over Highlands",
    /// "In space high over Mun"). In space high science files no biome, so the body shows; elsewhere the biome shows, the body when there is none
    /// in space. Without a science situation (no body table) the plan 210 line.
    /// </summary>
    public static string SituationLine(in FlightHudSnapshot snapshot)
    {
        if (snapshot.ScienceSituationNow is not { } s)
            return SituationLine(snapshot.Situation, snapshot.BiomeDisplayName);
        var biome = snapshot.BiomeDisplayName;
        var hasBiome = !string.IsNullOrEmpty(biome);
        var biomeText = biome ?? "";
        var body = snapshot.BodyName;
        switch (s)
        {
            case Periapsis.Sim.Science.ScienceSituation.Landed: return hasBiome ? Txt.Get("#PERI_hudt_s_landed_at", biomeText) : Txt.Get("#PERI_hudt_s_landed");
            case Periapsis.Sim.Science.ScienceSituation.Splashed: return hasBiome ? Txt.Get("#PERI_hudt_s_splashed_at", biomeText) : Txt.Get("#PERI_hudt_s_splashed");
            case Periapsis.Sim.Science.ScienceSituation.FlyingLow: return hasBiome ? Txt.Get("#PERI_hudt_s_flying_low_over", biomeText) : Txt.Get("#PERI_hudt_s_flying_low");
            case Periapsis.Sim.Science.ScienceSituation.FlyingHigh: return hasBiome ? Txt.Get("#PERI_hudt_s_flying_high_over", biomeText) : Txt.Get("#PERI_hudt_s_flying_high");
            case Periapsis.Sim.Science.ScienceSituation.InSpaceLow:
                return hasBiome ? Txt.Get("#PERI_hudt_s_space_low_over", biomeText) : string.IsNullOrEmpty(body) ? Txt.Get("#PERI_hudt_s_space_low") : Txt.Get("#PERI_hudt_s_space_low_over", body);
            default:
                return string.IsNullOrEmpty(body) ? Txt.Get("#PERI_hudt_s_space_high") : Txt.Get("#PERI_hudt_s_space_high_over", body);
        }
    }

    /// <summary>"Landed, Grasslands", "Flying over Shores", "Orbiting": the situation, then the biome when the body has a biome map (plan 210).</summary>
    public static string SituationLine(VesselSituation situation, string? biome)
    {
        string text;
        switch (situation)
        {
            case VesselSituation.Landed: text = Txt.Get("#PERI_hudt_s_landed"); break;
            case VesselSituation.Splashed: text = Txt.Get("#PERI_hudt_s_splashed"); break;
            case VesselSituation.Flying: text = Txt.Get("#PERI_hudt_s_flying"); break;
            case VesselSituation.SubOrbital: text = Txt.Get("#PERI_hudt_s_suborbital"); break;
            case VesselSituation.Orbiting: text = Txt.Get("#PERI_hudt_s_orbiting"); break;
            default: text = Txt.Get("#PERI_hudt_s_escaping"); break;
        }
        if (string.IsNullOrEmpty(biome))
            return text;
        return situation is VesselSituation.Landed ? Txt.Get("#PERI_hudt_s_landed_at", biome)
            : situation is VesselSituation.Splashed ? Txt.Get("#PERI_hudt_s_splashed_at", biome)
            : Txt.Get("#PERI_hudt_s_over", text, biome);
    }

    /// <summary>The view mode's lower-case name: "surface", "target" (Plan 416: the docking view, named as the ball's third speed frame), "rover" or "orbit".</summary>
    public static string ModeNameForDisplay(FlightViewMode mode)
    {
        switch (mode)
        {
            case FlightViewMode.Surface: return Txt.Get("#PERI_hudt_mode_surface");
            case FlightViewMode.Docking: return Txt.Get("#PERI_hudt_mode_target");
            case FlightViewMode.Rover: return Txt.Get("#PERI_hudt_mode_rover");
            default: return Txt.Get("#PERI_hudt_mode_orbit");
        }
    }

    /// <summary>"12.3s" below a minute, "2:05.5" from there up; a negative duration reads as zero.</summary>
    public static string FormatDuration(double seconds)
    {
        if (seconds < 0) seconds = 0;
        if (seconds < 60) return seconds.ToString("F1", Inv) + "s";
        var m = (int)(seconds / 60);
        var s = seconds - m * 60;
        return m.ToString(Inv) + ":" + s.ToString("00.0", Inv);
    }

    /// <summary>A span of time as "42s", "3m 05s", "2h 10m" or "4d 3h" (whole units, the largest two): the manoeuvre list's countdowns, which can be hours away.</summary>
    public static string FormatSpan(double seconds)
    {
        if (seconds < 0) seconds = 0;
        if (seconds < 60) return seconds.ToString("F0", Inv) + "s";
        if (seconds < 3600) return ((int)(seconds / 60)).ToString(Inv) + "m " + ((int)(seconds % 60)).ToString("D2", Inv) + "s";
        if (seconds < 86400) return ((int)(seconds / 3600)).ToString(Inv) + "h " + ((int)(seconds % 3600 / 60)).ToString("D2", Inv) + "m";
        return ((int)(seconds / 86400)).ToString(Inv) + "d " + ((int)(seconds % 86400 / 3600)).ToString(Inv) + "h";
    }

    /// <summary>"warp 10x rails" or "warp 3x": the rate, then " rails" when the rate is above the physics limit (<see cref="Periapsis.Sim.Time.TimeWarp.AllowsPhysics"/>).</summary>
    public static string WarpLabel(double rate) =>
        string.Format(Inv, "warp {0:F0}x{1}", rate, Periapsis.Sim.Time.TimeWarp.AllowsPhysics(rate) ? "" : " rails");

    // ---- orbit, thrust and attitude readouts (plan 308): the Unity right-hand panel's lines, moved here so the Godot rows read the same numbers ----

    /// <summary>The apoapsis row's value: "escape" while the orbit is open, the altitude (<see cref="FormatDistance"/>) when there is one, else an em dash.</summary>
    public static string ApoapsisValue(in FlightHudSnapshot snapshot) =>
        snapshot.Escaping ? Txt.Get("#PERI_hudt_escape") : snapshot.ApoapsisAltitudeMetres is { } ap ? FormatDistance(ap) : "—";

    /// <summary>The periapsis row's value: the altitude as <see cref="FormatDistance"/> (finite even when escaping).</summary>
    public static string PeriapsisValue(in FlightHudSnapshot snapshot) => FormatDistance(snapshot.PeriapsisAltitudeMetres);

    /// <summary>The one-line apsides: "Ap 1200 m  Pe 80 m", "Ap escape  Pe 80 m" while escaping, empty with no apoapsis (the Unity line, whole metres).</summary>
    public static string ApsisLine(in FlightHudSnapshot snapshot)
    {
        if (snapshot.Escaping)
            return Txt.Get("#PERI_hudt_ap_escape", Rounded(snapshot.PeriapsisAltitudeMetres, 0).ToString("F0", Inv));
        if (snapshot.ApoapsisAltitudeMetres is { } ap)
            return Txt.Get("#PERI_hudt_apsis", Rounded(ap, 0).ToString("F0", Inv), Rounded(snapshot.PeriapsisAltitudeMetres, 0).ToString("F0", Inv));
        return "";
    }

    /// <summary>The thrust-to-weight value, two decimals ("1.42").</summary>
    public static string TwrValue(in FlightHudSnapshot snapshot) => snapshot.ThrustToWeightRatio.ToString("F2", Inv);

    /// <summary>The one-line thrust-to-weight, "TWR 1.42".</summary>
    public static string TwrLine(in FlightHudSnapshot snapshot) => Txt.Get("#PERI_hudt_twr", TwrValue(snapshot));

    /// <summary>A heading, pitch or roll in whole degrees, "90°".</summary>
    public static string AngleValue(double degrees) =>
        (System.Math.Abs(degrees) < 0.5 ? "0" : degrees.ToString("F0", Inv)) + "°"; // a tiny negative angle reads "0", never "-0"

    /// <summary>The one-line attitude, "h 90°  p 12°  r 0°" (heading, pitch, roll).</summary>
    public static string AttitudeLine(in FlightHudSnapshot snapshot) =>
        "h " + AngleValue(snapshot.HeadingDegrees) + "  p " + AngleValue(snapshot.PitchDegrees) + "  r " + AngleValue(snapshot.RollDegrees);

    /// <summary>Plan 337: the latitude and longitude readout, "-0.097  -74.558" in degrees (north and east positive).</summary>
    public static string CoordinatesValue(in FlightHudSnapshot snapshot) =>
        snapshot.LatitudeDegrees.ToString("F3", Inv) + "  " + snapshot.LongitudeDegrees.ToString("F3", Inv);

    /// <summary>Plan 337: the height over the drawn terrain, "12.3 m" under 1 km and by <see cref="FormatDistance"/> above.</summary>
    public static string AboveTerrainValue(in FlightHudSnapshot snapshot) =>
        System.Math.Abs(snapshot.AboveTerrainMetres) < 1000 ? snapshot.AboveTerrainMetres.ToString("F1", Inv) + " m" : FormatDistance(snapshot.AboveTerrainMetres);

    /// <summary>What the box above the navball shows (plan 386): the height over the terrain, the height over sea level, or the compass heading. A click moves to the next one.</summary>
    public enum HeadingBoxMode
    {
        /// <summary>Radar altitude: the height over the ground (the default).</summary>
        RadarAltitude = 0,
        /// <summary>Altitude over sea level.</summary>
        SeaLevelAltitude = 1,
        /// <summary>The compass heading, "090" and a degree sign.</summary>
        Heading = 2,
        /// <summary>Plan 671: the g the craft feels, "1.0 g".</summary>
        GForce = 3,
    }

    /// <summary>The mode after <paramref name="mode"/> in the click order: sea level, radar altitude, heading, g, and round (plan 536: the surface height follows the water, not the degrees; plan 671: g last). The stored numbers are unchanged.</summary>
    public static HeadingBoxMode NextHeadingBoxMode(HeadingBoxMode mode) =>
        mode == HeadingBoxMode.SeaLevelAltitude ? HeadingBoxMode.RadarAltitude
        : mode == HeadingBoxMode.RadarAltitude ? HeadingBoxMode.Heading
        : mode == HeadingBoxMode.Heading ? HeadingBoxMode.GForce : HeadingBoxMode.SeaLevelAltitude;

    /// <summary>A stored mode number as a mode (anything unknown is the radar altitude).</summary>
    public static HeadingBoxMode HeadingBoxModeFromNumber(int number) =>
        number is >= 0 and <= 3 ? (HeadingBoxMode)number : HeadingBoxMode.RadarAltitude;

    /// <summary>Plan 671: a g value as drawn, "1.0 g" (one decimal).</summary>
    public static string GForceText(double g) => System.Math.Round(g, 1).ToString("0.0", Inv) + " g";

    /// <summary>Plan 671: the tone of the g box: 0 neutral, 1 warning (at 70 % of the sustainable g or over), 2 danger (at it or over). Neutral when g limits are off (<see cref="FlightHudSnapshot.GToleranceG"/> 0).</summary>
    public static int GForceTone(double g, double toleranceG) =>
        toleranceG <= 0.0 ? 0 : g >= toleranceG ? 2 : g >= 0.7 * toleranceG ? 1 : 0;

    /// <summary>The text of the box above the navball: "1,234 m" or "123.4 km" for the altitudes (under 1 km with one decimal), "090°" for the heading, "1.0 g" for the g.</summary>
    public static string HeadingBoxValue(HeadingBoxMode mode, in FlightHudSnapshot snapshot)
    {
        if (mode == HeadingBoxMode.GForce)
            return GForceText(snapshot.GForce);
        if (mode == HeadingBoxMode.Heading)
            return (((int)System.Math.Round(snapshot.HeadingDegrees, MidpointRounding.AwayFromZero)) % 360).ToString("000", Inv) + "°";
        var metres = mode == HeadingBoxMode.SeaLevelAltitude ? snapshot.SeaLevelAltitudeMetres : snapshot.RadarAltitudeMetres;
        return System.Math.Abs(metres) < 1000 ? metres.ToString("F1", Inv) + " m" : FormatDistance(metres);
    }

    /// <summary>
    /// Plan 386: the suicide-burn readout under the navball: the first line is "SUICIDE BURN T-12.3s", "BURN NOW" when it is time or late, or "THRUST UNDER GRAVITY" when the stage cannot
    /// out-push the pull; the second is "LANDING T-45.0s  12.3 m/s". Null without a landing on this airless body.
    /// </summary>
    public static (string Main, string Detail)? SuicideBurnLines(in FlightHudSnapshot snapshot)
    {
        if (snapshot.SuicideBurn is not { } burn)
            return null;
        var main = burn.Insufficient ? Txt.Get("#PERI_hudt_burn_under") : burn.Late || burn.SecondsUntilStart <= 0.0 ? Txt.Get("#PERI_hudt_burn_now") : Txt.Get("#PERI_hudt_burn_in", FormatDuration(burn.SecondsUntilStart));
        var detail = snapshot.LandingSeconds is { } seconds
            ? Txt.Get("#PERI_hudt_landing_t", FormatDuration(seconds), FormatSpeed(burn.ImpactSpeed))
            : Txt.Get("#PERI_hudt_landing", FormatSpeed(burn.ImpactSpeed));
        return (main, detail);
    }

    /// <summary>The target readout's three lines (Plan 416): the name with its kind, the distance with the speed relative to it and how fast it is closing, and the next closest approach.</summary>
    public readonly record struct TargetReadoutLines(string Name, string Detail, string? Approach, string? Launch = null, string? LaunchPlane = null, string? LaunchPhase = null);

    /// <summary>
    /// Plan 738: the launch lines of a landed craft with a vessel target in orbit. The headline is the countdown to the best launch ("LAUNCH IN 12m 40s", "LAUNCH NOW"; "(phase off 38°)" when no
    /// window within the horizon meets the phase), the plane line the site's offset from the target's plane now and the next northbound and southbound windows, the phase line the angle to the
    /// target now and the angle the assumed ascent needs (positive = target ahead). All of it is an approximation (<see cref="Orbit.PadRendezvous"/>, the ascent model is a hypothesis).
    /// </summary>
    public static (string Headline, string Plane, string Phase)? PadRendezvousLines(in FlightHudSnapshot snapshot)
    {
        if (snapshot.PadRendezvous is not { } r)
            return null;
        var now = snapshot.PadRendezvousUniversalTime;
        static string Deg(double radians) => (radians * 180.0 / System.Math.PI).ToString("+0;-0;0", Inv) + "°";
        string Headline;
        if (r.Best is not { } best)
            Headline = r.InPlane ? Txt.Get("#PERI_hudt_pad_no_match") : Txt.Get("#PERI_hudt_pad_no_window");
        else
        {
            var wait = best.UniversalTime - now;
            Headline = wait < 1.0 ? Txt.Get("#PERI_hudt_pad_now") : Txt.Get("#PERI_hudt_pad_in", FormatSpan(wait));
            if (!r.BestMeetsPhase)
                Headline += "  " + Txt.Get("#PERI_hudt_pad_phase_off", System.Math.Abs(best.PhaseErrorRadians * 180.0 / System.Math.PI).ToString("F0", Inv));
        }
        string Window(string tag, PadRendezvous.Window? w) => w is { } x ? tag + " " + (x.UniversalTime - now < 1.0 ? Txt.Get("#PERI_hudt_pad_win_now") : FormatSpan(x.UniversalTime - now)) : "";
        var plane = r.InPlane
            ? Txt.Get("#PERI_hudt_pad_in_plane", Deg(r.PlaneOffsetRadians))
            : string.Join("   ", new[] { Txt.Get("#PERI_hudt_pad_plane", Deg(r.PlaneOffsetRadians)), Window("N", r.NextNorthbound), Window("S", r.NextSouthbound) }.Where(s => s.Length > 0));
        // Within 5 degrees of the needed angle the readout shows a decimal, so the last stretch of the countdown is seen moving (plan 1489).
        var gap = System.Math.Abs(OrbitalMath.WrapPi(r.PhaseNowRadians - r.PhaseNeededRadians));
        static string Deg1(double radians) => (radians * 180.0 / System.Math.PI).ToString("+0.0;-0.0;0.0", Inv) + "°";
        var phase = gap < 5.0 * System.Math.PI / 180.0
            ? Txt.Get("#PERI_hudt_pad_phase", Deg1(r.PhaseNowRadians), Deg1(r.PhaseNeededRadians))
            : Txt.Get("#PERI_hudt_pad_phase", Deg(r.PhaseNowRadians), Deg(r.PhaseNeededRadians));
        return (Headline, plane, phase);
    }

    /// <summary>
    /// Plan 416: the target on the HUD. Null without a target. "TARGET  Name" (a body reads "TARGET  Name (body)"), "12.4 km   rel 123 m/s   closing 120 m/s" (opening shows "opening"), and, with a
    /// closest approach ahead, "CLOSEST 8.3 km in 12m 03s".
    /// </summary>
    public static TargetReadoutLines? TargetReadout(in FlightHudSnapshot snapshot)
    {
        if (snapshot.TargetKind == TargetKind.None || snapshot.TargetName is not { } name)
            return null;
        var title = Txt.Get(snapshot.TargetKind == TargetKind.Body ? "#PERI_hudt_tgt_title_body" : snapshot.TargetKind == TargetKind.Waypoint ? "#PERI_hudt_tgt_title_waypoint" : "#PERI_hudt_tgt_title", name);
        var parts = new List<string>();
        if (snapshot.TargetDistanceMetres is { } distance)
            parts.Add(FlightToolText.Distance(distance));
        if (snapshot.TargetRelativeSpeedMetresPerSecond is { } relative)
            parts.Add(Txt.Get("#PERI_hudt_tgt_rel", FormatSpeed(relative)));
        if (snapshot.TargetClosingSpeedMetresPerSecond is { } closing && System.Math.Abs(closing) >= 0.05)
            parts.Add(Txt.Get(closing >= 0 ? "#PERI_hudt_tgt_closing" : "#PERI_hudt_tgt_opening", FormatSpeed(System.Math.Abs(closing))));
        string? approach = null;
        if (snapshot.TargetKind == TargetKind.Waypoint)
            approach = WaypointRangeText(snapshot.TargetWaypointSurfaceMetres, snapshot.TargetWaypointRangeMetres);
        else if (snapshot.TargetClosestApproachMetres is { } ca && snapshot.TargetClosestApproachSeconds is { } seconds)
            approach = Txt.Get("#PERI_hudt_tgt_closest", FlightToolText.Distance(ca), FormatSpan(seconds));
        var pad = PadRendezvousLines(snapshot);
        if (pad is not null)
        {
            // Landed, the relative speed is the body's turning and the closest approach is of a track on the ground: only the distance is of use beside the launch lines.
            parts = parts.Take(1).ToList();
            approach = null;
        }
        return new TargetReadoutLines(title, string.Join("   ", parts), approach, pad?.Headline, pad?.Plane, pad?.Phase);
    }

    /// <summary>
    /// Plan 484: the line under a waypoint target: how far the vessel is from the contract's range, or that it is inside it ("RANGE 500 m  inside" / "RANGE 500 m  1.2 km to go"). Null when the vessel is not over
    /// the waypoint's body.
    /// </summary>
    public static string? WaypointRangeText(double? surfaceMetres, double? rangeMetres)
    {
        if (surfaceMetres is not { } surface || rangeMetres is not { } range)
            return null;
        return surface <= range
            ? Txt.Get("#PERI_hudt_tgt_inside", FlightToolText.Distance(range))
            : Txt.Get("#PERI_hudt_tgt_to_go", FlightToolText.Distance(range), FlightToolText.Distance(surface - range));
    }

    /// <summary>
    /// Plan 386: where the suicide burn's tick sits on the navball's burn arc (the arc fills as a burn nears: <see cref="BurnInfo.TimerArcFraction"/>, 0 a minute out, 1 at the start),
    /// or null when there is no burn or it is more than a minute off.
    /// </summary>
    public static double? SuicideBurnTickFraction(in FlightHudSnapshot snapshot)
    {
        if (snapshot.SuicideBurn is not { Insufficient: false } burn)
            return null;
        if (burn.SecondsUntilStart > BurnInfo.ArcApproachSeconds)
            return null;
        return BurnInfo.TimerArcFraction(false, burn.SecondsUntilStart, null, null);
    }

    /// <summary>Plan 343: the biome row under the coordinates, the localized biome name (or the facility the craft touches), "-" over a body with no biome map.</summary>
    public static string BiomeValue(in FlightHudSnapshot snapshot) =>
        string.IsNullOrEmpty(snapshot.BiomeDisplayName) ? "\u2014" : snapshot.BiomeDisplayName!;

    /// <summary>The craft's total delta-v: "3420 m/s" (<see cref="FormatStageDeltaV"/>'s unit rule), or an em dash when there is none.</summary>
    public static string TotalDeltaVValue(double metresPerSecond) => metresPerSecond > 0 ? FormatStageDeltaV(metresPerSecond) : "—";

    /// <summary>The one-line total delta-v the Unity stack shows, "Σ 3420 m/s"; empty when there is none (the head adds its own "vac" suffix).</summary>
    public static string TotalDeltaVLine(double metresPerSecond) => metresPerSecond > 0 ? "Σ " + FormatStageDeltaV(metresPerSecond) : "";

    /// <summary>A stage's delta-v: "1724 m/s", or "12.3 km/s" from 10,000 m/s up.</summary>
    public static string FormatStageDeltaV(double metresPerSecond) =>
        metresPerSecond >= 10000
            ? string.Format(Inv, "{0:0.0} km/s", metresPerSecond / 1000)
            : string.Format(Inv, "{0:0} m/s", metresPerSecond);

    /// <summary>How a stability-assist hold button is drawn.</summary>
    public enum HoldButtonState
    {
        /// <summary>The armed mode.</summary>
        Active,
        /// <summary>Available.</summary>
        Idle,
        /// <summary>Not available right now (assist off, or no direction to hold); still clickable.</summary>
        Greyed,
        /// <summary>Reserved: no target vessel or manoeuvre node yet. Not clickable.</summary>
        Unavailable,
    }

    /// <summary>
    /// The state of one hold button, the rule of the Unity selector panel: dim when assist is off (except the armed mode), directional
    /// modes dim when no direction is available, target modes need a target, the manoeuvre mode needs a node; those two are then not clickable.
    /// </summary>
    public static HoldButtonState HoldButton(StabilityHoldMode mode, in FlightHudSnapshot snapshot)
    {
        var active = mode == snapshot.ActiveHoldMode;
        if (!snapshot.SasAvailable)
            return HoldButtonState.Unavailable;
        if (snapshot.SasModesLimited && !SasModeLevels.Allows(snapshot.SasServiceLevel, mode))
            return HoldButtonState.Unavailable;  // plan 1457: the craft's service level does not open this mode
        var isTarget = mode == StabilityHoldMode.Target || mode == StabilityHoldMode.AntiTarget;
        var isDirectional = mode != StabilityHoldMode.Current && (mode < StabilityHoldMode.Target || mode == StabilityHoldMode.Up);
        var reserved = (mode == StabilityHoldMode.Manoeuvre && snapshot.ManoeuvreNodeCount <= 0)
                       || (isTarget && !snapshot.TargetDistanceMetres.HasValue);
        if (reserved)
            return HoldButtonState.Unavailable;
        var greyed = (!snapshot.StabilityAssistEnabled && !active) || (isDirectional && !snapshot.DirectionalHoldAvailable);
        if (greyed)
            return HoldButtonState.Greyed;
        return active ? HoldButtonState.Active : HoldButtonState.Idle;
    }

    /// <summary>
    /// Plan 831: the name of a navball marker (hover text of the marker and, with "hold " in front, of its button). Prograde and retrograde name the speed frame the ball shows:
    /// "Prograde (target)" in the target view, "(surface)" and "(orbit)" in the others.
    /// </summary>
    public static string NavMarkerName(string baseName, FlightViewMode view)
    {
        if (baseName != Periapsis.Data.Localization.OwnText.Get("#PERI_nav_prograde") && baseName != Periapsis.Data.Localization.OwnText.Get("#PERI_nav_retrograde"))
            return baseName;
        return view switch
        {
            FlightViewMode.Docking => Periapsis.Data.Localization.OwnText.Get("#PERI_nav_frame_target", baseName),
            FlightViewMode.Surface or FlightViewMode.Rover => Periapsis.Data.Localization.OwnText.Get("#PERI_nav_frame_surface", baseName),
            FlightViewMode.Orbit => Periapsis.Data.Localization.OwnText.Get("#PERI_nav_frame_orbit", baseName),
            _ => baseName,
        };
    }

    /// <summary>The state word of the SAS and RCS indicators (plan 279): "ON" or "OFF". The caption is the indicator's own ("SAS", "RCS").</summary>
    public static string ToggleStateText(bool on) => Txt.Get(on ? "#PERI_hudt_on" : "#PERI_hudt_off");

    // ---- flight messages (plan 268): the texts of the short on-screen messages ----

    /// <summary>How long a flight message stays on screen, in seconds, before it fades.</summary>
    public const double MessageSeconds = 2.0;

    /// <summary>The message after the gear key is refused: "Gear: no landing legs".</summary>
    public static string GearMessage(string result) => Txt.Get("#PERI_hudt_gear", result);

    /// <summary>The message after an impact destroyed parts: "Impact 12.5 m/s: Mk1 Pod destroyed" (the sim's own list text after the speed).</summary>
    public static string ImpactMessage(double speedMetresPerSecond, string destroyedText) =>
        Txt.Get("#PERI_hudt_impact", Rounded(speedMetresPerSecond, 1).ToString("F1", Inv), destroyedText);

    /// <summary>The message when people are lost with their part or vessel: "Crew lost: A, B".</summary>
    public static string CrewLostMessage(System.Collections.Generic.IEnumerable<string> names) => Txt.Get("#PERI_hudt_crew_lost", string.Join(", ", names));

    /// <summary>The message after a quicksave that failed.</summary>
    public static string QuicksaveFailedMessage(string error) => Txt.Get("#PERI_hudt_qs_failed", error);

    /// <summary>The message after a quicksave.</summary>
    public static string QuicksavedMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_quicksaved");

    /// <summary>The message after a quickload that has no save to load.</summary>
    public static string NoQuicksaveMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_no_quicksave");

    /// <summary>The message shown after a quickload has reloaded the scene.</summary>
    public static string QuickloadedMessage => Txt.Get("#PERI_hudt_quickloaded");

    /// <summary>The message shown after a named save point was loaded.</summary>
    public static string LoadedMessage => Txt.Get("#PERI_hudt_loaded");
}
