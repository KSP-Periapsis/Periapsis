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
        double SeaLevelThrustNewtons = 0);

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
    public static IReadOnlyList<StageResult> Walk(
        IReadOnlyList<CraftAssemblyPart> allParts,
        IReadOnlyList<StageInput> stages,
        HashSet<string> initialPartIds,
        InventoryBuilder buildInventory,
        HashSet<string>? decouplerPartNames,
        IReadOnlyDictionary<string, PartDefinition>? partCatalogue = null,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        AfterBurnCallback? afterBurn = null,
        IReadOnlyDictionary<string, double>? thrustLimits = null)
    {
        if (stages.Count == 0)
            return Array.Empty<StageResult>();

        var survivingPartIds = new HashSet<string>(initialPartIds, StringComparer.Ordinal);
        var drained = new Dictionary<string, double>(StringComparer.Ordinal);

        // Sort stages highest-first
        var sorted = stages.OrderByDescending(s => s.Stage).ToList();
        var results = new List<StageResult>(sorted.Count);

        foreach (var stage in sorted)
        {
            // 1. Drop decoupled parts (decoupler + descendants)
            foreach (var dropId in stage.PartIdsToDrop)
            {
                survivingPartIds.Remove(dropId);
                var descendants = CollectDescendants(dropId, allParts);
                foreach (var d in descendants)
                    survivingPartIds.Remove(d);
            }

            // 2. Build inventory for this stage step
            var (inventory, totalWetMass) = buildInventory(survivingPartIds, drained);
            double m0 = totalWetMass;

            // 3. Compute Δv
            double dv = 0;
            double thrustN = 0;
            double seaThrustN = 0;
            double burnedMass = 0;
            double stageMassFlow = 0;
            double stageVe = 0;

            if (stage.EngineIds.Count > 0 && inventory is not null)
            {
                // Filter engine ids to only include engines that are still attached
                // (plan 061 review finding 2). Decoupled engines must not contribute
                // thrust or mass flow to later stages.
                var survivingEngineIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var id in stage.EngineIds)
                {
                    if (survivingPartIds.Contains(id))
                        survivingEngineIds.Add(id);
                }

                if (survivingEngineIds.Count == 0)
                {
                    results.Add(new StageResult(stage.Stage, 0, 0, m0, m0));
                    continue;
                }

                var groups = ActiveEngines.BuildThrusterGroups(
                    allParts, survivingEngineIds,
                    partCatalogue,
                    decouplerPartNames, inventory, resourceDensities, thrustLimits);

                if (groups.Count > 0)
                {
                    // Collect feed tanks per group and build a combined propellant mix
                    // weighted by each group's mass flow (plan 061 review finding 3).
                    // Using only the first group's mix is wrong for radial boosters with
                    // separate feed sections and different propellant ratios.
                    var feedTanks = new HashSet<int>();
                    var combinedMix = new Dictionary<string, double>(StringComparer.Ordinal);
                    double totalMassFlow = 0;
                    foreach (var g in groups)
                    {
                        feedTanks.UnionWith(g.FeedTankIndices);
                        // Isp-carrying flow and mix only (plan 091): intake air is gathered, not carried, so it neither
                        // limits the burn nor counts as burned mass. Identical to the full flow and mix for a rocket.
                        var mdot = g.Thruster.IspPropellantMassFlowKgPerSec;
                        totalMassFlow += mdot;
                        foreach (var entry in g.Thruster.IspPropellantMix)
                        {
                            var contribution = mdot * entry.MassFraction;
                            if (combinedMix.TryGetValue(entry.Name, out var existing))
                                combinedMix[entry.Name] = existing + contribution;
                            else
                                combinedMix[entry.Name] = contribution;
                        }
                    }

                    // Normalize the combined mix to mass fractions summing to 1
                    var normalizedMix = new List<PropellantMixEntry>();
                    if (totalMassFlow > 0)
                    {
                        foreach (var kvp in combinedMix)
                            normalizedMix.Add(new PropellantMixEntry(kvp.Key, kvp.Value / totalMassFlow));
                    }

                    // Ratio-limited fuel mass: MixBurnTimeAvailable × ṁ gives the usable
                    // propellant mass respecting mix ratios (plan 061 §A).
                    var burnTime = inventory.MixBurnTimeAvailable(normalizedMix, totalMassFlow, feedTanks);
                    double fuelMass = burnTime * totalMassFlow;

                    // Record burned tanks proportionally using the combined mix
                    var burnedTanks = new List<(string OwnerId, string Resource, double Units, double KgPerUnit)>();
                    if (fuelMass > 0 && totalMassFlow > 0)
                    {
                        foreach (var mixEntry in normalizedMix)
                        {
                            var unitsToBurn = burnTime * totalMassFlow * mixEntry.MassFraction
                                              / (resourceDensities != null
                                                 && resourceDensities.TryGetValue(mixEntry.Name, out var d)
                                                    ? d
                                                    : 1.0);
                            // Spread across feed tanks for this resource proportionally
                            var totalAvail = 0.0;
                            foreach (var i in feedTanks)
                            {
                                var t = inventory.Tanks[i];
                                if (!string.Equals(t.Definition.Name, mixEntry.Name, StringComparison.Ordinal))
                                    continue;
                                totalAvail += t.Amount;
                            }
                            if (totalAvail <= 0) continue;
                            foreach (var i in feedTanks)
                            {
                                var t = inventory.Tanks[i];
                                if (!string.Equals(t.Definition.Name, mixEntry.Name, StringComparison.Ordinal))
                                    continue;
                                var share = t.Amount / totalAvail;
                                var actualBurn = System.Math.Min(t.Amount, unitsToBurn * share);
                                if (actualBurn > 0 && t.OwnerPartInstanceId is { } owner)
                                {
                                    var kgPerUnit = resourceDensities != null
                                        && resourceDensities.TryGetValue(mixEntry.Name, out var dens)
                                            ? dens
                                            : t.Definition.DensityKgPerUnit;
                                    burnedTanks.Add((owner, mixEntry.Name, actualBurn, kgPerUnit));
                                }
                            }
                        }
                    }

                    // Compute thrust and effective Isp
                    double totalIspFlow = 0;
                    foreach (var g in groups)
                    {
                        thrustN += g.Thruster.ThrustForceNewtons;
                        seaThrustN += g.Thruster.ThrustForceNewtonsAtPressure(1.0);
                        totalIspFlow += g.Thruster.VacuumIspSeconds * g.Thruster.IspPropellantMassFlowKgPerSec;
                    }

                    double m1 = m0 - fuelMass;
                    if (m1 > 0 && m0 > 0 && totalMassFlow > 0 && totalIspFlow > 0)
                    {
                        var effectiveIsp = totalIspFlow / totalMassFlow;
                        stageMassFlow = totalMassFlow;
                        stageVe = effectiveIsp * SimpleThruster.StandardGravity;
                        dv = effectiveIsp * SimpleThruster.StandardGravity * System.Math.Log(m0 / m1);
                    }

                    // 4. Drain burned tanks
                    foreach (var (ownerId, resName, units, kgPerUnit) in burnedTanks)
                    {
                        var key = ownerId + "/" + resName;
                        drained[key] = (drained.TryGetValue(key, out var d) ? d : 0) + units;
                        burnedMass += units * kgPerUnit;
                    }

                    // Notify caller of burned tanks
                    afterBurn?.Invoke(stage.Stage, burnedTanks);
                }
            }

            results.Add(new StageResult(stage.Stage, dv, thrustN, m0, m0 - burnedMass,
                stageMassFlow, stageVe, seaThrustN));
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
        var result = new HashSet<string>(StringComparer.Ordinal);
        bool changed;
        do
        {
            changed = false;
            foreach (var p in allParts)
            {
                if (p.ParentInstanceId is string pid &&
                    (string.Equals(pid, parentId, StringComparison.Ordinal) || result.Contains(pid)) &&
                    result.Add(p.PartInstanceId))
                {
                    changed = true;
                }
            }
        } while (changed);
        return result;
    }
}
