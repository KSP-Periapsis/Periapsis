// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
        AudioServer.AddBusEffect(AudioServer.GetBusIndex(Effects), new AudioEffectHardLimiter { CeilingDb = EffectsCeilingDb, PreGainDb = 0f });
        AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = MasterCeilingDb, PreGainDb = 0f });
    }
}
