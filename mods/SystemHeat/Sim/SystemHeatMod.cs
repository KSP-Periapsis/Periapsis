// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Mods;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.SystemHeat;

/// <summary>Plan 1532 (ADR-019): SystemHeat's registration (plans 1431 and 1440 built the modules; the loop model they feed is the data layer's <c>HeatSimulation</c>).</summary>
public sealed class SystemHeatMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "SystemHeat";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules { get; } = SystemHeatModules.All.Concat(ReactorModules.All).Append(new HeatColorAnimatorDefinition()).ToArray();

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["SystemHeat"] = new(ModStatus.Works, "Loops, radiators, exchangers, sinks, converters, reactors, fuel containers and animators: 68 of 68 module instances have a behaviour.", "1431, 1440"),
    };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
        ["ModuleSystemHeat"] = new("SystemHeat", "Heat loop member: loop volume and loop id; part window readouts and loop actions", "moduleID, volume, currentLoopID"),
        ["ModuleSystemHeatRadiator"] = new("SystemHeat", "Rejects loop heat by temperature curve; animation scalar", "moduleID, systemHeatModuleID, scalarModuleID, draperPoint, maxTempAnimation, heatAnimationRate; temperatureCurve node"),
        ["ModuleSystemHeatExchanger"] = new("SystemHeat", "Moves heat between two loops", "moduleID, systemHeatModuleID1, systemHeatModuleID2, ToggleSource, HeatRate, OutletAdjustment (OutletAdjustement too); temperatureDeltaHeatCurve, temperatureDeltaCostCurve, heatFlowCostCurve nodes"),
        ["ModuleSystemHeatSink"] = new("SystemHeat", "Stores loop heat up to a maximum; dump action", "moduleID, systemHeatModuleID, maxHeatRate, heatStorageMaximum, heatStorageMass, heatStorageSpecificHeat"),
        ["ModuleSystemHeatConverter"] = new("SystemHeat", "Adds heat to a loop for a resource converter, by efficiency curve", "moduleID, systemHeatModuleID, systemPower, systemOutletTemperature, shutdownTemperature, GeneratesHeat; systemEfficiency node"),
        ["ModuleSystemHeatFissionReactor"] = new("SystemHeat (fission)", "Reactor: core temperature and damage, throttle (automatic or manual), fuel in and waste out, electricity, repair", "moduleID, systemHeatModuleID, GeneratesElectricity, Efficiency, NominalTemperature, CriticalTemperature, MaximumTemperature, CoreDamageRate, InternalCoreTemperatureResponseScale, MinimumThrottle, ThrottleIncreaseRate, ThrottleDecreaseRate, RepairAmountPerKit, MaxRepairPercent, MinRepairPercent, MaxTempForRepair, FuelName; INPUT_RESOURCE and OUTPUT_RESOURCE nodes (ResourceName, Ratio)"),
        ["ModuleSystemHeatFissionFuelContainer"] = new("SystemHeat (fission)", "Fuel and waste container: transfer between fuel and waste by engineer level", "ResourceNames, EngineerLevelForTransfer"),
        ["ModuleSystemHeatResourceAnimator"] = new("SystemHeat (fission)", "Animation scalar driven by a resource's fill", "ResourceName, ScalarModuleID"),
        [HeatColorAnimatorDefinition.ModuleName] = new("SystemHeat", "State driver: a colour follows a heat scalar", "moduleID; shaderProperty, redCurve, greenCurve, blueCurve, includedRenderer, excludedRenderer"),
    };
}

/// <summary>
/// <c>ModuleSystemHeatColorAnimator</c> (plan 1440, <b>[P]</b>: published source, <c>ModuleSystemHeatColorAnimator.cs</c>): a colour whose position is a scalar that another module sets by this animator's
/// <c>moduleID</c> (a radiator: its loop's temperature over the radiator's range; a resource animator: a tank's fill). The sim works the scalar out (<c>IScalarModule</c>) and the heads read it as
/// <see cref="GlowDriverKind.Scalar"/>. The mod's own <c>animRate</c> smoothing (plan 1447) moves the colour linearly toward the scalar in <c>PartGlow</c>.
/// </summary>
public sealed class HeatColorAnimatorDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "ModuleSystemHeatColorAnimator";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part) =>
        new[] { new GlowDriverSpec(GlowDriverKind.Scalar, string.Empty, 0.0, null, true, ColourDriverReading.ColourOf(module), ModuleBehaviourRegistry.Text(module, "moduleID") ?? string.Empty, AnimRateOf(module)) };

    /// <summary>Plan 1447: the colour animator's <c>animRate</c> (position units per second; the published colour changers step linearly at it), 0 when absent or not positive.</summary>
    private static double AnimRateOf(ConfigNode module) =>
        double.TryParse(ModuleBehaviourRegistry.Text(module, "animRate"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0.0 && !double.IsInfinity(r) ? r : 0.0;
}
