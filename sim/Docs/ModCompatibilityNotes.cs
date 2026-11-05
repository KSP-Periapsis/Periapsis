// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Docs;

/// <summary>The hand-written columns of one mod's row in <c>docs/43-mod-compatibility.md</c>.</summary>
public sealed record ModNote(string Status, string Open, string Plans);

/// <summary>Plan 1477: status, open bugs and plans per mod folder (hand-written; the counts beside them are measured by <see cref="ModCompatibilityDoc.Census"/>).</summary>
public static class ModCompatibilityNotes
{
    public const string Works = "Works";
    public const string WorksWithGaps = "Works with gaps";
    public const string Broken = "Broken";
    public const string NotLoaded = "Not loaded";

    /// <summary>The status words, in the order the totals line lists them.</summary>
    public static IReadOnlyList<string> Statuses { get; } = new[] { Works, WorksWithGaps, Broken, NotLoaded };

    private static readonly Dictionary<string, ModNote> Notes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["000_Harmony"] = new(NotLoaded, "Code library for other mods (a DLL); nothing in it is data. Never opened.", "none"),
        ["B9AnimationModules"] = new(NotLoaded, "Code library (a DLL). Its modules `ModuleB9AnimateEngineMultiMode`, `ModuleB9AnimateIntake`, `ModuleB9AnimateThrottle` stay inert on the B9 Aerospace parts that use them (engine mode, intake and throttle clips do not play).", "none"),
        ["B9PartSwitch"] = new(WorksWithGaps, "Code library whose subtype switching is reimplemented (42 section 4.2): 188 of 907 parts carried it when measured, 187 of 188 had every subtype key read, the one left is not read.", "673, 678, 679, 1388, 1390"),
        ["B9_Aerospace"] = new(WorksWithGaps, "Propeller spin (`FSplanePropellerSpinner`, plan 1484) works; rotor and VTOL tilt (`FSVTOLrotator`) and the engine, intake and throttle clips do nothing; the rest of the parts work. Firespitter is a dependency of the pack only (rule below). RPM computer and `SCANRPMStorage` are IVA-only and invisible.", "1387, 1388, 1484"),
        ["B9_Aerospace_HX"] = new(WorksWithGaps, "One engine's mode clip (`ModuleB9AnimateEngineMultiMode`) does not play.", "1387, 1388"),
        ["CommunityResourcePack"] = new(Works, "Resource definitions and harvest definitions are read; nothing open.", "22, 25, 1387"),
        ["CommunityTechTree"] = new(Works, "Tech tree 63 nodes without it, 145 with it (82 added); no code gap found.", "1392"),
        ["ContractConfigurator"] = new(WorksWithGaps, "105 of 105 contracts of the copy ready and playable. Expression functions and methods with no body (tech tree, launch sites, agencies, vessel mass and size, orbit period, part engine numbers; the tables in 42 section 5.4 and 5.5) make a contract using them unavailable; the mod's other packs' own contract types (DMagic's) are not built.", "1405, 1441, 1442"),
        ["DeployableEngines"] = new(Works, "Engine hold on the deploy animation and the engine-mode clip work; look-at constraints of the Near Future mount links work.", "1403, 1447"),
        ["DMagicOrbitalScience"] = new(WorksWithGaps, "31 of 36 parts work. Not built: anomaly scanner, asteroid scanner, seismic hammer and sensor (5 parts). Gaps `[H]`: animation timing, several stored samples, asteroid reports, bathymetry depth always Shallow, DMagic's own contract types.", "1476"),
        ["DynamicBatteryStorage"] = new(NotLoaded, "Code (a DLL) with a settings file and localisation; no part of the copy carries a module of it, so there is nothing to load.", "1387"),
        ["Firespitter"] = new(WorksWithGaps, "Built (plan 1484): engines (`FSengine`: stage, activate, rotor wind-up, throttle, fuel, air), propeller spin and blur (`FSplanePropellerSpinner`), alternator, wheels (`FSwheel`: radius, travel, brakes, motor, roll of the mesh) and the editor-only aids. Not built: wings (`FSwing`, `FSliftSurface`), engine sounds, texture, mesh and fuel switches, thrust-transform switch, propeller tweaks and atmospheric nerf, hand crank, floats, part turners and the rest (see plan 1484 section 4).", "1387, 1471, 1484"),
        ["FuelTanksPlus"] = new(WorksWithGaps, "3 parts carry `FSfuelSwitch` or `FStextureSwitch2` (fuel mix and texture switch inert); the other 45 work. Titles were raw names before plan 1471 (48 of 591), 0 after.", "1471"),
        ["JSI"] = new(NotLoaded, "RasterPropMonitor: the IVA monitor props and the computer are not read, so the 2 external-camera parts load with `JSIExternalCameraSelector` inert. Used by other packs only for IVA, so left out by the dependency rule.", "1387"),
        ["Mk2Expansion"] = new(WorksWithGaps, "2 parts with `ModuleSystemHeatFissionEngine` (the Mk2 fission engines) have no behaviour; RPM computer and `SCANRPMStorage` are IVA-only. Lift fans and turboprop list under Engine since plan 1471.", "1471, 1472"),
        ["NearFutureAeronautics"] = new(WorksWithGaps, "Hover hold, rotor spin and blur work; `AnimatedIntake` is accepted but the intake door stays open (no intake switch); rotors have no reverse toggle or tilt clip.", "1464, 1472"),
        ["NearFutureConstruction"] = new(Works, "Every part has a behaviour for every module; nothing open.", "1387, 1388"),
        ["NearFutureElectrical"] = new(WorksWithGaps, "10 legacy reactor and fuel parts (hidden in the original too, `category = none`) are inert: replaced by the SystemHeat reactors. 8 `nfe-reactor-*` parts do not throw off their aeroshell panels on staging (`ModuleMultiJettison`, cosmetic). Capacitors and the SystemHeat reactors work.", "1440, 1445, 1452, 1464"),
        ["NearFutureLaunchVehicles"] = new(WorksWithGaps, "6 parts carry the ReStock shader hints `ModuleRestockDepthMask` (4) and `ModuleRestockModifyFairingMaterials` (2); cosmetic and inert.", "1389, 1390, 1472"),
        ["NearFutureProps"] = new(NotLoaded, "IVA props only (264 configs, no parts); they need RasterPropMonitor and an interior view that is not read, so nothing of it runs.", "1387"),
        ["NearFuturePropulsion"] = new(Works, "Variable engines, RCS glow per nozzle, model emitters and all engine settings work; the RCS glow curve is one value per part `[H]`.", "1389, 1444, 1447, 1452, 1478, 1480"),
        ["NearFutureSolar"] = new(Works, "Curved panels written as stock panels; nothing open.", "1387, 1395"),
        ["NearFutureSpacecraft"] = new(Works, "`SCANRPMStorage` on 10 pods is RasterPropMonitor's data store and does nothing without it. Cabin light colour changer works; the mirrored RCS nozzles of the pods fire the right way since plan 1480 (`command-ppd-1` and 9 other modded parts).", "1452, 1478, 1480"),
        ["ReStock"] = new(WorksWithGaps, "Replacement models and textures of stock parts (patches, no parts of its own): visual bugs of modded part models are open under plan 1472. Its plugin modules are inert (see ReStockPlus).", "660, 1471, 1472"),
        ["ReStockPlus"] = new(WorksWithGaps, "Cosmetic modules inert on 25 parts: depth mask, fairing materials, RCS glow, enhanced light, constraints. Visual bugs of modded part models are open under plan 1472.", "1471, 1472"),
        ["SCANsat"] = new(Works, "Scanners, coverage, maps, palettes, export and the three contracts. The resource display's own settings (hide zero, biome lock) are not read.", "1400 to 1406, 1414, 1443, 1464"),
        ["SmokeScreen"] = new(NotLoaded, "Particle plugin (a DLL); the effect models' own emitters are drawn instead (plans 1389, 1444).", "1389, 1444"),
        ["SystemHeat"] = new(Works, "Loops, radiators, exchangers, sinks, converters, reactors, fuel containers and animators: 68 of 68 module instances have a behaviour.", "1431, 1440"),
        ["WildBlueIndustries"] = new(WorksWithGaps, "Kerbal Actuators: the hover controller and rotor spinner work (used by Near Future Aeronautics). The sample arm and crane (2 parts, 5 modules) are left out by decision (dependency rule).", "1464"),
        ["XenonHallThrusters"] = new(Works, "Patches only: Near Future Propulsion's Hall thrusters switch to xenon; the Waterfall file is gated and not run.", "660, 1387"),
    };

    /// <summary>The note of a folder; a folder with none throws, so a newly installed mod must be written up here.</summary>
    public static ModNote For(string folder) =>
        Notes.TryGetValue(folder, out var n) ? n : throw new InvalidOperationException($"no compatibility note for mod folder '{folder}' (add it to ModCompatibilityNotes)");
}
