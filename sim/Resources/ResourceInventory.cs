namespace Periapsis.Sim.Resources;

/// <summary>
/// Dry mass + ordered local tanks. Mass coupling (docs/09 §1.6):
/// <c>m = m_dry + Σ ρ_i q_i</c> with <c>m_dry &gt; 0</c>.
/// Multi-tank drain: list order, first tank with amount &gt; 0 (same resource name).
/// Staging: <see cref="Jettison"/> drops dry mass and tanks (bookkeeping only).
/// </summary>
public sealed class ResourceInventory
{
    public ResourceInventory(double dryMass, IEnumerable<ResourceTank>? tanks = null)
    {
        if (dryMass <= 0)
            throw new ArgumentOutOfRangeException(nameof(dryMass), "Dry mass must be positive.");
        DryMass = dryMass;
        Tanks = tanks is null ? Array.Empty<ResourceTank>() : tanks.ToArray();
        foreach (var t in Tanks)
        {
            if (t.MaxAmount < 0)
                throw new ArgumentException("Invalid tank.");
        }
    }

    public double DryMass { get; }
    public IReadOnlyList<ResourceTank> Tanks { get; }

    /// <summary><c>m_dry + Σ ρ q</c>.</summary>
    public double TotalMass
    {
        get
        {
            var m = DryMass;
            foreach (var t in Tanks)
                m += t.ContentsMass;
            return m;
        }
    }

    public ResourceInventory WithTanks(IReadOnlyList<ResourceTank> tanks) =>
        new(DryMass, tanks);

    public ResourceInventory WithDryMass(double dryMass) =>
        new(dryMass, Tanks);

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
    /// First tank with matching name and <c>Amount &gt; 0</c>, else first matching (possibly empty), else −1.
    /// Drain order prefers non-empty tanks in list order.
    /// </summary>
    public int IndexOfDrainable(string resourceName)
    {
        var firstMatch = -1;
        for (var i = 0; i < Tanks.Count; i++)
        {
            if (!string.Equals(Tanks[i].Definition.Name, resourceName, StringComparison.Ordinal))
                continue;
            if (firstMatch < 0)
                firstMatch = i;
            if (Tanks[i].Amount > 0)
                return i;
        }

        return firstMatch;
    }

    /// <summary>Sum of contents mass for all tanks matching <paramref name="resourceName"/>.</summary>
    public double PropellantMass(string resourceName)
    {
        double m = 0;
        foreach (var t in Tanks)
        {
            if (string.Equals(t.Definition.Name, resourceName, StringComparison.Ordinal))
                m += t.ContentsMass;
        }

        return m;
    }

    /// <summary>
    /// Drain resource units in <b>list order</b>: walk matching tanks, emptying earlier tanks
    /// before later ones. No vessel-wide <c>flowMode</c> graph.
    /// </summary>
    public (ResourceInventory Inventory, double DrainedUnits) Drain(string resourceName, double resourceUnits)
    {
        if (resourceUnits <= 0)
            return (this, 0);

        var list = Tanks.ToArray();
        var remaining = resourceUnits;
        double totalDrained = 0;

        for (var i = 0; i < list.Length && remaining > 0; i++)
        {
            if (!string.Equals(list[i].Definition.Name, resourceName, StringComparison.Ordinal))
                continue;
            if (list[i].Amount <= 0)
                continue;

            var (tank, drained) = list[i].TryDrain(remaining);
            list[i] = tank;
            totalDrained += drained;
            remaining -= drained;
        }

        if (totalDrained == 0)
            return (this, 0);

        return (new ResourceInventory(DryMass, list), totalDrained);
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
        if (dryMassToDrop >= DryMass)
            throw new InvalidOperationException(
                $"Cannot jettison dry mass {dryMassToDrop}: remaining dry mass must stay > 0 (current dry = {DryMass}).");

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

        return new ResourceInventory(DryMass - dryMassToDrop, newTanks);
    }
}
