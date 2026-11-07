// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>Plan 634: the part menu's crossfeed toggle (a decoupler or pylon with <c>ModuleToggleCrossfeed</c>): fuel flows through the part or is blocked by it.</summary>
    public const string ActionToggleCrossfeed = "ToggleCrossfeed";

    /// <summary>Plan 634: whether fuel flows through the part now (its state, else the config's default), or null when the part has no crossfeed toggle.</summary>
    public bool? CrossfeedOf(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return null;
        foreach (var p in parts)
        {
            if (!string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal))
                continue;
            if (_partCatalogueByName is not null && _partCatalogueByName.TryGetValue(p.PartName, out var def))
                return PartCrossfeed.HasToggle(def) ? p.CrossFeed ?? PartCrossfeed.DefaultOf(def) : null;
            return p.CrossFeed;
        }
        return null;
    }

    private void AddCrossfeedAction(List<PartAction> actions, int vesselIndex, string partInstanceId, string partName, bool isControlled)
    {
        if (_partCatalogueByName is null || !_partCatalogueByName.TryGetValue(partName, out var def) || !PartCrossfeed.HasToggle(def))
            return;
        var on = CrossfeedOf(vesselIndex, partInstanceId) ?? false;
        var allowed = PartCrossfeed.CanToggleInFlight(def);
        actions.Add(new PartAction(
            ActionToggleCrossfeed,
            on ? "Crossfeed: On" : "Crossfeed: Off",
            isControlled && allowed,
            !isControlled ? ActionText.NotControlled : allowed ? null : "locked"));
    }

    private string? ToggleCrossfeed(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { Count: > 0 } old)
            return "invalid vessel";
        if (_partCatalogueByName is null)
            return "no part catalogue";
        var fresh = new List<CraftAssemblyPart>(old.Count);
        var done = false;
        foreach (var p in old)
        {
            if (string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal))
            {
                if (!_partCatalogueByName.TryGetValue(p.PartName, out var def) || !PartCrossfeed.HasToggle(def))
                    return "the part has no crossfeed toggle";
                if (!PartCrossfeed.CanToggleInFlight(def))
                    return "the crossfeed toggle is locked in flight";
                fresh.Add(p with { CrossFeed = !(p.CrossFeed ?? PartCrossfeed.DefaultOf(def)) });
                done = true;
            }
            else
            {
                fresh.Add(p);
            }
        }
        if (!done)
            return "part not found";
        // A new list (not derived by mass): the feed sections and everything cached per list are built again from the new flow.
        if (vesselIndex == PrimaryVesselIndex)
            CommitFreshPrimaryParts(old, fresh);
        else
            World.ReplaceAssemblyParts(vesselIndex, fresh);
        // The flight stage analysis is keyed by stage, part count, lit set and propellant, none of which the flow changed: ask for it again (and drop an answer a worker is making).
        _cacheLastRecomputeUt = double.NegativeInfinity;
        _analysisTask = null;
        return null;
    }
}
