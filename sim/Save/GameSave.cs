// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;

namespace Periapsis.Sim.Save;

/// <summary>
/// Save-point sidecar metadata: the information that displays in the Load menu for one
/// save point, paired with a <c>&lt;name&gt;.sfs</c> config-text file. Written to
/// <c>Saves/&lt;game-slug&gt;/&lt;save-point-name&gt;.meta.json</c>.
/// Format version 4 (plan 071a: the .sfs carries a ROSTER node and per-PART crew; version 3 files load with
/// the default roster and nobody aboard). Version 3 was one folder per game, §060.
/// </summary>
public sealed class GameSave
{
    /// <summary>Current save format version. Increment when extending FLIGHTSTATE tree.</summary>
    public const int CurrentFormatVersion = 4;

    /// <summary>Save format version; unknown newer versions are refused.</summary>
    [JsonProperty("version")]
    public int FormatVersion { get; set; } = CurrentFormatVersion;

    /// <summary>In-game universal time at save.</summary>
    [JsonProperty("ut")]
    public double UniversalTime { get; set; }

    /// <summary>Real-world write time in ISO 8601 UTC (e.g. "2026-09-10T14:30:45Z").</summary>
    [JsonProperty("writeTime")]
    public string WriteTime { get; set; }

    /// <summary>Number of vessels in the save.</summary>
    [JsonProperty("vesselCount")]
    public int VesselCount { get; set; }

    /// <summary>World mode when saved (e.g. "SpaceCenter" or "Flight").</summary>
    [JsonProperty("mode")]
    public string WorldMode { get; set; }

    public GameSave()
    {
        WriteTime = System.DateTime.UtcNow.ToString("O");
        UniversalTime = 0;
        VesselCount = 0;
        // SpaceCenter, not Flight: this default is only ever reached by a meta.json that omits
        // the field, and dropping such a player into flight with no craft is a worse failure than
        // dropping them at the hub.
        WorldMode = "SpaceCenter";
    }

    public GameSave(
        double universalTime,
        int vesselCount,
        string worldMode)
    {
        UniversalTime = universalTime;
        WriteTime = System.DateTime.UtcNow.ToString("O");
        VesselCount = vesselCount;
        WorldMode = worldMode ?? "SpaceCenter";
        FormatVersion = CurrentFormatVersion;
    }
}
