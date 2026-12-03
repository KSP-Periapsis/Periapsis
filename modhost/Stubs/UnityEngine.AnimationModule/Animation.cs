// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Collections.Generic;
using Periapsis.ModHost.Native.Engine;

// Plan 1610 (ADR-020): the legacy animation player a compiled mod binds to (type references into UnityEngine.AnimationModule). It plays
// no geometry: it keeps each clip's time, speed, weight and wrap mode so a mod that waits for a clip, reads its length or asks whether it
// plays sees what the engine would report. The host fills in the clips (name and length) from our model reader.
namespace UnityEngine
{
    /// <summary>A clip: a name and a length in seconds.</summary>
    public sealed class AnimationClip : Object
    {
        public float length { get; set; }

        public WrapMode wrapMode { get; set; } = WrapMode.Default;

        /// <summary>
        /// Plan 1983: the model's transform curves at a clip time, set by the host (which reads the model's clips and resolves their targets). Called for
        /// each enabled state after its time moves, in <see cref="Animation.Sample"/> and each tick; null for a clip the host did not bind.
        /// </summary>
        public System.Action<double> Pose { get; set; }
    }

    /// <summary>Plan 1621: how a clip mixes (Near Future Propulsion sets it, modsigs). Values <c>[P]</c> (the script reference's order).</summary>
    /// <summary>Plan 1628: off-screen behaviour of an animation player (script reference values [P]).</summary>
    public enum AnimationCullingType
    {
        AlwaysAnimate = 0,
        BasedOnRenderers = 1,
    }

    public enum AnimationBlendMode
    {
        Blend = 0,
        Additive = 1,
    }

    /// <summary>One clip's playback state in an <see cref="Animation"/>.</summary>
    public sealed partial class AnimationState : TrackedReference
    {
        internal AnimationState(AnimationClip clip)
        {
            this.clip = clip;
            name = clip.name;
        }

        public AnimationClip clip { get; }

        public string name { get; set; }

        /// <summary>Plan 1621: how the clip mixes with others (kept; nothing is posed).</summary>
        public AnimationBlendMode blendMode { get; set; }

        public bool enabled { get; set; }

        public float weight { get; set; }

        public float speed { get; set; } = 1f;

        /// <summary>Plan 1648: the speed in clip lengths per second (script reference); setting it sets <see cref="speed"/>.</summary>
        public float normalizedSpeed
        {
            get => length > 0f ? speed / length : speed;
            set => speed = length > 0f ? value * length : value;
        }

        public float time { get; set; }

        public float length => clip.length;

        public WrapMode wrapMode { get; set; } = WrapMode.Default;

        public int layer { get; set; }

        /// <summary>The time as a share of the length (script reference: "A value of 1 is the end of the animation").</summary>
        public float normalizedTime
        {
            get => length > 0f ? time / length : 0f;
            set => time = value * length;
        }
    }

    /// <summary>
    /// The legacy animation component. A state plays while it is enabled; a clip that is not looped stops at its end (Once and Default:
    /// disabled with its time back at the start; ClampForever: held at the end, still playing), per the script reference's WrapMode page.
    /// Default as Once is <c>[H]</c> (Default means "the clip's own setting", which the host does not know).
    /// </summary>
    public sealed class Animation : Behaviour, IEnumerable, IEngineTickable
    {
        private readonly Dictionary<string, AnimationState> _states = new Dictionary<string, AnimationState>();

        /// <summary>Plan 1988: the states that reached the end of a non-looping clip this tick; <see cref="Sample"/> poses their last frame, then stops them.</summary>
        private readonly List<AnimationState> _ending = new List<AnimationState>();

        /// <summary>Plan 1628: when the player stops animating off screen (kept; the stand-in always advances) [H].</summary>
        public AnimationCullingType cullingType { get; set; } = AnimationCullingType.AlwaysAnimate;

        public AnimationClip clip { get; set; }

