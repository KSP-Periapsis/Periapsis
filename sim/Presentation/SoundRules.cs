// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Data.Settings;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>A voice's loudness (0 and up, 1 is the clip's own level) and pitch (1 is the clip's own speed) before the player's volume settings.</summary>
public readonly record struct VoiceLevel(double Volume, double Pitch);

/// <summary>Which volume slider a sound belongs to (the master slider scales both).</summary>
public enum SoundCategory
{
    /// <summary>Engines, wind, staging: the effects slider.</summary>
    Effects,
    /// <summary>Button clicks: the UI slider.</summary>
    Ui,
    /// <summary>The hub and editor tracks: the music slider (plan 399).</summary>
    Music,
}

/// <summary>
/// The shared sound rules (plan 315): pure functions from the engine's power, the air and the settings to what each voice plays at, so the Unity and Godot
/// heads cannot drift. The control curves of an <c>EFFECTS</c> node are read as <c>docs/29</c> section 2.4 gives them (a 0..1 input, piecewise linear: the
/// data does not say whether the original interpolates linearly, section 8 question 3). Everything marked "project choice" is ours, not a reading of the data.
/// No engine types.
/// </summary>
public static class SoundRules
{
    /// <summary>
    /// Share of an engine's loudness that still reaches the listener in vacuum. 1 = no cut: the original does not lower engine volume in vacuum (plan 1555, owner
    /// 2026-11-07; before it a project choice of 0.1). The player can set it in the settings file (<see cref="SoundSettings.VacuumEngineGain"/>); the low-pass of
    /// <see cref="VacuumCutoffHz"/> still dulls it.
    /// </summary>
    public const double VacuumGain = SoundSettings.DefaultVacuumEngineGain;

    /// <summary>Dynamic pressure, pascals, at which the wind is at full loudness. Project choice: about the peak of a fast ascent.</summary>
    public const double FullWindDynamicPressurePascals = 20000.0;

    /// <summary>Sea-level air density the wind rule scales the pressure by, kg per cubic metre (the air at one atmosphere). Project choice (temperature is ignored).</summary>
    public const double SeaLevelDensity = 1.225;

    /// <summary>Wind pitch at no wind and at full wind. Project choice.</summary>
    public const double WindPitchMin = 0.8, WindPitchMax = 1.2;

    /// <summary>The clip a staging that fires a decoupler plays (a bare clip name; the loose copy and the embedded one are both PCM). Project choice.</summary>
    public const string StagingClip = "sound_decoupler_fire";

    /// <summary>The clip of the ambient air loop (an embedded PCM16 clip). Project choice.</summary>
    public const string WindClip = "sound_wind_constant_gusts";

    /// <summary>The clip of a button click (a loose clip in <c>Squad/Sounds</c>). Project choice.</summary>
    public const string UiClickClip = "Squad/Sounds/sound_click_tick";

    /// <summary>The clip played once when a vessel is destroyed. Project choice (plan 399).</summary>
    public const string CrashClip = "sound_explosion_high";

    /// <summary>Distance, metres, within which another vessel's engine is at full level; farther it falls as 1/distance. Project choice (plan 399).</summary>
    public const double RemoteUnitMetres = 40.0;

    /// <summary>Distance, metres, beyond which another vessel's engine is not played at all. Project choice (plan 399): about the edge of where a rocket is still a speck.</summary>
    public const double RemoteRangeMetres = 5000.0;

    /// <summary>The hub's track and the editor's loop (embedded clips; plan 399, project choices: the original's space-centre ambience is not what these play).</summary>
    public const string HubMusicClip = "KSP_MissionControlMusic", EditorMusicClip = "editorLoop01";

    /// <summary>Where the player is, as far as the background ambience goes (plan 504).</summary>
    public enum AmbienceContext
    {
        /// <summary>No ambience (a flight in the air, a menu).</summary>
        None,
        /// <summary>The space centre hub.</summary>
        Hub,
        /// <summary>The vehicle assembly editor.</summary>
        Vab,
        /// <summary>The spaceplane hangar editor.</summary>
        Sph,
        /// <summary>A flight in vacuum.</summary>
        Space,
        /// <summary>The start menu (plan 617).</summary>
        Menu,
    }

    /// <summary>The install's four space ambience clips, in the order a flight in vacuum takes them (plan 617; embedded clip names, <c>docs/08</c> section 2.2.9).</summary>
    public static readonly string[] SpaceAmbienceClips = { "KSP_SpaceAmbience01", "KSP_SpaceAmbience02", "KSP_SpaceAmbience03", "KSP_SpaceAmbience04" };

