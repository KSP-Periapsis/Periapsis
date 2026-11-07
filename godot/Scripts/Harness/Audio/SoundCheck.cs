// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>sound</c> scenario (plan 315): what the Godot head's players hold during a Kerbal X launch, against the sound rules worked out in this class on their own.
/// Needs no audio device (the players keep their volume, pitch and play state under Godot's dummy driver). Throttle 0 for 1 s, staged at 1 s with full throttle until
/// 11 s, half until 21 s, cut off until 31 s, then a second stage press and idle to 41 s.
/// <para>
/// Every frame: (1) the set of loops the head holds equals the set the config implies (each running engine's looping engine voices, the air when it is loud enough),
/// with no engine loop for an engine that is not burning; (2) each loop player's <c>VolumeDb</c> and <c>PitchScale</c>, read from the node, against the volume and pitch
/// worked out here from the config's curves (or, for a legacy voice, the power), the air gain <c>0.1 + 0.9 sqrt(p)</c> and the settings, and against the wind
/// from <c>0.5 * 1.225 * p * v^2</c>. At the events: the engage voices start on the frame an engine first burns, the disengage voices when the throttle is cut, a staging
/// that cut a decoupler starts the staging clip once.
/// </para>
/// </summary>
public sealed class SoundCheck
{
    public const string Scenario = "sound";
    public const double StageAtSeconds = 1.0;
    public const double FullUntil = 11.0;
    public const double HalfUntil = 21.0;
    public const double SecondStageAt = 31.0;
    public const double ScenarioSeconds = 66.0;

    /// <summary>Plan 1555: from this time the listener's air pressure is forced to vacuum (full throttle, second stage burning), and the "vacuum" read holds the engine players' volume.</summary>
    public const double VacuumFrom = 60.0;

    /// <summary>The editor's ambience is read at this time; the plan 617 beds follow in <see cref="ExtraBeds"/> from 41 s, each asked for 4 s before it is read.</summary>
    private const double EditorReadAt = 40.5;

    /// <summary>Plan 617: the beds the first four checks left out, asked for in turn from 41 s (four seconds each): the hub's night bed, the menu bed and the four space tracks.</summary>
    private static readonly string?[] ExtraBeds =
    {
        SoundRules.AmbienceClip(SoundRules.AmbienceContext.Hub, night: true),
        SoundRules.AmbienceClip(SoundRules.AmbienceContext.Menu),
        SoundRules.AmbienceClip(SoundRules.AmbienceContext.Space, spaceVariant: 0),
        SoundRules.AmbienceClip(SoundRules.AmbienceContext.Space, spaceVariant: 1),
        SoundRules.AmbienceClip(SoundRules.AmbienceContext.Space, spaceVariant: 2),
        SoundRules.AmbienceClip(SoundRules.AmbienceContext.Space, spaceVariant: 3),
    };

    private const double ExtraBedsFrom = 41.0, ExtraBedSeconds = 4.0;
    private sealed record ExtraBedRead(string? wanted, string? clip, bool playing, double fade, double volumeDb);
    private readonly List<ExtraBedRead> _extraBedReads = new();
    private int _extraBedsAsked, _extraBedsRead;
    private bool _editorRead;

    /// <summary>From 33 s to 39 s every other vessel's engine counts as burning (the frame does not say), to hear the fallen stage from a distance (plan 399).</summary>
    public const double RemoteBurnFrom = 33.0, RemoteBurnUntil = 39.0;

    private int _remoteFramesChecked, _remoteLoopsChecked;
    private double _maxRemoteError, _maxRemoteDistance;
    private double _minRemoteDistance = double.MaxValue;

