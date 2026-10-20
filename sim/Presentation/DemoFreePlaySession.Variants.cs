// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Presentation;

/// <summary>One variant part of a vessel (plan 209): the variant it is built in, the drag cube it flies and its mass.</summary>
/// <param name="PartInstanceId">The part's instance id.</param>
/// <param name="PartName">The part's name.</param>
/// <param name="Variant">The selected variant's name.</param>
/// <param name="VariantIndex">The variant's position in <c>VARIANT</c> order.</param>
/// <param name="DragLabel">The drag-cube label the part flies, or null when it has no cubes.</param>
/// <param name="MassKg">The part's mass in the vessel, kg (dry plus resources, as <c>CraftAssemblyPart.MassKg</c>), or null.</param>
/// <param name="ConfigDryMassKg">The part's own config mass plus the variant's mass delta, kg; null when the config has no mass.</param>
public readonly record struct PartVariantReadout(
    string PartInstanceId, string PartName, string Variant, int VariantIndex, string? DragLabel, double? MassKg,
    double? ConfigDryMassKg);

public sealed partial class DemoFreePlaySession
{
    /// <summary>The variant name part <paramref name="partInstanceId"/> of vessel <paramref name="vesselIndex"/> is built in, or null.</summary>
    public string? SelectedVariantOf(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && World.Vessels[vesselIndex].SelectedVariants is { } map && map.TryGetValue(partInstanceId, out var name)
            ? name : null;

    /// <summary>
    /// Plan 209: every variant part of vessel <paramref name="vesselIndex"/> with its variant, the drag-cube label it flies
    /// and its mass. Empty with no variant parts or no part catalogue. Read-only.
    /// </summary>
    public IReadOnlyList<PartVariantReadout> PartVariantReadouts(int vesselIndex = PrimaryVesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || _partCatalogueByName is null)
            return Array.Empty<PartVariantReadout>();
        var entry = World.Vessels[vesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } parts)
            return Array.Empty<PartVariantReadout>();

        VesselDragOcclusion? occlusion = null;
        if (_dragCubesByPartName is not null)
            occlusion = vesselIndex == PrimaryVesselIndex && ReferenceEquals(_dragOcclusionParts, parts) && _dragOcclusion is not null
                ? _dragOcclusion
                : DragOcclusion.Compute(parts, _partCatalogueByName, _dragCubesByPartName,
                    VesselAeroSampler.DefaultDragCubeLabel, _liftingSurfacesByPartName, entry.SelectedVariants, ServoFractions(entry, ServoParts));

        var result = new List<PartVariantReadout>();
        foreach (var part in parts)
        {
            if (!_partCatalogueByName.TryGetValue(part.PartName, out var def)
                || PartVariantsData.ReadPart(def) is not { } variants)
                continue;
            var index = variants.Resolve(SelectedVariantOf(vesselIndex, part.PartInstanceId));
            var active = variants.Active(SelectedVariantOf(vesselIndex, part.PartInstanceId));
            string? label = null;
            occlusion?.CubeLabels.TryGetValue(part.PartInstanceId, out label);
            double? configKg = def.MassTonnes is double t
                ? Units.MassUnits.TonnesToKg(t + active.MassDeltaTonnes)
                : null;
            result.Add(new PartVariantReadout(
                part.PartInstanceId, part.PartName, active.Name, index, label, part.MassKg, configKg));
        }
        return result;
    }
}
