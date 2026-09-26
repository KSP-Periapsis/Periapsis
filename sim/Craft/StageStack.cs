using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Per-stage snapshot of stageable parts and their status for the flight HUD (plan 051 Block 4).
/// Replaces the engine-only <see cref="StageEngineStatus"/> with a unified view of all stageable parts:
/// engines, decouplers, chutes, and fairings.
/// </summary>
public readonly record struct StageStackRow
{
    /// <summary>Stage number (0 is the topmost stage, higher numbers are lower).</summary>
    public int Stage { get; init; }

    /// <summary>Count of engines in this stage.</summary>
    public int EngineCount { get; init; }

    /// <summary>Count of activated engines in this stage (subset of <see cref="EngineCount"/>).</summary>
    public int ActivatedEngineCount { get; init; }

    /// <summary>Count of engines currently burning in this stage.</summary>
    public int BurningEngineCount { get; init; }

    /// <summary>Count of decouplers or clamps in this stage.</summary>
    public int DecouplerCount { get; init; }

    /// <summary>Count of parachutes in this stage.</summary>
    public int ParachuteCount { get; init; }

    /// <summary>Fuel fraction of this stage's feed section(s), 0 to 1. Zero when no fuel or no inventory.</summary>
    public double FuelFraction { get; init; }

    /// <summary>
    /// True when this stage will fire on the next Space press.
    /// Derived from <see cref="DemoFreePlaySession.CurrentStage"/>, ensuring the HUD and firing code
    /// point at exactly the same stage.
    /// </summary>
    public bool IsNextStageToFire { get; init; }
}

/// <summary>
/// Builder for stage stack snapshots. Pure static helper — no state, no side effects.
/// </summary>
public static class StageStack
{
    /// <summary>
    /// Build a stage stack snapshot for the HUD: one row per stage in firing order (highest stage first),
    /// with counts of all stageable parts (engines, decouplers, chutes) and the next-stage marker.
    /// </summary>
    /// <param name="parts">Assembly parts for the vessel.</param>
    /// <param name="activatedPartIds">Set of activated part instance ids.</param>
    /// <param name="burningPartIds">Set of burning part instance ids (engines only).</param>
    /// <param name="partCatalogue">Part definitions keyed by part name.</param>
    /// <param name="decouplerPartNames">Part names that are decouplers.</param>
    /// <param name="parachutePartNames">Part names that are parachutes.</param>
    /// <param name="inventory">Resource inventory for fuel calculations.</param>
    /// <param name="nextStageToFire">The stage that will fire on the next Space press (from CurrentStage).</param>
    public static IReadOnlyList<StageStackRow> BuildStageStack(
        IReadOnlyList<CraftAssemblyPart> parts,
        HashSet<string>? activatedPartIds,
        HashSet<string>? burningPartIds,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        HashSet<string>? decouplerPartNames,
        HashSet<string>? parachutePartNames,
        ResourceInventory? inventory,
        int nextStageToFire)
    {
        if (parts is null || parts.Count == 0 || partCatalogue is null)
            return Array.Empty<StageStackRow>();

        // Group all stageable parts by stage
        var partsByStage = new SortedDictionary<int, StagePartCounts>();
        foreach (var part in parts)
        {
            if (part.Stage is not int stage || stage < 0)
                continue;

            if (!partsByStage.TryGetValue(stage, out var counts))
            {
                counts = new StagePartCounts();
                partsByStage[stage] = counts;
            }

            var partName = part.PartName;
            if (partName is null || !partCatalogue.TryGetValue(partName, out var def))
                continue;

            // Classify the part: engine, decoupler, or parachute
            if (IsEngine(def))
            {
                counts.EnginePartIds.Add(part.PartInstanceId);
                if (activatedPartIds?.Contains(part.PartInstanceId) ?? false)
                    counts.ActivatedEngineCount++;
                if (burningPartIds?.Contains(part.PartInstanceId) ?? false)
                    counts.BurningEngineCount++;
            }
            else if (decouplerPartNames?.Contains(partName) ?? false)
            {
                counts.DecouplerCount++;
            }
            else if (parachutePartNames?.Contains(partName) ?? false)
            {
                counts.ParachuteCount++;
            }
        }

        if (partsByStage.Count == 0)
            return Array.Empty<StageStackRow>();

        // Build rows in reverse order (highest stage first)
        var rows = new List<StageStackRow>();
        foreach (var (stage, counts) in partsByStage.Reverse())
        {
            // Skip stages with no stageable parts
            if (counts.EnginePartIds.Count == 0 && counts.DecouplerCount == 0 && counts.ParachuteCount == 0)
                continue;

            double fuelFraction = ComputeFuelFraction(counts.EnginePartIds, parts, inventory, partCatalogue, decouplerPartNames);

            rows.Add(new StageStackRow
            {
                Stage = stage,
                EngineCount = counts.EnginePartIds.Count,
                ActivatedEngineCount = counts.ActivatedEngineCount,
                BurningEngineCount = counts.BurningEngineCount,
                DecouplerCount = counts.DecouplerCount,
                ParachuteCount = counts.ParachuteCount,
                FuelFraction = fuelFraction,
                IsNextStageToFire = stage == nextStageToFire
            });
        }

        return rows;
    }

    private static bool IsEngine(PartDefinition part)
    {
        return PartStagingEligibility.IsEngine(part);
    }

    private static double ComputeFuelFraction(
        HashSet<string> enginePartIds,
        IReadOnlyList<CraftAssemblyPart> parts,
        ResourceInventory? inventory,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        HashSet<string>? decouplerPartNames)
    {
        if (enginePartIds.Count == 0 || inventory is null)
            return 0;

        // Build thruster groups for this stage's engines (they share a feed section)
        var groups = ActiveEngines.BuildThrusterGroups(parts, enginePartIds, partCatalogue, decouplerPartNames, inventory);
        if (groups.Count == 0)
            return 0;

        // Collect all tank indices from all groups
        var feedTanks = new HashSet<int>();
        var mixNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in groups)
        {
            feedTanks.UnionWith(g.FeedTankIndices);
            foreach (var entry in g.Thruster.PropellantMix)
                mixNames.Add(entry.Name);
        }

        // Sum fuel in those tanks for the propellants in the mix
        double amount = 0, max = 0;
        foreach (var i in feedTanks)
        {
            var t = inventory.Tanks[i];
            if (!mixNames.Contains(t.Definition.Name))
                continue;
            amount += t.Amount;
            max += t.MaxAmount;
        }

        return max > 0 ? amount / max : 0;
    }

    private sealed class StagePartCounts
    {
        public HashSet<string> EnginePartIds { get; } = new(StringComparer.Ordinal);
        public int ActivatedEngineCount { get; set; }
        public int BurningEngineCount { get; set; }
        public int DecouplerCount { get; set; }
        public int ParachuteCount { get; set; }
    }
}
