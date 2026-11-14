// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Shared stage-walk engine (plan 061 §A). Walks stages highest-first, decouple-then-burn,
/// then drain. Two callers share this walk:
/// <list type="bullet">
/// <item><see cref="EditorStageAnalysis"/> — config source (full tanks), own-engines rule.</item>
/// <item>FlightStageAnalysis — live-inventory source, cumulative-engines rule.</item>
/// </list>
/// The walk computes per-stage Δv and thrust. The callers add their own TWR, icon groups,
/// and other presentation data.
/// </summary>
/// <remarks>
/// <para>The walk itself:</para>
/// <list type="number">
/// <item>Iterate stages from highest to lowest.</item>
/// <item>For each stage, drop decoupler parts and their descendants from the surviving set.</item>
/// <item>Build a resource inventory via the caller-supplied source (reflecting drained state).</item>
/// <item>Build thruster groups for the stage's engine ids.</item>
/// <item>Compute Δv = Isp·g₀·ln(m₀/m₁) from the feed tanks' propellant mass.</item>
/// <item>Drain the burned tanks so later stages start without that propellant.</item>
/// </list>
/// </remarks>
public static class StageWalk
{
    private static readonly IReadOnlyDictionary<string, PartDefinition> EmptyCatalogue = new Dictionary<string, PartDefinition>(StringComparer.Ordinal);

    /// <summary>
    /// Pre-computed per-stage input for the walk. The caller determines which engines belong
    /// to each stage and which parts to drop at each stage.
    /// </summary>
    public sealed class StageInput
    {
        public int Stage { get; init; }

        /// <summary>Engine part instance ids that burn at this stage.</summary>
        public HashSet<string> EngineIds { get; init; } = new(StringComparer.Ordinal);

