// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1627 (ADR-020): the engine's audio types 3 corpus DLLs bind to (census: Contract Configurator, Firespitter, RasterPropMonitor). Members are the
// script reference's. The layer plays nothing: a source keeps its settings and a playing flag, so a mod that starts and stops its sound sees the state it
// set [H: our head plays its own sounds; mod sounds through the layer are not heard].
namespace UnityEngine
{
    /// <summary>A sound asset: its name and length (no samples are loaded).</summary>
    public class AudioClip : Object
    {
        public float length { get; set; }

        public int channels { get; set; } = 1;

        public int frequency { get; set; } = 44100;

        public int samples => (int)(length * frequency);

        public bool loadInBackground { get; set; }
    }

    /// <summary>How a 3-D sound fades with distance (values from the script reference's order [P]).</summary>
    public enum AudioRolloffMode
    {
        Logarithmic = 0,
        Linear = 1,
        Custom = 2,
    }

    /// <summary>A sound player on an object.</summary>
    public class AudioSource : Behaviour
    {
        /// <summary>Plan 2119 (slice 4): plays a clip at a point (KIS's drop and pick-up sounds). The stand-in is silent [H: the head plays no mod sound yet].</summary>
        public static void PlayClipAtPoint(AudioClip clip, Vector3 position)
        {
        }

        /// <inheritdoc cref="PlayClipAtPoint(AudioClip, Vector3)"/>
        public static void PlayClipAtPoint(AudioClip clip, Vector3 position, float volume)
        {
        }

        public AudioClip clip { get; set; }

        public float volume { get; set; } = 1f;

        public float pitch { get; set; } = 1f;

        public bool loop { get; set; }

        public bool mute { get; set; }

        public bool playOnAwake { get; set; } = true;

        public float dopplerLevel { get; set; } = 1f;

        public float spatialBlend { get; set; }

        public float panStereo { get; set; }

        public int priority { get; set; } = 128;

        public float minDistance { get; set; } = 1f;

        public float maxDistance { get; set; } = 500f;

        public AudioRolloffMode rolloffMode { get; set; }

        public float time { get; set; }

        public bool isPlaying { get; private set; }

        public void Play() => isPlaying = clip != null;

        public void Play(ulong delay) => Play();

        public void PlayDelayed(float delay) => Play();

        public void PlayOneShot(AudioClip clip)
        {
        }

        public void PlayOneShot(AudioClip clip, float volumeScale)
        {
        }

        public void Stop() => isPlaying = false;

        public void Pause() => isPlaying = false;

        public void UnPause() => isPlaying = clip != null;
    }

    /// <summary>The listener (one per scene; nothing is heard through the layer).</summary>
    public class AudioListener : Behaviour
    {
        public static float volume { get; set; } = 1f;

        public static bool pause { get; set; }
    }
}