    private const double VolumeTolerance = 2e-3; // a 1e-4 linear floor and float decibels
    private const double PitchTolerance = 1e-4;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly FlightSound _sound;
    private readonly VesselNodes _vessel;
    private readonly string _outDir;
    private bool _stage1, _stage2;
    private int _frames, _framesWithLoops;
    private double _maxVolumeError, _maxPitchError;
    private int _setMismatches, _burningWithoutLoop, _loopWithoutBurning;
    private int _maxLoopsListed, _maxLoopsPlaying, _maxEngineLoops;
    private int _engageShots, _disengageShots, _flameoutShots, _stagingShots, _otherShots;
    private int _prevRunning;
    private double _lastTrace = -10;
    private readonly List<object> _trace = new();
    private readonly Dictionary<string, object> _reads = new();
    private readonly SortedDictionary<string, int> _clipsSeen = new();
    private readonly SortedSet<string> _unplayable = new();
    private double _firstLoopTime = double.NaN, _lastLoopTime = double.NaN;
    private readonly List<string> _problems = new();

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    private readonly MusicPlayer? _music;
    private bool _hubAsked, _editorAsked;
    private string? _musicAtHub, _musicAtEditor;
    private double _musicHubDb = double.NaN, _musicEditorDb = double.NaN, _musicHubFade, _musicEditorFade;
    private bool _musicHubPlaying, _musicEditorPlaying;
    private string? _ambAtHub, _ambAtEditor;
    private double _ambHubDb = double.NaN, _ambEditorDb = double.NaN, _ambHubFade, _ambEditorFade;
    private bool _ambHubPlaying, _ambEditorPlaying;
    private bool _ownDopplerFree = true;

    public SoundCheck(DemoFreePlaySession session, FlightSound sound, VesselNodes vessel, string outDir, MusicPlayer? music = null)
    {
        _music = music;
        _session = session;
        _sound = sound;
        _vessel = vessel;
        _outDir = outDir;
    }

    public void DriveBeforeStep(double t)
    {
        // Plan 1555: from VacuumFrom the listener is in vacuum (the flight is in air), to read what a vacuum burn plays at. Set before the frame's sound update, so the read matches.
        _sound.PressureOverrideAtm = t >= VacuumFrom ? 0.0 : null;
        var stageNow = !_stage1 && t >= StageAtSeconds;
        if (stageNow)
            _stage1 = true;
        var stage2Now = !_stage2 && t >= SecondStageAt;
        if (stage2Now)
            _stage2 = true;
        // After the second stage press the throttle goes up again, so the stage that fell away (another vessel) is a burning engine to hear at a distance (plan 399).
        var throttle = t < StageAtSeconds ? 0.0 : t < FullUntil ? 1.0 : t < HalfUntil ? 0.5 : t < SecondStageAt ? 0.0 : 1.0;
        var held = _session.CurrentControls;
        _session.SetControls(new FlightControls(throttle, held.Attitude, 0.0, 0.0, 0.0, StageRequested: stageNow || stage2Now));
    }

    // Plan 434: what the mixed buses carry, measured with an AudioEffectCapture (silent under the dummy driver). Each window holds the listener at a distance from the
    // middle of the engines; the first 0.5 s of a window is dropped so the loops and the capture buffer have settled.
    private static readonly (string Label, double From, double To, double? Metres)[] LevelWindows =
    {
        ("camera listener", 10.0, 10.9, null), ("5 m", 2.5, 3.9, 5.0), ("15 m", 4.0, 5.5, 15.0), ("30 m", 6.0, 7.5, 30.0), ("100 m", 8.0, 9.5, 100.0),
        ("15 m, half throttle", 14.0, 15.5, 15.0),
    };

    private readonly Dictionary<string, SoundMeter> _meters = new();
    private readonly bool[] _windowReset = new bool[LevelWindows.Length], _windowDone = new bool[LevelWindows.Length];
    private readonly List<object> _levels = new();

    private void MeasureLevels(double t)
    {
        if (_meters.Count == 0)
        {
            foreach (var bus in new[] { "Master", AudioBuses.Effects, AudioBuses.Music })
            {
                if (AudioBuses.Has(bus))
                    _meters[bus] = new SoundMeter(bus);
            }
        }
        foreach (var m in _meters.Values)
            m.Drain();
        for (var i = 0; i < LevelWindows.Length; i++)
        {
            var (label, from, to, metres) = LevelWindows[i];
            if (_windowDone[i] || t < from)
                continue;
            if (t < to)
            {
                _sound.ProbeListenerAt(metres);
                if (!_windowReset[i] && t >= from + 0.5)
                {
                    _windowReset[i] = true;
                    foreach (var m in _meters.Values)
                        m.Reset();
                }
                continue;
            }
            _windowDone[i] = true;
            _sound.ProbeListenerAt(null);
            var levels = new Dictionary<string, object>();
            foreach (var (bus, m) in _meters)
                levels[bus] = new { peakDb = Math.Round(SoundMeter.Db(m.Peak), 1), rmsDb = Math.Round(SoundMeter.Db(m.Rms), 1), samples = m.Samples };
            _levels.Add(new { window = label, from, to, levels });
        }
    }

