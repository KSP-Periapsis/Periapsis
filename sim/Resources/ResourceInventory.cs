namespace Periapsis.Sim.Resources;

/// <summary>
/// Dry mass + ordered local tanks. Mass coupling (docs/09 §1.6):
/// <c>m = m_dry + Σ ρ_i q_i</c> with <c>m_dry &gt; 0</c>.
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

    /// <summary>First tank whose definition name matches (ordinal).</summary>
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
    /// Drain resource units from the first matching tank (list order). Local tank only.
    /// </summary>
    public (ResourceInventory Inventory, double DrainedUnits) Drain(string resourceName, double resourceUnits)
    {
        var idx = IndexOf(resourceName);
        if (idx < 0 || resourceUnits <= 0)
            return (this, 0);

        var list = Tanks.ToArray();
        var (tank, drained) = list[idx].TryDrain(resourceUnits);
        list[idx] = tank;
        return (new ResourceInventory(DryMass, list), drained);
    }
}
