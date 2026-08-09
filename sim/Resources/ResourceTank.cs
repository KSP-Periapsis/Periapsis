namespace Periapsis.Sim.Resources;

/// <summary>
/// Local propellant tank only — no vessel-wide <c>flowMode</c> routing (docs/09 Q4 open).
/// </summary>
public readonly record struct ResourceTank(ResourceDefinition Definition, double Amount, double MaxAmount)
{
    public static ResourceTank Create(ResourceDefinition definition, double amount, double maxAmount)
    {
        if (maxAmount < 0)
            throw new ArgumentOutOfRangeException(nameof(maxAmount));
        if (amount < 0 || amount > maxAmount)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be in [0, MaxAmount].");
        return new ResourceTank(definition, amount, maxAmount);
    }

    /// <summary>Mass of contents: ρ·q (zero when density is 0).</summary>
    public double ContentsMass => Definition.Density * Amount;

    public ResourceTank WithAmount(double amount)
    {
        var a = System.Math.Clamp(amount, 0, MaxAmount);
        return this with { Amount = a };
    }

    /// <summary>Drain up to <paramref name="resourceUnits"/>; returns new tank and units actually drained.</summary>
    public (ResourceTank Tank, double Drained) TryDrain(double resourceUnits)
    {
        if (resourceUnits <= 0)
            return (this, 0);
        var drained = System.Math.Min(Amount, resourceUnits);
        return (WithAmount(Amount - drained), drained);
    }
}