    private static double Interp(IReadOnlyList<SoundCurvePoint> pts, double x, double absent)
    {
        // Worked out here: the end values outside the range, a straight line between two keys.
        if (pts.Count == 0)
            return absent;
        if (pts.Count == 1)
            return pts[0].Y;
        if (x <= pts[0].X)
            return pts[0].Y;
        for (var i = 1; i < pts.Count; i++)
        {
            if (x <= pts[i].X)
            {
                var a = pts[i - 1];
                var b = pts[i];
                var h = b.X - a.X;
                var u = (x - a.X) / h;
                if (a.OutTangent is { } m0 && b.InTangent is { } m1 && double.IsFinite(m0) && double.IsFinite(m1))
                    return a.Y * (1 + 2 * u) * (1 - u) * (1 - u) + m0 * h * u * (1 - u) * (1 - u) + b.Y * u * u * (3 - 2 * u) + m1 * h * u * u * (u - 1);
                if (a.OutTangent is not null && b.InTangent is not null)
                    return u < 1.0 ? a.Y : b.Y;
                return a.Y + (b.Y - a.Y) * u;
            }
        }
        return pts[^1].Y;
    }

    public void Sample(double t, RenderFrameSnapshot frame)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
            return;
        _frames++;
        DriveMusic(t);
        MeasureLevels(t);
        _sound.ForceRemoteBurn = t >= RemoteBurnFrom && t < RemoteBurnUntil;
        CheckRemote(t);
        var mix = _sound.Director.Mix;
        var gain = mix.Master * mix.Effects;
        var pressure = Math.Clamp(_sound.PressureOverrideAtm ?? _session.PrimaryAmbientPressureAtm, 0.0, 1.0);
        var air = mix.VacuumEngineGain + (1.0 - mix.VacuumEngineGain) * Math.Sqrt(pressure);
        var throttle = _session.CurrentControls.Throttle;

