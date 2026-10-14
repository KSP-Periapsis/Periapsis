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
