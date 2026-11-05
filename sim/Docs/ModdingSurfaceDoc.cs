// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Contracts.Config;
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Docs;

/// <summary>
/// Plan 1446: the generated blocks of <c>docs/42-modding-surface.md</c>. Each block is written from a registry (<see cref="ModuleBehaviourRegistry"/>, <see cref="ConfigTypeRegistry"/>,
/// <see cref="ExprLibrary"/>, <see cref="B9PartSwitch.ImplementedModules"/>) and sits between <c>&lt;!-- BEGIN GENERATED: id --&gt;</c> and <c>&lt;!-- END GENERATED: id --&gt;</c> markers.
/// <c>tools/ModdingDoc</c> rewrites them, and <c>ModdingSurfaceDocTests</c> fails when the file and the registries disagree. The only hand-written part is <see cref="ModuleNotes"/> (pack, what the
/// module does, the config keys it reads), and a registered module with no note makes the generator throw, so a new module cannot be added without its line.
/// </summary>
public static class ModdingSurfaceDoc
{
    /// <summary>Pack, behaviour and the config keys of one module name (hand-written; the names themselves come from the registry).</summary>
    private sealed record Note(string Pack, string Behaviour, string Keys);

    private static readonly Dictionary<string, Note> ModuleNotes = new(StringComparer.Ordinal)
    {
        ["ModuleCurvedSolarPanel"] = new("Near Future Solar", "Stock equivalent: written as a stock solar panel beside the module", "TotalEnergyRate, ResourceName, Deployable, DeployAnimation"),
        ["DischargeCapacitor"] = new("Near Future Electrical", "Stepped: stores charge, discharge action and rate slider (half to full), heat while discharging, recharge catch-up on load, status readout", "ChargeRate, ChargeRatio, DischargeRate, MaximumCharge"),
        ["VariableISPEngine"] = new("Near Future Propulsion", "Engine setting (slider 0 to 100) that retunes the part's engine modules, per mode", "CurThrustSetting, EnergyUsage; VARIABLEISPMODE nodes with an IspThrustCurve node"),
        ["VariablePowerEngine"] = new("Near Future Propulsion", "Engine setting (slider 0 to 100) that retunes the part's engine module", "CurPowerSetting, ConstantThrust; PowerCurve and IspCurve nodes"),
        ["SCANsat"] = new("SCANsat", "Scanner: scans the body below whenever on and charged; coverage, part window, start and stop", "sensorType, fov, min_alt, max_alt, best_alt, requireLight, scanName; RESOURCE node (ElectricCharge rate)"),
        ["ModuleSCANresourceScanner"] = new("SCANsat", "Scanner (the same rule as SCANsat) of the mod's patch on the stock survey and orbital scanners; part window, start and stop", "sensorType, fov, min_alt, max_alt, best_alt, requireLight, scanName; RESOURCE node (ElectricCharge rate)"),
        ["ModuleAdvancedColorChanger"] = new("Near Future Spacecraft", "Stock equivalent: a cabin light colour changer (emissive colour on the Light group) is written as a stock ModuleColorChanger beside the module", "shaderProperty, defaultActionGroup, animRate; redCurve, greenCurve, blueCurve nodes"),
        ["SCANexperiment"] = new("SCANsat", "Science from the coverage of the body below; collect action", "experimentType"),
        ["ModuleSystemHeat"] = new("SystemHeat", "Heat loop member: loop volume and loop id; part window readouts and loop actions", "moduleID, volume, currentLoopID"),
        ["ModuleSystemHeatRadiator"] = new("SystemHeat", "Rejects loop heat by temperature curve; animation scalar", "moduleID, systemHeatModuleID, scalarModuleID, draperPoint, maxTempAnimation, heatAnimationRate; temperatureCurve node"),
        ["ModuleSystemHeatExchanger"] = new("SystemHeat", "Moves heat between two loops", "moduleID, systemHeatModuleID1, systemHeatModuleID2, ToggleSource, HeatRate, OutletAdjustment (OutletAdjustement too); temperatureDeltaHeatCurve, temperatureDeltaCostCurve, heatFlowCostCurve nodes"),
        ["ModuleSystemHeatSink"] = new("SystemHeat", "Stores loop heat up to a maximum; dump action", "moduleID, systemHeatModuleID, maxHeatRate, heatStorageMaximum, heatStorageMass, heatStorageSpecificHeat"),
        ["ModuleSystemHeatConverter"] = new("SystemHeat", "Adds heat to a loop for a resource converter, by efficiency curve", "moduleID, systemHeatModuleID, systemPower, systemOutletTemperature, shutdownTemperature, GeneratesHeat; systemEfficiency node"),
        ["ModuleSystemHeatFissionReactor"] = new("SystemHeat (fission)", "Reactor: core temperature and damage, throttle (automatic or manual), fuel in and waste out, electricity, repair", "moduleID, systemHeatModuleID, GeneratesElectricity, Efficiency, NominalTemperature, CriticalTemperature, MaximumTemperature, CoreDamageRate, InternalCoreTemperatureResponseScale, MinimumThrottle, ThrottleIncreaseRate, ThrottleDecreaseRate, RepairAmountPerKit, MaxRepairPercent, MinRepairPercent, MaxTempForRepair, FuelName; INPUT_RESOURCE and OUTPUT_RESOURCE nodes (ResourceName, Ratio)"),
        ["ModuleSystemHeatFissionFuelContainer"] = new("SystemHeat (fission)", "Fuel and waste container: transfer between fuel and waste by engineer level", "ResourceNames, EngineerLevelForTransfer"),
        ["ModuleSystemHeatResourceAnimator"] = new("SystemHeat (fission)", "Animation scalar driven by a resource's fill", "ResourceName, ScalarModuleID"),
        ["FXModuleThrottleEffects"] = new("Deployable Engines and Near Future", "State driver: a colour changer follows throttle or engine state", "fxModuleNames, dependOnThrottle, dependOnEngineState, responseSpeed, engineName; the named colour module's moduleID, shaderProperty, redCurve, greenCurve, blueCurve, includedRenderer, excludedRenderer"),
        ["ModuleSystemHeatColorAnimator"] = new("SystemHeat", "State driver: a colour follows a heat scalar", "moduleID; shaderProperty, redCurve, greenCurve, blueCurve, includedRenderer, excludedRenderer"),
        ["ModuleRCSEmissive"] = new("Near Future Propulsion", "State driver: the meshes under an RCS block's thruster transforms glow with the block's thrust", "redCurve, greenCurve, blueCurve, alphaCurve, shaderColorParameter; thrusterTransformName of the block's RCS module"),
        ["ModuleAdvancedLookAtConstraint"] = new("Deployable Engines and Near Future", "Model constraint: a transform is aimed at another every frame (the Near Future engines' mount links)", "CONSTRAINLOOKFX { rotatorsName, targetName }"),
        ["ModuleDeployableEngine"] = new("Deployable Engines", "State driver and engine hold: the engines wait for the deploy animation", "EngineAnimationName, WaitForAnimation"),
        ["ModuleAntennaFeed"] = new("Near Future Exploration", "Stepped: a ray from the feed point finds a deployed reflector's dish and adds its range to the feeder's own; part window rows", "FeedTransformName, RayDistance, FeedScale"),
        ["ModuleDataTransmitterFeedeable"] = new("Near Future Exploration", "Transmitter whose range takes the reflector bonus its feed finds (also the spelling ModuleDataTransmitterFeedable)", "the stock transmitter keys"),
        ["ModuleDeployableReflector"] = new("Near Future Exploration", "Deployable antenna part (extend and retract) whose dish colliders give the feed its added range", "AddedRange, DishColliderName, animationName"),
        ["FSengine"] = new("Firespitter", "Stock equivalent: a stock engine (thrust, thrust transform, propellant rows with the intake air flagged as on the jets, an Isp that gives the published fuel flow, speed and density curves in Mach and density ratio) plus the rotor model: the rotor winds up by powerProduction a second while fed, down by engineBrake plus throttle times powerDrain, and the thrust is throttle times throttleThrust times the rotor share", "maxThrust, maxRPM, thrustTransformName, powerProduction, engineBrake, powerDrain, velocityLimit, fuelConsumption, atmosphericThrust, throttleThrust, resources"),
        ["FSplanePropellerSpinner"] = new("Firespitter", "State driver: the propeller transform turns about its Z with the engine's rotor speed, blades swap for the blur copies or a disc above the fade-in share (heads turn the transforms)", "propellerName, rotationSpeed, useRotorDiscSwap, rotorDiscName, rotorDiscSpeed, rotorDiscFadeInStart, duplicatedBlades, blade1 to blade6, spinUpTime"),
        ["FSalternator"] = new("Firespitter", "Stock equivalent: an alternator making chargeRate times 50 a second (the module asks for it every fixed step) at the rotor's speed", "resourceName, chargeRate"),
        ["FSwheel"] = new("Firespitter", "Stock equivalent: a wheel (free, or motorised with a torque curve) with suspension, brakes and a retract clip when the config names one; radius, travel and the direction of the suspension come from the wheel collider chunk of the model; the mesh rolls about its Z at rotationAdjustment over 6 of the true roll", "wheelColliderName, wheelMeshName, hasMotor, motorTorque, maxSpeed, brakeTorque, rotationAdjustment, animationName"),
        ["FSwheelAlignment"] = new("Firespitter", "Accepted: an editor guide (lines and angles), nothing to follow", "none"),
        ["FSengineMenuCleaner"] = new("Firespitter", "Accepted: hides stock engine and intake rows of the part window, nothing to follow", "none"),
        ["FSinputVisualizer"] = new("Firespitter", "Accepted: a pop-up window of the control input, nothing to follow", "none"),
        ["FSpartDirectionGuide"] = new("Firespitter", "Accepted: guide lines in the editor, nothing to follow", "none"),
        ["FSinfoPopup"] = new("Firespitter", "Accepted: a pop-up window of part information, nothing to follow", "none"),
        ["FSmaintenanceInfo"] = new("Firespitter", "Accepted: the cockpit's maintenance counters, nothing to follow", "none"),
        ["FSradarAltitude"] = new("Firespitter", "Accepted: a part window row of the radar altitude, which is not shown (the flight data has the altitude)", "none"),
        ["WBIHoverController"] = new("Near Future Aeronautics", "Stepped: vertical-speed hold for the part's own engine (full thrust below the target climb rate, none at or above it, the engine ignores the main throttle); part window actions toggle, target up and down, kill", "verticalSpeedIncrements"),
        ["WBIPropSpinner"] = new("Near Future Aeronautics", "State driver: the rotor transform turns while the engine runs, blades swap for a blurred disc at high thrust (heads turn the transforms)", "rotorTransformName, standardBladesName, blurredRotorName, rotorRotationAxis, rotorRPM, blurredRotorRPM, blurredRotorFactor, rotorSpoolTime, minThrustRotorBlur"),
        ["AnimatedIntake"] = new("Near Future Aeronautics", "Accepted: the door clip follows the intake's off switch, which the intake here does not have, so the door stays open", "CloseAnimationName"),
        ["SCANresourceDisplay"] = new("SCANsat", "Part window row: the resource's abundance under the vessel (percent with the high-resolution resource scan, a five-point band with the low one, no data without, too high above the scanner's limit)", "ResourceName"),
        ["DMModuleScienceAnimate"] = new("DMagic Orbital Science", "Stock equivalent: a stock experiment (the keys it shares are copied) plus a deploy clip the experiment opens and the reset closes; animation timing, several stored samples and asteroid reports are not read", "experimentID, animationName, xmitDataScalar, dataIsCollectable, rerunnable, usageReqMaskInternal, usageReqMaskExternal, interactionRange, experimentActionName, resetActionName, collectActionName, customFailMessage"),
        ["DMUniversalStorageScience"] = new("DMagic Orbital Science", "Same as DMModuleScienceAnimate (the ray transform for the storage rack is cosmetic)", "the DMModuleScienceAnimate keys"),
        ["DMSoilMoisture"] = new("DMagic Orbital Science", "Same as DMModuleScienceAnimate (the transmission switch and dish spin are cosmetic); noScience makes it only an antenna", "the DMModuleScienceAnimate keys, noScience"),
        ["DMUniversalStorageSoilMoisture"] = new("DMagic Orbital Science", "Same as DMSoilMoisture", "the DMModuleScienceAnimate keys, noScience"),
        ["DMSolarCollector"] = new("DMagic Orbital Science", "Same as DMModuleScienceAnimate (the looping clip is not played)", "the DMModuleScienceAnimate keys"),
        ["DMUniversalStorageSolarCollector"] = new("DMagic Orbital Science", "Same as DMSolarCollector", "the DMModuleScienceAnimate keys"),
        ["DMRoverGooMat"] = new("DMagic Orbital Science", "Same as DMModuleScienceAnimate (the sample clips are not played)", "the DMModuleScienceAnimate keys"),
        ["DMXRayDiffract"] = new("DMagic Orbital Science", "Same as DMModuleScienceAnimate; the drill's ground contact is the experiment's landed situation", "the DMModuleScienceAnimate keys"),
        ["DMBioDrill"] = new("DMagic Orbital Science", "As DMModuleScienceAnimate, refused over an airless body unless it is one of seven the mod's code names; the doubling of the value at one of them is not applied", "the DMModuleScienceAnimate keys"),
        ["DMBathymetry"] = new("DMagic Orbital Science", "As DMModuleScienceAnimate with the mod's situation: splashed in the sea, in space high elsewhere, the biome with a Shallow suffix (part depth is not simulated)", "the DMModuleScienceAnimate keys"),
        ["DMReconScope"] = new("DMagic Orbital Science", "As DMModuleScienceAnimate with in space low reaching five times the body's space threshold; the planet scan for contracts is not applied", "the DMModuleScienceAnimate keys"),
        ["DMSIGINT"] = new("DMagic Orbital Science", "As DMModuleScienceAnimate with in space low reaching ten times the body's space threshold; breaking of the dish and the survey contracts are not applied", "the DMModuleScienceAnimate keys"),
        ["DMMagBoomModule"] = new("DMagic Orbital Science", "Accepted: the field readout of the boom has no behaviour here; the boom's experiment is a DMModuleScienceAnimate", "none"),
        ["DMEnviroSensor"] = new("DMagic Orbital Science", "Accepted: the gauge needle animation of a stock-style sensor has no behaviour here; the sensor's experiment is a DMModuleScienceAnimate", "sensorType"),
        ["ModuleMultiStateEngine"] =new("Deployable Engines", "State driver: the engine-mode animation", "EngineAnimationName, EngineIDAtTimeZero"),
    };

