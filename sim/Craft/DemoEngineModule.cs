using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Craft;

/// <summary>Parsed first-party <c>MODULE { name = demo.engine ... }</c> thruster keys (not stock ModuleEngines).</summary>
public readonly record struct DemoEngineSpec(
    string Resource,
    double IspSeconds,
    double MassFlowKgPerSec);

/// <summary>
/// Locate and parse synthetic <c>demo.engine</c> modules from PART catalogue definitions
/// in craft PART document order.
/// </summary>
public static class DemoEngineModule
{
    public const string ModuleName = "demo.engine";
    public const string DefaultResource = "LiquidFuel";
    public const double DefaultIspSeconds = 250;
    public const double DefaultMassFlowKgPerSec = 0.025;

    /// <summary>Fallback thruster matching historical Headless constants.</summary>
    public static SimpleThruster CreateFallbackThruster() =>
        new(DefaultResource, DefaultIspSeconds, DefaultMassFlowKgPerSec);

    public static SimpleThruster ToThruster(DemoEngineSpec spec) =>
        new(spec.Resource, spec.IspSeconds, spec.MassFlowKgPerSec);

    /// <summary>
    /// First <c>demo.engine</c> on a craft part definition, walking craft PART list order.
    /// </summary>
    public static bool TryFindFirst(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        out DemoEngineSpec spec)
    {
        Guard.ThrowIfNull(craft);
        Guard.ThrowIfNull(partCatalogue);
        spec = default;

        foreach (var craftPart in craft.Parts)
        {
            if (!partCatalogue.TryGetValue(craftPart.GetPartName(), out var def))
                continue;
            if (TryFindOnPart(def, out spec))
                return true;
        }

        return false;
    }

    public static bool TryFindFirst(CraftDocument craft, PartCatalogue catalogue, out DemoEngineSpec spec)
    {
        Guard.ThrowIfNull(catalogue);
        return TryFindFirst(craft, catalogue.ByName, out spec);
    }

    /// <summary>First matching MODULE on a single part definition.</summary>
    public static bool TryFindOnPart(PartDefinition definition, out DemoEngineSpec spec)
    {
        Guard.ThrowIfNull(definition);
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (TryParseModule(child, out spec))
                return true;
        }

