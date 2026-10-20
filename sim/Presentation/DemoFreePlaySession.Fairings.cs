// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;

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
                VesselAeroSampler.DefaultDragCubeLabel, _liftingSurfacesByPartName, entry.SelectedVariants, ServoFractions(entry, ServoParts));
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

    /// <summary>
    /// Plan 378: the mass of a closed fairing's panels, kg: its shell's side area times the part config's unit area mass. Zero for a part with no shell or an unknown part.
    /// </summary>
    private double FairingShellMassKg(CraftAssemblyPart part)
    {
        if (part.Fairing is not { } shell)
            return 0.0;
        var unit = _partCatalogueByName is not null && _partCatalogueByName.TryGetValue(part.PartName, out var def)
            ? Periapsis.Data.Craft.FairingShell.UnitAreaMassOf(def)
            : Periapsis.Data.Craft.FairingShell.DefaultUnitAreaMassTonnes;
        return Units.MassUnits.TonnesToKg(shell.ShellMassTonnes(unit));
    }

    /// <summary>
    /// Plan 378: a fairing deploys and its panels leave, so their mass leaves the part and the vessel's dry mass, and the centre of mass moves with it.
    /// Called once, before the part joins the activated set.
    /// </summary>
    private void DropFairingMass(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { Count: > 0 } old)
            return;
        var fresh = new List<CraftAssemblyPart>(old.Count);
        var dropped = 0.0;
        foreach (var p in old)
        {
            if (string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal) && p.MassKg is { } mass)
            {
                dropped = System.Math.Min(mass, FairingShellMassKg(p));
                fresh.Add(p with { MassKg = mass - dropped });
            }
            else
            {
                fresh.Add(p);
            }
        }
        if (dropped <= 0)
            return;
        if (World.Vessels[vesselIndex].Inventory is ResourceInventory inv && inv.DryMassKg > dropped)
            World.ReplaceInventory(vesselIndex, inv.WithDryMassKg(inv.DryMassKg - dropped));
        if (vesselIndex == PrimaryVesselIndex)
            CommitFreshPrimaryParts(old, fresh);
        else
            World.ReplaceAssemblyParts(vesselIndex, fresh);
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

    /// <summary>
    /// Harness line (plan 174): the drag cubes a part name flies, with their source (<c>PartDatabase</c> url or
    /// <c>part://</c> for a cube inline in the part's own config) and each face as area / coefficient / depth, in the order
    /// +X -X +Y -Y +Z -Z. Empty when the name has none.
    /// </summary>
    public string DescribeDragCubes(string partName)
    {
        if (_dragCubesByPartName is null || !_dragCubesByPartName.TryGetValue(partName, out var set))
            return string.Empty;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder();
        sb.Append(partName).Append(" <- ").Append(set.Url).AppendLine();
        foreach (var cube in set.Cubes)
        {
            sb.Append("  '").Append(cube.Label).Append("':");
            foreach (var f in cube.Faces)
                sb.Append(' ').Append(f.Area.ToString("F4", ci)).Append('/').Append(f.Coefficient.ToString("F4", ci))
                    .Append('/').Append(f.Length.ToString("F4", ci));
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
