using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Presentation;

/// <summary>One payload fairing of a vessel (plan 131): whether its shell is deployed and how many parts it encloses.</summary>
/// <param name="PartInstanceId">The fairing part's instance id.</param>
/// <param name="PartName">The fairing part's name.</param>
/// <param name="Deployed">True once the fairing is in the vessel's activated set (staged, or its action).</param>
/// <param name="EnclosedParts">How many parts lie inside the shell (they are shielded while it is closed).</param>
/// <param name="ShellFrontalArea">The closed shell's frontal (top) face area, m².</param>
/// <param name="ShellTopCoefficient">The closed shell's top face coefficient (the taper rule).</param>
public readonly record struct FairingReadout(
    string PartInstanceId, string PartName, bool Deployed, int EnclosedParts, double ShellFrontalArea,
    double ShellTopCoefficient);

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 131: every payload fairing of vessel <paramref name="vesselIndex"/> with its state. Empty with no fairing, no
    /// part catalogue or no drag cubes. Read-only.
    /// </summary>
    public IReadOnlyList<FairingReadout> FairingReadouts(int vesselIndex = PrimaryVesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count
            || _partCatalogueByName is null || _dragCubesByPartName is null)
            return Array.Empty<FairingReadout>();
        var entry = World.Vessels[vesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } parts)
            return Array.Empty<FairingReadout>();

        var occlusion = vesselIndex == PrimaryVesselIndex && ReferenceEquals(_dragOcclusionParts, parts) && _dragOcclusion is not null
            ? _dragOcclusion
            : DragOcclusion.Compute(parts, _partCatalogueByName, _dragCubesByPartName,
                VesselAeroSampler.DefaultDragCubeLabel, _liftingSurfacesByPartName);
        if (occlusion.Fairings is not { Count: > 0 } fairings)
            return Array.Empty<FairingReadout>();

        var result = new List<FairingReadout>(fairings.Count);
        foreach (var fairing in fairings)
        {
            var name = string.Empty;
            foreach (var p in parts)
            {
                if (string.Equals(p.PartInstanceId, fairing.FairingInstanceId, StringComparison.Ordinal))
                {
                    name = p.PartName;
                    break;
                }
            }
            result.Add(new FairingReadout(
                fairing.FairingInstanceId, name,
                entry.ActivatedPartIds?.Contains(fairing.FairingInstanceId) ?? false,
                fairing.EnclosedPartIds.Count,
                fairing.ShellCube.Faces[2].Area, fairing.ShellCube.Faces[2].Coefficient));
        }
        return result;
    }

    /// <summary>Harness line: one per fairing, "closed" or "deployed", the parts inside, the shell's frontal area. Empty text with none.</summary>
    public string DescribeFairings()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var f in FairingReadouts())
        {
            sb.Append("  fairing ").Append(f.PartInstanceId).Append(": ").Append(f.Deployed ? "deployed" : "closed")
                .Append(", ").Append(f.EnclosedParts).Append(" parts inside, shell frontal area ")
                .Append(f.ShellFrontalArea.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))
                .Append(" m2 (top coefficient ")
                .Append(f.ShellTopCoefficient.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append(')')
                .AppendLine();
        }
        return sb.ToString();
    }
}
