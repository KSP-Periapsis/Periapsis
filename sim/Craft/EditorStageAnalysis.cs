// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Units;

namespace Periapsis.Sim.Craft;
/// <remarks>
/// The model simulates the stages in firing order:
/// <list type="bullet">
/// <item>Engines lit at a stage are those assigned to that stage (own engines, not cumulative).</item>
/// <item>They burn only from their own feed section (051's <see cref="ActiveEngines"/> feed-section
/// grouping).</item>
/// <item>Mass is everything still attached.</item>
/// <item>Δv = Isp·g₀·ln(m₀/m₁), with Isp the thrust-weighted combination of the burning engines.</item>
/// <item>A decoupler stage drops its side's parts before the next stage.</item>
/// <item>The burn ends when the feeding tanks are dry.</item>
/// </list>
/// This is an estimate, labelled as such in the UI. It is checked against hand calculation, not
/// against a reference readout.
/// </remarks>
public static class EditorStageAnalysis
{
    /// <summary>
    /// One row of the analysis: a stage's icon groups, Δv and TWR.
    /// </summary>
    public readonly record struct StageAnalysisRow(
        int Stage,
        IReadOnlyList<StageIconGroup> IconGroups,
        double DeltaVMetresPerSecond,
        double ThrustToWeightRatio,
        double VacuumThrustToWeightRatio = 0,
        double? AscentAltitudeMetres = null,
        double? AscentPressureAtm = null);

    /// <summary>
    /// Analyse the connected parts of an editor draft and return per-stage Δv and TWR.
    /// </summary>
    /// <param name="draft">The editor draft (connected-to-root parts only, via <see cref="EditorAssemblyDraft.CopyConnectedToRoot"/>).</param>
    /// <param name="partCatalogue">Part definitions keyed by part name.</param>
    /// <param name="resourceDensities">Resource densities (kg per unit) for propellant mix conversion.</param>
    /// <param name="bodyMu">Gravitational parameter of the launch body (m³/s²).</param>
    /// <param name="bodyRadius">Equatorial radius of the launch body (m).</param>
    /// <param name="decouplerPartNames">Part names that are decouplers (edges to cut for feed sections).</param>
    /// <param name="parachutePartNames">Part names that are parachutes.</param>
    /// <param name="crewMassKgByEntryId">Plan 471: the mass of the people seated in each part, kg by entry id (null or missing: nobody). The editor weighs the crew it would launch with, as the flight does.</param>
    /// <param name="vacuumThrust">Plan 330: false (default) reads <see cref="StageAnalysisRow.ThrustToWeightRatio"/> from the thrust at the launch body's sea level (1 atm), as the flight
    /// readout does on the pad; true reads the vacuum thrust. <see cref="StageAnalysisRow.VacuumThrustToWeightRatio"/> always holds the vacuum value.</param>
    /// <param name="ambientPressureAtm">Plan 592: the ambient pressure (atm) of the body and altitude the readout is for; the stage delta-v and
    /// <see cref="StageAnalysisRow.ThrustToWeightRatio"/> read the engines' Isp and thrust at it. Null (default) keeps delta-v at the vacuum Isp and the thrust-to-weight at 1 atm.
    /// <see cref="StageAnalysisRow.VacuumThrustToWeightRatio"/> is vacuum whatever this is. The surface gravity comes from <paramref name="bodyMu"/> and <paramref name="bodyRadius"/>.</param>
    public static IReadOnlyList<StageAnalysisRow> Analyse(
        EditorAssemblyDraft draft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        double bodyMu,
        double bodyRadius,
        HashSet<string>? decouplerPartNames = null,
        HashSet<string>? parachutePartNames = null,
        bool vacuumThrust = false,
        IReadOnlyDictionary<string, double>? crewMassKgByEntryId = null,
        double? ambientPressureAtm = null,
        EditorBodyChoice? ascentBody = null)
    {
        if (draft is null || partCatalogue is null)
            return Array.Empty<StageAnalysisRow>();

        var connected = draft.CopyConnectedToRoot();
        var snapshot = connected.Snapshot(partCatalogue);
        var parts = snapshot.Parts;
        if (parts.Count == 0)
            return Array.Empty<StageAnalysisRow>();

        // Build per-entry launch settings lookup (entry id == part instance id in editor context)
        var launchSettingsById = new Dictionary<string, PartLaunchSettings>(StringComparer.Ordinal);
        var thrustLimits = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var entry in connected.Entries)
        {
            if (entry.LaunchSettings is { } ls && !ls.IsEmpty)
            {
                launchSettingsById[entry.EntryId] = ls;
                if (ls.ThrustLimit is double tl)
                    thrustLimits[entry.EntryId] = tl;
            }
        }