    /// <summary>The space ambience clip for the <paramref name="variant"/>th flight in vacuum (wraps; negative counts wrap too). Project choice (plan 617): each flight takes the next.</summary>
    public static string SpaceAmbienceClip(int variant) => SpaceAmbienceClips[((variant % SpaceAmbienceClips.Length) + SpaceAmbienceClips.Length) % SpaceAmbienceClips.Length];

    /// <summary>Sun elevation, degrees at the space centre's pad, below which the hub plays the night bed instead of the day bed (plan 617; the horizon, project choice).</summary>
    public const double NightSunElevationDegrees = 0.0;

    /// <summary>True when the sun at the hub is below <see cref="NightSunElevationDegrees"/> (NaN counts as day).</summary>
    public static bool IsNightAtHub(double sunElevationDegrees) => sunElevationDegrees < NightSunElevationDegrees;

    /// <summary>
    /// The install's own ambience clip (a bare embedded clip name) for <paramref name="context"/>, or null for none (plan 504). The names are the install's
    /// (<c>docs/08</c> section 2.2.9 decodes them); which one plays where is a project choice: the original's own mapping is not in the data. The hub plays the day
    /// track by day and the night track by night.
    /// </summary>
    public static string? AmbienceClip(AmbienceContext context, bool night = false, int spaceVariant = 0) => context switch
    {
        AmbienceContext.Hub => night ? "KSP_SpaceCenterAmbienceNight" : "KSP_SpaceCenterAmbienceDay",
        AmbienceContext.Vab => "KSP_VABAmbience",
        AmbienceContext.Sph => "KSP_SPHAmbience",
        AmbienceContext.Space => SpaceAmbienceClip(spaceVariant),
        AmbienceContext.Menu => "KSP_MenuAmbience",
        _ => null,
    };

    /// <summary>Ambient pressure, atmospheres, below which a flight counts as in vacuum for the ambience and the Doppler shift. Project choice.</summary>
    public const double VacuumPressureAtm = 1e-3;

    /// <summary>The ambience of a flight: the space track in vacuum, none in the air (the wind plays there). Project choice (plan 504).</summary>
    public static AmbienceContext FlightAmbience(double ambientPressureAtm) => ambientPressureAtm < VacuumPressureAtm ? AmbienceContext.Space : AmbienceContext.None;

    /// <summary>Share of the music slider's level an ambience layer plays at. Project choice (plan 504): a bed under the music, not over it.</summary>
    public const double AmbienceLevel = 0.6;

    /// <summary>Speed of sound the Doppler shift uses, metres per second (air at sea level; project choice, plan 504).</summary>
    public const double SpeedOfSoundMetresPerSecond = 340.0;

    /// <summary>
    /// The pitch factor of a source whose distance to the listener changes at <paramref name="radialSpeedMetresPerSecond"/> (positive when it recedes):
    /// <c>c / (c + v)</c>, the shift of a source moving along the line to a still listener. The speed is limited to +-0.5 c so a teleport or an origin rebase never
    /// gives an absurd pitch (the factor stays in 0.667 to 2). No shift in vacuum (<paramref name="ambientPressureAtm"/> under <see cref="VacuumPressureAtm"/>: there is
    /// no air between the sound and the listener). Project choice (plan 504).
    /// </summary>
    public static double DopplerPitch(double radialSpeedMetresPerSecond, double ambientPressureAtm)
    {
        if (double.IsNaN(radialSpeedMetresPerSecond) || ambientPressureAtm < VacuumPressureAtm)
            return 1.0;
        var c = SpeedOfSoundMetresPerSecond;
        var v = SysMath.Clamp(radialSpeedMetresPerSecond, -0.5 * c, 0.5 * c);
        return c / (c + v);
    }

    /// <summary>
    /// How much of an engine's sound at the source reaches the listener <paramref name="distanceMetres"/> away: 1 within <see cref="RemoteUnitMetres"/>, then the
    /// inverse-distance law, and 0 beyond <see cref="RemoteRangeMetres"/> (a vessel that far is not played). Project choice (plan 399).
    /// </summary>
    public static double DistanceGain(double distanceMetres) => DistanceGain(distanceMetres, RemoteUnitMetres);

