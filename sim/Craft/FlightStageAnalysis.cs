// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Per-stage Δv analysis for a live flight vessel (plan 061 §B). Uses the shared
/// <see cref="StageWalk"/> with:
/// <list type="bullet">
/// <item>Dry mass from <see cref="CraftAssemblyPart.MassKg"/> of surviving parts.</item>
/// <item>Tanks from the live <see cref="ResourceInventory"/>, keyed by <c>OwnerPartInstanceId</c>.</item>
/// <item>Cumulative engines rule: activated engines still attached + each later stage's engines.</item>
/// <item>Stages already fired (above <c>CurrentStage</c>) are skipped.</item>
/// </list>
/// </summary>
public static class FlightStageAnalysis
{
    /// <summary>
    /// One row of the flight analysis: stage number, Δv, and burn time.
    /// </summary>
    public readonly record struct FlightStageRow(
        int Stage,
        double DeltaVMetresPerSecond,
        double BurnTimeSeconds,
        double MassAtIgnitionKg = 0,
        double MassFlowKgPerSec = 0,
        double ExhaustVelocityMetresPerSecond = 0);

    /// <summary>
    /// Result of a flight stage analysis: per-stage rows and craft total.
    /// </summary>
    public readonly record struct FlightAnalysisResult(
        IReadOnlyList<FlightStageRow> Rows,
        double CraftTotalDeltaVMetresPerSecond);

    /// <summary>
    /// Analyse the live flight vessel and return per-stage Δv rows and craft total.
    /// </summary>
    /// <param name="parts">Assembly parts for the vessel.</param>
    /// <param name="inventory">Live resource inventory.</param>
    /// <param name="activatedPartIds">Currently activated part ids (engines + chutes).</param>
    /// <param name="currentStage">The stage that will fire on the next Space press.</param>
    /// <param name="partCatalogue">Part definitions keyed by part name.</param>
    /// <param name="decouplerPartNames">Part names that are decouplers.</param>
    /// <param name="resourceDensities">Resource densities (kg per unit).</param>
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    public static FlightAnalysisResult Analyse(
        IReadOnlyList<CraftAssemblyPart> parts,
        ResourceInventory inventory,
        HashSet<string>? activatedPartIds,
        int currentStage,
        IReadOnlyDictionary<string, PartDefinition>? partCatalogue,
        HashSet<string>? decouplerPartNames,
        IReadOnlyDictionary<string, double>? resourceDensities)
    {
        if (parts is null || parts.Count == 0 || inventory is null)
            return new FlightAnalysisResult(Array.Empty<FlightStageRow>(), 0);

        // Collect engine part ids by stage (for stages <= currentStage, i.e. not yet fired).
        // Also collect ALL engine part ids for the activated-engine check — an engine from
        // an already-fired stage (stage > currentStage) that is still attached and still
        // activated should contribute to the cumulative set (plan 061 review finding 1).
        var engineIdsByStage = new SortedDictionary<int, HashSet<string>>();
        var allEnginePartIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var part in parts)
        {
            if (part.PartName is null || partCatalogue is null
                || !partCatalogue.TryGetValue(part.PartName, out var def))
                continue;
            if (!IsEngine(def))
                continue;

            allEnginePartIds.Add(part.PartInstanceId);

            // An already-fired engine that is still activated is the stage burning right now:
            // it needs its own row, otherwise the last engine stage vanishes from the analysis
            // the moment it fires and the burn bar reads zero Δv for the whole burn.
            var burningNow = activatedPartIds is not null && activatedPartIds.Contains(part.PartInstanceId);
            if (part.Stage is int stage && stage >= 0 && (stage <= currentStage || burningNow))
            {
                if (!engineIdsByStage.TryGetValue(stage, out var set))
                    engineIdsByStage[stage] = set = new HashSet<string>(StringComparer.Ordinal);
                set.Add(part.PartInstanceId);
            }
        }

        if (engineIdsByStage.Count == 0)
            return new FlightAnalysisResult(Array.Empty<FlightStageRow>(), 0);

