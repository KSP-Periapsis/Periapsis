// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Resource type (docs/09 §1.6). Density is mass per resource unit (kg/unit in SI tests).
/// Density 0 does not contribute to vessel mass (electric-style).
/// </summary>
public readonly record struct ResourceDefinition(string Name, double DensityKgPerUnit)
{
    public static ResourceDefinition Create(string name, double densityKgPerUnit)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Resource name is required.", nameof(name));
        if (densityKgPerUnit < 0)
            throw new ArgumentOutOfRangeException(nameof(densityKgPerUnit), "Density must be ≥ 0.");
        return new ResourceDefinition(name.Trim(), densityKgPerUnit);
    }

    /// <summary>Electric charge — zero mass density (not a propellant by weight).</summary>
    public static ResourceDefinition ElectricCharge =>
        Create("ElectricCharge", densityKgPerUnit: 0.0);
}