    private static readonly Dictionary<string, Note> B9Notes = new(StringComparer.Ordinal)
    {
        [B9PartSwitch.SwitchModuleName] = new("B9PartSwitch", "Subtypes: model, texture, resources, nodes, mass and cost, heat tolerance (docs/26 and plans 1390 and 673)", "see plan 1390"),
        [B9PartSwitch.InfoModuleName] = new("B9PartSwitch", "Part-window information only", "none"),
        [B9PartSwitch.DisableTransformModuleName] = new("B9PartSwitch", "Hides the model objects its transform lines name, for good", "transform"),
        [B9PartSwitch.AssignUiGroupsModuleName] = new("B9PartSwitch", "Accepted, no effect (this project's part window has no context menu to order)", "none"),
    };

    /// <summary>The block ids in the order they appear in the document.</summary>
    public static IReadOnlyList<string> BlockIds { get; } = new[] { "counts", "modules", "b9-modules", "contract-parameters", "contract-requirements", "contract-behaviours", "expr-globals", "expr-methods" };

    /// <summary>The text of one generated block (no markers, ends with a newline).</summary>
    public static string Block(string id) => Normalise(Raw(id));

    private static string Raw(string id) => id switch
    {
        "counts" => Counts(),
        "modules" => Modules(),
        "b9-modules" => B9Modules(),
        "contract-parameters" => ContractTypes(ConfigNodeKind.Parameter),
        "contract-requirements" => ContractTypes(ConfigNodeKind.Requirement),
        "contract-behaviours" => ContractTypes(ConfigNodeKind.Behaviour),
        "expr-globals" => Globals(),
        "expr-methods" => Methods(),
        _ => throw new ArgumentException("unknown block " + id, nameof(id)),
    };

