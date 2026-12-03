// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Audio;
using Periapsis.Data.Parts;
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
/// position each frame. Godot's current <see cref="Camera3D"/> is the listener. A clip this build cannot decode (none in the install since plan 399, which decodes the embedded
/// Vorbis clips, docs/08 section 2.2.9) is logged once and plays nothing; the rules still list its voice, so the harness reads the same numbers either way.
/// </remarks>
public sealed partial class FlightSound : Node, Periapsis.GodotHead.Mods.IModSoundHost
{
    /// <summary>
    /// Distance, metres, within which an engine plays at its full level and beyond which it falls by the inverse-distance rule (the 3D player's unit size, with the
    /// player's own +3 dB cap removed). 150 is what every stock part that declares one writes as <c>maxVolumeDistance</c> (32 of 32; plan 434, read as the original's
    /// distance of full volume [P]); a voice's own value is used when it has one. The earlier 40 m put a chase camera (5 to 30 m) at a level that fell 10 dB over it.
    /// </summary>
    public const double EngineUnitSize = 150.0;

    private sealed class LoopPlayer
    {
        public Node Player = null!;
        public bool Positional;
        public string Clip = "";
        public bool Playable;
    }

    private readonly InstallAudioLoader _loader;
    private bool _stagingClipLoaded;
    private bool _stagingWarmed;
    // Plan 496: the clips of the craft's engine and RCS loops, whose looping stream (a copy of the decoded samples into the engine, one to three milliseconds each) is made one per frame
    // once the worker has decoded the clip, not on the frame the first engine of that kind lights (the first stage press made them all, 8 ms).
    private readonly List<string> _loopWarm = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _preloadClips = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> _pcm = new(StringComparer.Ordinal);
    private int _preloadWorkerRunning;
    private readonly SettingsService? _settings;
    private readonly Action<string> _log;
    private readonly FlightSoundDirector _director = new();
    private readonly Dictionary<string, EngineSoundSource?> _sources = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Clip, bool Loop), AudioStreamWav?> _streams = new();
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LoopPlayer> _loops = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EngineSoundSource?> _rcsSources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PartSoundSpec?> _chuteSpecs = new(StringComparer.Ordinal);
    private readonly List<ChuteSoundInput> _chutes = new();
    private readonly List<EngineSoundInput> _engines = new();
    private readonly List<SoundVoiceState> _voices = new();
    private readonly Dictionary<string, Node3D> _partNodes = new(StringComparer.Ordinal);
    private int _shotCount;

    public FlightSound(string installRoot, SettingsService? settings, Action<string> log)
    {
        AudioBuses.Ensure();
        _loader = new InstallAudioLoader(installRoot);
        _settings = settings;
        _log = log;
        Name = "FlightSound";
    }

    /// <summary>The other vessels of the flight (plan 399): their engines and chutes are heard by distance. Set by <see cref="Boot"/>; null hears only the controlled vessel.</summary>
    public OtherVesselNodes? Others { get; set; }

    /// <summary>Plan 620: true while the camera is the IVA view (set by <see cref="Boot"/>); the effects bus is then muffled further. Null counts as outside.</summary>
    public Func<bool>? CockpitProbe { get; set; }

    /// <summary>
    /// Plan 620: the listener's effects (<see cref="SoundRules.ListenerCutoffHz"/>, <see cref="SoundRules.ListenerGainDb"/>) set on the effects bus once per update: a
    /// low-pass that dulls the sound as the air thins and inside a cockpit. Two comparisons when nothing moved; no per-part work. Public so the harness can read a vacuum
    /// and an in-air state in one flight (the next update puts the live state back).
    /// </summary>
    public void ApplyListener(double pressureAtm, bool inCockpit) =>
        AudioBuses.SetListener(SoundRules.ListenerCutoffHz(pressureAtm, inCockpit), SoundRules.ListenerGainDb(inCockpit));

    /// <summary>The clip loader (shared with the music player's decisions about what is playable).</summary>
    public InstallAudioLoader Loader => _loader;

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

    /// <summary>Harness only (plan 399): treat every other vessel's engines as burning at full throttle, so a run can check what one sounds like at a distance. The frame does not say whether another vessel burns.</summary>
    public bool ForceRemoteBurn { get; set; }

    /// <summary>Harness only (plan 1555): when set, the listener's air pressure (atm) in place of the session's, so a pad run can hear a vacuum burn.</summary>
    public double? PressureOverrideAtm { get; set; }

    /// <summary>Harness: every voice of another vessel's engines the last frame listed, by loop key, with the part's distance from the controlled vessel and whether it burned.</summary>
    public Dictionary<string, (SoundVoice Voice, double Distance, bool Running)> RemoteVoices { get; } = new(StringComparer.Ordinal);

    /// <summary>The most engine inputs of other vessels, and the most loops of theirs held at once, over the run (harness; plan 399).</summary>
    public int MaxRemoteEngines { get; private set; }

    public int MaxRemoteLoops { get; private set; }

    /// <summary>The most RCS loops held at once and the most parachute inputs seen (harness; plan 399).</summary>
    public int MaxRcsLoops { get; private set; }

    public int MaxChuteInputs { get; private set; }

    private AudioListener3D? _probe;

    /// <summary>
    /// Harness only (plan 434): puts the audio listener <paramref name="metres"/> from the middle of the controlled vessel's engines (null gives the camera's listener
    /// back), so a run can measure an engine's level at a chase-camera distance.
    /// </summary>
    public void ProbeListenerAt(double? metres)
    {
        if (metres is not { } d)
        {
            if (_probe is not null && GodotObject.IsInstanceValid(_probe) && _probe.IsCurrent())
                _probe.ClearCurrent();
            return;
        }
        if (_probe is null || !GodotObject.IsInstanceValid(_probe))
        {
            _probe = new AudioListener3D { Name = "ProbeListener" };
            AddChild(_probe);
        }
        var sum = Vector3.Zero;
        var n = 0;
        foreach (var (key, node) in _partNodes)
        {
            if ((key.StartsWith('v') && key.Contains(':')) || key.EndsWith("/rcs", StringComparison.Ordinal) || !node.IsInsideTree())
                continue;
            sum += node.GlobalPosition;
            n++;
        }
        if (n == 0 || !_probe.IsInsideTree())
            return;
        _probe.GlobalPosition = sum / n + new Vector3((float)d, 0f, 0f);
        if (!_probe.IsCurrent())
            _probe.MakeCurrent();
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
        _frameDt = double.IsNaN(_frameUt) ? 0.0 : frame.UniversalTime - _frameUt;
        _frameUt = frame.UniversalTime;
        _pressureAtm = PressureOverrideAtm ?? session.PrimaryAmbientPressureAtm;
        _director.Mix = _settings?.Current.Sound ?? SoundSettings.CreateDefault();
        ApplyListener(_pressureAtm, CockpitProbe?.Invoke() ?? false);
        if (silent || frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
        {
            StopAll();
            _director.Reset(); // what changed while silent is not an event when the sound comes back
            return;
        }

        // Plan 401: the clips a craft can play are read and decoded on a worker thread while the flight starts, not on the frame their sound first plays (the first stage press of a
        // craft with a second kind of engine stalled for 400 to 500 ms on the file and the Vorbis decode, on the main thread). The staging clip goes first and is then played once at
        // -80 dB (silence), so the engine's own first-voice work and the code of a one-shot are done early too.
        if (!_stagingClipLoaded)
        {
            _stagingClipLoaded = true;
            EnqueuePreload(SoundRules.StagingClip);
            EnqueuePreload(SoundRules.WindClip);
            // Plan 480: the booms of a destroyed piece, so the first crash does not stall on the file.
            EnqueuePreload(ExplosionRules.BoomClip(ExplosionRules.LargeBoomScale, 0));
            EnqueuePreload(ExplosionRules.BoomClip(0.5, 0));
            EnqueuePreload(ExplosionRules.BoomClip(0.5, 1));
            // Plan 1459: the docking clips.
            for (var n = 1; n <= DockingSoundRules.CoupleClipCount; n++)
                EnqueuePreload(DockingSoundRules.CoupleClip(n));
            EnqueuePreload(DockingSoundRules.UndockClip);
        }
        if (!_stagingWarmed && _pcm.ContainsKey(SoundRules.StagingClip))
        {
            _stagingWarmed = true;
            if (StreamFor(SoundRules.StagingClip, loop: false) is { } warm)
            {
                var player = new AudioStreamPlayer { Stream = warm, VolumeDb = -80f, Bus = AudioBuses.Effects };
                AddChild(player);
                player.Finished += player.QueueFree;
                player.Play();
                // Plan 496: the same through a positional player (how every engine, RCS and chute sound plays), so the first engine loop of a stage press does not meet the engine's 3D player,
                // its play call and its release for the first time.
                var positional = new AudioStreamPlayer3D
                {
                    Stream = warm, VolumeDb = -80f, Bus = AudioBuses.Effects, UnitSize = (float)EngineUnitSize, MaxDb = 0f, MaxDistance = 0f,
                    AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled, Name = "WarmPositional",
                };
                AddChild(positional);
                positional.Finished += positional.QueueFree;
                positional.Play(0f);
            }
        }
        WarmOneLoopStream();

        var lap = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        _engines.Clear();
        _chutes.Clear();
        _partNodes.Clear();
        var rcsDuty = RcsDuty(session);
        var rcsAdded = false;
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.PartInstanceId is not { } id)
                continue;
            if (!_sources.TryGetValue(part.PartName, out var source))
            {
                source = EngineSoundSource.From(vessel.PartDefinitionAt(i));
                _sources[part.PartName] = source;
                // Plan 401: every clip an engine of the craft can play is read and decoded in the first frames, a little each frame, not in the frame its engine first lights (a stage press
                // that lit a second kind of engine stalled for some 15 ms on the file and the decode).
                if (source is not null)
                {
                    foreach (var voice in source.Spec.Voices)
                    {
                        EnqueuePreload(voice.Clip);
                        QueueLoopWarm(voice.Clip);
                    }
                }
            }
            if (source is not null)
            {
                _engines.Add(new EngineSoundInput(id, source, part.EngineRunning, session.CurrentControls.Throttle, Secondary: part.EngineSecondaryMode));
                if (i < vessel.PartNodes.Count)
                    _partNodes[id] = vessel.PartNodes[i];
            }
            // RCS: the first RCS part with a sound is heard, at the level of the busiest thruster (project choice; the thrusters are not tied to parts in the session).
            if (!rcsAdded && RcsSourceOf(part.PartName, vessel.PartDefinitionAt(i)) is { } rcs)
            {
                _engines.Add(new EngineSoundInput(id + "/rcs", rcs, rcsDuty > 0.0, rcsDuty));
                if (i < vessel.PartNodes.Count)
                    _partNodes[id + "/rcs"] = vessel.PartNodes[i];
                rcsAdded = true;
            }
            if (part.Parachute is { } chute && ChuteSpecOf(part.PartName, vessel.PartDefinitionAt(i)) is { } chuteSpec)
                _chutes.Add(new ChuteSoundInput(id, chuteSpec, chute.Phase));
        }
        AddOtherVessels(frame, vessel, session);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("snd.inputs", ref lap);

        var sound = _director.Step(_engines, PressureOverrideAtm ?? session.PrimaryAmbientPressureAtm, frame.Vessels[0].AirspeedMetresPerSecond, session.StagingSerial, session.LastStagingDecouplers,
            _chutes, session.IsCrashed);
        MaxRemoteEngines = Math.Max(MaxRemoteEngines, _engines.Count(e => e.Remote));
        MaxChuteInputs = Math.Max(MaxChuteInputs, _chutes.Count);
        MaxRemoteLoops = Math.Max(MaxRemoteLoops, sound.Loops.Count(l => l.Remote));
        MaxRcsLoops = Math.Max(MaxRcsLoops, sound.Loops.Count(l => l.Key.Contains("/rcs/", StringComparison.Ordinal)));
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("snd.step", ref lap);
        ApplyLoops(sound);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("snd.loops", ref lap);
        foreach (var shot in sound.Shots)
            PlayShot(shot);
        PlayRepair(session);
        PlayDockingSounds(session, parts, vessel);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("snd.shots", ref lap);
    }

    /// <summary>Docking latches heard so far, by kind (harness; plan 1459).</summary>
    public int DockingSoundsHeard { get; private set; }

    /// <summary>
    /// Plan 1459: a port that latched plays one of the install's <c>couple1</c> to <c>couple8</c>, one that let go <see cref="DockingSoundRules.UndockClip"/>, at the port when its part is in the
    /// flown vessel's list (else plain), through the effects bus like the staging clip.
    /// </summary>
    private void PlayDockingSounds(DemoFreePlaySession session, IReadOnlyList<RenderPartSnapshot> parts, VesselNodes vessel)
    {
        var events = session.TakeDockingSounds();
        foreach (var e in events)
        {
            string? key = null;
            if (e.PortPartId is { } portId)
            {
                for (var i = 0; i < parts.Count && i < vessel.PartNodes.Count; i++)
                {
                    if (string.Equals(parts[i].PartInstanceId, portId, StringComparison.Ordinal))
                    {
                        key = "dock:" + portId;
                        _partNodes[key] = vessel.PartNodes[i];
                        break;
                    }
                }
            }
            if (_director.DockingShot(e.Kind, key) is not { } shot)
                continue;
            DockingSoundsHeard++;
            PlayShot(shot);
        }
    }

    private int _repairsHeard = -1;
    private Dictionary<string, SoundVoice?>? _repairVoices;

    /// <summary>
    /// Plan 452: a repair with a kit plays the kit's own effect (<c>repair1</c> or <c>repair2</c>, which the session alternates; the clips are the install's, read from the repair kit's cfg) once, at the effects
    /// slider's level like the staging clip. The first frame only records the count, so a flight loaded after repairs is silent.
    /// </summary>
    private void PlayRepair(DemoFreePlaySession session)
    {
        if (_repairVoices is null)
        {
            _repairVoices = new Dictionary<string, SoundVoice?>(StringComparer.Ordinal);
            var kit = session.PartDefinitionByName(DemoFreePlaySession.EvaRepairKitItem);
            foreach (var effect in new[] { "repair1", "repair2" })
            {
                var voice = kit is null ? null : PartSoundData.TryEffectVoice(kit, effect);
                _repairVoices[effect] = voice;
                if (voice is not null)
                    EnqueuePreload(voice.Clip);
            }
        }
        var done = session.RepairsDone;
        var fresh = _repairsHeard >= 0 && done > _repairsHeard;
        _repairsHeard = done;
        if (fresh && _repairVoices.TryGetValue(session.LastRepairEffect, out var played) && played is not null && _director.EffectShot(played) is { } shot)
            PlayShot(shot);
    }

    private static double RcsDuty(DemoFreePlaySession session)
    {
        if (session.LastRcsThrusters is not { Count: > 0 } thrusters)
            return 0.0;
        var duty = RcsPuffRules.CombineDuty(session.LastRcsTranslationFiringThrusters, session.LastRcsTorqueFiringThrusters, thrusters.Count);
        var max = 0.0;
        foreach (var d in duty)
            max = Math.Max(max, d);
        return Math.Clamp(max, 0.0, 1.0);
    }

    private EngineSoundSource? RcsSourceOf(string partName, Periapsis.Data.Parts.PartDefinition? definition)
    {
        if (!_rcsSources.TryGetValue(partName, out var source))
        {
            source = RcsSoundSource.From(definition);
            _rcsSources[partName] = source;
            if (source is not null)
            {
                foreach (var voice in source.Spec.Voices)
                {
                    EnqueuePreload(voice.Clip);
                    QueueLoopWarm(voice.Clip);
                }
            }
        }
        return source;
    }

    private PartSoundSpec? ChuteSpecOf(string partName, Periapsis.Data.Parts.PartDefinition? definition)
    {
        if (!_chuteSpecs.TryGetValue(partName, out var spec))
        {
            spec = definition is null ? null : Periapsis.Data.Parts.PartSoundData.TryParse(definition);
            _chuteSpecs[partName] = spec;
            if (spec is not null)
            {
                foreach (var voice in spec.Voices)
                    EnqueuePreload(voice.Clip);
            }
        }
        return spec;
    }

    /// <summary>
    /// The engines and chutes of the vessels that are drawn besides the controlled one (plan 399): keyed by vessel and part, placed at the part, played through the director's
    /// distance rule (the player does not attenuate again). Plan 677: a piece that burns plays at the throttle it was left at (a solid motor at full power whatever it is).
    /// </summary>
    private void AddOtherVessels(RenderFrameSnapshot frame, VesselNodes controlled, DemoFreePlaySession session)
    {
        RemoteVoices.Clear();
        if (Others is null || !GodotObject.IsInstanceValid(controlled.Root) || !controlled.Root.IsInsideTree())
            return;
        var origin = controlled.Root.GlobalPosition;
        foreach (var (index, nodes) in Others.Drawn)
        {
            if (index < 1 || index >= frame.Vessels.Count || frame.Vessels[index].Parts is not { } otherParts)
                continue;
            for (var i = 0; i < otherParts.Count && i < nodes.PartNodes.Count; i++)
            {
                var part = otherParts[i];
                if (part.PartInstanceId is not { } id)
                    continue;
                var key = "v" + index + ":" + id;
                if (!_sources.TryGetValue(part.PartName, out var source))
                {
                    source = EngineSoundSource.From(nodes.PartDefinitionAt(i));
                    _sources[part.PartName] = source;
                }
                var node = nodes.PartNodes[i];
                if (!node.IsInsideTree())
                    continue;
                var distance = (node.GlobalPosition - origin).Length();
                if (source is not null)
                {
                    var burning = part.EngineRunning || ForceRemoteBurn;
                    _engines.Add(new EngineSoundInput(key, source, burning, ForceRemoteBurn ? 1.0 : session.OtherVesselThrottle(index), distance, Remote: true, Secondary: part.EngineSecondaryMode));
                    _partNodes[key] = node;
                    for (var v = 0; v < source.Spec.Voices.Count; v++)
                        RemoteVoices[key + "/" + v] = (source.Spec.Voices[v], distance, burning);
                }
                if (part.Parachute is { } chute && ChuteSpecOf(part.PartName, nodes.PartDefinitionAt(i)) is { } spec)
                {
                    _chutes.Add(new ChuteSoundInput(key, spec, chute.Phase, distance, Remote: true));
                    _partNodes[key] = node;
                }
            }
        }
    }

    /// <summary>The booms played so far (harness; plan 480).</summary>
    public int ExplosionsHeard { get; private set; }

    /// <summary>
    /// Plan 480: the boom of a destroyed piece at <paramref name="worldPosition"/>. The level is the shot's (scale, effects slider) times the distance rule (full within
    /// <see cref="ExplosionUnitMetres"/>, then 1/distance, nothing past <see cref="SoundRules.RemoteRangeMetres"/>); the clip is the install's, decoded at the first one (a worker reads it from the first frame: <see cref="Preload"/>).
    /// </summary>
    public void PlayExplosion(Vector3 worldPosition, double scale, int variant)
    {
        var shot = _director.ExplosionShot(scale, variant);
        if (shot is null)
            return;
        var gain = ListenerPosition() is { } at ? SoundRules.DistanceGain((worldPosition - at).Length(), ExplosionUnitMetres) : 1.0;
        var stream = StreamFor(shot.Clip, loop: false);
        _voices.Add(new SoundVoiceState("shot:" + shot.Clip, shot.Clip, true, stream is not null, shot.Volume * gain, shot.Pitch, false));
        if (stream is null || gain <= 0.0)
            return;
        ExplosionsHeard++;
        var p = new AudioStreamPlayer3D
        {
            Stream = stream, Bus = BusOf(shot.Category), VolumeDb = (float)LinearToDb(shot.Volume * gain), PitchScale = (float)Math.Max(0.01, shot.Pitch),
            UnitSize = (float)ExplosionUnitMetres, MaxDb = 0f, MaxDistance = 0f, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
        };
        AddChild(p);
        p.GlobalPosition = worldPosition;
        p.Finished += p.QueueFree;
        p.Play();
    }

    /// <summary>Distance, metres, within which an explosion is at its full level (project choice, plan 480: it carries farther than an engine).</summary>
    public const double ExplosionUnitMetres = 300.0;

    /// <summary>Plays the button click (the interface volume).</summary>
    public void PlayUiClick()
    {
        if (!GodotObject.IsInstanceValid(this)) // plan 2051: a click on a button of a freed scene
            return;
        // Plan 477: the director's mix follows the settings only in a flight frame (Update); a click in the hub, the editor or a menu used the mix of the last flight frame, or the defaults before any,
        // so the interface played at the old master volume while the slider read 0 %. Read the settings now.
        _director.Mix = _settings?.Current.Sound ?? SoundSettings.CreateDefault();
        PlayShot(_director.UiClick());
    }

    /// <summary>
    /// Plan 1808 pass A: the sound hook a mod's head plays through (<see cref="IModSoundHost"/>). The mod builds its own shot and asks for the interface volume, the
    /// clip's length and a delayed call; this class only does what the flight sound does (the mix, the stream, the timer). It replaces the alarm sound that used to
    /// live here (plan 1391), which named the alarm clock.
    /// </summary>
    /// <returns>The interface volume now: the interface slider times the master, from the settings read at the call (plan 477).</returns>
    public double UiVolume()
    {
        // Step 1: the director's mix follows the settings only in a flight frame, so the settings are read here, as the interface click does (plan 477).
        _director.Mix = _settings?.Current.Sound ?? SoundSettings.CreateDefault();
        // Step 2: the interface category's gain under that mix (the volume the sound system applies to an interface shot).
        return SoundRules.Gain(_director.Mix, SoundCategory.Ui);
    }

    /// <summary>The length of a clip in seconds, or 1.0 when the clip has no stream (the caller then waits one second).</summary>
    public double ClipSeconds(string clip) => StreamFor(clip, loop: false)?.GetLength() ?? 1.0;

    /// <summary>Plays a shot now (the same path every other shot takes).</summary>
    public void Play(SoundShot shot) => PlayShot(shot);

    /// <summary>
    /// Runs <paramref name="action"/> after <paramref name="seconds"/> of scene-tree time (a lambda, because a signal takes a lambda and not a delegate value).
    /// Plan 1808 pass B: the timer outlives this sound when the scene changes (a flight to the hub while an alarm repeats). The action is then dropped, not run on a freed node.
    /// </summary>
    public void After(double seconds, Action action)
    {
        // The sound is not in a scene tree any more (it was freed or removed): there is no timer to make, so the call does nothing.
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
            return;
        // The timer belongs to the scene tree and fires once; the callback checks again, because the node may have been freed while the timer was waiting.
        GetTree().CreateTimer(seconds).Timeout += () =>
        {
            // A freed sound must not play: the action (an alarm repeat's Play) would touch the freed nodes and throw ObjectDisposedException.
            if (GodotObject.IsInstanceValid(this))
                action();
        };
    }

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
                if (loop.PartKey is not null && _partNodes.TryGetValue(loop.PartKey, out var part) && part.IsInsideTree())
                    p3.GlobalPosition = part.GlobalPosition;
                var doppler = DopplerFor(loop.Key, p3.GlobalPosition);
                p3.PitchScale = (float)Math.Max(0.01, loop.Pitch * doppler);
                p3.VolumeDb = loop.Remote ? volumeDb : (float)LinearToDb(loop.Volume * LocalReach(p3.GlobalPosition, loop.MaxVolumeDistance));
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
                _doppler.Remove(key);
                _dopplerFactor.Remove(key);
            }
        }
    }

    // Plan 504: Doppler. The radial speed of a positional loop is the change of its distance to the listener over the frame's universal-time step (a floating-origin shift moves both
    // ends and changes no distance), smoothed so a one-frame jump (a staging, a camera cut) does not whoop. The shift itself is SoundRules.DopplerPitch.
    private const double DopplerSmoothing = 0.25;
    private const double DopplerMaxStepSeconds = 0.5;
    private readonly Dictionary<string, (double Distance, double Speed)> _doppler = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _dopplerFactor = new(StringComparer.Ordinal);
    private double _frameUt = double.NaN, _frameDt;
    private double _pressureAtm = 1.0;

    /// <summary>The Doppler pitch factor each positional loop held in the last update, by loop key (harness; 1 when none).</summary>
    public double DopplerOf(string key) => _dopplerFactor.GetValueOrDefault(key, 1.0);

    /// <summary>The largest departure from 1 of any Doppler factor seen; the controlled vessel's own loops are never shifted, so it is another vessel's (harness).</summary>
    public double MaxDopplerShift { get; private set; }

    private double DopplerFor(string key, Vector3 source)
    {
        var factor = 1.0;
        // The controlled vessel's own sounds carry no shift: the camera is its frame of reference (a lagging chase camera, a free view or the pad-side camera of a harness
        // would otherwise bend its engines by the speed of the ascent). Only another vessel's loops are shifted.
        var remote = key.StartsWith('v') && key.Contains(':');
        if (remote && ListenerPosition() is { } at)
        {
            var distance = (source - at).Length();
            var speed = 0.0;
            if (_doppler.TryGetValue(key, out var before) && _frameDt > 1e-6 && _frameDt <= DopplerMaxStepSeconds)
                speed = before.Speed + DopplerSmoothing * ((distance - before.Distance) / _frameDt - before.Speed);
            _doppler[key] = (distance, speed);
            factor = SoundRules.DopplerPitch(speed, _pressureAtm);
        }
        _dopplerFactor[key] = factor;
        MaxDopplerShift = Math.Max(MaxDopplerShift, Math.Abs(factor - 1.0));
        return factor;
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
                Bus = BusOf(loop.Category),
                UnitSize = (float)(loop.MaxVolumeDistance is > 0.0 ? loop.MaxVolumeDistance.Value : EngineUnitSize),
                MaxDb = 0f, // Godot's default +3 dB lets a close engine play above its own clip's level
                MaxDistance = 0f,
                // Another vessel's level already carries its distance (SoundRules.DistanceGain); the player only pans it.
                // Distance is a gain the head works out (SoundRules.DistanceGain, never above 1); Godot's own model boosts near sources past the volume setting.
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                Name = "Loop_" + loop.Key.Replace('/', '_').Replace(':', '_'),
            };
        }
        else
        {
            player = new AudioStreamPlayer { Stream = stream, Bus = BusOf(loop.Category), Name = "Loop_" + loop.Key.Replace('/', '_') };
        }
        AddChild(player);
        var playable = stream is not null;
        if (playable)
        {
            // Each loop starts at its own point in the clip: engines of one kind that all start at 0 play the same samples in step and add as amplitudes (plan 434).
            var offset = (float)(StartFraction(loop.Key) * (stream!.GetLength() > 0.0 ? stream.GetLength() : 0.0));
            if (player is AudioStreamPlayer3D a)
                a.Play(offset);
            else
                ((AudioStreamPlayer)player).Play(offset);
        }
        return new LoopPlayer { Player = player, Positional = positional, Clip = loop.Clip, Playable = playable };
    }

    private readonly Dictionary<string, int> _shotsByClip = new(StringComparer.Ordinal);

    /// <summary>One-shots started so far whose clip name contains <paramref name="clipPart"/> (harness; a button click is a shot too, so a count of all of them cannot tell a repair from a click).</summary>
    public int ShotsWithClip(string clipPart) => _shotsByClip.Where(kv => kv.Key.Contains(clipPart, StringComparison.Ordinal)).Sum(kv => kv.Value);

    private void PlayShot(SoundShot shot)
    {
        // Plan 2051: a button keeps the callback of the sound that made it. After the scene that owned this sound is freed, a click on that button
        // reached AddChild on the freed node (ObjectDisposedException on every click). A freed sound plays nothing.
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
            return;
        _shotCount++;
        var stream = StreamFor(shot.Clip, loop: false);
        if (stream is not null)
            _shotsByClip[shot.Clip] = _shotsByClip.GetValueOrDefault(shot.Clip) + 1; // only a clip that decoded and played counts
        var positional = shot.PartKey is not null && _partNodes.ContainsKey(shot.PartKey);
        _voices.Add(new SoundVoiceState("shot:" + shot.Clip, shot.Clip, positional, stream is not null, shot.Volume, shot.Pitch, false));
        if (stream is null || shot.Volume <= 1e-4)
            return; // plan 477: a shot the mix has silenced (master or its category at 0 %) is not started at all
        var volumeDb = (float)LinearToDb(shot.Volume);
        var pitch = (float)Math.Max(0.01, shot.Pitch);
        if (positional && shot.PartKey is not null && _partNodes[shot.PartKey].IsInsideTree())
        {
            var p = new AudioStreamPlayer3D
            {
                Stream = stream, Bus = BusOf(shot.Category), VolumeDb = volumeDb, PitchScale = pitch, UnitSize = (float)EngineUnitSize, MaxDb = 0f, MaxDistance = 0f,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
            };
            AddChild(p);
            p.GlobalPosition = _partNodes[shot.PartKey].GlobalPosition;
            if (!shot.Remote)
                p.VolumeDb = (float)LinearToDb(shot.Volume * LocalReach(p.GlobalPosition, null));
            p.Finished += p.QueueFree;
            p.Play();
        }
        else
        {
            var p = new AudioStreamPlayer { Stream = stream, Bus = BusOf(shot.Category), VolumeDb = volumeDb, PitchScale = pitch };
            AddChild(p);
            p.Finished += p.QueueFree;
            p.Play();
        }
    }

    /// <summary>A repeatable 0..1 start point for a loop key (FNV-1a), so one run sounds like the next and the air starts at its beginning.</summary>
    private static double StartFraction(string key)
    {
        if (key == "air")
            return 0.0;
        var h = 2166136261u;
        foreach (var c in key)
            h = (h ^ c) * 16777619u;
        return (h & 0xFFFFu) / 65536.0;
    }

    /// <summary>Where the audio listener is: the probe when a harness window holds one, else the current camera; null with neither.</summary>
    private Vector3? ListenerPosition()
    {
        if (_probe is not null && GodotObject.IsInstanceValid(_probe) && _probe.IsInsideTree() && _probe.IsCurrent())
            return _probe.GlobalPosition;
        return GetViewport()?.GetCamera3D()?.GlobalPosition;
    }

    /// <summary>The share of an own-vessel engine's level that reaches the listener: 1 within its distance of full volume, then 1/distance (plan 434).</summary>
    private double LocalReach(Vector3 source, double? unitMetres)
    {
        if (ListenerPosition() is not { } at)
            return 1.0;
        return SoundRules.DistanceGain((source - at).Length(), unitMetres is > 0.0 ? unitMetres.Value : EngineUnitSize);
    }

    private static string BusOf(SoundCategory category) => category switch
    {
        SoundCategory.Ui => AudioBuses.Interface,
        SoundCategory.Music => AudioBuses.Music,
        _ => AudioBuses.Effects,
    };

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

    private void QueueLoopWarm(string clip)
    {
        if (!string.IsNullOrEmpty(clip) && !_streams.ContainsKey((clip, true)) && !_loopWarm.Contains(clip))
            _loopWarm.Add(clip);
    }

    /// <summary>Plan 496: makes the looping stream of one queued clip whose samples the worker has decoded (one per frame); a clip that already has its stream is dropped.</summary>
    private void WarmOneLoopStream()
    {
        for (var i = 0; i < _loopWarm.Count; i++)
        {
            var clip = _loopWarm[i];
            if (_streams.ContainsKey((clip, true)))
            {
                _loopWarm.RemoveAt(i--);
                continue;
            }
            if (!_pcm.ContainsKey(clip))
                continue;
            _loopWarm.RemoveAt(i);
            StreamFor(clip, loop: true);
            return;
        }
    }

    /// <summary>Plan 401: asks the worker to load and decode a clip (the file read, the decode and the 16-bit conversion; nothing of the engine's is touched off the main thread).</summary>
    private void EnqueuePreload(string clip)
    {
        if (string.IsNullOrEmpty(clip) || _pcm.ContainsKey(clip))
            return;
        _preloadClips.Enqueue(clip);
        StartPreloadWorker();
    }

    private void StartPreloadWorker()
    {
        if (System.Threading.Interlocked.CompareExchange(ref _preloadWorkerRunning, 1, 0) != 0)
            return;
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                while (_preloadClips.TryDequeue(out var clip))
                {
                    if (_pcm.ContainsKey(clip))
                        continue;
                    try
                    {
                        var result = _loader.Load(clip);
                        if (result.IsLoaded && result.Audio is { } audio)
                            _pcm[clip] = audio.ToPcm16Bytes();
                    }
                    catch (Exception)
                    {
                        // The main thread loads it again, and reports it, when its sound is first wanted.
                    }
                }
            }
            finally
            {
                System.Threading.Volatile.Write(ref _preloadWorkerRunning, 0);
                if (!_preloadClips.IsEmpty)
                    StartPreloadWorker();
            }
        });
    }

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
                Data = _pcm.TryGetValue(clip, out var decoded) ? decoded : audio.ToPcm16Bytes(),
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