        // Compute initial masses for each part (from config or draft entry, respecting per-entry fills)
        var massById = ComputePartMasses(connected, partCatalogue, resourceDensities, launchSettingsById, crewMassKgByEntryId);

        // Build stage info: which parts belong to each stage, what kind they are
        var stageCount = connected.StageCount;
        if (stageCount == 0)
            return Array.Empty<StageAnalysisRow>();

        // Collect parts by stage
        var partsByStage = new SortedDictionary<int, List<StagePartInfo>>();
        foreach (var entry in connected.Entries)
        {
            if (entry.Stage is not int stage || stage < 0)
                continue;
            if (!partCatalogue.TryGetValue(entry.PartName, out var def))
                continue;

            if (!partsByStage.TryGetValue(stage, out var list))
            {
                list = new List<StagePartInfo>();
                partsByStage[stage] = list;
            }

            var kind = StageIconClassifier.Classify(def);
            var isEngine = PartStagingEligibility.IsEngine(def);
            var isDecoupler = PartStagingEligibility.IsDecouplerOrClamp(def)
                              || HasModuleNamed(def, "ModuleAnchoredDecoupler")
                              || HasModuleNamed(def, "ModuleDecouple");
            var isParachute = parachutePartNames?.Contains(entry.PartName) ?? false;

            list.Add(new StagePartInfo(entry.EntryId, entry.PartName, kind, isEngine, isDecoupler, isParachute));
        }

        // Build stage inputs for the shared walk
        var stageInputs = new List<StageWalk.StageInput>();
        foreach (var (stage, stageParts) in partsByStage)
        {
            var engineIds = new HashSet<string>(
                stageParts.Where(p => p.IsEngine).Select(p => p.EntryId),
                StringComparer.Ordinal);

            var partIdsToDrop = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dec in stageParts.Where(p => p.IsDecoupler))
            {
                partIdsToDrop.Add(dec.EntryId);
                // Also drop descendants of the decoupler
                var descendants = CollectDescendants(dec.EntryId, connected.Entries);
                partIdsToDrop.UnionWith(descendants);
            }

