// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Harness meter (plan 434): an <c>AudioEffectCapture</c> as the last effect of a bus, drained into a peak and an RMS (of the stereo samples, as linear amplitude
/// where 1 is full scale) for as long as it is not reset. Works under the dummy audio driver, so a run is silent on the speakers.
/// </summary>
public sealed class SoundMeter
{
    private readonly AudioEffectCapture _capture = new() { BufferLength = 0.5f };
    private double _peak, _sumSquares;
    private long _samples;

    public SoundMeter(string bus)
    {
        var index = AudioServer.GetBusIndex(bus);
        AudioServer.AddBusEffect(index, _capture);
    }

    /// <summary>Reads what the bus mixed since the last call.</summary>
    public void Drain()
    {
        var available = _capture.GetFramesAvailable();
        if (available <= 0)
            return;
        var buffer = _capture.GetBuffer(available);
        foreach (var frame in buffer)
        {
            var l = Math.Abs((double)frame.X);
            var r = Math.Abs((double)frame.Y);
            _peak = Math.Max(_peak, Math.Max(l, r));
            _sumSquares += l * l + r * r;
            _samples += 2;
        }
    }

    public void Reset()
    {
        Drain();
        _peak = 0;
        _sumSquares = 0;
        _samples = 0;
    }

    public long Samples => _samples;

    public double Peak => _peak;

    public double Rms => _samples == 0 ? 0.0 : Math.Sqrt(_sumSquares / _samples);

    public static double Db(double linear) => linear <= 1e-6 ? -120.0 : 20.0 * Math.Log10(linear);
}
