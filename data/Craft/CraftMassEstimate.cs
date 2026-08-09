using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Craft;

/// <summary>Result of dry-mass sum over a craft against a part catalogue.</summary>
public readonly record struct CraftDryMassEstimate(
    double TotalMass,
    IReadOnlyList<string> MissingNames,
    int PartsWithMass,
    int PartCount)
{
    public bool HasMissing => MissingNames.Count > 0;
}

/// <summary>Dry + resource mass estimate.</summary>
public readonly record struct CraftWetMassEstimate(
    double DryMass,
    double ResourceMass,
    double TotalMass,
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
    /// Sums <see cref="PartDefinition.Mass"/> when present; collects missing type names (unique, first-seen order).
    /// Parts present in catalogue but without a mass key contribute 0 and are not "missing".
    /// </summary>
    public static CraftDryMassEstimate EstimateDryMass(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> catalogue)
    {
        ArgumentNullException.ThrowIfNull(craft);
        ArgumentNullException.ThrowIfNull(catalogue);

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

            if (def.Mass is double m)
            {
                total += m;
                withMass++;
            }
        }

        return new CraftDryMassEstimate(total, missing, withMass, craft.Parts.Count);
    }

    /// <summary>Overload using <see cref="PartCatalogue.ByName"/>.</summary>
    public static CraftDryMassEstimate EstimateDryMass(CraftDocument craft, PartCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        return EstimateDryMass(craft, catalogue.ByName);
    }

    /// <summary>
    /// Dry mass plus resource contents: for each PART child <c>RESOURCE</c> with <c>name</c> + <c>amount</c>,
    /// add density×amount when density is known. Missing resource names collected (skipped).
    /// <paramref name="resourceDensities"/> maps resource name → mass per unit.
    /// </summary>
    public static CraftWetMassEstimate EstimateWetMass(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        IReadOnlyDictionary<string, double> resourceDensities)
    {
        ArgumentNullException.ThrowIfNull(craft);
        ArgumentNullException.ThrowIfNull(partCatalogue);
        ArgumentNullException.ThrowIfNull(resourceDensities);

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
            dry.TotalMass,
            resourceMass,
            dry.TotalMass + resourceMass,
            dry.MissingNames,
            missingRes,
            craft.Parts.Count);
    }
}
