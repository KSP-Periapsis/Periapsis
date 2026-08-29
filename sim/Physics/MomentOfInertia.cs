using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Deliberately simplified scalar moment of inertia for a craft assembly: a point-mass sum,
/// not a full inertia tensor.
/// </summary>
/// <remarks>
/// <c>I = Σᵢ mᵢ · |rᵢ − CoM|²</c>, treating each part as a point mass at its own centre-of-mass-
/// relative position and ignoring each part's own rotational inertia about its own axes. This is
/// "good enough that a long, thin craft is harder to spin than a squat one," per
/// docs/plans/020-vessel-attitude-dynamics.md — it is not a claim of matching real or stock
/// rotational inertia, and a real inertia tensor is named there as a future upgrade local to this
/// type. Parts with unknown mass (<see cref="CraftAssemblyPart.Mass"/> is <c>null</c>) are skipped
/// entirely, the same handling <see cref="CraftAssembly.ComputeCom"/> already gives them (excluded
/// from the sum, not treated as zero-mass-contributes-zero).
/// </remarks>
public static class MomentOfInertia
{
    /// <summary>
    /// Compute <c>I = Σᵢ mᵢ · |rᵢ − centreOfMass|²</c> over <paramref name="parts"/>, skipping any
    /// part with unknown (<c>null</c>) mass.
    /// </summary>
    public static double Compute(IReadOnlyList<CraftAssemblyPart> parts, Vec3 centreOfMass)
    {
        Guard.ThrowIfNull(parts);

        double sum = 0;
        foreach (var part in parts)
        {
            if (part.Mass is not double mass)
                continue;

            var offset = part.LocalPose.Position - centreOfMass;
            sum += mass * offset.SqrMagnitude;
        }

        return sum;
    }
}
