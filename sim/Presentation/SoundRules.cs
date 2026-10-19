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
    /// <summary>Share of an engine's loudness that still reaches the listener in vacuum (through the structure). Project choice.</summary>
    public const double VacuumGain = 0.1;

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

    /// <summary>
    /// How much of an engine's sound at the source reaches the listener <paramref name="distanceMetres"/> away: 1 within <see cref="RemoteUnitMetres"/>, then the
    /// inverse-distance law, and 0 beyond <see cref="RemoteRangeMetres"/> (a vessel that far is not played). Project choice (plan 399).
    /// </summary>
    public static double DistanceGain(double distanceMetres)
    {
        if (double.IsNaN(distanceMetres) || distanceMetres < 0.0)
            return 1.0;
        if (distanceMetres > RemoteRangeMetres)
            return 0.0;
        return distanceMetres <= RemoteUnitMetres ? 1.0 : RemoteUnitMetres / distanceMetres;
    }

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
                return span <= 1e-12 ? b.Y : a.Y + (b.Y - a.Y) * ((x - a.X) / span);
            }
        }
        return points[points.Count - 1].Y;
    }

    /// <summary>The engine's power the loops follow: nothing when it is not burning, full for a solid motor (it cannot be throttled), the throttle otherwise (the plume's rule).</summary>
    public static double EnginePower(bool running, bool isSolid, double throttle) =>
        !running ? 0.0 : isSolid ? 1.0 : SysMath.Clamp(throttle, 0.0, 1.0);

    /// <summary>
    /// How much of a sound survives the air around the listener: <see cref="VacuumGain"/> in vacuum rising with the square root of the pressure to 1 at one
    /// atmosphere and above. Project choice.
    /// </summary>
    public static double AirGain(double ambientPressureAtm)
    {
        var p = double.IsNaN(ambientPressureAtm) ? 0.0 : SysMath.Clamp(ambientPressureAtm, 0.0, 1.0);
        return VacuumGain + (1.0 - VacuumGain) * SysMath.Sqrt(p);
    }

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
