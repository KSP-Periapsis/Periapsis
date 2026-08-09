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

/// <summary>
/// Estimate craft dry mass from part catalogue masses (structure/editor scale only).
/// Does not add propellant/resource mass.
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
}
