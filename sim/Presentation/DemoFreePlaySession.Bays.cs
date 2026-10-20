// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;

namespace Periapsis.Sim.Presentation;

/// <summary>One cargo or service bay of a vessel (plan 194): open or closed, its animation position and the parts inside it.</summary>
/// <param name="PartInstanceId">The bay part's instance id.</param>
/// <param name="PartName">The bay part's name.</param>
/// <param name="Closed">True when the deploy fraction is within the closed tolerance of <paramref name="ClosedPosition"/>.</param>
/// <param name="Fraction">The bay's deploy fraction (animation position).</param>
/// <param name="ClosedPosition">The animation position at which the bay is closed.</param>
/// <param name="EnclosedPartIds">Instance ids of the parts inside the bay's closed box (shielded while it is closed).</param>
public readonly record struct CargoBayReadout(
    string PartInstanceId, string PartName, bool Closed, double Fraction, double ClosedPosition,
    IReadOnlyList<string> EnclosedPartIds);

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// The occlusion with the shielding of every closed payload fairing (plan 131) and every closed cargo or service bay
    /// (plan 194) applied for the vessel's current state. One call for every path that samples drag or exposure, so they agree.
    /// </summary>
    private VesselDragOcclusion ApplyEnclosures(VesselDragOcclusion occlusion, Periapsis.Sim.World.WorldVessel entry)
    {
        var withFairings = FairingAero.Apply(occlusion, entry.ActivatedPartIds);
        return CargoBayAero.Apply(withFairings, entry.DeployStates);
    }

    /// <summary>Plan 194: every cargo or service bay of vessel <paramref name="vesselIndex"/> with its state. Empty with none. Read-only.</summary>
    public IReadOnlyList<CargoBayReadout> CargoBayReadouts(int vesselIndex = PrimaryVesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count
            || _partCatalogueByName is null || _dragCubesByPartName is null)
            return Array.Empty<CargoBayReadout>();
        var entry = World.Vessels[vesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } parts)
            return Array.Empty<CargoBayReadout>();

        var occlusion = vesselIndex == PrimaryVesselIndex && ReferenceEquals(_dragOcclusionParts, parts) && _dragOcclusion is not null
            ? _dragOcclusion
            : DragOcclusion.Compute(parts, _partCatalogueByName, _dragCubesByPartName,
                VesselAeroSampler.DefaultDragCubeLabel, _liftingSurfacesByPartName, entry.SelectedVariants, ServoFractions(entry, ServoParts));
        if (occlusion.Bays is not { Count: > 0 } bays)
            return Array.Empty<CargoBayReadout>();

        var result = new List<CargoBayReadout>(bays.Count);
        foreach (var bay in bays)
        {
            var name = string.Empty;
            foreach (var p in parts)
            {
                if (string.Equals(p.PartInstanceId, bay.BayInstanceId, StringComparison.Ordinal))
                {
                    name = p.PartName;
                    break;
                }
            }
            var fraction = entry.DeployStates is not null && entry.DeployStates.TryGetValue(bay.BayInstanceId, out var s)
                ? s.FractionTowardExtended : 0.0;
            result.Add(new CargoBayReadout(bay.BayInstanceId, name, CargoBayAero.IsClosed(fraction, bay.ClosedPosition),
                fraction, bay.ClosedPosition, bay.EnclosedPartIds));
        }
        return result;
    }

    /// <summary>Harness text: one line per bay of the primary, closed or open, fraction, closed position and the enclosed part ids. Empty with none.</summary>
    public string DescribeCargoBays()
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder();
        foreach (var b in CargoBayReadouts())
        {
            sb.Append("  bay ").Append(b.PartInstanceId).Append(" (").Append(b.PartName).Append("): ")
                .Append(b.Closed ? "closed" : "open")
                .Append(", fraction ").Append(b.Fraction.ToString("F2", ci))
                .Append(", closedPosition ").Append(b.ClosedPosition.ToString("F0", ci))
                .Append(", ").Append(b.EnclosedPartIds.Count).Append(" parts inside");
            if (b.EnclosedPartIds.Count > 0)
                sb.Append(": ").Append(string.Join(", ", b.EnclosedPartIds));
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
