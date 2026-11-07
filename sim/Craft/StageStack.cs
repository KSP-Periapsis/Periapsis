// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Visual state of an engine for icon tinting (plan 052 §C).
/// </summary>
public enum EngineIconState
{
    /// <summary>Not yet activated.</summary>
    NotFired = 0,

    /// <summary>Activated and currently burning.</summary>
    Burning = 1,

    /// <summary>Activated but not burning (flame-out or idle).</summary>
    FiredIdle = 2,

    /// <summary>Feed section is dry.</summary>
    Dry = 3,
}

/// <summary>
/// Visual state of a parachute for icon tinting (plan 052 §C).
/// </summary>
public enum ChuteIconState
{
    /// <summary>Packed, not yet staged.</summary>
    Stowed = 0,

    /// <summary>Staged, waiting for deployment conditions.</summary>
    Armed = 1,

    /// <summary>Canopy is out (semi-deployed or fully deployed).</summary>
    Open = 2,

    /// <summary>Canopy has been cut.</summary>
    Cut = 3,
}

/// <summary>
/// One icon tile in a stage row: a kind, a state, and a count of parts sharing that combination
/// (plan 052 §A). Parts with the same kind and state collapse into one group.
/// </summary>
public readonly record struct StageIconGroup(
    StageIconKind Kind,
    EngineIconState EngineState,
    ChuteIconState ChuteState,
    int Count,
    ChuteSafety? Safety = null);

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

    /// <summary>
    /// Fuel fraction of the tank group this stage's engines will drop next (plan 085): the feed tanks
    /// with the highest tank stage, so it reaches 0 exactly when it is time to stage. 0 to 1. Zero when
    /// no fuel or no inventory. See <see cref="FeedFuelFraction"/> for the whole feed set.
    /// </summary>
    public double FuelFraction { get; init; }

    /// <summary>
    /// Fuel fraction over the whole feed set of this stage's engines (every tank they can draw from,
    /// all tank stages), 0 to 1. Zero means the engines have nothing left to burn; the dry engine icon
    /// reads this. Zero when no fuel or no inventory.
    /// </summary>
    public double FeedFuelFraction { get; init; }

    /// <summary>
    /// Vacuum Δv this stage can deliver (m/s). From <see cref="FlightStageAnalysis"/> in flight,
    /// or <see cref="EditorStageAnalysis"/> in the editor. Zero when unknown.
    /// </summary>
    public double DeltaVMetresPerSecond { get; init; }

    /// <summary>
    /// Plan 1540: what is left of this stage's Δv over the most it was seen to have (0 to 1), the number the card's bar draws so it tracks the Δv text. Null when the Δv is not known
    /// (the bar then falls back to <see cref="FuelFraction"/>). Fuel is not linear in Δv (the rocket equation is a log), and the drop group is not the whole feed set, so the fuel share drifted from the readout.
    /// </summary>
    public double? DeltaVFraction { get; init; }

    /// <summary>
    /// True when this stage will fire on the next Space press.
    /// Derived from <see cref="DemoFreePlaySession.CurrentStage"/>, ensuring the HUD and firing code
    /// point at exactly the same stage.
    /// </summary>
    public bool IsNextStageToFire { get; init; }

    /// <summary>
    /// Icon groups for this stage (plan 052 §A): parts with the same kind and state collapse to
    /// one group with a count. Ordered engines, boosters, decouplers, chutes, unknown.
    /// Empty when the stage has no stageable parts.
    /// </summary>
    public IReadOnlyList<StageIconGroup> IconGroups { get; init; }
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
    /// <param name="parachuteStates">Per-instance parachute states for chute icon state (plan 052).</param>
    // Plan 401: compiled fully optimised on its first call (a method run a few times in a game stays unoptimised for 30 calls, which was 10 ms for this one).
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    public static IReadOnlyList<StageStackRow> BuildStageStack(
        IReadOnlyList<CraftAssemblyPart> parts,
        HashSet<string>? activatedPartIds,
        HashSet<string>? burningPartIds,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        HashSet<string>? decouplerPartNames,
        HashSet<string>? parachutePartNames,
        ResourceInventory? inventory,
        int nextStageToFire,
        IReadOnlyDictionary<string, ParachuteState>? parachuteStates = null)
    {
        if (parts is null || parts.Count == 0 || partCatalogue is null)
            return Array.Empty<StageStackRow>();

        // Group all stageable parts by stage, tracking icon kind per part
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

                var kind = StageIconClassifier.Classify(def);
                counts.EnginePartKindById[part.PartInstanceId] = kind;
            }
            else if (decouplerPartNames?.Contains(partName) ?? false)
            {
                counts.DecouplerCount++;
                counts.DecouplerKind = StageIconClassifier.Classify(def);
            }
            else if (parachutePartNames?.Contains(partName) ?? false)
            {
                counts.ParachuteCount++;
                counts.ParachutePartIds.Add(part.PartInstanceId);
            }
            else if (PartStagingEligibility.IsDeployableSolarPanel(def))
            {
                // Plan 1436: a deployable panel the player staged keeps its stage row (staging deploys it).
                counts.DeployableCount++;
            }
            else if (part.JettisonOnly is null && part.JettisonedObjects is null // the released piece and a part that has let go have nothing left to fire
                && Periapsis.Data.Parts.Modules.ModuleBehaviourRegistry.ObjectJettisonOf(def) is not null)
            {
                // Plan 1540: a part whose only stage action is letting go of named objects (a reactor's aeroshell panels) gets a decoupler-like card.
                counts.JettisonCount++;
            }
        }

        if (partsByStage.Count == 0)
            return Array.Empty<StageStackRow>();

        // Build rows in reverse order (highest stage first)
        var rows = new List<StageStackRow>();
        foreach (var (stage, counts) in partsByStage.Reverse())
        {
            // Skip stages with no stageable parts
            if (counts.EnginePartIds.Count == 0 && counts.DecouplerCount == 0 && counts.ParachuteCount == 0 && counts.DeployableCount == 0 && counts.JettisonCount == 0)
                continue;

            var lapS = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
            var (dropFraction, feedFraction) = ComputeFuelFractions(stage, counts.EnginePartIds, parts, inventory, partCatalogue, decouplerPartNames);
            Periapsis.Sim.Diagnostics.FrameProfiler.Lap("ss.fuel-fractions", ref lapS);

            // Build icon groups (plan 052 §A). Dry means the whole feed set is empty (plan 085).
            var iconGroups = BuildIconGroups(counts, activatedPartIds, burningPartIds, feedFraction, parachuteStates);

            rows.Add(new StageStackRow
            {
                Stage = stage,
                EngineCount = counts.EnginePartIds.Count,
                ActivatedEngineCount = counts.ActivatedEngineCount,
                BurningEngineCount = counts.BurningEngineCount,
                DecouplerCount = counts.DecouplerCount,
                ParachuteCount = counts.ParachuteCount,
                FuelFraction = dropFraction,
                FeedFuelFraction = feedFraction,
                IsNextStageToFire = stage == nextStageToFire,
                IconGroups = iconGroups,
            });
        }

        return rows;
    }

    /// <summary>
    /// The row the fuel bar describes (plan 267, moved from the Unity HUD): the first row with burning engines, else the first with
    /// activated (lit) engines, else the next stage to fire; -1 for none. A lit engine at zero throttle is still the stage being flown.
    /// </summary>
    public static int FuelBarRowIndex(IReadOnlyList<StageStackRow>? rows)
    {
        if (rows is null)
            return -1;
        for (var i = 0; i < rows.Count; i++)
            if (rows[i].BurningEngineCount > 0) return i;
        for (var i = 0; i < rows.Count; i++)
            if (rows[i].ActivatedEngineCount > 0) return i;
        for (var i = 0; i < rows.Count; i++)
            if (rows[i].IsNextStageToFire) return i;
        return -1;
    }

    /// <summary>
    /// Build icon groups for one stage: parts with the same kind and state collapse to one group
    /// with a count. Ordered engines, boosters, decouplers, chutes, unknown (plan 052 §A).
    /// </summary>
    private static IReadOnlyList<StageIconGroup> BuildIconGroups(
        StagePartCounts counts,
        HashSet<string>? activatedPartIds,
        HashSet<string>? burningPartIds,
        double fuelFraction,
        IReadOnlyDictionary<string, ParachuteState>? parachuteStates)
    {
        // Key: (kind, engineState, chuteState) → count
        var groups = new Dictionary<(StageIconKind, EngineIconState, ChuteIconState, ChuteSafety?), int>();

        // Engines: group by kind and state
        foreach (var (partId, kind) in counts.EnginePartKindById)
        {
            var activated = activatedPartIds?.Contains(partId) ?? false;
            var burning = burningPartIds?.Contains(partId) ?? false;

            EngineIconState state;
            if (!activated)
                state = EngineIconState.NotFired;
            else if (burning)
                state = EngineIconState.Burning;
            else if (fuelFraction < 1e-9)
                state = EngineIconState.Dry;
            else
                state = EngineIconState.FiredIdle;

            var key = (kind, state, ChuteIconState.Stowed, (ChuteSafety?)null);
            groups.TryGetValue(key, out var c);
            groups[key] = c + 1;
        }

        // Decouplers: always NotFired (they have no state beyond fired/unfired)
        if (counts.DecouplerCount > 0)
        {
            var key = (counts.DecouplerKind, EngineIconState.NotFired, ChuteIconState.Stowed, (ChuteSafety?)null);
            groups.TryGetValue(key, out var c);
            groups[key] = c + counts.DecouplerCount;
        }

        // Parachutes: state from the vessel's chute states
        foreach (var partId in counts.ParachutePartIds)
        {
            var chuteState = ChuteIconState.Stowed;
            ChuteSafety? chuteSafety = null;
            if (parachuteStates != null && parachuteStates.TryGetValue(partId, out var ps))
            {
                // Plan 693: a chute not yet out shows how safe it would be to open now (the icon's background in the install).
                if (ps.Phase is ParachutePhase.Stowed or ParachutePhase.Armed)
                    chuteSafety = ps.Safety;
                chuteState = ps.Phase switch
                {
                    ParachutePhase.Stowed => ChuteIconState.Stowed,
                    ParachutePhase.Armed => ChuteIconState.Armed,
                    ParachutePhase.SemiDeploying or ParachutePhase.SemiDeployed
                        or ParachutePhase.Deploying or ParachutePhase.Deployed => ChuteIconState.Open,
                    ParachutePhase.Cut => ChuteIconState.Cut,
                    _ => ChuteIconState.Stowed,
                };
            }
            else if (activatedPartIds?.Contains(partId) ?? false)
            {
                // Staged but no state record yet → armed.
                chuteState = ChuteIconState.Armed;
            }

            var key = (StageIconKind.Parachute, EngineIconState.NotFired, chuteState, chuteSafety);
            groups.TryGetValue(key, out var c);
            groups[key] = c + 1;
        }

        if (counts.JettisonCount > 0)
        {
            // Plan 1540: the panels leave sideways, so the radial decoupler's icon.
            var key = (StageIconKind.DecouplerRadial, EngineIconState.NotFired, ChuteIconState.Stowed, (ChuteSafety?)null);
            groups.TryGetValue(key, out var c);
            groups[key] = c + counts.JettisonCount;
        }

        if (counts.DeployableCount > 0)
        {
            var key = (StageIconKind.Unknown, EngineIconState.NotFired, ChuteIconState.Stowed, (ChuteSafety?)null);
            groups.TryGetValue(key, out var c);
            groups[key] = c + counts.DeployableCount;
        }

        if (groups.Count == 0)
            return Array.Empty<StageIconGroup>();

        // Order: engines/boosters first, then decouplers, then chutes, then unknown.
        var ordered = groups
            .OrderBy(g => g.Key.Item1 switch
            {
                StageIconKind.LiquidEngine => 0,
                StageIconKind.SolidBooster => 1,
                StageIconKind.DecouplerStack => 2,
                StageIconKind.DecouplerRadial => 3,
                StageIconKind.Parachute => 4,
                _ => 5,
            })
            .Select(g => new StageIconGroup(g.Key.Item1, g.Key.Item2, g.Key.Item3, g.Value, g.Key.Item4))
            .ToList();

        return ordered;
    }

    private static bool IsEngine(PartDefinition part)
    {
        return PartStagingEligibility.IsEngine(part);
    }

    /// <summary>
    /// Fuel fractions for one stage's engines: <c>Drop</c> covers only the tank group that drops next
    /// (<see cref="FlightStagingOverview.NextDropGroupFuelFraction"/>), <c>Feed</c> the whole feed set.
    /// </summary>
    private sealed record FeedInfo(int TankCount, long TankOwners, object? Decouplers, object Catalogue, HashSet<int>? FeedTanks, HashSet<string>? MixNames);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, Dictionary<int, FeedInfo>> FeedCache = new();

    /// <summary>
    /// Plan 391: which tanks a stage's engines draw from and which propellants they burn depends on the part list and the tanks' structure, not on how full they are, and finding it
    /// builds the thruster groups (the feed graph walk, a thruster per group) for every stage on every frame. It is kept per part list and stage; only the amounts are read live.
    /// </summary>
    private static (double Drop, double Feed) ComputeFuelFractions(
        int stage,
        HashSet<string> enginePartIds,
        IReadOnlyList<CraftAssemblyPart> parts,
        ResourceInventory? inventory,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        HashSet<string>? decouplerPartNames)
    {
        if (enginePartIds.Count == 0 || inventory is null)
            return (0, 0);
        var perStage = FeedCache.GetValue(PartListLineage.RootOf(parts), static _ => new Dictionary<int, FeedInfo>());
        var owners = TankOwners(inventory);
        if (!perStage.TryGetValue(stage, out var info) || info.TankCount != inventory.Tanks.Count || info.TankOwners != owners
            || !ReferenceEquals(info.Decouplers, decouplerPartNames) || !ReferenceEquals(info.Catalogue, partCatalogue))
        {
            info = FindFeed(enginePartIds, parts, inventory, partCatalogue, decouplerPartNames, owners);
            perStage[stage] = info;
        }
        if (info.FeedTanks is null || info.MixNames is null)
            return (0, 0);

        // Sum fuel in those tanks for the propellants in the mix
        double amount = 0, max = 0;
        foreach (var i in info.FeedTanks)
        {
            var t = inventory.Tanks[i];
            if (!info.MixNames.Contains(t.Definition.Name))
                continue;
            amount += t.Amount;
            max += t.MaxAmount;
        }

        var feed = max > 0 ? amount / max : 0;
        var drop = FlightStagingOverview.NextDropGroupFuelFraction(inventory, info.FeedTanks, info.MixNames);
        return (drop, feed);
    }

    // Plan 401: compiled fully optimised on its first call (a method run a few times in a game stays unoptimised for 30 calls, which was 10 ms for this one).
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    private static FeedInfo FindFeed(
        HashSet<string> enginePartIds,
        IReadOnlyList<CraftAssemblyPart> parts,
        ResourceInventory? inventory,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        HashSet<string>? decouplerPartNames,
        long owners)
    {
        // Build thruster groups for this stage's engines (they share a feed section)
        var groups = ActiveEngines.BuildThrusterGroups(parts, enginePartIds, partCatalogue, decouplerPartNames, inventory);
        if (groups.Count == 0)
            return new FeedInfo(inventory!.Tanks.Count, owners, decouplerPartNames, partCatalogue, null, null);

        // Collect all tank indices from all groups
        var feedTanks = new HashSet<int>();
        var mixNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in groups)
        {
            feedTanks.UnionWith(g.FeedTankIndices);
            foreach (var entry in g.Thruster.IspPropellantMix)
                mixNames.Add(entry.Name);
        }

        return new FeedInfo(inventory!.Tanks.Count, owners, decouplerPartNames, partCatalogue, feedTanks, mixNames);
    }

    /// <summary>A hash of which part owns each tank, in order: what the feed sets are built from besides the part list.</summary>
    private static long TankOwners(ResourceInventory inventory)
    {
        unchecked
        {
            long h = 17;
            for (var i = 0; i < inventory.Tanks.Count; i++)
                h = h * 31 + (inventory.Tanks[i].OwnerPartInstanceId?.GetHashCode() ?? 0);
            return h;
        }
    }

    private sealed class StagePartCounts
    {
        public HashSet<string> EnginePartIds { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, StageIconKind> EnginePartKindById { get; } = new(StringComparer.Ordinal);
        public int ActivatedEngineCount { get; set; }
        public int BurningEngineCount { get; set; }
        public int DecouplerCount { get; set; }
        public StageIconKind DecouplerKind { get; set; } = StageIconKind.DecouplerStack;
        public int ParachuteCount { get; set; }
        public int DeployableCount { get; set; }
        public int JettisonCount { get; set; }
        public HashSet<string> ParachutePartIds { get; } = new(StringComparer.Ordinal);
    }
}
