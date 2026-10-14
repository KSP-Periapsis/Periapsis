// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Space-centre buildings as pseudo-biomes (plan 213). The biome maps hold no facility sub-locations
/// (docs/14 §7.22.5), but science result keys name some, so a vessel touching a building, or resting on the pad or
/// runway, reports that facility instead of the map biome under it. Pure rules; the presentation layer measures the
/// touching and the session applies the result.
/// </summary>
public static class FacilityBiomes
{
    /// <summary>The pad's facility name (a data literal of the facility roster).</summary>
    public const string LaunchPadName = "LaunchPad";

    /// <summary>
    /// True for a connector piece (<c>{connector}_{piece}</c>, a path between buildings): never a facility. The
    /// roster's facility names carry no underscore.
    /// </summary>
    public static bool IsConnectorPiece(string name) => name.IndexOf('_') >= 0;

    /// <summary>
    /// The facility a set of touching contacts belongs to: the name with the most contacts, ties to the one listed
    /// first (callers list in roster order). Empty names and connector pieces are ignored. Null when none counts.
    /// </summary>
    public static string? Pick(IReadOnlyList<string?> contactFacilities)
    {
        string? best = null;
        var bestCount = 0;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < contactFacilities.Count; i++)
        {
            var name = contactFacilities[i];
            if (string.IsNullOrEmpty(name) || IsConnectorPiece(name!))
                continue;
            counts.TryGetValue(name!, out var n);
            counts[name!] = ++n;
        }
        // Second pass in list order, so a tie keeps the earliest name regardless of dictionary order.
        for (var i = 0; i < contactFacilities.Count; i++)
        {
            var name = contactFacilities[i];
            if (string.IsNullOrEmpty(name) || !counts.TryGetValue(name!, out var n))
                continue;
            if (n > bestCount)
            {
                best = name;
                bestCount = n;
            }
        }
        return best;
    }

    /// <summary>
    /// The facility name split at capitals ("VehicleAssemblyBuilding" becomes "Vehicle Assembly Building"). [H]: the
    /// data holds no display key for these names.
    /// </summary>
    public static string DisplayName(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i > 0 && char.IsUpper(c) && !char.IsWhiteSpace(name[i - 1]) && !char.IsUpper(name[i - 1]))
                sb.Append(' ');
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The pseudo-biome for a facility: its name, the name as the gameplay key, the split display text.</summary>
    public static BiomeResult ToResult(string facilityName) =>
        new(facilityName, facilityName.Replace(" ", ""), DisplayName(facilityName), IsFacility: true);
}