            stageInputs.Add(new StageWalk.StageInput
            {
                Stage = stage,
                EngineIds = engineIds,
                PartIdsToDrop = partIdsToDrop,
            });
        }

        // Initial surviving part ids
        var initialPartIds = new HashSet<string>(
            parts.Select(p => p.PartInstanceId), StringComparer.Ordinal);

        // Inventory builder: builds a synthetic inventory from the part configs (with per-entry fills)
        var inventoryBuilder = new StageWalk.InventoryBuilder(
            (survivingPartIds, drained) =>
            {
                var inv = BuildSyntheticInventory(parts, partCatalogue, resourceDensities,
                    survivingPartIds, massById, drained, launchSettingsById);
                double totalWetMass = 0;
                foreach (var id in survivingPartIds)
                {
                    if (massById.TryGetValue(id, out var m))
                        totalWetMass += m;
                }
                return (inv!, totalWetMass);
            });

        // After-burn callback: update massById as fuel is drained
        var afterBurn = new StageWalk.AfterBurnCallback(
            (stage, burnedTanks) =>
            {
                foreach (var (ownerId, resName, units, kgPerUnit) in burnedTanks)
                {
                    if (massById.TryGetValue(ownerId, out var pm))
                        massById[ownerId] = pm - units * kgPerUnit;
                }
            });

        // Run the shared walk
        var walkResults = StageWalk.Walk(
            parts, stageInputs, initialPartIds, inventoryBuilder,
            decouplerPartNames, partCatalogue, resourceDensities, afterBurn,
            thrustLimits: thrustLimits.Count > 0 ? thrustLimits : null,
            ambientPressureAtm: ambientPressureAtm,
            pressureAtSpentDeltaV: ascentBody is { } ab ? spent => ab.AscentPressureAtm(spent) : null);

        // Build a lookup for walk results by stage
        var walkByStage = new Dictionary<int, StageWalk.StageResult>();
        foreach (var r in walkResults)
            walkByStage[r.Stage] = r;

        // Build final rows using walk results for Δv and thrust
        // TWR is computed from the walk's MassAtIgnition (which accounts for decoupling)
        var results = new List<StageAnalysisRow>();
        var g = bodyMu / (bodyRadius * bodyRadius);

        foreach (var (stage, stageParts) in partsByStage.Reverse())
        {
            if (stageParts.Count == 0)
                continue;

            // Build icon groups for this stage (all unfired at analysis time)
            var iconGroups = BuildEditorIconGroups(stageParts);

            // Get Δv and thrust from walk result
            double dv = walkByStage.TryGetValue(stage, out var wr) ? wr.DeltaVMetresPerSecond : 0;
            double thrustN = wr.ThrustNewtons;

            // Compute TWR from walk's mass at ignition (already accounts for decoupling)
            double twr = 0, vacTwr = 0;
            // Plan 596: any burning engine counts, including ones lit in an earlier stage and still aboard (the walk carries them), so a stage
            // of only decouplers still shows the TWR of the core that keeps burning. No thrust at all: no TWR.
            if (thrustN > 0 && wr.MassAtIgnitionKg > 0 && g > 0)
            {
                vacTwr = thrustN / (wr.MassAtIgnitionKg * g);
                twr = vacuumThrust ? vacTwr : wr.SeaLevelThrustNewtons / (wr.MassAtIgnitionKg * g);
            }

            // Plan 1671: in the ascent mode a stage says where on the ascent it was read (a stage with no burn: where the ascent then stands).
            double? ascentAltitude = null, ascentPressure = null;
            if (ascentBody is { } asc)
            {
                ascentAltitude = asc.AscentAltitudeMetres(wr.SpentDeltaVBeforeMetresPerSecond);
                ascentPressure = asc.PressureAtm(ascentAltitude.Value);
            }

            results.Add(new StageAnalysisRow(stage, iconGroups, dv, twr, vacTwr, ascentAltitude, ascentPressure));
        }

        return results;
    }

    /// <summary>
    /// Sum of all stage Δv values — the craft total.
    /// </summary>
    public static double TotalDeltaV(IReadOnlyList<StageAnalysisRow> rows)
    {
        var sum = 0.0;
        foreach (var r in rows)
            sum += r.DeltaVMetresPerSecond;
        return sum;
    }

    private static double ComputeStageThrust(
        IReadOnlyList<CraftAssemblyPart> parts,
        HashSet<string> engineIds,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities)
    {
        var thruster = ActiveEngines.BuildThruster(parts, engineIds, partCatalogue, resourceDensities);
        return thruster?.ThrustForceNewtons ?? 0;
    }

    private static ResourceInventory? BuildSyntheticInventory(
        IReadOnlyList<CraftAssemblyPart> parts,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        HashSet<string> survivingPartIds,
        Dictionary<string, double> massById,
        IReadOnlyDictionary<string, double> drained,
        IReadOnlyDictionary<string, PartLaunchSettings>? launchSettingsById = null)
    {
        var tanks = new List<ResourceTank>();
        double dryMass = 0;
        foreach (var part in parts)
        {
            if (!survivingPartIds.Contains(part.PartInstanceId))
                continue;
            if (part.PartName is null || !partCatalogue.TryGetValue(part.PartName, out var def))
                continue;

            // Part dry mass = total mass minus resource mass
            var partMass = massById.TryGetValue(part.PartInstanceId, out var m) ? m : 0;
            var partResourceMass = 0.0;

            // Per-entry resource fills (plan 075 Block C): override definition amounts
            var fills = launchSettingsById is not null
                && launchSettingsById.TryGetValue(part.PartInstanceId, out var ls)
                ? ls.ResourceFills : null;

            // Parse RESOURCE nodes from the part definition
            foreach (var node in def.SourceNode.Nodes)
            {
                if (!string.Equals(node.Name, "RESOURCE", StringComparison.Ordinal))
                    continue;
                var nameValues = node.GetValues("name");
                var maxValues = node.GetValues("maxAmount");
                var amtValues = node.GetValues("amount");
                if (nameValues.Count == 0 || maxValues.Count == 0)
                    continue;

                var resName = nameValues[0];
                if (!double.TryParse(maxValues[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var maxAmount))
                    continue;

                // Use per-entry fill if available, otherwise definition amount, otherwise maxAmount
                double amount;
                if (fills is not null && fills.TryGetValue(resName, out var fillAmount))
                {
                    amount = fillAmount;
                }
                else
                {
                    amount = amtValues.Count > 0 && double.TryParse(amtValues[0],
                        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                        out var a) ? a : maxAmount;
                }

                if (drained.TryGetValue(part.PartInstanceId + "/" + resName, out var used))
                    amount = System.Math.Max(0, amount - used);

                var resDensity = resourceDensities != null && resourceDensities.TryGetValue(resName, out var rd)
                    ? rd : 0;
                var resDef = new ResourceDefinition(resName, resDensity);
                tanks.Add(new ResourceTank(resDef, amount, maxAmount,
                    OwnerPartInstanceId: part.PartInstanceId));

                if (resourceDensities != null && resourceDensities.TryGetValue(resName, out var density))
                    partResourceMass += amount * density;
            }

            dryMass += System.Math.Max(0, partMass - partResourceMass);
        }

        if (tanks.Count == 0)
            return null;

        if (dryMass <= 0)
            dryMass = 1; // fallback: at least some dry mass

        return new ResourceInventory(dryMass, tanks);
    }

    /// <summary>
    /// Wet mass per entry (kg): the config/draft mass is the dry mass, so the RESOURCE nodes'
    /// starting contents are added on top. <see cref="BuildSyntheticInventory"/> subtracts the
    /// same resource mass back out to recover the dry mass.
    /// Uses per-entry <see cref="PartLaunchSettings.ResourceFills"/> when available (plan 075 Block C).
    /// </summary>
    internal static Dictionary<string, double> ComputePartMasses(
        EditorAssemblyDraft draft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        IReadOnlyDictionary<string, PartLaunchSettings>? launchSettingsById = null,
        IReadOnlyDictionary<string, double>? crewMassKgByEntryId = null)
    {
        var masses = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var entry in draft.Entries)
        {
            // Both sources are in tonnes: the editor copies PartDefinition.MassTonnes (the config's
            // `mass`) into the entry, so the entry value must be converted like the config one.
            // Reading it as kg made a 0.8 t pod weigh 0.8 kg and inflated Δv ~6x.
            double massTonnes = entry.MassTonnes ?? 0;
            if (massTonnes <= 0 && partCatalogue.TryGetValue(entry.PartName, out var def))
            {
                var massValues = def.SourceNode.GetValues("mass");
                if (massValues.Count > 0 && double.TryParse(massValues[0],
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                    out var configMass))
                {
                    massTonnes = configMass;
                }
            }
            var mass = MassUnits.TonnesToKg(massTonnes);
            if (resourceDensities != null && partCatalogue.TryGetValue(entry.PartName, out var resDef))
            {
                var fills = launchSettingsById is not null
                    && launchSettingsById.TryGetValue(entry.EntryId, out var ls)
                    ? ls.ResourceFills : null;
                mass += StartingResourceMass(resDef, resourceDensities, fills);
            }
            // Plan 471: the people seated in the part are part of it (the flight weighs them the same way).
            if (crewMassKgByEntryId is not null && crewMassKgByEntryId.TryGetValue(entry.EntryId, out var crewKg))
                mass += crewKg;
            masses[entry.EntryId] = mass;
        }
        return masses;
    }

    private static double StartingResourceMass(
        PartDefinition def,
        IReadOnlyDictionary<string, double> resourceDensities,
        IReadOnlyDictionary<string, double>? perEntryFills = null)
    {
        double total = 0;
        foreach (var node in def.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "RESOURCE", StringComparison.Ordinal))
                continue;
            var nameValues = node.GetValues("name");
            if (nameValues.Count == 0 || !resourceDensities.TryGetValue(nameValues[0], out var density))
                continue;

            var resName = nameValues[0];
            var maxValues = node.GetValues("maxAmount");
            var amtValues = node.GetValues("amount");

            // Use per-entry fill if available, otherwise fall back to definition amount
            double amount;
            if (perEntryFills is not null && perEntryFills.TryGetValue(resName, out var fillAmount))
            {
                amount = fillAmount;
            }
            else
            {
                var raw = amtValues.Count > 0 ? amtValues[0] : maxValues.Count > 0 ? maxValues[0] : null;
                if (raw == null || !double.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out amount))
                    continue;
            }

            total += amount * density;
        }
        return total;
    }

    private static void DropDecoupledParts(
        EditorAssemblyDraft draft,
        string decouplerEntryId,
        HashSet<string> survivingPartIds,
        Dictionary<string, double> massById,
        ref double totalMass)
    {
        // Find what is attached below/through this decoupler and drop it.
        // The decoupler itself stays with the surviving craft; its children (what it was holding)
        // are dropped.
        var decouplerIndex = -1;
        var entries = draft.Entries;
        for (var i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].EntryId, decouplerEntryId, StringComparison.Ordinal))
            {
                decouplerIndex = i;
                break;
            }
        }
        if (decouplerIndex < 0)
            return;

        // Collect descendants of the decoupler (parts attached below it)
        var dropped = CollectDescendants(decouplerEntryId, entries);

        // Also drop the decoupler's own mass (it separates too)
        dropped.Add(decouplerEntryId);

        foreach (var id in dropped)
        {
            if (survivingPartIds.Remove(id) && massById.TryGetValue(id, out var m))
                totalMass -= m;
        }
    }

    private static HashSet<string> CollectDescendants(
        string parentId,
        IReadOnlyList<EditorAssemblyDraftEntry> entries)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        bool changed;
        do
        {
            changed = false;
            foreach (var e in entries)
            {
                if (e.ParentEntryId is string pid &&
                    (string.Equals(pid, parentId, StringComparison.Ordinal) || result.Contains(pid)) &&
                    result.Add(e.EntryId))
                {
                    changed = true;
                }
            }
        } while (changed);
        return result;
    }

    private static IReadOnlyList<StageIconGroup> BuildEditorIconGroups(List<StagePartInfo> stageParts)
    {
        var groups = new Dictionary<(StageIconKind, EngineIconState, ChuteIconState), int>();

        foreach (var p in stageParts)
        {
            EngineIconState eState = EngineIconState.NotFired;
            ChuteIconState cState = ChuteIconState.Stowed;

            if (p.IsParachute)
                cState = ChuteIconState.Stowed;

            var key = (p.Kind, eState, cState);
            groups.TryGetValue(key, out var c);
            groups[key] = c + 1;
        }

        if (groups.Count == 0)
            return Array.Empty<StageIconGroup>();

        return groups
            .OrderBy(g => g.Key.Item1 switch
            {
                StageIconKind.LiquidEngine => 0,
                StageIconKind.SolidBooster => 1,
                StageIconKind.DecouplerStack => 2,
                StageIconKind.DecouplerRadial => 3,
                StageIconKind.Parachute => 4,
                _ => 5,
            })
            .Select(g => new StageIconGroup(g.Key.Item1, g.Key.Item2, g.Key.Item3, g.Value))
            .ToList();
    }

    private static bool HasModuleNamed(PartDefinition part, string moduleName)
    {
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0], moduleName, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private readonly record struct StagePartInfo(
        string EntryId,
        string PartName,
        StageIconKind Kind,
        bool IsEngine,
        bool IsDecoupler,
        bool IsParachute);
}