        // Build the surviving part ids (all parts currently on the vessel)
        var survivingPartIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts)
            survivingPartIds.Add(part.PartInstanceId);

        // Build stage inputs with cumulative engines rule:
        // Each stage burns with its own engines + all activated engines from higher stages
        // that are still attached.
        var stageInputs = new List<StageWalk.StageInput>();
        var activatedEnginesStillAttached = new HashSet<string>(StringComparer.Ordinal);
        if (activatedPartIds is not null)
        {
            foreach (var id in activatedPartIds)
            {
                if (allEnginePartIds.Contains(id))
                    activatedEnginesStillAttached.Add(id);
            }
        }

        // Process stages highest first to build cumulative engine sets
        var stagesByPriority = engineIdsByStage.Keys.OrderByDescending(s => s).ToList();
        var cumulativeEnginesByStage = new Dictionary<int, HashSet<string>>();
        var runningActivated = new HashSet<string>(activatedEnginesStillAttached, StringComparer.Ordinal);

        foreach (var stage in stagesByPriority)
        {
            // Cumulative engines = this stage's own engines (lit or not: an unfired stage will
            // light them when it fires, and before launch nothing is lit yet) + engines from
            // higher stages that are already lit and still attached (plan 061 §B cumulative rule).
            var cumulative = new HashSet<string>(StringComparer.Ordinal);
            if (engineIdsByStage.TryGetValue(stage, out var stageEngines))
                cumulative.UnionWith(stageEngines);
            cumulative.UnionWith(runningActivated);
            cumulativeEnginesByStage[stage] = cumulative;

            // Engines lit at this stage keep burning for the lower stages (the walk drops any
            // that a decoupler has removed by then).
            if (engineIdsByStage.TryGetValue(stage, out var se))
                runningActivated.UnionWith(se);
        }

        // Determine decoupler parts to drop at each stage
        var decouplerIdsByStage = new Dictionary<int, HashSet<string>>();
        foreach (var part in parts)
        {
            if (part.Stage is not int stage || stage < 0 || stage > currentStage)
                continue;
            if (decouplerPartNames is null || part.PartName is null
                || !decouplerPartNames.Contains(part.PartName))
                continue;

            if (!decouplerIdsByStage.TryGetValue(stage, out var set))
                decouplerIdsByStage[stage] = set = new HashSet<string>(StringComparer.Ordinal);
            set.Add(part.PartInstanceId);
        }

        // Build stage inputs
        // A stage that only separates parts (decouplers, no engine) still happens before the engine stages below it:
        // the walk must drop what it takes along, or the editor's reading (which does) and this one disagree by the
        // separated mass (plan 291). Such a stage gets an input with no engines and no row of its own.
        foreach (var stage in engineIdsByStage.Keys.Union(decouplerIdsByStage.Keys))
        {
            var partIdsToDrop = new HashSet<string>(StringComparer.Ordinal);
            if (decouplerIdsByStage.TryGetValue(stage, out var decIds))
            {
                foreach (var decId in decIds)
                {
                    partIdsToDrop.Add(decId);
                    var descendants = StageWalk.CollectDescendants(decId, parts);
                    partIdsToDrop.UnionWith(descendants);
                }
            }

            stageInputs.Add(new StageWalk.StageInput
            {
                Stage = stage,
                EngineIds = cumulativeEnginesByStage.TryGetValue(stage, out var cumulativeEngines)
                    ? cumulativeEngines
                    : new HashSet<string>(StringComparer.Ordinal),
                PartIdsToDrop = partIdsToDrop,
            });
        }

        // Flight inventory builder: uses live inventory, with dry mass from surviving parts
        var inventoryBuilder = new StageWalk.InventoryBuilder(
            (survivingIds, drained) =>
            {
                return BuildFlightInventory(parts, inventory, survivingIds, drained, partCatalogue);
            });

        // Run the shared walk
        var walkResults = StageWalk.Walk(
            parts, stageInputs, survivingPartIds, inventoryBuilder,
            decouplerPartNames, partCatalogue, resourceDensities);

        // Build flight rows
        var rows = new List<FlightStageRow>();
        double total = 0;
        foreach (var wr in walkResults.OrderByDescending(r => r.Stage))
        {
            // A stage that only separates parts has a row when the burn it continues has Δv to give (plan 365: an asparagus craft's
            // first engine stage ends when the outer boosters are empty, and the separation stage after it flies the next part of the burn).
            var ownsEngines = engineIdsByStage.ContainsKey(wr.Stage);
            if (!ownsEngines && wr.DeltaVMetresPerSecond <= 0)
                continue;
            var burnTime = 0.0;
            if (wr.DeltaVMetresPerSecond > 0)
            {
                // Burn time from the walk's mass change and the flow it burned at
                var massBurned = wr.MassAtIgnitionKg - wr.MassAfterBurnKg;
                if (massBurned > 0 && wr.MassFlowKgPerSec > 0)
                    burnTime = massBurned / wr.MassFlowKgPerSec;
            }

            rows.Add(new FlightStageRow(wr.Stage, wr.DeltaVMetresPerSecond, burnTime,
                wr.MassAtIgnitionKg, wr.MassFlowKgPerSec, wr.ExhaustVelocityMetresPerSecond));
            total += wr.DeltaVMetresPerSecond;
        }

        return new FlightAnalysisResult(rows, total);
    }

    /// <summary>
    /// Δv the stage that is delivering thrust now can still supply: the first row in firing order
    /// that has any. A burnt-out stage still attached (rows with 0 Δv) is skipped, so this does not
    /// read 0 while a later stage is the one that will actually fly the burn. 0 when no stage can.
    /// </summary>
    public static double ActiveStageDeltaV(FlightAnalysisResult analysis)
    {
        if (analysis.Rows is null)
            return 0;
        foreach (var row in analysis.Rows)
        {
            if (row.DeltaVMetresPerSecond > 0)
                return row.DeltaVMetresPerSecond;
        }
        return 0;
    }

    /// <summary>Plan 385: one stage's share of a burn: the Δv it flies, and the time that takes from the stage's own mass, mass flow (thrust and Isp) and exhaust velocity.</summary>
    public readonly record struct BurnStageShare(int Stage, double DeltaVMetresPerSecond, double Seconds);

    /// <summary>
    /// Plan 385: splits a burn of <paramref name="deltaVMetresPerSecond"/> over the stages in firing order, each stage with its own mass, mass flow and exhaust velocity:
    /// <c>t = (m0 / mdot) (1 - exp(-dv / ve))</c> per stage. A stage contributes at most the Δv it can deliver; the rest falls to the next stage, and what no stage can supply is
    /// <paramref name="shortfallDeltaV"/>. Empty (shortfall = the whole Δv) when no row can supply any. Taken from the live analysis, so a staging in mid-burn drops the spent stage's row and
    /// the shares are the stages still to fly.
    /// </summary>
    public static IReadOnlyList<BurnStageShare> BurnStageShares(FlightAnalysisResult analysis, double deltaVMetresPerSecond, out double shortfallDeltaV)
    {
        var shares = new List<BurnStageShare>();
        shortfallDeltaV = System.Math.Max(0.0, deltaVMetresPerSecond);
        if (analysis.Rows is null || deltaVMetresPerSecond <= 0)
            return shares;

        var remaining = deltaVMetresPerSecond;
        foreach (var row in analysis.Rows)
        {
            if (remaining <= 1e-9)
                break;
            if (row.DeltaVMetresPerSecond <= 0 || row.MassFlowKgPerSec <= 0
                || row.ExhaustVelocityMetresPerSecond <= 0 || row.MassAtIgnitionKg <= 0)
                continue;

            var dv = System.Math.Min(remaining, row.DeltaVMetresPerSecond);
            var seconds = row.MassAtIgnitionKg / row.MassFlowKgPerSec
                          * (1.0 - System.Math.Exp(-dv / row.ExhaustVelocityMetresPerSecond));
            shares.Add(new BurnStageShare(row.Stage, dv, seconds));
            remaining -= dv;
        }

        shortfallDeltaV = System.Math.Max(0.0, remaining);
        return shares;
    }

    /// <summary>
    /// Time to fly <paramref name="deltaVMetresPerSecond"/> through the stages in firing order (the sum of <see cref="BurnStageShares"/>).
    /// Returns null when no row can supply any Δv (the caller falls back to a single-thruster estimate).
    /// </summary>
    public static double? BurnDurationSeconds(FlightAnalysisResult analysis, double deltaVMetresPerSecond)
    {
        var shares = BurnStageShares(analysis, deltaVMetresPerSecond, out _);
        if (shares.Count == 0)
            return null;
        var seconds = 0.0;
        foreach (var share in shares)
            seconds += share.Seconds;
        return seconds;
    }

    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    private static (ResourceInventory Inventory, double TotalWetMassKg) BuildFlightInventory(
        IReadOnlyList<CraftAssemblyPart> parts,
        ResourceInventory liveInventory,
        HashSet<string> survivingPartIds,
        IReadOnlyDictionary<string, double> drained,
        IReadOnlyDictionary<string, PartDefinition>? partCatalogue)
    {
        // Build a new inventory from the live tanks, filtered to surviving parts
        var tanks = new List<ResourceTank>();
        double dryMass = 0;

        // Sum dry mass from surviving parts
        foreach (var part in parts)
        {
            if (!survivingPartIds.Contains(part.PartInstanceId))
                continue;
            // CraftAssemblyPart.MassKg is the spawn-time WET mass (dry + the propellant loaded), and
            // the live tanks added below carry the propellant themselves; summing MassKg here counted
            // every kilogram of propellant twice, inflating the starting mass and so understating the
            // Δv (about 200 m/s on a craft the player then flew without staging). Use the catalogue
            // dry mass; fall back to MassKg only for a part the catalogue cannot give one for.
            if (part.PartName is not null && partCatalogue is not null
                && partCatalogue.TryGetValue(part.PartName, out var def)
                && def.MassTonnes is double dryTonnes && dryTonnes > 0)
                dryMass += Units.MassUnits.TonnesToKg(dryTonnes) + part.CrewMassKg; // plan 471: the people seated in the part ride with it
            else
                dryMass += part.MassKg ?? 0;
        }

        // Copy tanks from the live inventory, filtering to surviving owners and applying drained
        foreach (var tank in liveInventory.Tanks)
        {
            if (tank.OwnerPartInstanceId is null
                || !survivingPartIds.Contains(tank.OwnerPartInstanceId))
                continue;

            var amount = tank.Amount;
            // Apply drained amounts
            var key = tank.OwnerPartInstanceId + "/" + tank.Definition.Name;
            if (drained.TryGetValue(key, out var used))
                amount = System.Math.Max(0, amount - used);

            tanks.Add(tank.WithAmount(amount));
        }

        if (dryMass <= 0)
            dryMass = 1;

        var inv = new ResourceInventory(dryMass, tanks);

        // Compute total wet mass
        double totalWet = dryMass;
        foreach (var t in tanks)
            totalWet += t.ContentsMassKg;

        return (inv, totalWet);
    }

    private static bool IsEngine(PartDefinition def)
    {
        return PartStagingEligibility.IsEngine(def);
    }
}
