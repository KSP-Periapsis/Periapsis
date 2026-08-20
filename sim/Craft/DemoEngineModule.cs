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
}
