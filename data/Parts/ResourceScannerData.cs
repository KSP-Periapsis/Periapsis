// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// One <c>ModuleResourceScanner</c> (plan 685, docs/25 §11.4).
/// </summary>
/// <param name="ResourceName">What it reads (<c>ResourceName</c>; <c>Ore</c> on both stock scanners, and the default when the key is absent).</param>
/// <param name="ScannerType">The raw <c>ScannerType</c> (0 on both) [P].</param>
/// <param name="MaxAbundanceAltitude">The highest altitude it reads from, metres (500000 on the narrow-band scanner, 1000 on the surface scanner) [P].</param>
/// <param name="RequiresUnlock">True when the body must have been surveyed from orbit first (the narrow-band scanner) [P].</param>
public sealed record ResourceScannerEntry(string ResourceName, int ScannerType, double MaxAbundanceAltitude, bool RequiresUnlock)
{
    /// <summary>True for a scanner that reads from orbit (needs the survey); false for the surface scanner that reads only the ground it stands on.</summary>
    public bool ReadsFromOrbit => RequiresUnlock;
}

/// <summary>One <c>ModuleOrbitalSurveyor</c>: <c>ScanTime</c> (5) and <c>SciBonus</c> (10), as stored.</summary>
public sealed record OrbitalSurveyorEntry(double ScanTime, double SciBonus);

/// <summary>The scanner modules of one part.</summary>
public sealed record PartScanners(IReadOnlyList<ResourceScannerEntry> Scanners, OrbitalSurveyorEntry? Surveyor);

/// <summary>Reads <c>ModuleResourceScanner</c> and <c>ModuleOrbitalSurveyor</c> from part definitions.</summary>
public static class ResourceScannerData
{
    public const string ScannerModule = "ModuleResourceScanner";
    public const string SurveyorModule = "ModuleOrbitalSurveyor";

    /// <summary>The scanner modules of a part, or null when it has none.</summary>
    public static PartScanners? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var scanners = new List<ResourceScannerEntry>();
        OrbitalSurveyorEntry? surveyor = null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;
            var name = names[0].Trim();
            if (string.Equals(name, ScannerModule, StringComparison.Ordinal))
            {
                var resource = node.GetValues("ResourceName");
                scanners.Add(new ResourceScannerEntry(
                    resource.Count > 0 && !string.IsNullOrWhiteSpace(resource[0]) ? resource[0].Trim() : "Ore",
                    (int)Number(node, "ScannerType", 0.0),
                    Number(node, "MaxAbundanceAltitude", 0.0),
                    Bool(node, "RequiresUnlock")));
            }
            else if (string.Equals(name, SurveyorModule, StringComparison.Ordinal) && surveyor is null)
            {
                surveyor = new OrbitalSurveyorEntry(Number(node, "ScanTime", 0.0), Number(node, "SciBonus", 0.0));
            }
        }
        return scanners.Count == 0 && surveyor is null ? null : new PartScanners(scanners, surveyor);
    }

    private static double Number(ConfigNode node, string key, double fallback)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback;
    }

    private static bool Bool(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && string.Equals(values[0].Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }
}
