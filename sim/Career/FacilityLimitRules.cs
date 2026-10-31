// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Career;

/// <summary>What a facility limit looks at on a craft: its parts, its launch mass and (where the part models are known) its size.</summary>
/// <param name="Parts">How many parts the craft has.</param>
/// <param name="MassTonnes">The launch mass with the tanks as filled. <c>[H]</c>: launch clamps count as parts and mass (owner observation needed).</param>
/// <param name="Size">Width, height and length in metres of the box round the craft, or null when the head has not measured it (a craft file picked in the hub has no models loaded).</param>
public readonly record struct CraftLimitStats(int Parts, double MassTonnes, (double Width, double Height, double Length)? Size);

/// <summary>One limit a craft is over.</summary>
/// <param name="Building">The building whose level sets the limit.</param>
/// <param name="Level">Its level now.</param>
/// <param name="Key">The <see cref="FacilityLimitKeys"/> key.</param>
/// <param name="Actual">What the craft has.</param>
/// <param name="Limit">What the level allows.</param>
public readonly record struct FacilityViolation(string Building, int Level, string Key, double Actual, double Limit)
{
    /// <summary>"40 parts: the Vehicle Assembly Building (level 1) supports 30; upgrade it." and the like.</summary>
    public string Text()
    {
        var name = "the " + HubFacilityRules.DisplayName(Building) + " (level " + Level.ToString(CultureInfo.InvariantCulture) + ")";
        var actual = Actual.ToString("0.##", CultureInfo.InvariantCulture);
        var limit = Limit.ToString("0.##", CultureInfo.InvariantCulture);
        return Key switch
        {
            FacilityLimitKeys.MaxParts => actual + " parts: " + name + " supports " + limit + ".",
            FacilityLimitKeys.MaxMassTonnes => "mass " + actual + " t: " + name + " lifts " + limit + " t.",
            FacilityLimitKeys.MaxHeightMetres => "height " + actual + " m: " + name + " takes " + limit + " m.",
            FacilityLimitKeys.MaxWidthMetres => "width " + actual + " m: " + name + " takes " + limit + " m.",
            FacilityLimitKeys.MaxLengthMetres => "length " + actual + " m: " + name + " takes " + limit + " m.",
            _ => FacilityLimitKeys.Label(Key) + " " + actual + ": " + name + " allows " + limit + ".",
        };
    }
}

/// <summary>
/// The rules that turn a craft and the building levels into a yes or a list of reasons (plan 417, career step 03). The editor building (vessel assembly or spaceplane hangar) limits the part
/// count; the launch site (pad or runway) limits mass and size. Only career has limits (<see cref="FacilityLevels.LimitsOf"/> is empty elsewhere), and a stat with no recorded figure is
/// not limited, so every check is a plain comparison against what the table says.
/// </summary>
public static class FacilityLimitRules
{
    /// <summary>The craft file's own facility's building, by the editor that built it.</summary>
    public static string EditorBuildingOf(CraftFacility facility) => facility == CraftFacility.Sph ? FacilityBuildings.Sph : FacilityBuildings.Vab;

    /// <summary>
    /// Plan 806: why <paramref name="group"/> cannot be assigned to now, or null. The editor building's level 1 locks every group (the message says the building must be upgraded);
    /// level 2 opens the basic groups and keeps the ten custom ones locked; level 3 opens all. No levels (sandbox, none given) never refuses.
    /// </summary>
    public static string? ActionGroupRefusal(FacilityLevels? levels, CraftFacility facility, Periapsis.Sim.Craft.ActionGroupFlags group)
    {
        if (levels is null)
            return null;
        var building = EditorBuildingOf(facility);
        var limits = levels.LimitsOf(building);
        string? what = limits.ActionGroups == false ? "Action groups are locked"
            : group >= Periapsis.Sim.Craft.ActionGroupFlags.Custom01 && limits.CustomActionGroups == false ? "Custom action groups are locked"
            : null;
        return what is null ? null
            : what + ": upgrade the " + HubFacilityRules.DisplayName(building) + " (it is at level " + levels.LevelOf(building).ToString(System.Globalization.CultureInfo.InvariantCulture) + ").";
    }

