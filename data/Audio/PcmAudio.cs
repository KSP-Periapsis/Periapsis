// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Audio;

/// <summary>
/// Decoded audio held in memory (plan 315): interleaved samples in -1..1, whatever the source depth. Engine-agnostic; each head turns it into its own
/// clip type at load time. Never written to disk and never part of a commit or release (AGENTS.md: no game content redistributed).
/// </summary>
public sealed class PcmAudio
{
    public PcmAudio(int channels, int sampleRate, float[] samples)
    {
        Guard.ThrowIfNull(samples);
        if (channels < 1)
            throw new ArgumentOutOfRangeException(nameof(channels));
        if (sampleRate < 1)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        Channels = channels;
        SampleRate = sampleRate;
        Samples = samples;
    }

    /// <summary>Channel count (1 mono, 2 stereo).</summary>
    public int Channels { get; }

    /// <summary>Frames per second.</summary>
    public int SampleRate { get; }

    /// <summary>Interleaved samples, -1..1.</summary>
    public float[] Samples { get; }

    /// <summary>Frames (one sample per channel).</summary>
    public int FrameCount => Samples.Length / Channels;

    /// <summary>Length in seconds.</summary>
    public double DurationSeconds => (double)FrameCount / SampleRate;

    /// <summary>The samples as little-endian signed 16-bit bytes (what an engine's 16-bit stream wants), clipped to range.</summary>
    public byte[] ToPcm16Bytes()
    {
        var bytes = new byte[Samples.Length * 2];
        for (var i = 0; i < Samples.Length; i++)
        {
            var v = (int)Math.Round(Math.Max(-1f, Math.Min(1f, Samples[i])) * 32767.0);
            bytes[2 * i] = (byte)(v & 0xFF);
            bytes[2 * i + 1] = (byte)((v >> 8) & 0xFF);
        }
        return bytes;
    }
}
