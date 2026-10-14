// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Thermal;

/// <summary>
/// Synthetic thermal properties for a point-mass vessel (not stock Physics.cfg fidelity).
/// <see cref="HeatCapacity"/> is absolute capacity in J/K (not per-kg).
/// </summary>
public readonly record struct ThermalProfile(
    double HeatCapacity,
    double RadiatingArea,
    double Emissivity,
    double MaxTemperature,
    double Absorptivity)
{
    /// <summary>Create profile; absorptivity defaults to emissivity when omitted.</summary>
    public static ThermalProfile Create(
        double heatCapacity,
        double radiatingArea,
        double emissivity,
        double maxTemperature,
        double? absorptivity = null)
    {
        if (heatCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(heatCapacity), "Heat capacity must be > 0 (J/K).");
        if (radiatingArea < 0)
            throw new ArgumentOutOfRangeException(nameof(radiatingArea));
        if (emissivity < 0 || emissivity > 1)
            throw new ArgumentOutOfRangeException(nameof(emissivity), "Emissivity must be in [0, 1].");
        if (maxTemperature <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxTemperature));
        var alpha = absorptivity ?? emissivity;
        if (alpha < 0 || alpha > 1)
            throw new ArgumentOutOfRangeException(nameof(absorptivity), "Absorptivity must be in [0, 1].");
        return new ThermalProfile(heatCapacity, radiatingArea, emissivity, maxTemperature, alpha);
    }
}