    /// <summary>The building a launch site belongs to: the runway's, or the pad's for any other site.</summary>
    public static string SiteBuildingOf(SpawnSite site) => site.IsRunway() ? FacilityBuildings.Runway : FacilityBuildings.LaunchPad;

    /// <summary>The limits a craft is over at the editor building and the launch site (empty: it may launch). Size is checked only when <paramref name="stats"/> has one.</summary>
    public static IReadOnlyList<FacilityViolation> Violations(FacilityLevels levels, string editorBuilding, string siteBuilding, CraftLimitStats stats)
    {
        var found = new List<FacilityViolation>();
        if (!levels.Leveled)
            return found;
        var editor = levels.LimitsOf(editorBuilding);
        var editorLevel = levels.LevelOf(editorBuilding);
        if (editor.MaxParts is { } maxParts && stats.Parts > maxParts)
            found.Add(new FacilityViolation(editorBuilding, editorLevel, FacilityLimitKeys.MaxParts, stats.Parts, maxParts));
        var site = levels.LimitsOf(siteBuilding);
        var siteLevel = levels.LevelOf(siteBuilding);
        if (site.MaxMassTonnes is { } maxMass && stats.MassTonnes > maxMass + 1e-9)
            found.Add(new FacilityViolation(siteBuilding, siteLevel, FacilityLimitKeys.MaxMassTonnes, stats.MassTonnes, maxMass));
        if (stats.Size is { } size)
        {
            if (site.MaxHeightMetres is { } maxHeight && size.Height > maxHeight + 1e-9)
                found.Add(new FacilityViolation(siteBuilding, siteLevel, FacilityLimitKeys.MaxHeightMetres, size.Height, maxHeight));
            if (site.MaxWidthMetres is { } maxWidth && size.Width > maxWidth + 1e-9)
                found.Add(new FacilityViolation(siteBuilding, siteLevel, FacilityLimitKeys.MaxWidthMetres, size.Width, maxWidth));
            if (site.MaxLengthMetres is { } maxLength && size.Length > maxLength + 1e-9)
                found.Add(new FacilityViolation(siteBuilding, siteLevel, FacilityLimitKeys.MaxLengthMetres, size.Length, maxLength));
        }
        return found;
    }

    /// <summary>The sentence refusing a launch, listing every limit the craft is over, or null when it may launch.</summary>
    public static string? LaunchRefusal(FacilityLevels levels, string editorBuilding, string siteBuilding, CraftLimitStats stats)
    {
        var violations = Violations(levels, editorBuilding, siteBuilding, stats);
        if (violations.Count == 0)
            return null;
        return "Cannot launch: " + string.Join(" ", violations.Select(v => v.Text())) + " Upgrade the building to launch this craft.";
    }

    /// <summary>The part count the editor building supports, or null for no limit.</summary>
    public static int? PartLimit(FacilityLevels levels, string editorBuilding) => levels.LimitsOf(editorBuilding).MaxParts;

    /// <summary>
    /// True when a placement that took the craft from <paramref name="before"/> to <paramref name="after"/> parts must be refused: the new count is over the limit and it grew. A craft that is
    /// already over the limit (loaded from a save, or built when the building was higher) can still be moved about and shrunk; it only cannot get bigger.
    /// </summary>
    public static bool RefusesGrowth(FacilityLevels levels, string editorBuilding, int before, int after) =>
        PartLimit(levels, editorBuilding) is { } max && after > max && after > before;

