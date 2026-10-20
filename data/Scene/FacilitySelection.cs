// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>What clicking a facility does (plan 037). Presentation maps this to its own click handling.</summary>
public enum FacilityAction
{
    /// <summary>Built, but not a click target.</summary>
    None,

    /// <summary>Resume flight, or open the craft picker if nothing is flying.</summary>
    LaunchPad,

    /// <summary>VAB / SPH: the vessel editor.</summary>
    VesselEditor,

    /// <summary>Map view over the active vessel.</summary>
    TrackingStation,

    /// <summary>Built; click shows a "not implemented yet" notice.</summary>
    Notice,

    /// <summary>The research building (plan 406): opens the science archive.</summary>
    ScienceArchive,

    /// <summary>The Astronaut Complex (plan 408): the roster with levels, hiring and dismissal.</summary>
    AstronautComplex,

    /// <summary>Mission Control (plan 422): the contracts screen.</summary>
    MissionControl,

    /// <summary>The Administration building (plan 424): strategies, with a commitment slider and a cancel button.</summary>
    Administration,
}

/// <summary>
/// Which facility nodes a head builds, in what order, at which tier, and what a node does when clicked (plans 036d, 037, 262).
/// Moved here from the Unity space-centre controller so every head applies one rule.
/// </summary>
public static class FacilitySelection
{
    /// <summary>Roster name of the launch pad node.</summary>
    public const string LaunchPadNodeName = "LaunchPad";

    // Roster node name -> click behaviour. FlagPole, Crawlerway and the connector pieces are deliberately not click targets.
    private static readonly Dictionary<string, FacilityAction> ActionByName = new(StringComparer.Ordinal)
    {
        ["VehicleAssemblyBuilding"] = FacilityAction.VesselEditor,
        ["SpaceplaneHangar"] = FacilityAction.VesselEditor,
        ["LaunchPad"] = FacilityAction.LaunchPad,
        ["TrackingStation"] = FacilityAction.TrackingStation,
        ["MissionControl"] = FacilityAction.MissionControl,
        ["ResearchAndDevelopment"] = FacilityAction.ScienceArchive,
        ["Administration"] = FacilityAction.Administration,
        ["AstronautComplex"] = FacilityAction.AstronautComplex,
        ["Runway"] = FacilityAction.Notice,
    };

    /// <summary>
    /// The roster in build order: the <c>LaunchPad</c> node first (if present), then every other node in the catalogue's own
    /// order. The pad is what the player stands next to, so it is built first.
    /// </summary>
    public static IEnumerable<FacilityNode> PadFirstOrder(IReadOnlyList<FacilityNode> nodes)
    {
        FacilityNode? pad = null;
        foreach (var node in nodes)
        {
            if (node.Name == LaunchPadNodeName)
            {
                pad = node;
                break;
            }
        }
        if (pad != null)
            yield return pad;
        foreach (var node in nodes)
        {
            if (!ReferenceEquals(node, pad))
                yield return node;
        }
    }

    /// <summary>The single tier prefab reference a tiered facility node builds at <paramref name="tier"/> (1, 2, else 3).</summary>
    public static (int FileId, long PathId) ChosenTierRef(FacilityNode node, int tier)
    {
        var tiers = node.Tiers ?? throw new ArgumentException($"Facility node '{node.Name}' has no tier array.", nameof(node));
        return tier switch
        {
            1 => tiers.Tier1,
            2 => tiers.Tier2,
            _ => tiers.Tier3,
        };
    }

    /// <summary>What clicking the named roster node does; <see cref="FacilityAction.None"/> for a node that is not a click target.</summary>
    public static FacilityAction ActionFor(string nodeName) =>
        ActionByName.TryGetValue(nodeName, out var action) ? action : FacilityAction.None;

    /// <summary>
    /// A marker inside a facility's tier prefab (<paramref name="relativeToPrefabRoot"/>) in site-local metres: the node's own
    /// placement composed with the marker's offset (docs/17 §5.1: every facility child is at the origin with identity rotation, so
    /// the frame composes trivially; §7.2 for the pad). One place, because two copies of it drift and the y component is what pins
    /// the whole site to the ground.
    /// </summary>
    public static (float X, float Y, float Z) SpawnMarkerSiteOffset(FacilityNode node, (double X, double Y, double Z) relativeToPrefabRoot)
    {
        var scaled = (
            (float)relativeToPrefabRoot.X * node.LocalScale.X,
            (float)relativeToPrefabRoot.Y * node.LocalScale.Y,
            (float)relativeToPrefabRoot.Z * node.LocalScale.Z);
        var rotated = TransformCompose.Rotate(node.LocalRotation, scaled);
        return (node.LocalPosition.X + rotated.X, node.LocalPosition.Y + rotated.Y, node.LocalPosition.Z + rotated.Z);
    }
}
