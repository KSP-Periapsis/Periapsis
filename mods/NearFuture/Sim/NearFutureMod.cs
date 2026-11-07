// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.NearFuture;

/// <summary>
/// Plans 1532 and 1533 (ADR-019): the registration of the Near Future and Deployable Engines modules: the state drivers (plan 1403), the curved solar panel (1395, 1397), the discharge capacitor (1395, 1445), the variable
/// engines (1398), the advanced colour changer (1452) and the antenna feed family (1445). They were in the data layer's module table; the feed rule's session hook is <see cref="NearFutureFeedModel"/>.
/// </summary>
public sealed class NearFutureMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "Near Future and Deployable Engines";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules { get; } = StateDriverModules.All
        .Concat(new ModuleBehaviourDefinition[] { new CurvedSolarPanelBehaviour(), new DischargeCapacitorBehaviour(), new VariableIspEngineBehaviour(), new VariablePowerEngineBehaviour(), new AdvancedColorChangerBehaviour(), new MultiJettisonBehaviour() })
        .Concat(AntennaFeedModules.All)
        .ToArray();

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["DeployableEngines"] = new(ModStatus.Works, "Engine hold on the deploy animation and the engine-mode clip work; look-at constraints of the Near Future mount links work.", "1403, 1447"),
        ["NearFutureAeronautics"] = new(ModStatus.WorksWithGaps, "Hover hold, rotor spin and blur work; `AnimatedIntake` is accepted but the intake door stays open (no intake switch); rotors have no reverse toggle or tilt clip.", "1464, 1472"),
        ["NearFutureConstruction"] = new(ModStatus.Works, "Every part has a behaviour for every module; nothing open.", "1387, 1388"),
        ["NearFutureElectrical"] = new(ModStatus.WorksWithGaps, "10 legacy reactor and fuel parts (hidden in the original too, `category = none`) are inert: replaced by the SystemHeat reactors. The 8 `nfe-reactor-*` parts throw off their aeroshell panels as a debris piece when staged or from the part menu (`ModuleMultiJettison`, plan 1534; the rule is read from key names `[H]`, the push strength is a design value, and a part is not put in a stage by default). Capacitors and the SystemHeat reactors work.", "1440, 1445, 1452, 1464"),
        ["NearFutureLaunchVehicles"] = new(ModStatus.WorksWithGaps, "6 parts carry the ReStock shader hints `ModuleRestockDepthMask` (4) and `ModuleRestockModifyFairingMaterials` (2); cosmetic and inert.", "1389, 1390, 1472"),
        ["NearFutureProps"] = new(ModStatus.NotLoaded, "IVA props only (264 configs, no parts); they need RasterPropMonitor and an interior view that is not read, so nothing of it runs.", "1387"),
        ["NearFuturePropulsion"] = new(ModStatus.Works, "Variable engines, RCS glow per nozzle, model emitters and all engine settings work; the RCS glow curve is one value per part `[H]`.", "1389, 1444, 1447, 1452, 1478, 1480"),
        ["NearFutureSolar"] = new(ModStatus.Works, "Curved panels written as stock panels; nothing open.", "1387, 1395"),
        ["NearFutureSpacecraft"] = new(ModStatus.Works, "`SCANRPMStorage` on 10 pods is RasterPropMonitor's data store and does nothing without it. Cabin light colour changer works; the mirrored RCS nozzles of the pods fire the right way since plan 1480 (`command-ppd-1` and 9 other modded parts).", "1452, 1478, 1480"),
    };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
        ["FXModuleThrottleEffects"] = new("Deployable Engines and Near Future", "State driver: a colour changer follows throttle or engine state", "fxModuleNames, dependOnThrottle, dependOnEngineState, responseSpeed, engineName; the named colour module's moduleID, shaderProperty, redCurve, greenCurve, blueCurve, includedRenderer, excludedRenderer"),
        ["ModuleRCSEmissive"] = new("Near Future Propulsion", "State driver: the meshes under an RCS block's thruster transforms glow with the block's thrust", "redCurve, greenCurve, blueCurve, alphaCurve, shaderColorParameter; thrusterTransformName of the block's RCS module"),
        ["ModuleAdvancedLookAtConstraint"] = new("Deployable Engines and Near Future", "Model constraint: a transform is aimed at another every frame (the Near Future engines' mount links)", "CONSTRAINLOOKFX { rotatorsName, targetName }"),
        ["ModuleDeployableEngine"] = new("Deployable Engines", "State driver and engine hold: the engines wait for the deploy animation", "EngineAnimationName, WaitForAnimation"),
        ["ModuleMultiStateEngine"] = new("Deployable Engines", "State driver: the engine-mode animation", "EngineAnimationName, EngineIDAtTimeZero"),
        ["ModuleCurvedSolarPanel"] = new("Near Future Solar", "Stock equivalent: written as a stock solar panel beside the module", "TotalEnergyRate, ResourceName, Deployable, DeployAnimation"),
        ["DischargeCapacitor"] = new("Near Future Electrical", "Stepped: stores charge, discharge action and rate slider (half to full), heat while discharging, recharge catch-up on load, status readout", "ChargeRate, ChargeRatio, DischargeRate, MaximumCharge"),
        ["VariableISPEngine"] = new("Near Future Propulsion", "Engine setting (slider 0 to 100) that retunes the part's engine modules, per mode", "CurThrustSetting, EnergyUsage; VARIABLEISPMODE nodes with an IspThrustCurve node"),
        ["VariablePowerEngine"] = new("Near Future Propulsion", "Engine setting (slider 0 to 100) that retunes the part's engine module", "CurPowerSetting, ConstantThrust; PowerCurve and IspCurve nodes"),
        ["ModuleAdvancedColorChanger"] = new("Near Future Spacecraft", "Stock equivalent: a cabin light colour changer (emissive colour on the Light group) is written as a stock ModuleColorChanger beside the module", "shaderProperty, defaultActionGroup, animRate; redCurve, greenCurve, blueCurve nodes"),
        ["ModuleMultiJettison"] = new("Near Future Electrical", "Generic debris spawn: the named panel transforms leave as a debris vessel of their own on staging or the part action, their mass off the part", "fairingTransformName, fairingTotalMass, jettisonDirection, jettisonForce"),
        ["ModuleAntennaFeed"] = new("Near Future Exploration", "Stepped: a ray from the feed point finds a deployed reflector's dish and adds its range to the feeder's own; part window rows", "FeedTransformName, RayDistance, FeedScale"),
        ["ModuleDataTransmitterFeedeable"] = new("Near Future Exploration", "Transmitter whose range takes the reflector bonus its feed finds (also the spelling ModuleDataTransmitterFeedable)", "the stock transmitter keys"),
        ["ModuleDeployableReflector"] = new("Near Future Exploration", "Deployable antenna part (extend and retract) whose dish colliders give the feed its added range", "AddedRange, DishColliderName, animationName"),
    };
}
