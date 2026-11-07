// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Data.Settings;

namespace Periapsis.Sim.Presentation;

/// <summary>An engine part's sounds and whether it is a solid motor (it burns at full power whatever the throttle says).</summary>
public sealed record EngineSoundSource(PartSoundSpec Spec, bool IsSolid)
{
    /// <summary>The sounds of an engine part, or null when the part is not an engine or has no sound.</summary>
    public static EngineSoundSource? From(PartDefinition? definition)
    {
        if (definition is null || !ExhaustRules.HasEngineModule(definition))
            return null;
        var spec = PartSoundData.TryParse(definition);
        return spec is null ? null : new EngineSoundSource(spec, ExhaustRules.StyleOf(definition) == PlumeStyle.Solid);
    }
}

/// <summary>The sounds of an RCS part (plan 399: <c>ModuleRCS</c> and <c>ModuleRCSFX</c> name a running group like an engine does), driven by the thrusters' duty.</summary>
public static class RcsSoundSource
{
    /// <summary>The sounds of an RCS part, or null when the part has no RCS module or no running sound.</summary>
    public static EngineSoundSource? From(PartDefinition? definition)
    {
        if (definition is null)
            return null;
        var hasRcs = false;
        foreach (var module in definition.SourceNode.Nodes)
        {
            var name = module.GetValues("name");
            if (module.Name == "MODULE" && name.Count > 0 && name[0].Trim().StartsWith("ModuleRCS", StringComparison.Ordinal))
                hasRcs = true;
        }
        if (!hasRcs)
            return null;
        var spec = PartSoundData.TryParse(definition);
        return spec is not null && spec.HasEngineLoop ? new EngineSoundSource(spec, false) : null;
    }
}

/// <summary>One engine's inputs for a frame. <paramref name="Key"/> is stable for the part (its instance id).</summary>
/// <param name="DistanceMetres">How far the engine is from the listener's own vessel; 0 for the controlled vessel's parts, whose distance the head's player applies itself (plan 399).</param>
/// <param name="Remote">True for a part of another vessel: the director applies <see cref="SoundRules.DistanceGain"/> and the head's player does not attenuate.</param>
public readonly record struct EngineSoundInput(string Key, EngineSoundSource Source, bool Running, double Throttle, double DistanceMetres = 0.0, bool Remote = false, bool Secondary = false);

/// <summary>One parachute's state for a frame (plan 399); its sounds come from the part's legacy <c>deploy</c> and <c>activate</c> keys.</summary>
public readonly record struct ChuteSoundInput(string Key, PartSoundSpec Spec, Periapsis.Sim.Craft.ParachutePhase Phase, double DistanceMetres = 0.0, bool Remote = false);

/// <summary>
/// A sound that plays continuously while it is in the frame: its player keeps playing it at this level and stops when the key is no longer listed. The volume is
/// final (after the air and the player's volume settings); <see cref="PartKey"/> is the part it comes from (null for the air).
/// </summary>
public sealed record SoundLoop(string Key, string Clip, SoundCategory Category, double Volume, double Pitch, string? PartKey, double? MaxVolumeDistance, bool Remote = false);

/// <summary>A sound that plays once, started this frame. The volume is final.</summary>
public sealed record SoundShot(string Clip, SoundCategory Category, double Volume, double Pitch, string? PartKey, bool Remote = false);

/// <summary>Everything to play this frame: the loops that should be running and the one-shots that start now.</summary>
public sealed class SoundFrame
{
    public List<SoundLoop> Loops { get; } = new();
    public List<SoundShot> Shots { get; } = new();
}

/// <summary>
/// Turns the flight's state into sound (plan 315): which loops run at what volume and pitch, and which one-shots start this frame. Shared by the Unity and Godot
/// heads (each only maps a <see cref="SoundLoop"/> or <see cref="SoundShot"/> to its own player), so the two cannot drift. Holds the previous frame's engine
/// states and the last staging count to find the events; give it one frame at a time, in order. No engine types.
/// </summary>
/// <remarks>
/// Events: an engine that starts burning plays its engage voices; one that stops while the throttle is still up flamed out (flameout voices); one that stops with
/// the throttle down was shut down (disengage voices). A part that disappears (it was staged away) plays nothing. A staging that fired a decoupler plays
/// <see cref="SoundRules.StagingClip"/> once. The first frame only records state, so loading a flight in progress is silent.
/// </remarks>
public sealed class FlightSoundDirector
{
    private readonly Dictionary<string, bool> _running = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Periapsis.Sim.Craft.ParachutePhase> _chutes = new(StringComparer.Ordinal);
    private bool _wasCrashed;
    private int _lastStagingSerial;
    private bool _primed;

