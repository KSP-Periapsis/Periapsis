// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Dry mass + ordered local tanks. Mass coupling (docs/09 §1.6):
/// <c>m = m_dry + Σ ρ_i q_i</c> with <c>m_dry &gt; 0</c>.
/// Drain respects per-tank <see cref="ResourceFlowMode.NoFlow"/> and a vessel drain mode
/// (<see cref="ResourceFlowMode.AllVessel"/> list order, or <see cref="ResourceFlowMode.StagePriority"/>).
/// Staging: <see cref="Jettison"/> drops dry mass and tanks (bookkeeping only).
/// </summary>
public sealed class ResourceInventory
{
    public ResourceInventory(
        double dryMassKg,
        IEnumerable<ResourceTank>? tanks = null,
        int currentStage = 0)
    {
        if (dryMassKg <= 0)
            throw new ArgumentOutOfRangeException(nameof(dryMassKg), "Dry mass must be positive.");
        DryMassKg = dryMassKg;
        CurrentStage = currentStage;
        Tanks = tanks is null ? Array.Empty<ResourceTank>() : tanks.ToArray();
        foreach (var t in Tanks)
        {
            if (t.MaxAmount < 0)
                throw new ArgumentException("Invalid tank.");
        }
    }

    /// <summary>
    /// Takes the array as the tank list without copying or re-checking it (plan 394). Only for a caller that built the array
    /// itself from this inventory's own valid tanks and keeps no reference to it, as the electrical step does every tick.
    /// </summary>
    private ResourceInventory(double dryMassKg, ResourceTank[] ownedTanks, int currentStage)
    {
        DryMassKg = dryMassKg;
        CurrentStage = currentStage;
        Tanks = ownedTanks;
    }

    /// <summary>Same dry mass and stage with <paramref name="ownedTanks"/> as the tanks, adopted without a copy (plan 394; see the private constructor).</summary>
    internal ResourceInventory WithOwnedTanks(ResourceTank[] ownedTanks) =>
        new(DryMassKg, ownedTanks, CurrentStage);

    public double DryMassKg { get; }

    /// <summary>Vessel current stage index for <see cref="ResourceFlowMode.StagePriority"/> drain.</summary>
    public int CurrentStage { get; }

    public IReadOnlyList<ResourceTank> Tanks { get; }

    /// <summary><c>m_dry + Σ ρ q</c>.</summary>
    public double TotalMassKg
    {
        get
        {
            var m = DryMassKg;
            foreach (var t in Tanks)
                m += t.ContentsMassKg;
            return m;
        }
    }

    public ResourceInventory WithTanks(IReadOnlyList<ResourceTank> tanks) =>
        new(DryMassKg, tanks, CurrentStage);

    public ResourceInventory WithDryMassKg(double dryMassKg) =>
        new(dryMassKg, Tanks, CurrentStage);

    public ResourceInventory WithCurrentStage(int currentStage) =>
        new(DryMassKg, Tanks, currentStage);

