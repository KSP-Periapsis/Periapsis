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
}
