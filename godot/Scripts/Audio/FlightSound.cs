// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Audio;
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>What one sound voice was doing after the last <see cref="FlightSound.Update"/> (the harness reads it).</summary>
public readonly record struct SoundVoiceState(string Key, string Clip, bool Positional, bool Playing, double Volume, double Pitch, bool Loop);

/// <summary>What a loop's player node holds right now (read from the node, not from the rule): the harness compares it with the rule's numbers.</summary>
public readonly record struct SoundPlayerReading(string Key, string Clip, bool Positional, bool Playing, double VolumeDb, double PitchScale, bool Stereo, bool Looping, double LengthSeconds);

/// <summary>
/// The Godot head's sound (plan 315): maps the shared <see cref="FlightSoundDirector"/>'s loops and one-shots onto <see cref="AudioStreamPlayer3D"/> (engines, at the
/// engine part's place, so they pan and fade with distance) and <see cref="AudioStreamPlayer"/> (the air, staging, button clicks). Which sound plays at what volume
/// and pitch is entirely the director's; this class loads clips from the install at runtime (<see cref="InstallAudioLoader"/>: nothing is cached on disk), keeps one
/// player per loop key and sets <c>VolumeDb</c> and <c>PitchScale</c> from the rule's numbers.
/// </summary>
/// <remarks>
/// Players live under this node, not under the part: a staging rebuilds the part nodes and a loop parented there would restart. The 3D ones follow their part's
/// position each frame. Godot's current <see cref="Camera3D"/> is the listener. A clip this build cannot decode (an embedded Vorbis clip, docs/08 section 2.2.7) is
/// logged once and plays nothing; the rules still list its voice, so the harness reads the same numbers either way.
/// </remarks>
public sealed partial class FlightSound : Node
{
    /// <summary>Distance, metres, over which an engine's sound falls by the inverse-distance rule (the 3D player's unit size). Project choice.</summary>
    public const double EngineUnitSize = 40.0;

    private sealed class LoopPlayer
    {
        public Node Player = null!;
        public bool Positional;
        public string Clip = "";
        public bool Playable;
    }

