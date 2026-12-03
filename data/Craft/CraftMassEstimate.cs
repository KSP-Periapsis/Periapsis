// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Craft;

/// <summary>Result of dry-mass sum over a craft against a part catalogue.</summary>
public readonly record struct CraftDryMassEstimate(
    double TotalMassTonnes,
    IReadOnlyList<string> MissingNames,
    int PartsWithMass,
    int PartCount)
{
    public bool HasMissing => MissingNames.Count > 0;
}

/// <summary>
/// Dry + resource mass estimate. The two halves come in different units (config tonnes, kg from
/// kg/unit densities) and are deliberately not summed here: the data layer has no unit boundary
/// helper, and a <c>TotalMass</c> field summed tonnes with kg until plan 053. Callers that need a
/// total convert <see cref="DryMassTonnes"/> with <c>Periapsis.Sim.Units.MassUnits</c>.
/// </summary>
public readonly record struct CraftWetMassEstimate(
    double DryMassTonnes,
    double ResourceMassKg,
    IReadOnlyList<string> MissingPartNames,
    IReadOnlyList<string> MissingResourceNames,
    int PartCount)
{
    public bool HasMissingParts => MissingPartNames.Count > 0;
    public bool HasMissingResources => MissingResourceNames.Count > 0;
}

/// <summary>
/// Estimate craft dry / wet mass from catalogues (structure/editor scale only).
/// </summary>
public static class CraftMassEstimate
{
    /// <summary>
    /// For each craft part instance, resolve <see cref="CraftDocument.GetPartName"/> → catalogue entry.
    /// Sums <see cref="PartDefinition.MassTonnes"/> when present; collects missing type names (unique, first-seen order).
    /// Parts present in catalogue but without a mass key contribute 0 and are not "missing".
    /// </summary>
    /// <param name="bindInstance">Plan 1778: binds a placed part's definition to what the part saved (a mod module's mass, see <see cref="PartDefinition.WithModuleMass"/>), after its part switch choices; null: the catalogue's mass.</param>
    public static CraftDryMassEstimate EstimateDryMass(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> catalogue,
        Func<CraftPart, PartDefinition, PartDefinition>? bindInstance = null)
    {
        Guard.ThrowIfNull(craft);
        Guard.ThrowIfNull(catalogue);

        double total = 0;
        var withMass = 0;
        var missing = new List<string>();
        var missingSet = new HashSet<string>(StringComparer.Ordinal);

        foreach (var part in craft.Parts)
        {
            var typeName = part.GetPartName();
            if (!catalogue.TryGetValue(typeName, out var def))
            {
                if (missingSet.Add(typeName))
                    missing.Add(typeName);
                continue;
            }

            def = def.WithB9Choices(B9PartSwitch.SavedChoices(part.ChildNodes)); // plan 1390: the saved part switch subtypes' mass, as CraftAssembly.Build takes it
            if (bindInstance is not null)
                def = bindInstance(part, def);
            if (def.MassTonnes is double m)
            {
                // Plan 209: the selected variant's mass delta (tonnes) rides on the part's own mass.
                total += m + (PartVariantsData.ReadPart(def) is { } variants ? PartVariantsData.MassDeltaTonnes(variants, part) : 0.0);
                // Plan 378: a closed payload fairing carries its panels' mass (shell area times the config's unit area mass); deploying drops it.
                total += FairingShell.FromCraftPart(part) is { } shell ? shell.ShellMassTonnes(FairingShell.UnitAreaMassOf(def)) : 0.0;
                withMass++;
            }
        }

        return new CraftDryMassEstimate(total, missing, withMass, craft.Parts.Count);
    }

    /// <summary>Overload using <see cref="PartCatalogue.ByName"/>.</summary>
    public static CraftDryMassEstimate EstimateDryMass(CraftDocument craft, PartCatalogue catalogue)
    {
        Guard.ThrowIfNull(catalogue);
        return EstimateDryMass(craft, catalogue.ByName);
    }

    /// <summary>
    /// Dry mass plus resource contents: for each PART child <c>RESOURCE</c> with <c>name</c> + <c>amount</c>,
    /// add density×amount when density is known. Missing resource names collected (skipped).
    /// <paramref name="resourceDensities"/> maps resource name → kg per unit.
    /// </summary>
    public static CraftWetMassEstimate EstimateWetMass(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double> resourceDensities)
    {
        Guard.ThrowIfNull(craft);
        Guard.ThrowIfNull(partCatalogue);
        Guard.ThrowIfNull(resourceDensities);

        var dry = EstimateDryMass(craft, partCatalogue);
        double resourceMass = 0;
        var missingRes = new List<string>();
        var missingResSet = new HashSet<string>(StringComparer.Ordinal);

        foreach (var part in craft.Parts)
        {
            foreach (var node in part.ChildNodes)
            {
                if (!string.Equals(node.Name, "RESOURCE", StringComparison.Ordinal))
                    continue;

                var names = node.GetValues("name");
                if (names.Count == 0 || string.IsNullOrWhiteSpace(names[0]))
                    continue;
                var resName = names[0].Trim();

                var amounts = node.GetValues("amount");
                if (amounts.Count == 0
                    || !double.TryParse(amounts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
                    continue;

                if (!resourceDensities.TryGetValue(resName, out var density))
                {
                    if (missingResSet.Add(resName))
                        missingRes.Add(resName);
                    continue;
                }

                if (density > 0 && amount > 0)
                    resourceMass += density * amount;
            }
        }

        return new CraftWetMassEstimate(
            dry.TotalMassTonnes,
            resourceMass,
            dry.MissingNames,
            missingRes,
            craft.Parts.Count);
    }
}
