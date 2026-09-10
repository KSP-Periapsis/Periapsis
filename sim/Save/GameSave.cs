using Newtonsoft.Json;

namespace Periapsis.Sim.Save;

/// <summary>
/// Save document metadata: the immutable information that displays in the Load menu,
/// paired with a persistent.sfs config-text file. Format version gates save compatibility.
/// Written to <c>Application.persistentDataPath/Saves/&lt;slug&gt;/meta.json</c>.
/// </summary>
public sealed class GameSave
{
    /// <summary>Current save format version. Increment when extending FLIGHTSTATE tree.</summary>
    public const int CurrentFormatVersion = 2;

    /// <summary>Display name of the save slot (what the player entered, not the slug).</summary>
    [JsonProperty("name")]
    public string DisplayName { get; set; }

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
        DisplayName = "Unnamed Save";
        WriteTime = System.DateTime.UtcNow.ToString("O");
        UniversalTime = 0;
        VesselCount = 0;
        // SpaceCenter, not Flight: this default is only ever reached by a meta.json that omits
        // the field, and dropping such a player into flight with no craft is a worse failure than
        // dropping them at the hub.
        WorldMode = "SpaceCenter";
    }

    public GameSave(
        string displayName,
        double universalTime,
        int vesselCount,
        string worldMode)
    {
        DisplayName = displayName ?? "Unnamed Save";
        UniversalTime = universalTime;
        WriteTime = System.DateTime.UtcNow.ToString("O");
        VesselCount = vesselCount;
        WorldMode = worldMode ?? "SpaceCenter";
        FormatVersion = CurrentFormatVersion;
    }
}
