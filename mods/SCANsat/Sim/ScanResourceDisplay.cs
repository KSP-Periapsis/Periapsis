// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Mods;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.SCANsat;

/// <summary>Plan 1525 (ADR-019): SCANsat's registration (the scanner, the stock-scanner patch module, the scan experiment and the resource display; the coverage layer is the core's, driven through <see cref="ScannerModuleDefinition"/> and <see cref="ScanScienceModuleDefinition"/>).</summary>
public sealed class ScanSatMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "SCANsat";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules { get; } = new ModuleBehaviourDefinition[]
    {
        new ScanSatModuleDefinition(), new ScanSatModuleDefinition(ScanSatModuleDefinition.ResourceScannerModuleName), new ScanExperimentModuleDefinition(), new ScanResourceDisplayDefinition(),
    };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["SCANsat"] = new(ModStatus.Works, "Scanners, coverage, maps, palettes, export and the three contracts. The resource display's own settings (hide zero, biome lock) are not read.", "1400 to 1406, 1414, 1443, 1464"),
    };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
        [ScanSatModuleDefinition.ModuleName] = new("SCANsat", "Scanner: scans the body below whenever on and charged; coverage, part window, start and stop", "sensorType, fov, min_alt, max_alt, best_alt, requireLight, scanName; RESOURCE node (ElectricCharge rate)"),
        [ScanSatModuleDefinition.ResourceScannerModuleName] = new("SCANsat", "Scanner (the same rule as SCANsat) of the mod's patch on the stock survey and orbital scanners; part window, start and stop", "sensorType, fov, min_alt, max_alt, best_alt, requireLight, scanName; RESOURCE node (ElectricCharge rate)"),
        [ScanExperimentModuleDefinition.ModuleName] = new("SCANsat", "Science from the coverage of the body below; collect action", "experimentType"),
        [ScanResourceDisplayDefinition.ModuleName] = new("SCANsat", "Part window row: the resource's abundance under the vessel (percent with the high-resolution resource scan, a five-point band with the low one, no data without, too high above the scanner's limit)", "ResourceName"),
    };
}

/// <summary>
/// Plan 1464: <c>SCANresourceDisplay</c> (the SCANsat resource scanners): a part-window row for one resource, <c>ResourceName</c>, showing its abundance under the vessel. Provenance <b>[P]</b>: the keys are the shipped
/// configs'; the rule is read as text from the mod's published source (no binary opened), https://github.com/S-C-A-N/SCANsat (<c>SCAN_PartModules/SCANresourceDisplay.cs</c>, <c>SCAN_UI/UI_Framework/SCANuiUtil.cs</c> for the
/// coarse bands). Rule: the row reads
/// "Too high" above the scanner's <c>MaxAbundanceAltitude</c> (the part's own <c>ModuleResourceScanner</c> of that resource at scanner type 0, else the <c>SCANsat</c> module's <c>max_alt</c>, else 0) unless landed;
/// "No data" where the spot is not covered by the resource scan; the abundance as a percent with two decimals where the high-resolution resource scan covers it; and a band of five points
/// ("10-15%", "0%" for none) where only the low-resolution scan does. <b>[H] gaps:</b> the mod's settings (hide zero resources, biome lock, the stock scanner's disable switch) are not read; the row is always shown.
/// </summary>
public sealed class ScanResourceDisplayDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "SCANresourceDisplay";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override bool ReadsScanWhenLanded => true;

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module) => Create(module, module);

    /// <inheritdoc />
    public override IModuleBehaviour? Create(ConfigNode module, ConfigNode part)
    {
        if (ModuleBehaviourRegistry.Text(module, "ResourceName") is not { Length: > 0 } resource)
            return null;
        var maxAltitude = 0.0;
        var found = false;
        foreach (var node in part.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var kind = ModuleBehaviourRegistry.Text(node, "name");
            if (kind == "ModuleResourceScanner" && ModuleBehaviourRegistry.Number(node, "ScannerType", 0.0) == 0.0 && ModuleBehaviourRegistry.Text(node, "ResourceName") == resource)
            {
                maxAltitude = ModuleBehaviourRegistry.Number(node, "MaxAbundanceAltitude", 0.0);
                found = true;
                break;
            }
        }
        if (!found)
            foreach (var node in part.Nodes)
                if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && ModuleBehaviourRegistry.Text(node, "name") == ScanSatModuleDefinition.ModuleName)
                {
                    maxAltitude = ModuleBehaviourRegistry.Number(node, "max_alt", 500000.0);
                    break;
                }
        return new Instance(resource, maxAltitude);
    }

    /// <summary>The coarse band of a low-resolution reading: five-point steps ("10-15%"), "0%" when nothing (the published <c>LoResourceGroup</c>).</summary>
    public static string Band(double abundance)
    {
        if (abundance <= 0.0)
            return "0%";
        var low = Math.Floor(abundance * 100.0 / 5.0) * 5.0;
        return low.ToString("F0", CultureInfo.InvariantCulture) + "-" + (low + 5.0).ToString("F0", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>The row's text for a vessel's place (the rule in the class summary).</summary>
    public static string Reading(ScanReadout? scan, string resource, double maxAltitude)
    {
        if (scan is null || scan.CoveredHere is null || scan.AbundanceHere is null)
            return "No data";
        if (!scan.Landed && scan.Altitude > maxAltitude)
            return "Too high";
        if (scan.CoveredHere(ScanTypes.ResourceHiRes))
            return scan.AbundanceHere(resource).ToString("P2", CultureInfo.InvariantCulture);
        if (scan.CoveredHere(ScanTypes.ResourceLoRes))
            return Band(scan.AbundanceHere(resource));
        return "No data";
    }

    private sealed class Instance : IModuleBehaviour
    {
        private readonly string _resource;
        private readonly double _maxAltitude;

        public Instance(string resource, double maxAltitude)
        {
            _resource = resource;
            _maxAltitude = maxAltitude;
        }

        public string ModuleName => ScanResourceDisplayDefinition.ModuleName;

        public IReadOnlyList<ModuleAction> Actions { get; } = Array.Empty<ModuleAction>();

        public ModuleStepOutput Step(IModuleStepContext c) => ModuleStepOutput.None;

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext c) =>
            new[] { new ModuleField("Abundance:" + _resource, _resource + " [Surface]", Reading(c.Scan, _resource, _maxAltitude)) };

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => Array.Empty<FlagChange>();
    }
}
