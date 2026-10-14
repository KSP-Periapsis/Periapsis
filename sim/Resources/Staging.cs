// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Minimal staging bookkeeping (not a craft tree / decoupler sim).
/// Rule: <see cref="ActivateStage"/> lowers <see cref="ResourceInventory.CurrentStage"/> by 1
/// and removes tanks whose <see cref="ResourceTank.Stage"/> is greater than the new stage
/// (e.g. current 1 → 0 drops stage-1 tanks, keeps stage-0).
/// </summary>
public static class Staging
{
    /// <summary>
    /// Activate next lower stage: <c>newStage = CurrentStage - 1</c> (if CurrentStage &gt; 0),
    /// jettison tanks with <c>Stage &gt; newStage</c>, drop <paramref name="droppedDryMass"/>,
    /// set <see cref="ResourceInventory.CurrentStage"/> to <c>newStage</c>.
    /// When already at stage 0, returns inventory unchanged.
    /// </summary>
    public static ResourceInventory ActivateStage(ResourceInventory inventory, double droppedDryMass = 0)
        => ActivateStage(inventory, droppedDryMass, onlyUnownedTanks: false);

    /// <summary>
    /// Plan 083: the stage step with an option for craft built from an assembly. With
    /// <paramref name="onlyUnownedTanks"/> false this is the original rule (every tank above the new stage goes).
    /// With it true, only tanks that have no <see cref="ResourceTank.OwnerPartInstanceId"/> are jettisoned by stage
    /// number; a tank that belongs to a part stays in the inventory and leaves only when a decoupler split hands
    /// that part, and its tanks, to a separate vessel. Stage number is not attachment: a booster's tanks used to be
    /// deleted here before the split could give them to the dropped piece, and a tank still bolted to the rocket
    /// was emptied whenever its stage number disagreed with the decouplers. Probe-fallback and toy inventories have
    /// no owners, so for them stage number remains the only information and still decides.
    /// </summary>
    public static ResourceInventory ActivateStage(ResourceInventory inventory, double droppedDryMass, bool onlyUnownedTanks)
    {
        Guard.ThrowIfNull(inventory);
        if (inventory.CurrentStage <= 0)
            return inventory;

        var newStage = inventory.CurrentStage - 1;
        var remove = new List<int>();
        for (var i = 0; i < inventory.Tanks.Count; i++)
        {
            var tank = inventory.Tanks[i];
            if (tank.Stage > newStage && (!onlyUnownedTanks || tank.OwnerPartInstanceId is null))
                remove.Add(i);
        }

        var after = remove.Count > 0 || droppedDryMass > 0
            ? inventory.Jettison(droppedDryMass, remove.Count > 0 ? remove : null)
            : inventory;

        return after.WithCurrentStage(newStage);
    }
}
