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
    {
        ArgumentNullException.ThrowIfNull(inventory);
        if (inventory.CurrentStage <= 0)
            return inventory;

        var newStage = inventory.CurrentStage - 1;
        var remove = new List<int>();
        for (var i = 0; i < inventory.Tanks.Count; i++)
        {
            if (inventory.Tanks[i].Stage > newStage)
                remove.Add(i);
        }

        var after = remove.Count > 0 || droppedDryMass > 0
            ? inventory.Jettison(droppedDryMass, remove.Count > 0 ? remove : null)
            : inventory;

        return after.WithCurrentStage(newStage);
    }
}