    /// <summary>The player's volume settings (master, effects, interface).</summary>
    public SoundSettings Mix { get; set; } = SoundSettings.CreateDefault();

    /// <summary>
    /// One frame. <paramref name="airspeedMetresPerSecond"/> is the speed through the air, <paramref name="stagingSerial"/> the count of stagings so far (it only
    /// ever rises), <paramref name="decouplersFired"/> how many decouplers the latest staging cut.
    /// </summary>
    public SoundFrame Step(
        IReadOnlyList<EngineSoundInput> engines, double ambientPressureAtm, double airspeedMetresPerSecond, int stagingSerial, int decouplersFired,
        IReadOnlyList<ChuteSoundInput>? chutes = null, bool crashed = false)
    {
        var frame = new SoundFrame();
        var effects = SoundRules.Gain(Mix, SoundCategory.Effects);
        var air = SoundRules.AirGain(ambientPressureAtm, Mix.VacuumEngineGain);

        _seen.Clear();
        var engineLoops = new List<SoundLoop>();
        var engineShots = new List<SoundShot>();
        foreach (var engine in engines)
        {
            _seen.Add(engine.Key);
            var reach = engine.Remote ? SoundRules.DistanceGain(engine.DistanceMetres) : 1.0;
            if (reach <= 0.0)
            {
                _running[engine.Key] = engine.Running;
                continue;
            }
            var power = SoundRules.EnginePower(engine.Running, engine.Source.IsSolid, engine.Throttle);
            var voices = engine.Source.Spec.Voices;
            for (var i = 0; i < voices.Count; i++)
            {
                var voice = voices[i];
                if (!voice.Loop || !PartSoundSpec.IsLoopRole(voice.Role) || !engine.Running)
                    continue;
                if (voice.Mode >= 0 && voice.Mode != (engine.Secondary ? 1 : 0))
                    continue; // plan 1552: the other mode of a dual-mode engine is not the one burning
                var level = SoundRules.EngineLoop(voice, power);
                var volume = level.Volume * air * effects * reach;
                if (volume <= 0.0)
                    continue;
                engineLoops.Add(new SoundLoop(engine.Key + "/" + i, voice.Clip, SoundCategory.Effects, volume, level.Pitch, engine.Key, voice.MaxVolumeDistance, engine.Remote));
            }

            if (_primed && _running.TryGetValue(engine.Key, out var before) && before != engine.Running)
            {
                var role = engine.Running ? SoundRole.Engage : engine.Throttle > SoundRules.ThrottleUpThreshold ? SoundRole.Flameout : SoundRole.Disengage;
                foreach (var voice in engine.Source.Spec.OfRole(role).Where(v => v.Mode < 0 || v.Mode == (engine.Secondary ? 1 : 0)))
                {
                    var level = SoundRules.EngineLoop(voice, 1.0);
                    var volume = level.Volume * air * effects * reach;
                    if (volume > 0.0)
                        engineShots.Add(new SoundShot(voice.Clip, SoundCategory.Effects, volume, level.Pitch, engine.Key, engine.Remote));
                }
            }
            _running[engine.Key] = engine.Running;
        }
        // Plan 434: engines that burn together add up (a Kerbal X's seven first-stage engines were 17 dB above one engine); each loop gets 1/sqrt(count).
        var ensemble = SoundRules.EnsembleGain(engineLoops.Count) * SoundRules.EngineTrim;
        foreach (var l in engineLoops)
            frame.Loops.Add(l with { Volume = l.Volume * ensemble });
        foreach (var s in engineShots)
            frame.Shots.Add(s with { Volume = s.Volume * ensemble });
        // Forget parts that are gone, so a part that returns is read as new.
        if (_running.Count > _seen.Count)
        {
            var gone = new List<string>();
            foreach (var key in _running.Keys)
                if (!_seen.Contains(key))
                    gone.Add(key);
            foreach (var key in gone)
                _running.Remove(key);
        }

        StepChutes(frame, chutes, air, effects);

        var wind = SoundRules.Wind(airspeedMetresPerSecond, ambientPressureAtm);
        if (wind.Volume * effects > 0.0)
            frame.Loops.Add(new SoundLoop("air", SoundRules.WindClip, SoundCategory.Effects, wind.Volume * effects, wind.Pitch, null, null));

        if (_primed && stagingSerial > _lastStagingSerial && decouplersFired > 0 && effects > 0.0)
            frame.Shots.Add(new SoundShot(SoundRules.StagingClip, SoundCategory.Effects, effects, 1.0, null));
        if (_primed && crashed && !_wasCrashed && effects > 0.0)
            frame.Shots.Add(new SoundShot(SoundRules.CrashClip, SoundCategory.Effects, effects, 1.0, null));
        _wasCrashed = crashed;
        _lastStagingSerial = stagingSerial;
        _primed = true;
        return frame;
    }