        public bool playAutomatically { get; set; } = true;

        public WrapMode wrapMode { get; set; } = WrapMode.Default;

        /// <summary>Adds a clip (the host's way in, and the script reference's <c>AddClip</c>).</summary>
        public void AddClip(AnimationClip c, string newName)
        {
            c.name = newName;
            _states[newName] = new AnimationState(c);
            if (clip == null)
                clip = c;
        }

        public int GetClipCount() => _states.Count;

        public AnimationState this[string name] => _states.TryGetValue(name, out var s) ? s : null;

        public IEnumerator GetEnumerator() => _states.Values.GetEnumerator();

        public bool isPlaying
        {
            get
            {
                foreach (var s in _states.Values)
                    if (s.enabled)
                        return true;
                return false;
            }
        }

        public bool IsPlaying(string name) => this[name] is { } s && s.enabled;

        public bool Play() => clip != null && Play(clip.name);

        public bool Play(string animation)
        {
            if (this[animation] is not { } s)
                return false;
            foreach (var other in _states.Values)
                if (other != s)
                    other.enabled = false;
            s.enabled = true;
            s.weight = 1f;
            _ending.Remove(s);
            return true;
        }

        public void Blend(string animation) => Blend(animation, 1f);

        public void Blend(string animation, float targetWeight)
        {
            if (this[animation] is { } s)
            {
                s.enabled = true;
                _ending.Remove(s);
                s.weight = targetWeight;
            }
        }

        public void Blend(string animation, float targetWeight, float fadeLength) => Blend(animation, targetWeight);

        public void CrossFade(string animation) => Play(animation);

        public void CrossFade(string animation, float fadeLength) => Play(animation);

        public void Stop()
        {
            foreach (var s in _states.Values)
            {
                s.enabled = false;
                s.time = 0f;
            }
        }

        public void Stop(string name)
        {
            if (this[name] is { } s)
            {
                s.enabled = false;
                s.time = 0f;
            }
        }

        /// <summary>
        /// Applies the states' poses: each enabled state's clip poses the model at the state's time (plan 1983; a clip with no host pose poses nothing).
        /// A non-looping state that reached its end this tick is still enabled here, so its last frame is posed; then it stops and rewinds (plan 1988).
        /// </summary>
        public void Sample()
        {
            foreach (var s in _states.Values)
                if (s.enabled)
                    s.clip.Pose?.Invoke(s.time);
            foreach (var s in _ending)
            {
                s.enabled = false;
                s.time = 0f;
            }
            _ending.Clear();
        }

        void IEngineTickable.EngineTick(float deltaTime)
        {
            AdvanceStates(deltaTime);
            Sample();
        }

        private void AdvanceStates(float deltaTime)
        {
            foreach (var s in _states.Values)
            {
                if (!s.enabled)
                    continue;
                s.time += s.speed * deltaTime;
                var mode = s.wrapMode == WrapMode.Default ? wrapMode : s.wrapMode;
                var atEnd = s.speed >= 0f ? s.time >= s.length : s.time <= 0f;
                if (!atEnd)
                    continue;
                switch (mode)
                {
                    case WrapMode.Loop:
                        s.time = s.length > 0f ? (s.time % s.length + s.length) % s.length : 0f;
                        break;
                    case WrapMode.PingPong:
                        s.speed = -s.speed;
                        s.time = s.speed < 0f ? s.length : 0f;
                        break;
                    case WrapMode.ClampForever:
                        s.time = s.speed >= 0f ? s.length : 0f;
                        break;
                    default:
                        // Once (= Clamp) and Default: the last frame is held for this tick's Sample, then the state stops and rewinds (script reference,
                        // WrapMode.Once; plan 1988 for the posed end frame).
                        s.time = s.speed >= 0f ? s.length : 0f;
                        _ending.Add(s);
                        break;
                }
            }
        }
    }
}