        /// <summary>
        /// Part instance ids dropped at this stage (decouplers and their descendants).
        /// The decoupler itself is included.
        /// </summary>
        public HashSet<string> PartIdsToDrop { get; init; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Per-stage result of the walk.
    /// </summary>
    public readonly record struct StageResult(
        int Stage,
        double DeltaVMetresPerSecond,
        double ThrustNewtons,
        double MassAtIgnitionKg,
        double MassAfterBurnKg,
        double MassFlowKgPerSec = 0,
        double ExhaustVelocityMetresPerSecond = 0,
        double SeaLevelThrustNewtons = 0,
        double? AmbientPressureAtm = null,
        double SpentDeltaVBeforeMetresPerSecond = 0);

    /// <summary>
    /// Builds the resource inventory for one step of the walk. Receives the surviving part ids
    /// and the cumulative drain record. Returns the inventory and the total wet mass
    /// (dry + fuel) of all surviving parts.
    /// </summary>
    public delegate (ResourceInventory Inventory, double TotalWetMassKg) InventoryBuilder(
        HashSet<string> survivingPartIds,
        IReadOnlyDictionary<string, double> drained);

    /// <summary>
    /// Called after each stage's burn, with the list of burned tanks. The caller can use this
    /// to update per-part mass tracking.
    /// </summary>
    public delegate void AfterBurnCallback(
        int stage,
        IReadOnlyList<(string OwnerId, string Resource, double Units, double KgPerUnit)> burnedTanks);

    /// <summary>
    /// Walk the stages and return per-stage Δv and thrust, in firing order (highest stage first).
    /// </summary>
    /// <param name="allParts">All assembly parts (for ancestry lookups and thruster group building).</param>
    /// <param name="stages">Per-stage inputs in any order (will be sorted highest-first).</param>
    /// <param name="initialPartIds">Initial set of surviving part instance ids.</param>
    /// <param name="buildInventory">Callback to build the inventory for each stage step.</param>
    /// <param name="decouplerPartNames">Part names that are decouplers (for feed section cuts).</param>
    /// <param name="partCatalogue">Part definitions keyed by part name (needed for thruster group building).</param>
    /// <param name="resourceDensities">Resource densities (kg per unit) for propellant mix conversion.</param>
    /// <param name="afterBurn">Optional callback invoked after each stage's burn with the burned tanks.</param>
    /// <param name="thrustLimits">Per-engine thrust limits (0–1) by part instance id (plan 075 Block C).</param>
    /// <param name="ambientPressureAtm">Plan 592: the pressure the burn's Isp and <see cref="StageResult.SeaLevelThrustNewtons"/> are read at; null keeps the vacuum Isp and the 1 atm thrust.</param>
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    public static IReadOnlyList<StageResult> Walk(
        IReadOnlyList<CraftAssemblyPart> allParts,
        IReadOnlyList<StageInput> stages,
        HashSet<string> initialPartIds,
        InventoryBuilder buildInventory,
        HashSet<string>? decouplerPartNames,
        IReadOnlyDictionary<string, PartDefinition>? partCatalogue = null,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        AfterBurnCallback? afterBurn = null,
        IReadOnlyDictionary<string, double>? thrustLimits = null,
        double? ambientPressureAtm = null,
        Func<double, double?>? pressureAtSpentDeltaV = null)
    {
        // Plan 1671: with pressureAtSpentDeltaV each step reads its pressure from the delta-v the earlier steps spent (the editor's ascent mode);
        // otherwise every step reads ambientPressureAtm.
        var spent = 0.0;
        if (stages.Count == 0)
            return Array.Empty<StageResult>();

        var survivingPartIds = new HashSet<string>(initialPartIds, StringComparer.Ordinal);
        var drained = new Dictionary<string, double>(StringComparer.Ordinal);
        // Engines that have been lit and are still aboard keep burning through the later stages (plan 365): a stage that only separates parts
        // continues the burn of the engines already lit, so its dV is the burn between that separation and the next.
        var active = new HashSet<string>(StringComparer.Ordinal);

        // Sort stages highest-first
        var sorted = stages.OrderByDescending(s => s.Stage).ToList();
        var results = new List<StageResult>(sorted.Count);

        for (var stageIndex = 0; stageIndex < sorted.Count; stageIndex++)
        {
            var stage = sorted[stageIndex];
            var nextStage = stageIndex + 1 < sorted.Count ? sorted[stageIndex + 1] : null;

            // 1. Drop decoupled parts (decoupler + descendants)
            foreach (var dropId in stage.PartIdsToDrop)
            {
                survivingPartIds.Remove(dropId);
                var lapD = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
                var descendants = CollectDescendants(dropId, allParts);
                Periapsis.Sim.Diagnostics.FrameProfiler.Lap("an.descendants", ref lapD);
                foreach (var d in descendants)
                    survivingPartIds.Remove(d);
            }

            // 2. The stage lights its engines (an engine a decoupler took away never burns again, plan 061 review finding 2).
            active.RemoveWhere(id => !survivingPartIds.Contains(id));
            foreach (var id in stage.EngineIds)
            {
                if (survivingPartIds.Contains(id))
                    active.Add(id);
            }

            // 3. Build inventory for this stage step
            var lapW = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
            var (inventory, totalWetMass) = buildInventory(survivingPartIds, drained);
            Periapsis.Sim.Diagnostics.FrameProfiler.Lap("an.build-inventory", ref lapW);
            double m0 = totalWetMass;

            if (active.Count == 0 || inventory is null)
            {
                results.Add(new StageResult(stage.Stage, 0, 0, m0, m0, SpentDeltaVBeforeMetresPerSecond: spent));
                continue;
            }

            var lapG = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
            var groups = ActiveEngines.BuildThrusterGroups(
                allParts, active,
                partCatalogue ?? EmptyCatalogue,
                decouplerPartNames, inventory, resourceDensities, thrustLimits);
            Periapsis.Sim.Diagnostics.FrameProfiler.Lap("an.thruster-groups", ref lapG);
            if (groups.Count == 0)
            {
                results.Add(new StageResult(stage.Stage, 0, 0, m0, m0, SpentDeltaVBeforeMetresPerSecond: spent));
                continue;
            }

            // 4. Burn until the engines are dry or the tanks the next stage takes away are empty (the cue to stage).
            var lapB = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
            var pressure = pressureAtSpentDeltaV is null ? ambientPressureAtm : pressureAtSpentDeltaV(spent);
            var burn = StageBurn.Run(inventory, groups, m0, resourceDensities, nextStage?.PartIdsToDrop, pressure);
            var spentBefore = spent;
            spent += burn.DeltaVMetresPerSecond;
            Periapsis.Sim.Diagnostics.FrameProfiler.Lap("an.stage-burn", ref lapB);

            var burnedTanks = new List<(string OwnerId, string Resource, double Units, double KgPerUnit)>();
            foreach (var (tankIndex, units) in burn.DrawnUnitsByTank)
            {
                var t = inventory.Tanks[tankIndex];
                if (t.OwnerPartInstanceId is not { } owner)
                    continue;
                var kgPerUnit = resourceDensities != null && resourceDensities.TryGetValue(t.Definition.Name, out var dens)
                    ? dens
                    : t.Definition.DensityKgPerUnit;
                burnedTanks.Add((owner, t.Definition.Name, units, kgPerUnit));
            }

            double burnedMass = 0;
            foreach (var (ownerId, resName, units, kgPerUnit) in burnedTanks)
            {
                var key = ownerId + "/" + resName;
                drained[key] = (drained.TryGetValue(key, out var d) ? d : 0) + units;
                burnedMass += units * kgPerUnit;
            }

            // Notify caller of burned tanks
            afterBurn?.Invoke(stage.Stage, burnedTanks);

            results.Add(new StageResult(stage.Stage, burn.DeltaVMetresPerSecond, burn.ThrustNewtons, m0, m0 - burnedMass,
                burn.MassFlowKgPerSec, burn.ExhaustVelocityMetresPerSecond, burn.SeaLevelThrustNewtons, pressure, spentBefore));
        }

        return results;
    }

    /// <summary>
    /// Collect all descendant part ids of a parent (parts attached below it via ParentInstanceId).
    /// </summary>
    public static HashSet<string> CollectDescendants(
        string parentId,
        IReadOnlyList<CraftAssemblyPart> allParts)
    {
        // Plan 391: a walk down a children index (cached per part list) instead of a repeated scan of every part until nothing changes, which
        // was quadratic in the part count and took 12 ms of a frame on a 600-part craft.
        // Plan 1504: the answer depends on the part list's ancestry alone, so it is kept per parent for the list (the stage analysis asks again for every
        // decoupler of the craft each time it runs: 160 sets, 600 KiB a run on a 600-part craft). The sets are read-only to every caller.
        var memo = DescendantsCache.GetValue(PartListLineage.RootOf(allParts), static _ => new Dictionary<string, HashSet<string>>(StringComparer.Ordinal));
        lock (memo)
        {
            if (memo.TryGetValue(parentId, out var kept))
                return kept;
        }
        var computed = ComputeDescendants(parentId, allParts);
        lock (memo)
            memo[parentId] = computed;
        return computed;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, Dictionary<string, HashSet<string>>> DescendantsCache = new();

    private static HashSet<string> ComputeDescendants(
        string parentId,
        IReadOnlyList<CraftAssemblyPart> allParts)
    {
        var children = ChildrenOf(allParts);
        var result = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        stack.Push(parentId);
        while (stack.Count > 0)
        {
            if (!children.TryGetValue(stack.Pop(), out var kids))
                continue;
            foreach (var kid in kids)
            {
                if (result.Add(kid))
                    stack.Push(kid);
            }
        }
        return result;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, Dictionary<string, List<string>>> ChildrenCache = new();

    /// <summary>Part id to the ids of the parts attached directly below it, for one part list (a list is replaced, never edited, when the craft changes).</summary>
    private static Dictionary<string, List<string>> ChildrenOf(IReadOnlyList<CraftAssemblyPart> allParts)
    {
        var key = PartListLineage.RootOf(allParts);
        if (ChildrenCache.TryGetValue(key, out var cached))
            return cached;
        var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var p in allParts)
        {
            if (p.ParentInstanceId is not string pid)
                continue;
            if (!map.TryGetValue(pid, out var list))
                map[pid] = list = new List<string>();
            list.Add(p.PartInstanceId);
        }
        ChildrenCache.AddOrUpdate(key, map);
        return map;
    }
}
