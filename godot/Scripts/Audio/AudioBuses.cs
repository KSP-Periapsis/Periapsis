// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>The audio buses (plan 434): effects, interface and music, each sending to Master, created once at run time.</summary>
public static class AudioBuses
{
    public const string Effects = "Effects", Interface = "Interface", Music = "Music";

    /// <summary>Where the hard limiters stop the effects bus and the master bus, decibels below full scale. Project choice.</summary>
    public const float EffectsCeilingDb = -3f, MasterCeilingDb = -1f;

    private static bool _ready;

    public static bool Has(string bus) => AudioServer.GetBusIndex(bus) >= 0;

    /// <summary>Sets the effects bus's listener low-pass and level (plan 620); writes only when a value moved, so a steady flight costs two comparisons.</summary>
    public static void SetListener(double cutoffHz, double gainDb)
    {
        var bus = AudioServer.GetBusIndex(Effects);
        if (bus < 0)
            return;
        if (Math.Abs(AudioServer.GetBusVolumeDb(bus) - (float)gainDb) > 1e-3)
            AudioServer.SetBusVolumeDb(bus, (float)gainDb);
        for (var i = 0; i < AudioServer.GetBusEffectCount(bus); i++)
        {
            if (AudioServer.GetBusEffect(bus, i) is AudioEffectLowPassFilter f)
            {
                if (Math.Abs(f.CutoffHz - cutoffHz) > cutoffHz * 0.005)
                    f.CutoffHz = (float)cutoffHz;
                return;
            }
        }
    }

    /// <summary>The effects bus's listener low-pass cutoff and level now (harness).</summary>
    public static (double CutoffHz, double GainDb) ReadListener()
    {
        var bus = AudioServer.GetBusIndex(Effects);
        if (bus < 0)
            return (double.NaN, double.NaN);
        for (var i = 0; i < AudioServer.GetBusEffectCount(bus); i++)
        {
            if (AudioServer.GetBusEffect(bus, i) is AudioEffectLowPassFilter f)
                return (f.CutoffHz, AudioServer.GetBusVolumeDb(bus));
        }
        return (double.NaN, AudioServer.GetBusVolumeDb(bus));
    }

    /// <summary>Makes the buses (idempotent).</summary>
    public static void Ensure()
    {
        if (_ready)
            return;
        _ready = true;
        foreach (var name in new[] { Effects, Interface, Music })
        {
            if (Has(name))
                continue;
            AudioServer.AddBus();
            var index = AudioServer.BusCount - 1;
            AudioServer.SetBusName(index, name);
            AudioServer.SetBusSend(index, "Master");
        }
        // The mix limits (plan 434): engines that burn together, or a slider at full, cannot go past full scale and clip. A hard limiter at the end of the effects bus, and
        // another at the end of the master bus for the music and the interface on top of it. Project choice: the ceilings.
        // Plan 620: the listener's low-pass (air density, cockpit) sits first on the effects bus, before the limiter.
        AudioServer.AddBusEffect(AudioServer.GetBusIndex(Effects), new AudioEffectLowPassFilter { CutoffHz = 20500f });
        AudioServer.AddBusEffect(AudioServer.GetBusIndex(Effects), new AudioEffectHardLimiter { CeilingDb = EffectsCeilingDb, PreGainDb = 0f });
        AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = MasterCeilingDb, PreGainDb = 0f });
    }
}
