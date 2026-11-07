// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// The scan-type bits (plan 1402). Names and values of the scan types as the published source of the scan mod lists them, <b>[P]</b>: https://raw.githubusercontent.com/S-C-A-N/SCANsat/dev/SCANsat/SCAN_Data/SCANtype.cs
/// (read as text 2026-11-02; no binary opened). The part files write the same integers as <c>sensorType</c>, so a part's value is a set of these bits. The sim's coverage layer treats a bit as an opaque
/// kind of map; only this table and the experiment/contract names give a bit a meaning. (Plan 1532: the mapping from an experiment id to its bit lives with the mod's experiment module.)
/// </summary>
public static class ScanTypes
{
    /// <summary>The single bits.</summary>
    public const int AltimetryLoRes = 1, AltimetryHiRes = 2, VisualLoRes = 4, Biome = 8, Anomaly = 16, AnomalyDetail = 32, VisualHiRes = 64, ResourceLoRes = 128, ResourceHiRes = 256;

    /// <summary>Every bit of the nine.</summary>
    public const int All = 511;

    /// <summary>The nine single bits in order.</summary>
    public static readonly int[] Bits = { AltimetryLoRes, AltimetryHiRes, VisualLoRes, Biome, Anomaly, AnomalyDetail, VisualHiRes, ResourceLoRes, ResourceHiRes };

    /// <summary>The bit set a name stands for (the names of the experiments' and contracts' <c>scanType</c>), or 0 for an unknown name. Matched ignoring case.</summary>
    public static int Parse(string? name) => (name ?? "").Trim().ToLowerInvariant() switch
    {
        "altimetrylores" => AltimetryLoRes,
        "altimetryhires" => AltimetryHiRes,
        "altimetry" => AltimetryLoRes | AltimetryHiRes,
        "visuallores" => VisualLoRes,
        "biome" => Biome,
        "anomaly" => Anomaly,
        "anomalydetail" => AnomalyDetail,
        "visualhires" => VisualHiRes,
        "resourcelores" => ResourceLoRes,
        "resourcehires" => ResourceHiRes,
        _ => 0,
    };
}