        // What the config implies.
        var expected = new Dictionary<string, (double Volume, double Pitch, string Clip)>();
        var running = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var def = _vessel.PartDefinitionAt(i);
            if (def is null || parts[i].PartInstanceId is not { } id || !ExhaustRules.HasEngineModule(def))
                continue;
            if (PartSoundData.TryParse(def) is not { } spec)
                continue;
            if (parts[i].EngineRunning)
                running++;
            var solid = ExhaustRules.StyleOf(def) == PlumeStyle.Solid;
            for (var v = 0; v < spec.Voices.Count; v++)
            {
                var voice = spec.Voices[v];
                if (!voice.Loop || !(voice.Role is SoundRole.Running or SoundRole.Power or SoundRole.Spool) || !parts[i].EngineRunning)
                    continue;
                if (voice.Mode >= 0 && voice.Mode != (parts[i].EngineSecondaryMode ? 1 : 0))
                    continue;
                var power = solid ? 1.0 : Math.Clamp(throttle, 0.0, 1.0);
                double vol, pitch;
                if (!voice.FromEffects && voice.Volume.Count == 0)
                {
                    vol = power;
                    pitch = Interp(voice.Pitch, power, 1.0);
                }
                else
                {
                    vol = Math.Max(0.0, Interp(voice.Volume, power, 1.0));
                    pitch = Math.Max(0.0, Interp(voice.Pitch, power, 1.0));
                }
                vol *= air * gain;
                if (vol > 0.0)
                    expected[id + "/" + v] = (vol, pitch, voice.Clip);
            }
        }
        var speed = frame.Vessels[0].AirspeedMetresPerSecond;
        var q = 0.5 * 1.225 * pressure * speed * speed;
        var windVolume = Math.Min(1.0, Math.Sqrt(q / 20000.0));
        if (windVolume * mix.Effects * mix.Master > 0.0)
            expected["air"] = (windVolume * gain, 0.8 + 0.4 * windVolume, SoundRules.WindClip);

        // What the head holds: read from the nodes.
        var players = _sound.ReadPlayers().ToDictionary(p => p.Key);
        var ensemble = SoundRules.EnsembleGain(players.Keys.Count(k => k != "air")) * SoundRules.EngineTrim; // plan 434: engines that burn together share the loudness
        var listed = _sound.Voices.Where(v => v.Loop).Select(v => v.Key).ToHashSet();
        var engineLoops = 0;
        var playing = 0;
        foreach (var (key, want) in expected)
        {
            if (!players.TryGetValue(key, out var p))
            {
                _setMismatches++;
                if (key != "air" || _setMismatches < 5)
                    _problems.Add($"t={t:F2}: expected loop {key} ({want.Clip}) is not held");
                continue;
            }
            var volume = Math.Pow(10.0, p.VolumeDb / 20.0);
            _maxVolumeError = Math.Max(_maxVolumeError, Math.Abs(volume - want.Volume * (key == "air" ? 1.0 : ensemble)));
            _maxPitchError = Math.Max(_maxPitchError, Math.Abs(p.PitchScale - want.Pitch * _sound.DopplerOf(key))); // plan 504: the rule's pitch times the Doppler factor the head held for the loop
            if (Math.Abs(_sound.DopplerOf(key) - 1.0) > 1e-12)
                _ownDopplerFree = false;
            if (p.Playing)
                playing++;
            if (key != "air")
                engineLoops++;
            if (p.Clip != want.Clip)
                _problems.Add($"t={t:F2}: loop {key} plays {p.Clip}, the config says {want.Clip}");
        }
        foreach (var key in players.Keys)
        {
            if (_sound.RemoteVoices.ContainsKey(key))
                continue; // another vessel's engine: CheckRemote holds it to its own rule
            if (!expected.ContainsKey(key))
            {
                _setMismatches++;
                if (key == "air")
                    _problems.Add($"t={t:F2}: an air loop is held with no wind");
                else
                {
                    _loopWithoutBurning++;
                    _problems.Add($"t={t:F2}: loop {key} is held but its engine is not burning");
                }
            }
        }
        if (running > 0 && engineLoops == 0 && expected.Keys.Any(k => k != "air"))
            _burningWithoutLoop++;
        _maxLoopsListed = Math.Max(_maxLoopsListed, listed.Count);
        _maxLoopsPlaying = Math.Max(_maxLoopsPlaying, playing);
        _maxEngineLoops = Math.Max(_maxEngineLoops, engineLoops);
        if (players.Count > 0)
        {
            _framesWithLoops++;
            if (double.IsNaN(_firstLoopTime))
                _firstLoopTime = t;
            _lastLoopTime = t;
        }
        foreach (var p in players.Values)
        {
            if (p.Clip.Length > 0 && !p.Playing)
                _unplayable.Add(p.Clip);
        }

        // The one-shots of this frame.
        foreach (var voice in _sound.Voices.Where(v => !v.Loop))
        {
            _clipsSeen[voice.Clip] = _clipsSeen.GetValueOrDefault(voice.Clip) + 1;
            if (!voice.Playing)
                _unplayable.Add(voice.Clip);
            if (voice.Clip == SoundRules.StagingClip)
                _stagingShots++;
        }
        var burning = running;
        var edgeShots = _sound.Voices.Count(v => !v.Loop && v.Clip != SoundRules.StagingClip);
        if (burning > _prevRunning && t >= StageAtSeconds)
            _engageShots += edgeShots;
        else if (burning < _prevRunning && throttle <= SoundRules.ThrottleUpThreshold)
            _disengageShots += edgeShots;
        else if (burning < _prevRunning)
            _flameoutShots += edgeShots;
        else
            _otherShots += edgeShots;
        _prevRunning = burning;

        foreach (var (name, at) in new[] { ("rest", 0.9), ("full", FullUntil - 0.05), ("half", HalfUntil - 0.05), ("cutoff", SecondStageAt - 0.05), ("vacuum", VacuumFrom + 0.9) })
        {
            if (!_reads.ContainsKey(name) && t >= at)
            {
                _reads[name] = new
                {
                    phase = name,
                    t = Math.Round(t, 2),
                    throttle,
                    pressureAtm = Math.Round(pressure, 4),
                    airspeed = Math.Round(speed, 2),
                    burningEngines = running,
                    loops = players.Values.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new
                    {
                        p.Key,
                        p.Clip,
                        p.Positional,
                        p.Playing,
                        volume = Math.Round(Math.Pow(10.0, p.VolumeDb / 20.0), 5),
                        volumeDb = Math.Round(p.VolumeDb, 3),
                        pitch = Math.Round(p.PitchScale, 5),
                        expectedVolume = expected.TryGetValue(p.Key, out var e) ? Math.Round(e.Volume, 5) : (double?)null,
                        expectedPitch = expected.TryGetValue(p.Key, out e) ? Math.Round(e.Pitch, 5) : (double?)null,
                        stereo = p.Stereo,
                        looping = p.Looping,
                        seconds = Math.Round(p.LengthSeconds, 3),
                    }).ToList(),
                };
            }
        }
        if (t >= 0.95 && _listenerRows.Count == 0)
            ReadListenerRows(pressure);
        if (t - _lastTrace >= 0.5)
        {
            _lastTrace = t;
            _trace.Add(new
            {
                t = Math.Round(t, 2),
                throttle,
                pressure = Math.Round(pressure, 4),
                airspeed = Math.Round(speed, 1),
                burning = running,
                loops = players.Count,
                playing,
                loudestEngine = Math.Round(expected.Where(kv => kv.Key != "air").Select(kv => kv.Value.Volume).DefaultIfEmpty(0).Max(), 4),
                wind = Math.Round(expected.TryGetValue("air", out var w) ? w.Volume : 0.0, 4),
            });
        }
    }

    private sealed record ListenerRow(string label, double pressureAtm, bool cockpit, double cutoffHz, double gainDb, double wantCutoffHz, double wantGainDb);
    private readonly List<ListenerRow> _listenerRows = new();

    /// <summary>
    /// Plan 620: the effects bus's listener low-pass and level, read back from the audio server. The live state (pad, about one atmosphere, outside) first, then the
    /// head's rule set to vacuum, air, and a cockpit in each (the next update puts the live state back); each must equal <see cref="SoundRules.ListenerCutoffHz"/>.
    /// </summary>
    private void ReadListenerRows(double livePressure)
    {
        var cases = new (string Label, double P, bool Cockpit, bool Live)[]
        {
            ("live (pad)", livePressure, false, true), ("air, outside", 1.0, false, false), ("vacuum, outside", 0.0, false, false),
            ("air, cockpit", 1.0, true, false), ("vacuum, cockpit", 0.0, true, false),
        };
        foreach (var (label, p, cockpit, live) in cases)
        {
            if (!live)
                _sound.ApplyListener(p, cockpit);
            var (cutoff, gain) = AudioBuses.ReadListener();
            var wantCutoff = SoundRules.ListenerCutoffHz(p, cockpit);
            var wantGain = SoundRules.ListenerGainDb(cockpit);
            _listenerRows.Add(new ListenerRow(label, Math.Round(p, 4), cockpit, Math.Round(cutoff, 1), Math.Round(gain, 2), Math.Round(wantCutoff, 1), wantGain));
            if (double.IsNaN(cutoff) || Math.Abs(cutoff - wantCutoff) > wantCutoff * 0.01 || Math.Abs(gain - wantGain) > 0.01)
                _problems.Add($"listener row '{label}': cutoff {cutoff} Hz and {gain} dB, the rule says {wantCutoff} Hz and {wantGain} dB");
        }
        var byLabel = _listenerRows.ToDictionary(r => r.label);
        if (!(byLabel["vacuum, outside"].cutoffHz < byLabel["air, outside"].cutoffHz * 0.2))
            _problems.Add("the vacuum cutoff is not well under the air cutoff");
        if (!(byLabel["air, cockpit"].cutoffHz < byLabel["air, outside"].cutoffHz))
            _problems.Add("the cockpit cutoff is not under the outside cutoff");
    }

    /// <summary>
    /// Other vessels' engines (plan 399): while they are forced to burn, every remote loop's node volume must equal the level worked out here, the voice at full power times
    /// the air gain, the settings and the distance rule (1 inside 40 m, 40 / d beyond, none past 5 km), and a remote engine beyond 5 km must hold no loop.
    /// </summary>
    private void CheckRemote(double t)
    {
        if (t < RemoteBurnFrom + 1.0 || t >= RemoteBurnUntil)
            return;
        var mix = _sound.Director.Mix;
        var pressure = Math.Clamp(_sound.PressureOverrideAtm ?? _session.PrimaryAmbientPressureAtm, 0.0, 1.0);
        var air = mix.VacuumEngineGain + (1.0 - mix.VacuumEngineGain) * Math.Sqrt(pressure);
        var players = _sound.ReadPlayers().ToDictionary(p => p.Key);
        var ensemble = SoundRules.EnsembleGain(players.Keys.Count(k => k != "air")) * SoundRules.EngineTrim;
        _remoteFramesChecked++;
        foreach (var (key, info) in _sound.RemoteVoices)
        {
            if (!info.Voice.Loop || !(info.Voice.Role is SoundRole.Running or SoundRole.Power or SoundRole.Spool))
                continue;
            _maxRemoteDistance = Math.Max(_maxRemoteDistance, info.Distance);
            _minRemoteDistance = Math.Min(_minRemoteDistance, info.Distance);
            var reach = info.Distance > 5000.0 ? 0.0 : info.Distance <= 40.0 ? 1.0 : 40.0 / info.Distance;
            double level;
            if (!info.Voice.FromEffects && info.Voice.Volume.Count == 0)
                level = 1.0;
            else
                level = Math.Max(0.0, Interp(info.Voice.Volume, 1.0, 1.0));
            var want = level * air * mix.Master * mix.Effects * reach * ensemble;
            if (!players.TryGetValue(key, out var p))
            {
                if (want > 0.0)
                    _problems.Add($"t={t:F2}: remote loop {key} ({info.Distance:F0} m) is not held, it should play at {want:F4}");
                continue;
            }
            if (want <= 0.0)
            {
                _problems.Add($"t={t:F2}: remote loop {key} ({info.Distance:F0} m) is held but should be silent");
                continue;
            }
            _remoteLoopsChecked++;
            _maxRemoteError = Math.Max(_maxRemoteError, Math.Abs(Math.Pow(10.0, p.VolumeDb / 20.0) - want));
            if (p.Positional == false)
                _problems.Add($"t={t:F2}: remote loop {key} is not placed at its part");
        }
    }

    /// <summary>
    /// The music (plan 399): the hub's track is asked for at 1 s, the editor's at 25 s. At 24 s and 40 s of the run the player must hold the asked-for track, playing, and once it
    /// has faded in (its fade is 1) its volume must be the rule's (master times music) in decibels.
    /// </summary>
    private void DriveMusic(double t)
    {
        if (_music is null)
            return;
        if (!_hubAsked && t >= 1.0)
        {
            _hubAsked = true;
            _music.Play(SoundRules.HubMusicClip);
            _music.PlayAmbience(SoundRules.AmbienceClip(SoundRules.AmbienceContext.Hub));
        }
        if (!_editorAsked && t >= 25.0)
        {
            _musicAtHub = _music.PlayingClip;
            _musicHubDb = _music.VolumeDb;
            _musicHubFade = _music.Fade;
            _musicHubPlaying = _music.IsPlaying;
            _ambAtHub = _music.AmbienceClip;
            _ambHubDb = _music.AmbienceVolumeDb;
            _ambHubFade = _music.AmbienceFade;
            _ambHubPlaying = _music.AmbienceIsPlaying;
            _editorAsked = true;
            _music.Play(SoundRules.EditorMusicClip);
            _music.PlayAmbience(SoundRules.AmbienceClip(SoundRules.AmbienceContext.Vab));
        }
        // Plan 617: one bed after another; each is read just before the next is asked for, and must hold the asked clip, playing, at the rule's volume once faded in.
        var slot = (int)Math.Floor((t - ExtraBedsFrom) / ExtraBedSeconds);
        if (t >= ExtraBedsFrom && slot >= 0 && slot < ExtraBeds.Length && _extraBedsAsked == slot)
        {
            _music.PlayAmbience(ExtraBeds[slot]);
            _extraBedsAsked++;
        }
        var readSlot = (int)Math.Floor((t - ExtraBedsFrom + 0.4) / ExtraBedSeconds) - 1;
        if (readSlot >= 0 && readSlot < ExtraBeds.Length && _extraBedsRead == readSlot && _extraBedsAsked > readSlot)
        {
            _extraBedReads.Add(new ExtraBedRead(ExtraBeds[readSlot], _music.AmbienceClip, _music.AmbienceIsPlaying, _music.AmbienceFade, _music.AmbienceVolumeDb));
            _extraBedsRead++;
        }
        if (_editorAsked && t >= EditorReadAt && !_editorRead)
        {
            _editorRead = true;
            _musicAtEditor = _music.PlayingClip;
            _musicEditorDb = _music.VolumeDb;
            _musicEditorFade = _music.Fade;
            _musicEditorPlaying = _music.IsPlaying;
            _ambAtEditor = _music.AmbienceClip;
            _ambEditorDb = _music.AmbienceVolumeDb;
            _ambEditorFade = _music.AmbienceFade;
            _ambEditorPlaying = _music.AmbienceIsPlaying;
        }
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        if (_frames == 0) _problems.Add("no frame was checked");
        if (_maxEngineLoops == 0) _problems.Add("no engine loop was ever held");
        if (_maxLoopsPlaying == 0) _problems.Add("no loop was ever playing");
        if (_setMismatches > 0) _problems.Add($"{_setMismatches} loop set mismatches");
        if (_burningWithoutLoop > 0) _problems.Add($"{_burningWithoutLoop} frames with a burning engine and no engine loop");
        if (_maxVolumeError > VolumeTolerance) _problems.Add($"loop volume differs from the rule by {_maxVolumeError}");
        if (_maxPitchError > PitchTolerance) _problems.Add($"loop pitch differs from the rule by {_maxPitchError}");
        if (!_ownDopplerFree) _problems.Add("the controlled vessel's own loops were Doppler shifted");
        if (_engageShots == 0) _problems.Add("no engage voice was started at ignition");
        if (_disengageShots == 0) _problems.Add("no disengage voice was started at the throttle cut");
        var musicWant = Math.Clamp(_sound.Director.Mix.Master * _sound.Director.Mix.Music, 0.0, 1.0);
        if (_music is not null)
        {
            if (_musicAtHub != SoundRules.HubMusicClip || !_musicHubPlaying) _problems.Add($"the hub track is not playing at 25 s ({_musicAtHub ?? "none"})");
            if (_musicAtEditor != SoundRules.EditorMusicClip || !_musicEditorPlaying) _problems.Add($"the editor track is not playing at the end ({_musicAtEditor ?? "none"})");
            if (_musicHubFade >= 1.0 && Math.Abs(_musicHubDb - FlightSound.LinearToDb(musicWant)) > 0.05) _problems.Add($"hub track volume {_musicHubDb} dB, the rule says {FlightSound.LinearToDb(musicWant)}");
            if (_musicEditorFade >= 1.0 && Math.Abs(_musicEditorDb - FlightSound.LinearToDb(musicWant)) > 0.05) _problems.Add($"editor track volume {_musicEditorDb} dB, the rule says {FlightSound.LinearToDb(musicWant)}");
            var hubAmb = SoundRules.AmbienceClip(SoundRules.AmbienceContext.Hub);
            var vabAmb = SoundRules.AmbienceClip(SoundRules.AmbienceContext.Vab);
            var ambWant = FlightSound.LinearToDb(musicWant * SoundRules.AmbienceLevel);
            if (_ambAtHub != hubAmb || !_ambHubPlaying) _problems.Add($"the hub ambience is not playing at 25 s ({_ambAtHub ?? "none"})");
            if (_ambAtEditor != vabAmb || !_ambEditorPlaying) _problems.Add($"the editor ambience is not playing at the end ({_ambAtEditor ?? "none"})");
            if (_extraBedReads.Count != ExtraBeds.Length) _problems.Add($"{_extraBedReads.Count} of {ExtraBeds.Length} extra ambience beds were read");
            for (var i = 0; i < _extraBedReads.Count; i++)
            {
                var read = _extraBedReads[i];
                if (!string.Equals(read.clip, ExtraBeds[i], StringComparison.Ordinal) || !read.playing)
                    _problems.Add($"extra ambience bed {i} ({ExtraBeds[i]}) is not playing ({read.clip ?? "none"})");
                else if (read.fade >= 1.0 && Math.Abs(read.volumeDb - ambWant) > 0.05)
                    _problems.Add($"extra ambience bed {ExtraBeds[i]} volume {read.volumeDb} dB, the rule says {ambWant}");
            }
            if (_ambHubFade >= 1.0 && Math.Abs(_ambHubDb - ambWant) > 0.05) _problems.Add($"hub ambience volume {_ambHubDb} dB, the rule says {ambWant}");
            if (_ambEditorFade >= 1.0 && Math.Abs(_ambEditorDb - ambWant) > 0.05) _problems.Add($"editor ambience volume {_ambEditorDb} dB, the rule says {ambWant}");
        }
        if (_remoteLoopsChecked == 0) _problems.Add("no remote engine loop was held while the other vessels were forced to burn");
        if (_maxRemoteError > VolumeTolerance) _problems.Add($"a remote loop's volume differs from the rule by {_maxRemoteError}");
        if (_listenerRows.Count == 0) _problems.Add("no listener-effect row was read");
        if (_unplayable.Count > 0) _problems.Add("clips not playable: " + string.Join(", ", _unplayable));
        Failed = _problems.Count > 0;
        return new
        {
            music = _music is null ? null : new
            {
                hubTrack = _musicAtHub, hubPlaying = _musicHubPlaying, hubFade = _musicHubFade, hubVolumeDb = _musicHubDb,
                editorTrack = _musicAtEditor, editorPlaying = _musicEditorPlaying, editorFade = _musicEditorFade, editorVolumeDb = _musicEditorDb,
                expectedDb = FlightSound.LinearToDb(musicWant),
                ambienceHub = _ambAtHub, ambienceHubPlaying = _ambHubPlaying, ambienceHubFade = _ambHubFade, ambienceHubVolumeDb = _ambHubDb,
                ambienceEditor = _ambAtEditor, ambienceEditorPlaying = _ambEditorPlaying, ambienceEditorFade = _ambEditorFade, ambienceEditorVolumeDb = _ambEditorDb,
                extraBeds = _extraBedReads,
                ambienceExpectedDb =FlightSound.LinearToDb(musicWant * SoundRules.AmbienceLevel),
            },
            maxDopplerShiftRemote = _sound.MaxDopplerShift,
            ownLoopsDopplerFree = _ownDopplerFree,
            busLevels = _levels,
            listenerRows = _listenerRows,
            remote = new { forcedBurnFrames = _remoteFramesChecked, loopsChecked = _remoteLoopsChecked, maxVolumeError = _maxRemoteError, nearestM = _minRemoteDistance, farthestM = _maxRemoteDistance },
            remoteEnginesMax = _sound.MaxRemoteEngines,
            remoteLoopsMax = _sound.MaxRemoteLoops,
            rcsLoopsMax = _sound.MaxRcsLoops,
            chuteInputsMax = _sound.MaxChuteInputs,
            framesChecked = _frames,
            framesWithLoops = _framesWithLoops,
            firstLoopAt = _firstLoopTime,
            lastLoopAt = _lastLoopTime,
            maxLoopsListed = _maxLoopsListed,
            maxLoopsPlaying = _maxLoopsPlaying,
            maxEngineLoops = _maxEngineLoops,
            maxVolumeError = _maxVolumeError,
            maxPitchError = _maxPitchError,
            loopSetMismatches = _setMismatches,
            burningWithoutLoopFrames = _burningWithoutLoop,
            engageVoicesStarted = _engageShots,
            disengageVoicesStarted = _disengageShots,
            flameoutVoicesStarted = _flameoutShots,
            stagingClipStarts = _stagingShots,
            otherShotVoices = _otherShots,
            stagingSerial = _session.StagingSerial,
            lastStagingDecouplers = _session.LastStagingDecouplers,
            oneShotClipsSeen = _clipsSeen,
            clipsNotPlayable = _unplayable.ToList(),
            reads = new[] { "rest", "full", "half", "cutoff", "vacuum" }.Where(_reads.ContainsKey).Select(k => _reads[k]).ToList(),
            trace = _trace,
            problems = _problems.Take(40).ToList(),
            failed = Failed,
        };
    }
}