        spec = default;
        return false;
    }

    public static bool TryParseModule(ConfigNode module, out DemoEngineSpec spec)
    {
        spec = default;
        Guard.ThrowIfNull(module);
        if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
            return false;

        var names = module.GetValues("name");
        if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
            return false;

        var resource = DefaultResource;
        var resVals = module.GetValues("resource");
        if (resVals.Count > 0 && !string.IsNullOrWhiteSpace(resVals[0]))
            resource = resVals[0].Trim();

        if (!TryGetDouble(module, "isp", out var isp) || isp <= 0)
            isp = DefaultIspSeconds;
        if (!TryGetDouble(module, "massFlow", out var mDot) || mDot <= 0)
            mDot = DefaultMassFlowKgPerSec;

        spec = new DemoEngineSpec(resource, isp, mDot);
        return true;
    }

    private static bool TryGetDouble(ConfigNode node, string key, out double value)
    {
        value = 0;
        var vals = node.GetValues(key);
        return vals.Count > 0
               && double.TryParse(vals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Read maxThrust from a stock ModuleEngines module. Returns 0 if not found.
    /// Stock engines use MODULE { name = ModuleEngines { maxThrust = ... } }.
    /// </summary>
    public static double TryReadStockEngineThrust(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!string.Equals(child.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = child.GetValues("name");
            if (names.Count == 0)
                continue;
            var moduleName = names[0].Trim();
            if (moduleName != "ModuleEngines" && moduleName != "ModuleEnginesFX")
                continue;
            if (TryGetDouble(child, "maxThrust", out var thrust) && thrust > 0)
                return thrust;
        }
        return 0;
    }

    /// <summary>
    /// Find the first stock engine thrust in a craft (walks parts in document order).
    /// </summary>
    public static double FindFirstStockEngineThrust(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue)
    {
        Guard.ThrowIfNull(craft);
        Guard.ThrowIfNull(partCatalogue);
        foreach (var craftPart in craft.Parts)
        {
            if (!partCatalogue.TryGetValue(craftPart.GetPartName(), out var def))
                continue;
            var thrust = TryReadStockEngineThrust(def);
            if (thrust > 0)
                return thrust;
        }
        return 0;
    }

    /// <summary>
    /// Parse a stock ModuleEngines / ModuleEnginesFX block from a part definition.
    /// Returns false when no active engine module is found.
    /// </summary>
    public static bool TryParseStockEngine(PartDefinition definition, out StockEngineSpec? spec)
    {
        Guard.ThrowIfNull(definition);
        spec = null;

        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!string.Equals(child.Name, "MODULE", StringComparison.Ordinal))
                continue;

            var names = child.GetValues("name");
            if (names.Count == 0)
                continue;
            var moduleName = names[0].Trim();
            if (moduleName != "ModuleEngines" && moduleName != "ModuleEnginesFX")
                continue;

            // maxThrust
            if (!TryGetDouble(child, "maxThrust", out var maxThrust) || maxThrust <= 0)
                maxThrust = 0;

            // atmosphereCurve: key = 0 <vacIsp>, key = 1 <seaLevelIsp>
            var vacIsp = 0.0;
            var seaLevelIsp = 0.0;
            foreach (var subNode in child.Nodes)
            {
                if (!string.Equals(subNode.Name, "atmosphereCurve", StringComparison.Ordinal))
                    continue;
                foreach (var keyVal in subNode.GetValues("key"))
                {
                    var parts = keyVal.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2)
                        continue;
                    if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var isp))
                        continue;
                    if (parts[0] == "0")
                        vacIsp = isp;
                    else if (parts[0] == "1")
                        seaLevelIsp = isp;
                }
                break; // only one atmosphereCurve
            }

            // If sea-level ISP absent, default to vacuum
            if (seaLevelIsp <= 0)
                seaLevelIsp = vacIsp;

            // thrustVectorTransformName
            var tvtn = FirstOrNull(child, "thrustVectorTransformName");

            // engineType
            var engineType = FirstOrNull(child, "engineType") ?? "LiquidFuel";

            // PROPELLANT sub-nodes
            var propellants = new List<PropellantEntry>();
            foreach (var subNode in child.Nodes)
            {
                if (!string.Equals(subNode.Name, "PROPELLANT", StringComparison.Ordinal))
                    continue;
                var pName = FirstOrNull(subNode, "name");
                if (pName is null)
                    continue;
                var ratio = 0.0;
                TryGetDouble(subNode, "ratio", out ratio);
                propellants.Add(new PropellantEntry(pName.Trim(), ratio));
            }

            spec = new StockEngineSpec(maxThrust, vacIsp, seaLevelIsp, tvtn, propellants, engineType.Trim());
            return true;
        }

        return false;
    }

    /// <summary>
    /// Try to create a <see cref="SimpleThruster"/> from the first stock engine
    /// (ModuleEngines / ModuleEnginesFX) found walking craft parts in document order.
    /// Uses vacuum ISP and the propellant with the highest ratio from the spec.
    /// Backward-compatible single-propellant path (no resource densities → no mix).
    /// </summary>
    public static bool TryCreateStockThruster(
        CraftDocument craft,
        PartCatalogue catalogue,
        out SimpleThruster thruster)
    {
        return TryCreateStockThruster(craft, catalogue, resourceDensities: null, out thruster);
    }

    /// <summary>
    /// Try to create a <see cref="SimpleThruster"/> from the first stock engine with a proper
    /// propellant mix (mass fractions from volume ratios × resource densities) and pressure-dependent Isp.
    /// When <paramref name="resourceDensities"/> is null, falls back to the single-highest-ratio propellant.
    /// </summary>
    public static bool TryCreateStockThruster(
        CraftDocument craft,
        PartCatalogue catalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        out SimpleThruster thruster)
    {
        Guard.ThrowIfNull(craft);
        Guard.ThrowIfNull(catalogue);
        thruster = null!;

        foreach (var craftPart in craft.Parts)
        {
            if (!catalogue.ByName.TryGetValue(craftPart.GetPartName(), out var def))
                continue;
            if (!TryParseStockEngine(def, out var stockSpec) || stockSpec is null)
                continue;

            var spec = stockSpec;
            if (spec.VacuumIspSeconds <= 0)
                continue;

            var mdot = spec.MaxThrustNewtons / (spec.VacuumIspSeconds * SimpleThruster.StandardGravity);
            if (mdot <= 0)
                continue;

            var mix = BuildPropellantMix(spec.Propellants, resourceDensities);
            thruster = new SimpleThruster(
                mix, spec.VacuumIspSeconds, mdot,
                vacuumIspSeconds: spec.VacuumIspSeconds,
                seaLevelIspSeconds: spec.SeaLevelIspSeconds);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Convert stock PROPELLANT volume ratios to mass fractions using resource densities.
    /// When densities are unavailable, falls back to the single highest-ratio propellant.
    /// </summary>
    public static IReadOnlyList<PropellantMixEntry> BuildPropellantMix(
        IReadOnlyList<PropellantEntry> propellants,
        IReadOnlyDictionary<string, double>? resourceDensities)
    {
        if (propellants is null || propellants.Count == 0)
            return new[] { new PropellantMixEntry(DefaultResource, 1.0) };

        if (resourceDensities is null || resourceDensities.Count == 0)
        {
            string? best = null;
            var bestRatio = -1.0;
            foreach (var p in propellants)
            {
                if (p.Ratio > bestRatio)
                {
                    bestRatio = p.Ratio;
                    best = p.Name;
                }
            }
            return new[] { new PropellantMixEntry(best ?? DefaultResource, 1.0) };
        }

        var totalMassRate = 0.0;
        foreach (var p in propellants)
        {
            var density = resourceDensities.TryGetValue(p.Name, out var d) ? d : 0;
            totalMassRate += p.Ratio * density;
        }

        if (totalMassRate <= 0)
        {
            string? best = null;
            var bestRatio = -1.0;
            foreach (var p in propellants)
            {
                if (p.Ratio > bestRatio)
                {
                    bestRatio = p.Ratio;
                    best = p.Name;
                }
            }
            return new[] { new PropellantMixEntry(best ?? DefaultResource, 1.0) };
        }

        var mix = new PropellantMixEntry[propellants.Count];
        for (var i = 0; i < propellants.Count; i++)
        {
            var p = propellants[i];
            var density = resourceDensities.TryGetValue(p.Name, out var d) ? d : 0;
            var massFraction = p.Ratio * density / totalMassRate;
            mix[i] = new PropellantMixEntry(p.Name, massFraction);
        }
        return mix;
    }

    private static string? FirstOrNull(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }
}