    private static string Cell(string text) => text.Replace("|", "\\|").Replace("\n", " ");

    private static string Counts()
    {
        var sb = new StringBuilder();
        sb.AppendLine("| What | Count |");
        sb.AppendLine("|---|---|");
        sb.AppendLine($"| Plugin modules with a behaviour (module registry) | {ModuleBehaviourRegistry.BuiltInNames.Count} |");
        sb.AppendLine($"| Part-switch modules accepted | {B9PartSwitch.ImplementedModules.Count} |");
        foreach (var (kind, label) in new[] { (ConfigNodeKind.Parameter, "parameter"), (ConfigNodeKind.Requirement, "requirement"), (ConfigNodeKind.Behaviour, "behaviour") })
        {
            var all = ConfigTypeRegistry.All.Where(t => t.Kind == kind).ToList();
            sb.AppendLine($"| Contract {label} types known / with a runtime body | {all.Count} / {all.Count(t => t.Implemented)} |");
        }
        var globals = ExprLibrary.GlobalEntries.GroupBy(e => e.Name).ToList();
        var methods = ExprLibrary.MethodEntries.GroupBy(e => e.Name).ToList();
        sb.AppendLine($"| Expression global functions known / implemented | {globals.Count} / {globals.Count(g => g.Any(e => e.Implemented))} |");
        sb.AppendLine($"| Expression method names known / implemented | {methods.Count} / {methods.Count(g => g.Any(e => e.Implemented))} |");
        return sb.ToString();
    }

