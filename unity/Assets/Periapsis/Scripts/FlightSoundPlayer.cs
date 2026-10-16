// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Audio;
using Periapsis.Data.Parts;
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The Unity head's sound (plan 315): maps the shared <see cref="FlightSoundDirector"/>'s loops and one-shots onto <see cref="AudioSource"/>s. Which sound plays at
    /// what volume and pitch is entirely the director's (the Godot head's <c>FlightSound</c> maps the same output onto its own players); this component loads clips
    /// from the install at runtime (<see cref="InstallAudioLoader"/>, nothing is cached on disk), keeps one source per loop key and sets <c>volume</c> and
    /// <c>pitch</c> from the rule's numbers.
    /// </summary>
    /// <remarks>
    /// Sources live under this object, not under the part: a staging rebuilds the part objects and a loop parented there would restart. A 3D (engine) source follows its
    /// part's position each frame. An <see cref="AudioSource"/> volume is capped at 1 where the Godot players take decibels, so a loud <c>EFFECTS</c> curve (a jet's 1.5)
    /// is clamped here. A clip this build cannot decode (an embedded Vorbis clip, docs/08 section 2.2.7) is logged once and plays nothing.
    /// </remarks>
    public sealed class FlightSoundPlayer : MonoBehaviour
    {
        /// <summary>Distance, metres, over which an engine's sound falls by the inverse rule (the source's min distance). Project choice, same as the Godot head's.</summary>
        public const float EngineUnitSize = 40f;

        private sealed class LoopSource
        {
            public AudioSource Source;
            public bool Positional;
        }

        private static SoundSettings _mix;

        /// <summary>The volumes as last read or set (the settings file's, or the defaults).</summary>
        public static SoundSettings Mix
        {
            get
            {
                if (_mix == null)
                {
                    try { _mix = GameSettingsStore.Load().Sound ?? SoundSettings.CreateDefault(); }
                    catch (Exception) { _mix = SoundSettings.CreateDefault(); }
                }
                return _mix;
            }
        }

        /// <summary>Stores the volumes (carrying every other category of the file across) and applies them from the next frame.</summary>
        public static void SetMix(SoundSettings sound)
        {
            _mix = sound;
            GameSettingsStore.Save(GameSettingsStore.Load().WithSound(sound));
        }

        /// <summary>The button click, set by the first player that is created (a button has no reference to one).</summary>
        public static void Click()
        {
            if (_instance != null && _instance._loader != null)
                _instance.PlayShot(_instance._director.UiClick(), null);
        }

        private static FlightSoundPlayer _instance;

        private readonly FlightSoundDirector _director = new FlightSoundDirector();
        private readonly Dictionary<string, EngineSoundSource> _sources = new Dictionary<string, EngineSoundSource>(StringComparer.Ordinal);
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly HashSet<string> _reported = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, LoopSource> _loops = new Dictionary<string, LoopSource>(StringComparer.Ordinal);
        private readonly List<EngineSoundInput> _engines = new List<EngineSoundInput>();
        private readonly Dictionary<string, Transform> _partTransforms = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private InstallAudioLoader _loader;
        private float _nextListenerCheck;

        /// <summary>The director (its mix follows the settings each feed).</summary>
        public FlightSoundDirector Director => _director;

        /// <summary>How many loop sources are live (harness).</summary>
        public int LiveLoops => _loops.Count;

        /// <summary>What a live loop source holds (harness): its volume, pitch and play state.</summary>
        public bool TryReadLoop(string key, out float volume, out float pitch, out bool playing)
        {
            volume = pitch = 0f;
            playing = false;
            if (!_loops.TryGetValue(key, out var loop) || loop.Source == null)
                return false;
            volume = loop.Source.volume;
            pitch = loop.Source.pitch;
            playing = loop.Source.isPlaying;
            return true;
        }

        private void Awake()
        {
            _instance = this;
            Periapsis.UnityIntegration.Ui.UiKit.Clicked = Click;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
                Periapsis.UnityIntegration.Ui.UiKit.Clicked = null;
            }
        }

        /// <summary>
        /// One frame for the controlled vessel. <paramref name="partObjects"/> are the part objects in the snapshot's order and <paramref name="definitions"/> their
        /// part definitions by index. <paramref name="silent"/> is true while the flight is paused or time-warped: every loop stops and nothing starts, and the director is
        /// not stepped, so the first frame after it only records state.
        /// </summary>
        public void Feed(
            string installRoot, DemoFreePlaySession session, RenderVesselSnapshot vessel, IReadOnlyList<GameObject> partObjects,
            IReadOnlyDictionary<int, PartDefinition> definitions, bool silent)
        {
            EnsureListener();
            _director.Mix = Mix;
            if (silent || vessel.Parts == null)
            {
                StopAll();
                _director.Reset(); // what changed while silent is not an event when the sound comes back
                return;
            }
            if (_loader == null)
                _loader = new InstallAudioLoader(installRoot);

            _engines.Clear();
            _partTransforms.Clear();
            var throttle = session.CurrentControls.Throttle;
            for (var i = 0; i < vessel.Parts.Count; i++)
            {
                var part = vessel.Parts[i];
                if (part.PartInstanceId == null)
                    continue;
                if (!_sources.TryGetValue(part.PartName, out var source))
                {
                    PartDefinition definition = null;
                    if (definitions != null)
                        definitions.TryGetValue(i, out definition);
                    source = EngineSoundSource.From(definition);
                    _sources[part.PartName] = source;
                }
                if (source == null)
                    continue;
                _engines.Add(new EngineSoundInput(part.PartInstanceId, source, part.EngineRunning, throttle));
                if (partObjects != null && i < partObjects.Count && partObjects[i] != null)
                    _partTransforms[part.PartInstanceId] = partObjects[i].transform;
            }

            var frame = _director.Step(
                _engines, session.PrimaryAmbientPressureAtm, vessel.AirspeedMetresPerSecond, session.StagingSerial, session.LastStagingDecouplers);
            ApplyLoops(frame);
            foreach (var shot in frame.Shots)
                PlayShot(shot, shot.PartKey);
        }

        private void ApplyLoops(SoundFrame frame)
        {
            var listed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var loop in frame.Loops)
            {
                listed.Add(loop.Key);
                var positional = loop.PartKey != null && _partTransforms.ContainsKey(loop.PartKey);
                if (!_loops.TryGetValue(loop.Key, out var entry) || entry.Source == null || entry.Positional != positional)
                {
                    if (entry != null && entry.Source != null)
                        Destroy(entry.Source.gameObject);
                    entry = CreateLoop(loop, positional);
                    _loops[loop.Key] = entry;
                }
                if (entry.Source == null)
                    continue;
                entry.Source.volume = Mathf.Clamp01((float)loop.Volume);
                entry.Source.pitch = Mathf.Max(0.01f, (float)loop.Pitch);
                if (loop.PartKey != null && _partTransforms.TryGetValue(loop.PartKey, out var part) && part != null)
                    entry.Source.transform.position = part.position;
            }

            List<string> gone = null;
            foreach (var key in _loops.Keys)
            {
                if (!listed.Contains(key))
                    (gone ??= new List<string>()).Add(key);
            }
            if (gone != null)
            {
                foreach (var key in gone)
                {
                    if (_loops[key].Source != null)
                        Destroy(_loops[key].Source.gameObject);
                    _loops.Remove(key);
                }
            }
        }

        private LoopSource CreateLoop(SoundLoop loop, bool positional)
        {
            var go = new GameObject("Loop_" + loop.Key.Replace('/', '_'));
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = ClipFor(loop.Clip);
            source.loop = true;
            source.playOnAwake = false;
            ConfigureSpatial(source, positional);
            if (source.clip != null)
                source.Play();
            return new LoopSource { Source = source, Positional = positional };
        }

        private void PlayShot(SoundShot shot, string partKey)
        {
            var clip = ClipFor(shot.Clip);
            if (clip == null)
                return;
            var positional = partKey != null && _partTransforms.ContainsKey(partKey);
            var go = new GameObject("Shot_" + shot.Clip);
            go.transform.SetParent(transform, false);
            if (positional && _partTransforms[partKey] != null)
                go.transform.position = _partTransforms[partKey].position;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = Mathf.Clamp01((float)shot.Volume);
            source.pitch = Mathf.Max(0.01f, (float)shot.Pitch);
            source.playOnAwake = false;
            ConfigureSpatial(source, positional);
            source.Play();
            Destroy(go, clip.length / source.pitch + 0.25f);
        }

        private static void ConfigureSpatial(AudioSource source, bool positional)
        {
            source.spatialBlend = positional ? 1f : 0f;
            if (positional)
            {
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = EngineUnitSize;
                source.maxDistance = 50000f;
            }
        }

        private void StopAll()
        {
            foreach (var loop in _loops.Values)
            {
                if (loop.Source != null)
                    Destroy(loop.Source.gameObject);
            }
            _loops.Clear();
        }

        private AudioClip ClipFor(string name)
        {
            if (_clips.TryGetValue(name, out var cached))
                return cached;
            if (_loader == null)
                return null;
            AudioClip clip = null;
            var result = _loader.Load(name);
            if (result.IsLoaded && result.Audio != null)
            {
                var audio = result.Audio;
                clip = AudioClip.Create(name, audio.FrameCount, audio.Channels, audio.SampleRate, false);
                clip.SetData(audio.Samples, 0);
            }
            else if (_reported.Add(name))
            {
                Debug.Log("[Periapsis] sound: " + name + " not played (" + result.Status + ": " + result.Detail + ")");
            }
            _clips[name] = clip;
            return clip;
        }

        /// <summary>A scene with no listener is silent: add one to the main camera when none exists (checked once a second, the camera may be built late).</summary>
        private void EnsureListener()
        {
            if (Time.unscaledTime < _nextListenerCheck)
                return;
            _nextListenerCheck = Time.unscaledTime + 1f;
            if (FindFirstObjectByType<AudioListener>() != null)
                return;
            var camera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (camera != null)
                camera.gameObject.AddComponent<AudioListener>();
        }
    }
}
