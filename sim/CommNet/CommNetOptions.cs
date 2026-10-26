// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;

namespace Periapsis.Sim.CommNet;

/// <summary>
/// The communication network's game options (plan 429, commnet step 08): what <c>game.json</c> stores under <c>difficulty.commNet</c> and the new-game difficulty page sets. The option
/// names follow the parameter block the install's own save and mission files carry (<c>CommNetParams</c>: <c>requireSignalForControl</c>, <c>plasmaBlackout</c>, <c>rangeModifier</c>,
/// <c>DSNModifier</c>, <c>occlusionMultiplierVac</c>, <c>occlusionMultiplierAtm</c>, <c>enableGroundStations</c>), plus the on switch the install's dictionary labels "Enable Comm Network"
/// (no file stores it). A field absent from a stored file keeps the value here, so a game saved before the network existed reads as off.
/// <para>
/// <b>Values.</b> The defaults are the modal value over the 16 shipped mission and scenario blocks that carry <c>CommNetParams</c> <c>[P]</c> (a mission's own values, not a preset's):
/// require signal false 16 of 16, plasma blackout false 16 of 16, extra ground stations true 16 of 16, DSN modifier 1 in 16 of 16, range modifier 1 in 10 of 16 (1.5 in 3, 10 in 2, 0.65 in 1),
/// occlusion vacuum 0.9 and atmosphere 0.75 in 12 of 16 (0 in 3, 1 in 1). <b>The class's own Enabled is false</b> (a game saved before the network reads as off); the new-game presets set the options from the wiki's table (plan 444, <c>[P]</c>,
/// <see cref="CommNetTuning.WikiCommNetUrl"/>, <see cref="Periapsis.Sim.Career.DifficultyPresets"/>), the deep space network's powers being recorded now (<c>docs/38</c> section 4).
/// </para>
/// </summary>
public sealed class CommNetOptions
{
    /// <summary>The range modifier of a new game: 1 in 10 of 16 shipped blocks <c>[P]</c>.</summary>
    public const double DefaultRangeMultiplier = 1.0;

    /// <summary>The DSN modifier of a new game: 1 in 16 of 16 shipped blocks <c>[P]</c>.</summary>
    public const double DefaultDsnMultiplier = 1.0;

    /// <summary>The occlusion multiplier for a body without an atmosphere: 0.9 in 12 of 16 shipped blocks <c>[P]</c>.</summary>
    public const double DefaultOcclusionVacuum = 0.9;

    /// <summary>The occlusion multiplier for a body with an atmosphere: 0.75 in 12 of 16 shipped blocks <c>[P]</c>.</summary>
    public const double DefaultOcclusionAtmosphere = 0.75;

    /// <summary>The network is on: links are solved, probes need a connection, science needs one. A stored game without the block reads as off; a new game takes its preset's value (plan 444: on for Normal, Moderate and Hard).</summary>
    [JsonProperty("enabled")]
    public bool Enabled { get; set; }

    /// <summary>
    /// An uncrewed vessel with no connection has no control at all; off, it keeps partial control (the install's dictionary: "Probes require a signal for any control rather than going to
    /// partial control when lacking a signal"). False in 16 of 16 shipped blocks <c>[P]</c>.
    /// </summary>
    [JsonProperty("requireSignal")]
    public bool RequireSignalForControl { get; set; }

    /// <summary>Re-entry plasma blocks the signal (the shipped <c>plasmaBlackout</c>; false in 16 of 16 blocks). Plan 661: while the active vessel's plasma level is high (<see cref="PlasmaBlackoutRules"/>) its antennas have no power; on from the Hard preset.</summary>
    [JsonProperty("plasmaBlackout")]
    public bool PlasmaBlackout { get; set; }

    /// <summary>Multiplier on every vessel antenna's power (the shipped <c>rangeModifier</c>; "Multiplier applied to antenna strengths").</summary>
    [JsonProperty("rangeMultiplier")]
    public double RangeMultiplier { get; set; } = DefaultRangeMultiplier;

    /// <summary>Multiplier on the ground stations' power (the shipped <c>DSNModifier</c>; "Multiplier applied to the strength of the DSN").</summary>
    [JsonProperty("dsnMultiplier")]
    public double DsnMultiplier { get; set; } = DefaultDsnMultiplier;

    /// <summary>Multiplier on the radius of a body without an atmosphere in the line-of-sight test (the shipped <c>occlusionMultiplierVac</c>).</summary>
    [JsonProperty("occlusionVacuum")]
    public double OcclusionVacuum { get; set; } = DefaultOcclusionVacuum;

    /// <summary>Multiplier on the radius of a body with an atmosphere in the line-of-sight test (the shipped <c>occlusionMultiplierAtm</c>).</summary>
    [JsonProperty("occlusionAtmosphere")]
    public double OcclusionAtmosphere { get; set; } = DefaultOcclusionAtmosphere;

    /// <summary>The remote ground stations are part of the network (the shipped <c>enableGroundStations</c>; true in 16 of 16 blocks); off: only the home station.</summary>
    [JsonProperty("extraGroundStations")]
    public bool ExtraGroundStations { get; set; } = true;

    /// <summary>A copy that can be edited without touching this one.</summary>
    public CommNetOptions Clone() => (CommNetOptions)MemberwiseClone();
}
