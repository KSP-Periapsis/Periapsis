// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Local propellant tank. Per-tank <see cref="FlowMode"/> of <see cref="ResourceFlowMode.NoFlow"/>
/// always blocks supply; vessel-level drain mode selects among the rest
/// (minimal subset — docs/09 Q4 full graph remains open).
/// </summary>
public readonly record struct ResourceTank(
    ResourceDefinition Definition,
    double Amount,
    double MaxAmount,
    int Stage = 0,
    ResourceFlowMode FlowMode = ResourceFlowMode.AllVessel,
    EcFlowMode EcFlowMode = EcFlowMode.PoolOnly,
    string? OwnerPartInstanceId = null)
{
    public static ResourceTank Create(
        ResourceDefinition definition,
        double amount,
        double maxAmount,
        int stage = 0,
        ResourceFlowMode flowMode = ResourceFlowMode.AllVessel,
        EcFlowMode ecFlowMode = EcFlowMode.PoolOnly,
        string? ownerPartInstanceId = null)
    {
        if (maxAmount < 0)
            throw new ArgumentOutOfRangeException(nameof(maxAmount));
        if (amount < 0 || amount > maxAmount)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be in [0, MaxAmount].");
        return new ResourceTank(definition, amount, maxAmount, stage, flowMode, ecFlowMode, ownerPartInstanceId);
    }

    /// <summary>Mass of contents: ρ·q (zero when density is 0).</summary>
    public double ContentsMassKg => Definition.DensityKgPerUnit * Amount;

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