    /// <summary>
    /// <see cref="DistanceGain(double)"/> with the distance of full level given: never above 1. A head's own attenuation model must not do this instead: Godot's
    /// inverse-distance model boosts a source nearer than its unit size, and caps only the sum with the player's volume, so the volume sliders stopped working at
    /// close range (plan 434).
    /// </summary>
    public static double DistanceGain(double distanceMetres, double unitMetres)
    {
        if (double.IsNaN(distanceMetres) || distanceMetres < 0.0 || unitMetres <= 0.0)
            return 1.0;
        if (distanceMetres > RemoteRangeMetres)
            return 0.0;
        return distanceMetres <= unitMetres ? 1.0 : unitMetres / distanceMetres;
    }

    /// <summary>
    /// The gain each of <paramref name="engineLoops"/> burn loops plays at so that together they are as loud as a few engines, not as their sum: 1 for one loop, then
    /// <c>1 / sqrt(count)</c> (the power of incoherent sources adds, their amplitudes do not). A project choice (plan 434): the original's levels are not in the data,
    /// and its sources are attenuated by the engine-to-camera distance.
    /// </summary>
    public static double EnsembleGain(int engineLoops) => engineLoops <= 1 ? 1.0 : 1.0 / SysMath.Sqrt(engineLoops);

    /// <summary>
    /// Decibels every engine voice is trimmed by before the sliders. The stock clips are mastered near full scale; with the other fixes of plan 434 (no near-field
    /// boost, the ensemble gain, the limiter) a Kerbal X launch at master 50 % reads about -30 dBFS RMS on the effects bus at a chase camera (measured, see the plan),
    /// at about the level of the hub music at its default slider and 20 dB under the +1 dBFS RMS it had. Project choice [H]: the original's levels are not in the
    /// data; the owner compared them by ear (the original at 50 % master was quieter than this build at 5 %).
    /// </summary>
    public const double EngineTrimDb = -6.0;

    /// <summary>The linear form of <see cref="EngineTrimDb"/>.</summary>
    public static readonly double EngineTrim = SysMath.Pow(10.0, EngineTrimDb / 20.0);

    /// <summary>Throttle at or below which an engine counts as shut down by the player rather than flamed out. Same threshold as the plumes.</summary>
    public const double ThrottleUpThreshold = ExhaustRules.MinThrottle;

    /// <summary>
    /// A control curve at <paramref name="x"/> (clamped to the curve's range): no points give <paramref name="whenAbsent"/>, one point is a constant, more are
    /// linear between keys.
    /// </summary>
    public static double CurveValue(IReadOnlyList<SoundCurvePoint> points, double x, double whenAbsent)
    {
        if (points.Count == 0)
            return whenAbsent;
        if (points.Count == 1 || x <= points[0].X)
            return points[0].Y;
        for (var i = 1; i < points.Count; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            if (x <= b.X)
            {
                var span = b.X - a.X;
                if (span <= 1e-12)
                    return b.Y;
                var u = (x - a.X) / span;
                // Plan 1552: keys written with tangents (time value in out) are joined by the cubic Hermite a Unity animation curve is; an infinite tangent holds the value until the next key.
                if (a.OutTangent is { } m0 && b.InTangent is { } m1)
                {
                    if (double.IsNaN(m0) || double.IsNaN(m1) || double.IsInfinity(m0) || double.IsInfinity(m1))
                        return u < 1.0 ? a.Y : b.Y;
                    var u2 = u * u;
                    var u3 = u2 * u;
                    return (2 * u3 - 3 * u2 + 1) * a.Y + (u3 - 2 * u2 + u) * m0 * span + (-2 * u3 + 3 * u2) * b.Y + (u3 - u2) * m1 * span;
                }
                return a.Y + (b.Y - a.Y) * u;
            }
        }
        return points[points.Count - 1].Y;
    }

    /// <summary>The engine's power the loops follow: nothing when it is not burning, full for a solid motor (it cannot be throttled), the throttle otherwise (the plume's rule).</summary>
    public static double EnginePower(bool running, bool isSolid, double throttle) =>
        !running ? 0.0 : isSolid ? 1.0 : SysMath.Clamp(throttle, 0.0, 1.0);

    /// <summary>
    /// How much of a sound survives the air around the listener: <see cref="VacuumGain"/> in vacuum rising with the square root of the pressure to 1 at one
    /// atmosphere and above (continuous in the pressure; with a vacuum gain of 1 it is 1 everywhere). Project choice.
    /// </summary>
    public static double AirGain(double ambientPressureAtm, double vacuumGain = VacuumGain)
    {
        var p = double.IsNaN(ambientPressureAtm) ? 0.0 : SysMath.Clamp(ambientPressureAtm, 0.0, 1.0);
        var v = SoundSettings.Clamp(vacuumGain, VacuumGain);
        return v + (1.0 - v) * SysMath.Sqrt(p);
    }

