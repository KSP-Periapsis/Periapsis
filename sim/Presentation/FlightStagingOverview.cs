// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Pure helper: reports remaining stage-block count and current-stage fuel fraction
/// for the flight HUD. No part names, no chips, no part list — numbers only.
/// </summary>
public static class FlightStagingOverview
{
    /// <summary>
    /// Remaining stage-block count: <c>CurrentStage + 1</c> when the inventory has stages,
    /// <c>0</c> when there is no assembly / no valid <c>istg</c> anywhere (probe fallback).
    /// </summary>
    public static int RemainingStageBlockCount(ResourceInventory? inventory)
    {
        if (inventory == null)
            return 0;

        // Check if there are any tanks with a valid stage.
        // If there are no stages defined on any tank, this is a probe fallback.
        bool hasAnyStage = false;
        foreach (var tank in inventory.Tanks)
        {
            if (tank.Stage >= 0)
            {
                hasAnyStage = true;
                break;
            }
        }

        if (!hasAnyStage)
            return 0;

        return inventory.CurrentStage + 1;
    }

    /// <summary>
    /// Current-stage fuel fraction: sum of <c>Amount</c> divided by sum of <c>MaxAmount</c>
    /// for tanks whose <c>Stage == CurrentStage</c> AND whose resource name matches
    /// <paramref name="propellantName"/> (ordinal comparison).
    /// Returns 0 when denominator is zero (no tanks or all empty).
    /// </summary>
    public static double CurrentStageFuelFraction(
        ResourceInventory? inventory,
        string propellantName)
    {
        if (inventory == null || string.IsNullOrEmpty(propellantName))
            return 0;

        double sumAmount = 0;
        double sumMaxAmount = 0;

        foreach (var tank in inventory.Tanks)
        {
            // Match resource name and stage
            if (!string.Equals(tank.Definition.Name, propellantName, StringComparison.Ordinal))
                continue;
            if (tank.Stage != inventory.CurrentStage)
                continue;

            sumAmount += tank.Amount;
            sumMaxAmount += tank.MaxAmount;
        }

        if (sumMaxAmount <= 0)
            return 0;

        return sumAmount / sumMaxAmount;
    }

    /// <summary>
    /// Fuel fraction of the tank group that drops next (plan 085, plan 077 decision 6). Among
    /// <paramref name="feedTankIndices"/>, the tanks that hold one of <paramref name="propellantNames"/>
    /// with capacity above zero (NoFlow tanks excluded) are grouped by tank <c>Stage</c>; the group
    /// with the highest stage is the one the drain empties first (plan 084), so the returned value is
    /// that group's amount over its capacity. An empty top group reads 0 and does not skip ahead: it
    /// is the staging cue. Returns 0 when no tank qualifies.
    /// </summary>
    public static double NextDropGroupFuelFraction(
        ResourceInventory? inventory,
        IEnumerable<int>? feedTankIndices,
        IReadOnlyCollection<string>? propellantNames)
    {
        if (inventory is null || feedTankIndices is null || propellantNames is null || propellantNames.Count == 0)
            return 0;

        bool IsCandidate(int i)
        {
            if (i < 0 || i >= inventory.Tanks.Count)
                return false;
            var t = inventory.Tanks[i];
            if (t.FlowMode == ResourceFlowMode.NoFlow || t.MaxAmount <= 0)
                return false;
            foreach (var name in propellantNames)
                if (string.Equals(t.Definition.Name, name, StringComparison.Ordinal))
                    return true;
            return false;
        }

        var topStage = (Drop: int.MinValue, Stage: int.MinValue);
        var any = false;
        foreach (var i in feedTankIndices)
        {
            if (!IsCandidate(i))
                continue;
            any = true;
            var key = FeedTankSet.PriorityOf(feedTankIndices, i, inventory.Tanks[i].Stage);
            if (key.CompareTo(topStage) > 0)
                topStage = key;
        }
        if (!any)
            return 0;

        double amount = 0, max = 0;
        foreach (var i in feedTankIndices)
        {
            if (!IsCandidate(i) || FeedTankSet.PriorityOf(feedTankIndices, i, inventory.Tanks[i].Stage) != topStage)
                continue;
            amount += inventory.Tanks[i].Amount;
            max += inventory.Tanks[i].MaxAmount;
        }
        return max > 0 ? amount / max : 0;
    }
}
