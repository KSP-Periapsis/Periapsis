using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Units;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Per-stage analysis of an editor draft: icon groups, Δv (vacuum) and TWR (sea level at a given
/// body) for each stage, in firing order (plan 052 §A). Pure static helper — no state, no side
/// effects. Used by the editor stage planner and the craft-total Δv readout.
/// </summary>
/// <remarks>
/// The model simulates the stages in firing order:
/// <list type="bullet">
/// <item>Engines lit at a stage are those activated at or above it and not yet decoupled.</item>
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
        double ThrustToWeightRatio);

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
    public static IReadOnlyList<StageAnalysisRow> Analyse(
        EditorAssemblyDraft draft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        double bodyMu,
        double bodyRadius,
        HashSet<string>? decouplerPartNames = null,
        HashSet<string>? parachutePartNames = null)
    {
        if (draft is null || partCatalogue is null)
            return Array.Empty<StageAnalysisRow>();

        var connected = draft.CopyConnectedToRoot();
        var snapshot = connected.Snapshot();
        var parts = snapshot.Parts;
        if (parts.Count == 0)
            return Array.Empty<StageAnalysisRow>();

        // Build part name → definition map for the draft parts
        var partDefs = new Dictionary<string, PartDefinition>(StringComparer.Ordinal);
        foreach (var p in parts)
        {
            if (p.PartName is not null && partCatalogue.TryGetValue(p.PartName, out var def))
                partDefs[p.PartInstanceId] = def;
        }

        // Compute initial masses for each part (from config or draft entry)
        var massById = ComputePartMasses(connected, partCatalogue, resourceDensities);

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

        // Simulate stages in firing order (highest first)
        var results = new List<StageAnalysisRow>();
        var survivingPartIds = new HashSet<string>(
            parts.Select(p => p.PartInstanceId), StringComparer.Ordinal);
        var totalMass = massById.Values.Sum();
        // Propellant already burned by earlier stages, keyed "partId/resource" → units.
        var drained = new Dictionary<string, double>(StringComparer.Ordinal);

        foreach (var (stage, stageParts) in partsByStage.Reverse())
        {
            if (stageParts.Count == 0)
                continue;

            // Build icon groups for this stage (all unfired at analysis time)
            var iconGroups = BuildEditorIconGroups(stageParts);

            // Separation happens first: a decoupler staged together with the next engine fires
            // at the same moment, so that engine never pushes the spent side. Computing Δv/TWR
            // before the drop charged it for the dead mass (a decoupler on its own stage gave the
            // same answer either way, which hid the bug).
            foreach (var dec in stageParts.Where(p => p.IsDecoupler))
                DropDecoupledParts(connected, dec.EntryId, survivingPartIds, massById, ref totalMass);

            // Compute Δv for this stage
            double dv = 0;
            double burnedMass = 0;
            var engineParts = stageParts.Where(p => p.IsEngine).ToList();
            if (engineParts.Count > 0)
            {
                var engineIds = new HashSet<string>(engineParts.Select(e => e.EntryId), StringComparer.Ordinal);
                dv = ComputeStageDeltaV(parts, engineIds, partCatalogue, resourceDensities,
                    decouplerPartNames, massById, survivingPartIds, drained, out var burnedTanks);

                // The stage runs its feed tanks dry: later stages start without that propellant
                // and without its mass. TWR below is still taken at ignition (full tanks).
                foreach (var (ownerId, resName, units, kgPerUnit) in burnedTanks)
                {
                    var key = ownerId + "/" + resName;
                    drained[key] = (drained.TryGetValue(key, out var d) ? d : 0) + units;
                    if (massById.TryGetValue(ownerId, out var pm))
                        massById[ownerId] = pm - units * kgPerUnit;
                    burnedMass += units * kgPerUnit;
                }

            }

            // Compute TWR for this stage (sea level at the given body)
            double twr = 0;
            if (engineParts.Count > 0 && totalMass > 0 && bodyMu > 0 && bodyRadius > 0)
            {
                var engineIds = new HashSet<string>(engineParts.Select(e => e.EntryId), StringComparer.Ordinal);
                var thrustN = ComputeStageThrust(parts, engineIds, partCatalogue, resourceDensities);
                var g = bodyMu / (bodyRadius * bodyRadius);
                twr = thrustN / (totalMass * g);
            }

            results.Add(new StageAnalysisRow(stage, iconGroups, dv, twr));
            totalMass -= burnedMass;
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

    private static double ComputeStageDeltaV(
        IReadOnlyList<CraftAssemblyPart> parts,
        HashSet<string> engineIds,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        HashSet<string>? decouplerPartNames,
        Dictionary<string, double> massById,
        HashSet<string> survivingPartIds,
        IReadOnlyDictionary<string, double> drained,
        out List<(string OwnerId, string Resource, double Units, double KgPerUnit)> burnedTanks)
    {
        burnedTanks = new List<(string, string, double, double)>();

        // Build a synthetic inventory from the surviving parts' remaining fuel content
        var inventory = BuildSyntheticInventory(parts, partCatalogue, resourceDensities, survivingPartIds, massById, drained);
        if (inventory is null)
            return 0;

        // Build thruster groups for this stage's engines
        var groups = ActiveEngines.BuildThrusterGroups(
            parts, engineIds, partCatalogue, decouplerPartNames, inventory, resourceDensities);
        if (groups.Count == 0)
            return 0;

        // Collect feed tanks and propellant mix
        var feedTanks = new HashSet<int>();
        var mixNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in groups)
        {
            feedTanks.UnionWith(g.FeedTankIndices);
            foreach (var entry in g.Thruster.PropellantMix)
                mixNames.Add(entry.Name);
        }

        // m₀ = total mass of surviving parts
        double m0 = 0;
        foreach (var id in survivingPartIds)
        {
            if (massById.TryGetValue(id, out var m))
                m0 += m;
        }

        // Fuel mass in feed tanks
        double fuelMass = 0;
        foreach (var i in feedTanks)
        {
            var t = inventory.Tanks[i];
            if (!mixNames.Contains(t.Definition.Name))
                continue;
            var kgPerUnit = resourceDensities != null && resourceDensities.TryGetValue(t.Definition.Name, out var density)
                ? density
                : 1.0; // fallback: treat units as kg
            fuelMass += t.Amount * kgPerUnit;
            if (t.Amount > 0 && t.OwnerPartInstanceId is { } owner)
                burnedTanks.Add((owner, t.Definition.Name, t.Amount, kgPerUnit));
        }

        // m₁ = m₀ - fuelMass
        double m1 = m0 - fuelMass;
        if (m1 <= 0 || m0 <= 0)
            return 0;

        // Effective Isp: thrust-weighted average across all groups
        double totalThrust = 0, totalIspFlow = 0;
        foreach (var g in groups)
        {
            var thrust = g.Thruster.ThrustForceNewtons;
            totalThrust += thrust;
            totalIspFlow += g.Thruster.VacuumIspSeconds * g.Thruster.PropellantMassFlowKgPerSec;
        }

        if (totalThrust <= 0 || totalIspFlow <= 0)
            return 0;

        // Isp_eff = Σ(Isp_i · ṁ_i) / Σ(ṁ_i)
        double totalMassFlow = 0;
        foreach (var g in groups)
            totalMassFlow += g.Thruster.PropellantMassFlowKgPerSec;

        if (totalMassFlow <= 0)
            return 0;

        var effectiveIsp = totalIspFlow / totalMassFlow;

        return effectiveIsp * SimpleThruster.StandardGravity * System.Math.Log(m0 / m1);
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
        IReadOnlyDictionary<string, double> drained)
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
                var amount = amtValues.Count > 0 && double.TryParse(amtValues[0],
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                    out var a) ? a : maxAmount;
                if (drained.TryGetValue(part.PartInstanceId + "/" + resName, out var used))
                    amount = System.Math.Max(0, amount - used);

                var resDef = new ResourceDefinition(resName, 0);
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
    /// </summary>
    private static Dictionary<string, double> ComputePartMasses(
        EditorAssemblyDraft draft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities)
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
                mass += StartingResourceMass(resDef, resourceDensities);
            masses[entry.EntryId] = mass;
        }
        return masses;
    }

    private static double StartingResourceMass(
        PartDefinition def,
        IReadOnlyDictionary<string, double> resourceDensities)
    {
        double total = 0;
        foreach (var node in def.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "RESOURCE", StringComparison.Ordinal))
                continue;
            var nameValues = node.GetValues("name");
            if (nameValues.Count == 0 || !resourceDensities.TryGetValue(nameValues[0], out var density))
                continue;
            var amtValues = node.GetValues("amount");
            var maxValues = node.GetValues("maxAmount");
            var raw = amtValues.Count > 0 ? amtValues[0] : maxValues.Count > 0 ? maxValues[0] : null;
            if (raw != null && double.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var amount))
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