    private readonly InstallAudioLoader _loader;
    private readonly SettingsService? _settings;
    private readonly Action<string> _log;
    private readonly FlightSoundDirector _director = new();
    private readonly Dictionary<string, EngineSoundSource?> _sources = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Clip, bool Loop), AudioStreamWav?> _streams = new();
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LoopPlayer> _loops = new(StringComparer.Ordinal);
    private readonly List<EngineSoundInput> _engines = new();
    private readonly List<SoundVoiceState> _voices = new();
    private readonly Dictionary<string, Node3D> _partNodes = new(StringComparer.Ordinal);
    private int _shotCount;

    public FlightSound(string installRoot, SettingsService? settings, Action<string> log)
    {
        _loader = new InstallAudioLoader(installRoot);
        _settings = settings;
        _log = log;
        Name = "FlightSound";
    }

    /// <summary>The director (its <see cref="FlightSoundDirector.Mix"/> follows the settings each update).</summary>
    public FlightSoundDirector Director => _director;

    /// <summary>The voices of the last update: every loop that was listed, whether it plays, and the one-shots started in it.</summary>
    public IReadOnlyList<SoundVoiceState> Voices => _voices;

    /// <summary>What every live loop player holds (harness): the node's own volume, pitch and play state.</summary>
    public List<SoundPlayerReading> ReadPlayers()
    {
        var list = new List<SoundPlayerReading>();
        foreach (var (key, entry) in _loops)
        {
            if (!GodotObject.IsInstanceValid(entry.Player))
                continue;
            AudioStreamWav? stream = null;
            double volume = 0, pitch = 0;
            var playing = false;
            if (entry.Player is AudioStreamPlayer3D p3)
            {
                stream = p3.Stream as AudioStreamWav;
                volume = p3.VolumeDb;
                pitch = p3.PitchScale;
                playing = p3.Playing;
            }
            else if (entry.Player is AudioStreamPlayer p2)
            {
                stream = p2.Stream as AudioStreamWav;
                volume = p2.VolumeDb;
                pitch = p2.PitchScale;
                playing = p2.Playing;
            }
            var frames = stream is null ? 0 : stream.Data.Length / (stream.Stereo ? 4 : 2);
            list.Add(new SoundPlayerReading(key, entry.Clip, entry.Positional, playing, volume, pitch, stream?.Stereo ?? false,
                stream?.LoopMode == AudioStreamWav.LoopModeEnum.Forward, stream is null ? 0.0 : frames / (double)stream.MixRate));
        }
        return list;
    }

    /// <summary>One-shots started so far (harness).</summary>
    public int ShotsStarted => _shotCount;

    /// <summary>Loads and decodes every clip the sounds of a part list could play, so the first frame that needs one does not stall (the runtime load, not a cache).</summary>
    public void Preload(IEnumerable<string> clips)
    {
        foreach (var clip in clips)
            StreamFor(clip, loop: false);
    }

    /// <summary>
    /// One frame. <paramref name="silent"/> is true while the flight is paused or time-warped (every loop is stopped and nothing starts); the director is not stepped,
    /// so the first frame after it only records state.
    /// </summary>
    public void Update(RenderFrameSnapshot frame, VesselNodes vessel, DemoFreePlaySession session, bool silent)
    {
        _voices.Clear();
        _director.Mix = _settings?.Current.Sound ?? SoundSettings.CreateDefault();
        if (silent || frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
        {
            StopAll();
            _director.Reset(); // what changed while silent is not an event when the sound comes back
            return;
        }

        _engines.Clear();
        _partNodes.Clear();
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.PartInstanceId is not { } id)
                continue;
            if (!_sources.TryGetValue(part.PartName, out var source))
            {
                source = EngineSoundSource.From(vessel.PartDefinitionAt(i));
                _sources[part.PartName] = source;
            }
            if (source is null)
                continue;
            _engines.Add(new EngineSoundInput(id, source, part.EngineRunning, session.CurrentControls.Throttle));
            if (i < vessel.PartNodes.Count)
                _partNodes[id] = vessel.PartNodes[i];
        }

        var sound = _director.Step(_engines, session.PrimaryAmbientPressureAtm, frame.Vessels[0].AirspeedMetresPerSecond, session.StagingSerial, session.LastStagingDecouplers);
        ApplyLoops(sound);
        foreach (var shot in sound.Shots)
            PlayShot(shot);
    }

    /// <summary>Plays the button click (the interface volume).</summary>
    public void PlayUiClick() => PlayShot(_director.UiClick());

    private void ApplyLoops(SoundFrame sound)
    {
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var loop in sound.Loops)
        {
            listed.Add(loop.Key);
            var positional = loop.PartKey is not null && _partNodes.ContainsKey(loop.PartKey);
            if (!_loops.TryGetValue(loop.Key, out var entry) || entry.Positional != positional || !GodotObject.IsInstanceValid(entry.Player))
            {
                if (entry is not null && GodotObject.IsInstanceValid(entry.Player))
                    entry.Player.QueueFree();
                entry = CreateLoop(loop, positional);
                _loops[loop.Key] = entry;
            }
            var volumeDb = (float)LinearToDb(loop.Volume);
            if (entry.Player is AudioStreamPlayer3D p3)
            {
                p3.VolumeDb = volumeDb;
                p3.PitchScale = (float)Math.Max(0.01, loop.Pitch);
                if (loop.PartKey is not null && _partNodes.TryGetValue(loop.PartKey, out var part) && part.IsInsideTree())
                    p3.GlobalPosition = part.GlobalPosition;
            }
            else if (entry.Player is AudioStreamPlayer p2)
            {
                p2.VolumeDb = volumeDb;
                p2.PitchScale = (float)Math.Max(0.01, loop.Pitch);
            }
            _voices.Add(new SoundVoiceState(loop.Key, loop.Clip, positional, entry.Playable && IsPlaying(entry.Player), loop.Volume, loop.Pitch, true));
        }

        List<string>? gone = null;
        foreach (var key in _loops.Keys)
        {
            if (!listed.Contains(key))
                (gone ??= new List<string>()).Add(key);
        }
        if (gone is not null)
        {
            foreach (var key in gone)
            {
                if (GodotObject.IsInstanceValid(_loops[key].Player))
                    _loops[key].Player.QueueFree();
                _loops.Remove(key);
            }
        }
    }

    private LoopPlayer CreateLoop(SoundLoop loop, bool positional)
    {
        var stream = StreamFor(loop.Clip, loop: true);
        Node player;
        if (positional)
        {
            player = new AudioStreamPlayer3D
            {
                Stream = stream,
                UnitSize = (float)EngineUnitSize,
                MaxDistance = 0f,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                Name = "Loop_" + loop.Key.Replace('/', '_'),
            };
        }
        else
        {
            player = new AudioStreamPlayer { Stream = stream, Name = "Loop_" + loop.Key.Replace('/', '_') };
        }
        AddChild(player);
        var playable = stream is not null;
        if (playable)
        {
            if (player is AudioStreamPlayer3D a)
                a.Play();
            else
                ((AudioStreamPlayer)player).Play();
        }
        return new LoopPlayer { Player = player, Positional = positional, Clip = loop.Clip, Playable = playable };
    }

    private void PlayShot(SoundShot shot)
    {
        _shotCount++;
        var stream = StreamFor(shot.Clip, loop: false);
        var positional = shot.PartKey is not null && _partNodes.ContainsKey(shot.PartKey);
        _voices.Add(new SoundVoiceState("shot:" + shot.Clip, shot.Clip, positional, stream is not null, shot.Volume, shot.Pitch, false));
        if (stream is null)
            return;
        var volumeDb = (float)LinearToDb(shot.Volume);
        var pitch = (float)Math.Max(0.01, shot.Pitch);
        if (positional && shot.PartKey is not null && _partNodes[shot.PartKey].IsInsideTree())
        {
            var p = new AudioStreamPlayer3D { Stream = stream, VolumeDb = volumeDb, PitchScale = pitch, UnitSize = (float)EngineUnitSize, MaxDistance = 0f };
            AddChild(p);
            p.GlobalPosition = _partNodes[shot.PartKey].GlobalPosition;
            p.Finished += p.QueueFree;
            p.Play();
        }
        else
        {
            var p = new AudioStreamPlayer { Stream = stream, VolumeDb = volumeDb, PitchScale = pitch };
            AddChild(p);
            p.Finished += p.QueueFree;
            p.Play();
        }
    }

    private void StopAll()
    {
        foreach (var entry in _loops.Values)
        {
            if (GodotObject.IsInstanceValid(entry.Player))
                entry.Player.QueueFree();
        }
        _loops.Clear();
    }

    private static bool IsPlaying(Node player) => player switch
    {
        AudioStreamPlayer3D p3 => p3.Playing,
        AudioStreamPlayer p2 => p2.Playing,
        _ => false,
    };

    /// <summary>Decibels of a linear volume; silence is -80 dB (Godot's floor).</summary>
    public static double LinearToDb(double linear) => linear <= 1e-4 ? -80.0 : 20.0 * Math.Log10(linear);

    private AudioStreamWav? StreamFor(string clip, bool loop)
    {
        if (_streams.TryGetValue((clip, loop), out var cached))
            return cached;
        var result = _loader.Load(clip);
        AudioStreamWav? stream = null;
        if (result.IsLoaded && result.Audio is { } audio)
        {
            stream = new AudioStreamWav
            {
                Data = audio.ToPcm16Bytes(),
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = audio.SampleRate,
                Stereo = audio.Channels == 2,
                LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
                LoopBegin = 0,
                LoopEnd = audio.FrameCount,
            };
        }
        else if (_reported.Add(clip))
        {
            _log($"[Periapsis.Godot] sound: {clip} not played ({result.Status}: {result.Detail})");
        }
        _streams[(clip, loop)] = stream;
        return stream;
    }
}