    /// <summary>The note the editor shows when a placement was refused for the part limit.</summary>
    public static string PartLimitNote(FacilityLevels levels, string editorBuilding)
    {
        var max = PartLimit(levels, editorBuilding);
        return "The " + HubFacilityRules.DisplayName(editorBuilding) + " (level " + levels.LevelOf(editorBuilding).ToString(CultureInfo.InvariantCulture) + ") supports "
            + (max?.ToString(CultureInfo.InvariantCulture) ?? "any number of") + " parts. Upgrade it for more.";
    }

    // ---- the numbers of a craft -------------------------------------------------------------------------------------------------------

    /// <summary>The stats of the editor's draft (size left for the head to measure).</summary>
    public static CraftLimitStats OfDraft(EditorAssemblyDraft draft, System.Func<string, PartDefinition?> lookup, IReadOnlyDictionary<string, double>? densitiesKgPerUnit)
    {
        var mass = 0.0;
        foreach (var e in draft.Entries)
        {
            var def = lookup(e.PartName);
            var dry = e.MassTonnes ?? def?.MassTonnes ?? 0.0;
            IReadOnlyDictionary<string, double>? amounts = null;
            if (e.LaunchSettings?.ResourceFills is { } fills && def is not null)
            {
                var map = new Dictionary<string, double>(System.StringComparer.Ordinal);
                foreach (var spec in CraftResourceBuilder.ParseResourceNodes(def.SourceNode))
                    map[spec.Name] = fills.TryGetValue(spec.Name, out var fill) ? System.Math.Max(0.0, System.Math.Min(spec.MaxAmount, fill)) : spec.MaxAmount;
                amounts = map;
            }
            mass += dry + ResourceTonnes(def, amounts, densitiesKgPerUnit);
        }
        return new CraftLimitStats(draft.Entries.Count, mass, null);
    }

    /// <summary>The stats of a craft file's text: its part count and launch mass (each part's own resource amounts, else the definition's full tanks). Null when the text is not a craft.</summary>
    public static CraftLimitStats? OfCraftText(string craftText, System.Func<string, PartDefinition?> lookup, IReadOnlyDictionary<string, double>? densitiesKgPerUnit)
    {
        CraftDocument document;
        try
        {
            document = CraftDocument.Parse(craftText);
        }
        catch (System.Exception ex) when (ex is System.InvalidOperationException or System.ArgumentException or System.FormatException)
        {
            return null;
        }
        var mass = 0.0;
        foreach (var p in document.Parts)
        {
            var def = lookup(p.GetPartName());
            IReadOnlyDictionary<string, double>? amounts = null;
            var hasInstance = p.ChildNodes.Any(child => string.Equals(child.Name, CraftResourceBuilder.ResourceNodeName, System.StringComparison.Ordinal));
            if (hasInstance)
            {
                var map = new Dictionary<string, double>(System.StringComparer.Ordinal);
                foreach (var spec in CraftResourceBuilder.ResourcesForInstance(p, def))
                    map[spec.Name] = spec.Amount;
                amounts = map;
            }
            mass += (def?.MassTonnes ?? 0.0) + ResourceTonnes(def, amounts, densitiesKgPerUnit);
        }
        return new CraftLimitStats(document.Parts.Count, mass, null);
    }

    private static double ResourceTonnes(PartDefinition? def, IReadOnlyDictionary<string, double>? amounts, IReadOnlyDictionary<string, double>? densities)
    {
        if (def is null || densities is null)
            return 0.0;
        var tonnes = 0.0;
        if (amounts is null)
        {
            foreach (var spec in CraftResourceBuilder.ParseResourceNodes(def.SourceNode))
                tonnes += spec.MaxAmount * Density(densities, spec.Name) / 1000.0;
        }
        else
        {
            foreach (var (name, amount) in amounts)
                tonnes += System.Math.Max(0.0, amount) * Density(densities, name) / 1000.0;
        }
        return tonnes;
    }

    private static double Density(IReadOnlyDictionary<string, double> densities, string name) => densities.TryGetValue(name, out var d) ? d : 0.0;
}