    /// <summary>A chute that goes to its first opening plays its <c>deploy</c> voices, one that opens fully its <c>activate</c> voices (plan 399; the first frame only records).</summary>
    private void StepChutes(SoundFrame frame, IReadOnlyList<ChuteSoundInput>? chutes, double air, double effects)
    {
        if (chutes is null)
        {
            _chutes.Clear();
            return;
        }
        foreach (var chute in chutes)
        {
            if (_primed && _chutes.TryGetValue(chute.Key, out var before) && before != chute.Phase)
            {
                var role = chute.Phase switch
                {
                    Periapsis.Sim.Craft.ParachutePhase.SemiDeploying => (SoundRole?)SoundRole.Deploy,
                    Periapsis.Sim.Craft.ParachutePhase.Deploying => SoundRole.Activate,
                    _ => null,
                };
                var reach = chute.Remote ? SoundRules.DistanceGain(chute.DistanceMetres) : 1.0;
                if (role is { } r)
                {
                    foreach (var voice in chute.Spec.OfRole(r))
                    {
                        var volume = air * effects * reach;
                        if (volume > 0.0)
                            frame.Shots.Add(new SoundShot(voice.Clip, SoundCategory.Effects, volume, 1.0, chute.Key, chute.Remote));
                    }
                }
            }
            _chutes[chute.Key] = chute.Phase;
        }
    }

    /// <summary>
    /// A sound the game plays by name once (plan 452: a repair with a kit plays the kit's <c>repair1</c> or <c>repair2</c>), at the effects slider's level like the staging clip (no engine trim: that
    /// is for the engine loops, plan 434), with the voice's own volume and pitch. Null when the level is zero.
    /// </summary>
    public SoundShot? EffectShot(Periapsis.Data.Parts.SoundVoice voice)
    {
        var level = SoundRules.EngineLoop(voice, 1.0);
        var volume = level.Volume * SoundRules.Gain(Mix, SoundCategory.Effects);
        return volume > 0.0 ? new SoundShot(voice.Clip, SoundCategory.Effects, volume, level.Pitch, null) : null;
    }

    private readonly Random _dockingRandom = new();

    /// <summary>
    /// Plan 1459: the shot of a docking port latching (one of <c>couple1</c> to <c>couple8</c> at random) or letting go (<see cref="DockingSoundRules.UndockClip"/>), at the effects slider's
    /// level, played at <paramref name="partKey"/>'s node when the head has one. <paramref name="random"/> is for a seeded pick; null uses the director's own. Null when that level is zero.
    /// </summary>
    public SoundShot? DockingShot(DockingSoundKind kind, string? partKey = null, Random? random = null)
    {
        var volume = SoundRules.Gain(Mix, SoundCategory.Effects);
        return volume > 0.0 ? new SoundShot(DockingSoundRules.ClipFor(kind, random ?? _dockingRandom), SoundCategory.Effects, volume, 1.0, partKey) : null;
    }

    /// <summary>Plan 480: the boom of a destroyed piece (<see cref="ExplosionRules.BoomClip"/> at its scale's volume and pitch) at the effects slider's level; null when that is silent.</summary>
    public SoundShot? ExplosionShot(double scale, int variant)
    {
        var volume = ExplosionRules.BoomVolume(scale) * SoundRules.Gain(Mix, SoundCategory.Effects);
        return volume > 0.0 ? new SoundShot(ExplosionRules.BoomClip(scale, variant), SoundCategory.Effects, volume, ExplosionRules.BoomPitch(scale), null) : null;
    }

    /// <summary>A button click, final volume (the interface slider times the master).</summary>
    public SoundShot UiClick() => new(SoundRules.UiClickClip, SoundCategory.Ui, SoundRules.Gain(Mix, SoundCategory.Ui), 1.0, null);

    /// <summary>Plan 1391: the alarm clock's sound (a clip under <c>Squad/Alarms/Sounds</c>), at the interface volume.</summary>
    public SoundShot AlarmShot(string clip) => new(clip, SoundCategory.Ui, SoundRules.Gain(Mix, SoundCategory.Ui), 1.0, null);

    /// <summary>Forgets every engine state and the staging count (a new flight): the next frame only records state.</summary>
    public void Reset()
    {
        _running.Clear();
        _chutes.Clear();
        _wasCrashed = false;
        _lastStagingSerial = 0;
        _primed = false;
    }
}
