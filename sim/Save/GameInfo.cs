// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;

namespace Periapsis.Sim.Save;

/// <summary>
/// Game-level metadata stored as <c>game.json</c> at the root of a game folder.
/// A game folder (<c>Saves/&lt;slug&gt;/</c>) holds this file, zero or more save points,
/// and the game's craft. Format version 3 (replaces the version-2 flat slot layout).
/// </summary>
public sealed class GameInfo
{
    public const int CurrentFormatVersion = 3;

    [JsonProperty("name")]
    public string Name { get; set; }

    [JsonProperty("version")]
    public int FormatVersion { get; set; } = CurrentFormatVersion;

    [JsonProperty("mode")]
    public string Mode { get; set; }

    [JsonProperty("created")]
    public string Created { get; set; }

    [JsonProperty("lastPlayed")]
    public string LastPlayed { get; set; }

    [JsonProperty("lastSavePoint")]
    public string LastSavePoint { get; set; }

    /// <summary>
    /// Upgrade tier (1-3) the space centre is built at for this game (plan 252, docs/17). Games written before the field
    /// existed read the default, 3, which is what every game showed until then.
    /// </summary>
    [JsonProperty("facilityTier")]
    public int FacilityTier { get; set; } = MaxFacilityTier;

    /// <summary>
    /// Plan 736 (debug): building levels set one by one from the debug window in a game whose mode keeps no levels of its own (sandbox, science), by roster node name. Null reads as none:
    /// every building is at <see cref="FacilityTier"/>. A career game keeps its levels in <c>career.json</c> instead.
    /// </summary>
    [JsonProperty("facilityLevelOverrides", NullValueHandling = NullValueHandling.Ignore)]
    public System.Collections.Generic.Dictionary<string, int>? FacilityLevelOverrides { get; set; }

    /// <summary>
    /// The agency flag (plan 350): a flag url as the original's save <c>GAME</c> header carries it (<c>flag = Squad/Flags/default</c>), chosen at new game and changed at the
    /// space centre. The save text keeps the same pair; this is the copy the game list and a new session start from. A game written before the field existed reads the default.
    /// </summary>
    [JsonProperty("flag")]
    public string Flag { get; set; } = Periapsis.Data.Scene.FlagCatalogue.DefaultUrl;

    /// <summary>
    /// The difficulty options chosen at creation (plan 402, career step 01): the preset's name and every resolved value. Null in a sandbox game and in a game written before the field
    /// existed; both read as the defaults (<see cref="Periapsis.Sim.Career.DifficultyPresets.ForMode"/>), which keep every permission on.
    /// </summary>
    [JsonProperty("difficulty")]
    public Periapsis.Sim.Career.GameDifficulty? Difficulty { get; set; }

    /// <summary>Lowest and highest upgrade tier in the data (docs/17: every facility node has exactly three).</summary>
    public const int MinFacilityTier = 1, MaxFacilityTier = 3;

    /// <summary><see cref="FacilityTier"/> clamped to the valid range, for a hand-edited or damaged file.</summary>
    [JsonIgnore]
    public int ClampedFacilityTier => System.Math.Clamp(FacilityTier, MinFacilityTier, MaxFacilityTier);

    public GameInfo()
    {
        Name = "Untitled";
        Mode = "Sandbox";
        Created = System.DateTime.UtcNow.ToString("O");
        LastPlayed = Created;
        LastSavePoint = "";
    }

    public GameInfo(string name, string mode)
    {
        Name = name ?? "Untitled";
        Mode = mode ?? "Sandbox";
        Created = System.DateTime.UtcNow.ToString("O");
        LastPlayed = Created;
        LastSavePoint = "";
        FormatVersion = CurrentFormatVersion;
    }
}