    /// <summary>Low-pass cutoff of the effects bus in vacuum, hertz: what reaches the listener there is dull (structure-borne). Project choice [H] (plan 620): the install holds no such value.</summary>
    public const double VacuumCutoffHz = 1500.0;

    /// <summary>Low-pass cutoff in air of at least one atmosphere, hertz: above the range the filter is heard in. Project choice [H] (plan 620).</summary>
    public const double OpenAirCutoffHz = 20000.0;

    /// <summary>Share of the cutoff that is left inside a cockpit (the hull muffles the high end), and the level change there in decibels. Project choice [H] (plan 620).</summary>
    public const double CockpitCutoffFactor = 0.4, CockpitGainDb = -6.0;

    /// <summary>
    /// The effects bus's low-pass cutoff for a listener in air of <paramref name="ambientPressureAtm"/>: <see cref="VacuumCutoffHz"/> in vacuum, rising on a log scale
    /// with the square root of the pressure (the same shape as <see cref="AirGain"/>) to <see cref="OpenAirCutoffHz"/> at one atmosphere; inside a cockpit it is
    /// <see cref="CockpitCutoffFactor"/> of that. Project choice [H] (plan 620).
    /// </summary>
    public static double ListenerCutoffHz(double ambientPressureAtm, bool inCockpit)
    {
        var p = double.IsNaN(ambientPressureAtm) ? 0.0 : SysMath.Clamp(ambientPressureAtm, 0.0, 1.0);
        var cutoff = VacuumCutoffHz * SysMath.Pow(OpenAirCutoffHz / VacuumCutoffHz, SysMath.Sqrt(p));
        return inCockpit ? cutoff * CockpitCutoffFactor : cutoff;
    }

    /// <summary>The effects bus's level change for the listener's place, decibels: 0 outside, <see cref="CockpitGainDb"/> inside a cockpit. Project choice [H] (plan 620).</summary>
    public static double ListenerGainDb(bool inCockpit) => inCockpit ? CockpitGainDb : 0.0;

    /// <summary>
    /// A burn loop's level at <paramref name="power"/> (0..1) before the air: an <c>EFFECTS</c> voice follows its own volume and pitch curves (1 where a key is
    /// absent); a legacy voice has no curves and follows the power (volume = power, pitch 1; project choice).
    /// </summary>
    public static VoiceLevel EngineLoop(SoundVoice voice, double power)
    {
        var x = SysMath.Clamp(power, 0.0, 1.0);
        if (!voice.FromEffects && voice.Volume.Count == 0)
            return new VoiceLevel(x, CurveValue(voice.Pitch, x, 1.0));
        return new VoiceLevel(SysMath.Max(0.0, CurveValue(voice.Volume, x, 1.0)), SysMath.Max(0.0, CurveValue(voice.Pitch, x, 1.0)));
    }

    /// <summary>
    /// The air rushing past: loudness grows with the square root of the dynamic pressure (<c>0.5 * density * v^2</c>, the density taken from the pressure at
    /// <see cref="SeaLevelDensity"/> per atmosphere), full at <see cref="FullWindDynamicPressurePascals"/>; pitch rises with it. Silent in vacuum. Project choice.
    /// </summary>
    public static VoiceLevel Wind(double airspeedMetresPerSecond, double ambientPressureAtm)
    {
        var p = double.IsNaN(ambientPressureAtm) ? 0.0 : SysMath.Clamp(ambientPressureAtm, 0.0, 1.0);
        var v = double.IsNaN(airspeedMetresPerSecond) || double.IsInfinity(airspeedMetresPerSecond) ? 0.0 : SysMath.Abs(airspeedMetresPerSecond);
        var q = 0.5 * SeaLevelDensity * p * v * v;
        var volume = SysMath.Clamp(SysMath.Sqrt(q / FullWindDynamicPressurePascals), 0.0, 1.0);
        return new VoiceLevel(volume, WindPitchMin + (WindPitchMax - WindPitchMin) * volume);
    }

    /// <summary>The volume a category plays at after the player's settings: master times the category slider.</summary>
    public static double Gain(SoundSettings settings, SoundCategory category) =>
        settings.Master * (category switch { SoundCategory.Ui => settings.Ui, SoundCategory.Music => settings.Music, _ => settings.Effects });
}
