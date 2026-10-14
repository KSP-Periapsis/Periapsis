// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Deliberately simplified scalar moment of inertia for a craft assembly: a point-mass sum plus
/// optional part-shape terms, not a full inertia tensor.
/// </summary>
/// <remarks>
/// <c>I = Σᵢ mᵢ · |rᵢ − CoM|²</c>, treating each part as a point mass at its own centre-of-mass-
/// relative position and ignoring each part's own rotational inertia about its own axes. This is
/// "good enough that a long, thin craft is harder to spin than a squat one," per
/// docs/plans/020-vessel-attitude-dynamics.md — it is not a claim of matching real or stock
/// rotational inertia, and a real inertia tensor is named there as a future upgrade local to this
/// type. Parts with unknown mass (<see cref="CraftAssemblyPart.MassKg"/> is <c>null</c>) are skipped
/// entirely, the same handling <see cref="CraftAssembly.ComputeCom"/> already gives them (excluded
/// from the sum, not treated as zero-mass-contributes-zero).
///
/// <para>
/// <b>Shape term (plan 021c).</b> When an extent is provided via <paramref name="partsExtents"/>,
/// each part with resolvable extent receives an additional scalar term representing the average
/// principal-axis inertia of a solid box of the same dimensions:
/// <c>I_shape = (1/18) · m · (a² + b² + c²)</c> where <c>a, b, c</c> are the part's full
/// bounding-box side lengths (<see cref="DragCube.Extent"/>, which docs/09 §1.5.1 Result 1
/// establishes is the box <i>size</i>, not a half-extent). This is averaged across the three
/// principal-axis formulas <c>(1/12)·m·(a²+b²)</c>, giving a single representative number
/// consistent with this type's existing scalar convention. A part whose drag-cube extent cannot be resolved contributes only
/// the point-mass term, exactly as before — additive, not a regression. The full tensor remains
/// the named future upgrade; this step adds per-part size awareness without changing the output
/// signature.
/// </para>
/// </remarks>
public static class MomentOfInertia
{
    /// <summary>
    /// Compute <c>I = Σᵢ mᵢ · |rᵢ − centreOfMass|²</c> over <paramref name="parts"/>, skipping any
    /// part with unknown (<c>null</c>) mass. No shape terms applied.
    /// </summary>
    public static double Compute(IReadOnlyList<CraftAssemblyPart> parts, Vec3 centreOfMass) =>
        Compute(parts, centreOfMass, null);

    /// <summary>
    /// Compute <c>I = Σᵢ [mᵢ · |rᵢ − centreOfMass|² + I_shape(mᵢ, extentᵢ)]</c> over
    /// <paramref name="parts"/>, skipping any part with unknown (<c>null</c>) mass. Parts whose
    /// name does not resolve in <paramref name="partsExtents"/> contribute only the point-mass term,
    /// unchanged from the pre-021c path.
    /// </summary>
    /// <param name="partsExtents">
    /// Part-name → extent mapping, keyed like <see cref="CraftAssemblyPart.PartName"/> (the same
    /// join shape <see cref="VesselAeroSampler.ResolveByPartName"/> uses). Optional; when null
    /// behaviour is byte-identical to the two-parameter overload.
    /// </param>
    public static double Compute(
        IReadOnlyList<CraftAssemblyPart> parts,
        Vec3 centreOfMass,
        IReadOnlyDictionary<string, Data.Parts.DragCube>? partsExtents)
    {
        Guard.ThrowIfNull(parts);

        double sum = 0;
        foreach (var part in parts)
        {
            if (part.MassKg is not double mass)
                continue;

            var offset = part.LocalPose.Position - centreOfMass;
            sum += mass * offset.SqrMagnitude;

            // Shape term: average principal-axis inertia of a solid box with this part's extent.
            if (partsExtents is not null && partsExtents.TryGetValue(part.PartName, out var dragCube))
            {
                var ext = dragCube.Extent;
                // Solid box of full side lengths a, b, c: I_x = (1/12)·m·(b²+c²), and the three
                // principal values average to (1/18)·m·(a²+b²+c²).
                //
                // Correction: this was (2/9)·m·(a²+b²+c²), the formula for *half*-extents, applied
                // to DragCube.Extent — which docs/09 §1.5.1 Result 1 establishes is the full
                // bounding-box size (fuelTank measures 1.250 × 1.949 × 1.250 m, matching the part's
                // real dimensions, not half of them). The shape term was therefore 4× too large.
                var extentSqr = ext.X * ext.X + ext.Y * ext.Y + ext.Z * ext.Z;
                sum += (1.0 / 18.0) * mass * extentSqr;
            }
        }

        return sum;
    }
}
