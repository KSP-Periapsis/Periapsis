// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Module type that produces EC (solar array, RTG, fuel cell, launch clamp, etc.).
/// <see cref="ElectricalSystem.BuildSolarGenerators"/> and related static methods use this.
/// </summary>
public enum EcGeneratorModuleType
{
    /// <summary>
    /// <c>ModuleSolarPanel</c> — legacy fixed panel (no tracking, no deploy). Stock example:
    /// <c>radialFlatSolarPanel</c> (OX-STAT). Currently unused in stock (superseded by
    /// <see cref="Deployable"/>), reserved for mod authors.
    /// </summary>
    Fixed,

    /// <summary>
    /// <c>ModuleDeployableSolarPanel</c> — deployable panel with optional sun tracking.
    /// Stock panels all use this: <c>solarPanelOX10C</c>, <c>solarPanelSP10C</c>,
    /// <c>solarPanels2</c>, <c>largeSolarPanel</c>, etc.
    /// </summary>
    Deployable,

    /// <summary>
    /// <c>ModuleGenerator</c> with an <c>OUTPUT_RESOURCE</c> producing <c>ElectricCharge</c>.
    /// Stock example: <c>rtg</c> (PB-NUK RTG). Always-on; output is constant rate.
    /// </summary>
    Isotope,
}