    /// <summary>First tank whose definition name matches (ordinal), or −1.</summary>
    public int IndexOf(string resourceName)
    {
        for (var i = 0; i < Tanks.Count; i++)
        {
            if (string.Equals(Tanks[i].Definition.Name, resourceName, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// First tank with matching name and <c>Amount &gt; 0</c> that is not <see cref="ResourceFlowMode.NoFlow"/>,
    /// else first matching (possibly empty / NoFlow), else −1.
    /// </summary>
    public int IndexOfDrainable(string resourceName, ResourceFlowMode mode = ResourceFlowMode.AllVessel)
    {
        if (mode == ResourceFlowMode.NoFlow)
            return -1;

        var order = BuildDrainOrder(resourceName, mode);
        foreach (var i in order)
        {
            if (Tanks[i].Amount > 0)
                return i;
        }

        // Fall back: first matching name (for density / presence)
        return IndexOf(resourceName);
    }

    /// <summary>
    /// Sum of contents mass for all tanks matching <paramref name="resourceName"/>
    /// (includes <see cref="ResourceFlowMode.NoFlow"/> tanks — total inventory mass bookkeeping).
    /// </summary>
    public double PropellantMass(string resourceName)
    {
        double m = 0;
        foreach (var t in Tanks)
        {
            if (string.Equals(t.Definition.Name, resourceName, StringComparison.Ordinal))
                m += t.ContentsMassKg;
        }

        return m;
    }

    /// <summary>
    /// Propellant mass that can be supplied under <paramref name="mode"/>
    /// (excludes per-tank <see cref="ResourceFlowMode.NoFlow"/>).
    /// </summary>
    public double DrainablePropellantMass(string resourceName, ResourceFlowMode mode = ResourceFlowMode.AllVessel)
    {
        if (mode == ResourceFlowMode.NoFlow)
            return 0;

        double m = 0;
        foreach (var i in BuildDrainOrder(resourceName, mode))
            m += Tanks[i].ContentsMassKg;
        return m;
    }

    /// <summary>
    /// Drain resource units under a vessel-level <paramref name="mode"/>.
    /// <list type="bullet">
    /// <item><see cref="ResourceFlowMode.NoFlow"/> — drain nothing.</item>
    /// <item><see cref="ResourceFlowMode.AllVessel"/> — matching tanks in list order; skip per-tank NoFlow.</item>
    /// <item><see cref="ResourceFlowMode.StagePriority"/> — among matching non-NoFlow tanks:
    ///   (1) <c>Stage == CurrentStage</c> in list order;
    ///   (2) <c>Stage &lt; CurrentStage</c>, higher stage first, then list order;
    ///   (3) <c>Stage &gt; CurrentStage</c> in list order.</item>
    /// </list>
    /// </summary>
    public (ResourceInventory Inventory, double DrainedUnits) Drain(
        string resourceName,
        double resourceUnits,
        ResourceFlowMode mode = ResourceFlowMode.AllVessel)
    {
        if (resourceUnits <= 0 || mode == ResourceFlowMode.NoFlow)
            return (this, 0);

        var list = Tanks.ToArray();
        var remaining = resourceUnits;
        double totalDrained = 0;

        foreach (var i in BuildDrainOrder(resourceName, mode))
        {
            if (remaining <= 0)
                break;
            if (list[i].Amount <= 0)
                continue;

            var (tank, drained) = list[i].TryDrain(remaining);
            list[i] = tank;
            totalDrained += drained;
            remaining -= drained;
        }

        if (totalDrained == 0)
            return (this, 0);

        return (new ResourceInventory(DryMassKg, list, CurrentStage), totalDrained);
    }

    /// <summary>
    /// Drainable propellant mass restricted to a set of tank indices (plan 046 Phase B).
    /// Still excludes per-tank <see cref="ResourceFlowMode.NoFlow"/>.
    /// </summary>
    public double DrainablePropellantMass(string resourceName, HashSet<int> allowedTankIndices)
    {
        if (allowedTankIndices is null || allowedTankIndices.Count == 0)
            return 0;

        double m = 0;
        for (var i = 0; i < Tanks.Count; i++)
        {
            if (!allowedTankIndices.Contains(i))
                continue;
            if (!string.Equals(Tanks[i].Definition.Name, resourceName, StringComparison.Ordinal))
                continue;
            if (Tanks[i].FlowMode == ResourceFlowMode.NoFlow)
                continue;
            m += Tanks[i].ContentsMassKg;
        }
        return m;
    }

    /// <summary>
    /// Drain resource units restricted to a set of tank indices (plan 046 Phase B).
    /// Among the allowed set, tanks with the higher separation stage (a <see cref="FeedTankSet"/>'s drop stage, plan 365) and then the higher <see cref="ResourceTank.Stage"/> drain first (plan 084): a
    /// stage number is the stage at which the tank is dropped, so the tanks that go soonest run dry before
    /// the ones that stay. Tanks of one stage drain together (plan 086), each losing a share proportional to
    /// what it holds, so they run dry on the same step. Per-tank NoFlow is still honoured.
    /// </summary>
    public (ResourceInventory Inventory, double DrainedUnits) Drain(
        string resourceName,
        double resourceUnits,
        HashSet<int> allowedTankIndices)
    {
        if (resourceUnits <= 0 || allowedTankIndices is null || allowedTankIndices.Count == 0)
            return (this, 0);

        var list = Tanks.ToArray();
        var remaining = resourceUnits;
        double totalDrained = 0;

        var order = new List<int>(allowedTankIndices.Count);
        foreach (var idx in allowedTankIndices)
        {
            if (idx >= 0 && idx < list.Length)
                order.Add(idx);
        }
        (int Drop, int Stage) Key(int i) => FeedTankSet.PriorityOf(allowedTankIndices, i, list[i].Stage);
        order.Sort((a, b) =>
        {
            var ka = Key(a);
            var kb = Key(b);
            var byDrop = kb.Drop.CompareTo(ka.Drop);
            if (byDrop != 0)
                return byDrop;
            var byStage = kb.Stage.CompareTo(ka.Stage);
            return byStage != 0 ? byStage : a.CompareTo(b);
        });

        var start = 0;
        while (start < order.Count && remaining > 0)
        {
            // [start, end) is one priority group (the order is sorted by priority, highest first).
            var groupKey = Key(order[start]);
            var end = start;
            double groupTotal = 0;
            while (end < order.Count && Key(order[end]) == groupKey)
            {
                var t = list[order[end]];
                if (string.Equals(t.Definition.Name, resourceName, StringComparison.Ordinal)
                    && t.FlowMode != ResourceFlowMode.NoFlow
                    && t.Amount > 0)
                    groupTotal += t.Amount;
                end++;
            }

            if (groupTotal > 0)
            {
                var take = System.Math.Min(remaining, groupTotal);
                var emptyAll = take >= groupTotal;
                for (var k = start; k < end; k++)
                {
                    var i = order[k];
                    var t = list[i];
                    if (!string.Equals(t.Definition.Name, resourceName, StringComparison.Ordinal)
                        || t.FlowMode == ResourceFlowMode.NoFlow
                        || t.Amount <= 0)
                        continue;

                    var share = emptyAll ? t.Amount : take * (t.Amount / groupTotal);
                    var (tank, drained) = t.TryDrain(share);
                    list[i] = emptyAll ? t.WithAmount(0) : tank;
                    totalDrained += drained;
                }
                remaining -= take;
            }
            start = end;
        }

        if (totalDrained == 0)
            return (this, 0);

        return (new ResourceInventory(DryMassKg, list, CurrentStage), totalDrained);
    }

    /// <summary>
    /// Burn time (seconds) available for a thruster's propellant mix at the given total mass flow.
    /// Returns the minimum over all propellants: whichever runs out first starves the engine.
    /// Each propellant's available time = drainable mass / (ṁ · mass fraction).
    /// </summary>
    public double MixBurnTimeAvailable(
        IReadOnlyList<PropellantMixEntry> mix,
        double totalMassFlowKgPerSec,
        ResourceFlowMode mode = ResourceFlowMode.AllVessel)
    {
        if (mix is null || mix.Count == 0 || totalMassFlowKgPerSec <= 0)
            return 0;

        var tMin = double.PositiveInfinity;
        foreach (var entry in mix)
        {
            var drainable = DrainablePropellantMass(entry.Name, mode);
            var mdot = totalMassFlowKgPerSec * entry.MassFraction;
            if (mdot <= 0)
                return 0;
            var t = drainable / mdot;
            if (t < tMin)
                tMin = t;
        }
        return tMin == double.PositiveInfinity ? 0 : tMin;
    }

    /// <summary>
    /// Burn time restricted to a set of tank indices (plan 046 Phase B feed sections).
    /// </summary>
    public double MixBurnTimeAvailable(
        IReadOnlyList<PropellantMixEntry> mix,
        double totalMassFlowKgPerSec,
        HashSet<int> allowedTankIndices)
    {
        if (mix is null || mix.Count == 0 || totalMassFlowKgPerSec <= 0)
            return 0;

        var tMin = double.PositiveInfinity;
        foreach (var entry in mix)
        {
            var drainable = DrainablePropellantMass(entry.Name, allowedTankIndices);
            var mdot = totalMassFlowKgPerSec * entry.MassFraction;
            if (mdot <= 0)
                return 0;
            var t = drainable / mdot;
            if (t < tMin)
                tMin = t;
        }
        return tMin == double.PositiveInfinity ? 0 : tMin;
    }

    /// <summary>
    /// Drain all propellants in a mix proportionally. Each propellant gets
    /// <c>totalMassBurned · massFraction / density</c> units drained.
    /// Returns the new inventory.
    /// </summary>
    public ResourceInventory DrainMix(
        IReadOnlyList<PropellantMixEntry> mix,
        double totalMassBurnedKg,
        ResourceFlowMode mode = ResourceFlowMode.AllVessel)
    {
        if (mix is null || mix.Count == 0 || totalMassBurnedKg <= 0)
            return this;

        var inv = this;
        foreach (var entry in mix)
        {
            var massBurned = totalMassBurnedKg * entry.MassFraction;
            if (massBurned <= 0)
                continue;
            var tankIdx = inv.IndexOf(entry.Name);
            if (tankIdx < 0)
                continue;
            var density = inv.Tanks[tankIdx].Definition.DensityKgPerUnit;
            if (density <= 0)
                continue;
            var units = massBurned / density;
            (inv, _) = inv.Drain(entry.Name, units, mode);
        }
        return inv;
    }

    /// <summary>
    /// Drain mix restricted to a set of tank indices (plan 046 Phase B).
    /// </summary>
    public ResourceInventory DrainMix(
        IReadOnlyList<PropellantMixEntry> mix,
        double totalMassBurnedKg,
        HashSet<int> allowedTankIndices)
    {
        if (mix is null || mix.Count == 0 || totalMassBurnedKg <= 0)
            return this;

        var inv = this;
        foreach (var entry in mix)
        {
            var massBurned = totalMassBurnedKg * entry.MassFraction;
            if (massBurned <= 0)
                continue;
            var tankIdx = inv.IndexOf(entry.Name);
            if (tankIdx < 0)
                continue;
            var density = inv.Tanks[tankIdx].Definition.DensityKgPerUnit;
            if (density <= 0)
                continue;
            var units = massBurned / density;
            (inv, _) = inv.Drain(entry.Name, units, allowedTankIndices);
        }
        return inv;
    }

    /// <summary>
    /// Electric charge held in the pool-only EC tanks (the pool <see cref="ElectricalSystem"/> owns).
    /// </summary>
    public double PoolElectricCharge
    {
        get
        {
            double ec = 0;
            for (var i = 0; i < Tanks.Count; i++)
            {
                var tank = Tanks[i];
                if (tank.EcFlowMode == EcFlowMode.PoolOnly
                    && string.Equals(tank.Definition.Name, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal))
                    ec += tank.Amount;
            }
            return ec;
        }
    }

    /// <summary>Capacity of the pool-only EC tanks (plan 121: a craft with none has no charge to run out of).</summary>
    public double PoolElectricChargeCapacity
    {
        get
        {
            double cap = 0;
            for (var i = 0; i < Tanks.Count; i++)
            {
                var tank = Tanks[i];
                if (tank.EcFlowMode == EcFlowMode.PoolOnly
                    && string.Equals(tank.Definition.Name, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal))
                    cap += tank.MaxAmount;
            }
            return cap;
        }
    }

    /// <summary>
    /// Whether every propellant in the mix still has drainable mass (vessel-wide). One empty
    /// propellant starves the engine, so a partly-drained mix is not "drainable".
    /// </summary>
    public bool HasDrainablePropellant(
        IReadOnlyList<PropellantMixEntry> mix,
        ResourceFlowMode mode = ResourceFlowMode.AllVessel)
    {
        if (mix is null || mix.Count == 0)
            return false;
        foreach (var entry in mix)
        {
            if (DrainablePropellantMass(entry.Name, mode) <= 0)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Whether every propellant in the mix still has drainable mass in the given tank indices.
    /// </summary>
    public bool HasDrainablePropellant(
        IReadOnlyList<PropellantMixEntry> mix,
        HashSet<int> allowedTankIndices)
    {
        if (mix is null || mix.Count == 0)
            return false;
        foreach (var entry in mix)
        {
            if (DrainablePropellantMass(entry.Name, allowedTankIndices) <= 0)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Indices of tanks that may supply <paramref name="resourceName"/> under <paramref name="mode"/>,
    /// in drain priority order.
    /// </summary>
    public IReadOnlyList<int> BuildDrainOrder(string resourceName, ResourceFlowMode mode)
    {
        if (mode == ResourceFlowMode.NoFlow)
            return Array.Empty<int>();

        var isEc = string.Equals(resourceName, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal);
        var candidates = new List<int>();
        for (var i = 0; i < Tanks.Count; i++)
        {
            if (!string.Equals(Tanks[i].Definition.Name, resourceName, StringComparison.Ordinal))
                continue;
            if (Tanks[i].FlowMode == ResourceFlowMode.NoFlow)
                continue;
            // EC tanks with PoolOnly are owned by ElectricalSystem — drain path cannot touch them.
            if (isEc && Tanks[i].EcFlowMode == EcFlowMode.PoolOnly)
                continue;
            candidates.Add(i);
        }

        if (mode == ResourceFlowMode.AllVessel || candidates.Count <= 1)
            return candidates;

        // StagePriority ranking
        var current = CurrentStage;
        candidates.Sort((a, b) =>
        {
            var cmp = StagePriorityKey(Tanks[a].Stage, current)
                .CompareTo(StagePriorityKey(Tanks[b].Stage, current));
            if (cmp != 0)
                return cmp;
            // Among same stage band: higher stage first when both below current
            var sa = Tanks[a].Stage;
            var sb = Tanks[b].Stage;
            if (sa != current && sb != current && sa < current && sb < current)
            {
                cmp = sb.CompareTo(sa); // higher stage first
                if (cmp != 0)
                    return cmp;
            }

            return a.CompareTo(b); // list order
        });

        return candidates;
    }

    /// <summary>0 = current stage, 1 = lower stages, 2 = higher stages.</summary>
    private static int StagePriorityKey(int tankStage, int currentStage)
    {
        if (tankStage == currentStage)
            return 0;
        if (tankStage < currentStage)
            return 1;
        return 2;
    }

    /// <summary>
    /// Stage / jettison bookkeeping (docs/09 §2.8 mass cut only — no structural graph).
    /// Drops <paramref name="dryMassToDrop"/> from dry mass and removes tanks at the given indices.
    /// Remaining dry mass must stay &gt; 0.
    /// </summary>
    /// <param name="dryMassToDrop">Dry mass jettisoned (kg); must be ≥ 0 and &lt; current dry mass.</param>
    /// <param name="tankIndicesToRemove">Tank indices to remove (duplicates ignored). Null = keep all tanks.</param>
    public ResourceInventory Jettison(double dryMassToDrop, IReadOnlyList<int>? tankIndicesToRemove = null)
    {
        if (dryMassToDrop < 0)
            throw new ArgumentOutOfRangeException(nameof(dryMassToDrop), "Dry mass to drop must be ≥ 0.");
        if (dryMassToDrop >= DryMassKg)
            throw new InvalidOperationException(
                $"Cannot jettison dry mass {dryMassToDrop}: remaining dry mass must stay > 0 (current dry = {DryMassKg}).");

        HashSet<int>? remove = null;
        if (tankIndicesToRemove is not null && tankIndicesToRemove.Count > 0)
        {
            remove = new HashSet<int>();
            foreach (var idx in tankIndicesToRemove)
            {
                if (idx < 0 || idx >= Tanks.Count)
                    throw new ArgumentOutOfRangeException(
                        nameof(tankIndicesToRemove),
                        $"Tank index {idx} out of range [0, {Tanks.Count}).");
                remove.Add(idx);
            }
        }

        IReadOnlyList<ResourceTank> newTanks;
        if (remove is null || remove.Count == 0)
        {
            newTanks = Tanks;
        }
        else
        {
            var kept = new List<ResourceTank>(Tanks.Count - remove.Count);
            for (var i = 0; i < Tanks.Count; i++)
            {
                if (!remove.Contains(i))
                    kept.Add(Tanks[i]);
            }

            newTanks = kept;
        }

        return new ResourceInventory(DryMassKg - dryMassToDrop, newTanks, CurrentStage);
    }
}