    private static string Modules()
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Module name | Pack | Behaviour | Config keys read |");
        sb.AppendLine("|---|---|---|---|");
        var builtIn = ModuleBehaviourRegistry.BuiltInNames;
        foreach (var name in builtIn)
        {
            if (!ModuleNotes.TryGetValue(name, out var note))
                throw new InvalidOperationException($"module '{name}' is in the registry but has no note in ModdingSurfaceDoc.ModuleNotes");
            sb.AppendLine($"| `{name}` | {Cell(note.Pack)} | {Cell(note.Behaviour)} | {Cell(note.Keys)} |");
        }
        foreach (var name in ModuleNotes.Keys)
            if (!builtIn.Contains(name))
                throw new InvalidOperationException($"ModdingSurfaceDoc.ModuleNotes has '{name}', which is not in the registry");
        return sb.ToString();
    }

    private static string B9Modules()
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Module name | Pack | Behaviour | Config keys read |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var name in B9PartSwitch.ImplementedModules.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!B9Notes.TryGetValue(name, out var note))
                throw new InvalidOperationException($"part-switch module '{name}' has no note in ModdingSurfaceDoc.B9Notes");
            sb.AppendLine($"| `{name}` | {Cell(note.Pack)} | {Cell(note.Behaviour)} | {Cell(note.Keys)} |");
        }
        return sb.ToString();
    }

    private static string ContractTypes(ConfigNodeKind kind)
    {
        var generic = ConfigTypeRegistry.GenericKeys(kind);
        var sb = new StringBuilder();
        sb.AppendLine("| Name | Runtime body | Slice | Keys beyond the generic ones | Sub-nodes |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var t in ConfigTypeRegistry.All.Where(t => t.Kind == kind))
        {
            var keys = string.Join(", ", t.Keys.Where(k => !generic.Contains(k)).OrderBy(k => k, StringComparer.Ordinal));
            var subs = string.Join(", ", t.SubNodes.OrderBy(k => k, StringComparer.Ordinal));
            sb.AppendLine($"| `{t.Name}` | {(t.Implemented ? "yes" : "no (listed, not run)")} | {t.Slice} | {Cell(keys.Length == 0 ? "none" : keys)} | {Cell(subs.Length == 0 ? "none" : subs)} |");
        }
        return sb.ToString();
    }

    private static string Args(IEnumerable<ExprLibrary.LibraryEntry> entries)
    {
        var list = entries.ToList();
        var min = list.Min(e => e.MinArgs);
        var max = list.Max(e => e.MaxArgs);
        return max >= 99 ? "any" : min == max ? min.ToString() : $"{min} to {max}";
    }

    private static string Globals()
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Function | Arguments | Status |");
        sb.AppendLine("|---|---|---|");
        foreach (var g in ExprLibrary.GlobalEntries.GroupBy(e => e.Name))
        {
            var done = g.Where(e => e.Implemented).ToList();
            if (done.Count > 0)
                sb.AppendLine($"| `{g.Key}` | {Args(done)} | implemented |");
            else
                sb.AppendLine($"| `{g.Key}` | - | not supported: {Cell(g.First().Reason ?? "")} |");
        }
        return sb.ToString();
    }

    private static string Methods()
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Method | Receiver types | Arguments | Status |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var g in ExprLibrary.MethodEntries.GroupBy(e => e.Name))
        {
            var done = g.Where(e => e.Implemented).ToList();
            if (done.Count > 0)
                sb.AppendLine($"| `.{g.Key}()` | {string.Join(", ", done.Select(e => e.Receiver).Distinct().OrderBy(r => r, StringComparer.Ordinal))} | {Args(done)} | implemented |");
            var open = g.Where(e => !e.Implemented).ToList();
            if (open.Count > 0)
                sb.AppendLine($"| `.{g.Key}()` | {string.Join(", ", open.Select(e => e.Receiver).Distinct().OrderBy(r => r, StringComparer.Ordinal))} | - | not supported: {Cell(open[0].Reason ?? "")} |");
        }
        return sb.ToString();
    }

    private static string Begin(string id) => $"<!-- BEGIN GENERATED: {id} (tools/ModdingDoc, do not edit by hand) -->";

    private static string End(string id) => $"<!-- END GENERATED: {id} -->";

    private static string Normalise(string text) => text.Replace("\r\n", "\n");

    /// <summary>The document with every generated block rewritten from the registries. A missing marker throws.</summary>
    public static string Apply(string document)
    {
        var text = Normalise(document);
        foreach (var id in BlockIds)
        {
            var (start, end) = Span(text, id);
            text = text[..start] + Block(id) + text[end..];
        }
        return text;
    }

    /// <summary>The ids of the blocks whose text in <paramref name="document"/> differs from the registries (a missing marker counts as a difference).</summary>
    public static IReadOnlyList<string> Stale(string document)
    {
        var text = Normalise(document);
        var stale = new List<string>();
        foreach (var id in BlockIds)
        {
            try
            {
                var (start, end) = Span(text, id);
                if (!string.Equals(text[start..end], Block(id), StringComparison.Ordinal))
                    stale.Add(id);
            }
            catch (InvalidOperationException)
            {
                stale.Add(id);
            }
        }
        return stale;
    }

    // The span between the end of the BEGIN line (after its newline) and the start of the END marker.
    private static (int Start, int End) Span(string text, string id)
    {
        var b = text.IndexOf(Begin(id) + "\n", StringComparison.Ordinal);
        var e = text.IndexOf(End(id), StringComparison.Ordinal);
        if (b < 0 || e < b)
            throw new InvalidOperationException($"generated block '{id}' markers not found");
        return (b + Begin(id).Length + 1, e);
    }

    /// <summary>The marker pair of a block, for writing a new document.</summary>
    public static string Markers(string id) => Begin(id) + "\n" + End(id);
}
