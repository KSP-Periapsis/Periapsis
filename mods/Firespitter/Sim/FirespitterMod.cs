// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.Firespitter;

/// <summary>Plan 1531 (ADR-019): Firespitter's registration (the aircraft, wheel and engine pack; plan 1484 built the modules).</summary>
public sealed class FirespitterMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "Firespitter";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules => FirespitterModules.All;

    /// <inheritdoc />
    public int ResolvePartModels(IReadOnlyList<PartDefinition> parts, string installRoot) => FirespitterWheelGeometry.Resolve(parts, installRoot);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["Firespitter"] = new(ModStatus.WorksWithGaps, "Built (plan 1484): engines (`FSengine`: stage, activate, rotor wind-up, throttle, fuel, air), propeller spin and blur (`FSplanePropellerSpinner`), alternator, wheels (`FSwheel`: radius, travel, brakes, motor, roll of the mesh) and the editor-only aids. Not built: wings (`FSwing`, `FSliftSurface`), engine sounds, texture, mesh and fuel switches, thrust-transform switch, propeller tweaks and atmospheric nerf, hand crank, floats, part turners and the rest (see plan 1484 section 4).", "1387, 1471, 1484"),
    };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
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
    };
}
