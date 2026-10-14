// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Thermal;

/// <summary>
/// Synthetic heating/cooling (engineering model — not stock thermal fidelity).
/// </summary>
/// <remarks>
/// Net power (W):
/// <c>P_conv = k_conv · ρ · ‖v‖³ · A_ref</c> (convective/aero heating proxy),
/// <c>P_rad = −ε · σ · A_rad · T⁴</c> (Stefan–Boltzmann cooling),
/// <c>P_solar = 0</c> (omit).
/// Explicit Euler: <c>T ← T + (P_conv + P_rad)·Δt / C</c>, clamp T ≥ <see cref="MinTemperatureKelvin"/>.
/// <c>A_ref</c> defaults to the aero reference area when provided, else radiating area.
/// Default <c>k_conv = 1e-4</c> SI design constant (kg⁻¹·m⁻¹) for tests — not stock-claimed.
/// Overheat does not destroy the vessel; only sets sticky <see cref="ThermalState.IsFailed"/>.
/// <para>This is the per-vessel lumped model the headless tool uses. The interactive session heats
/// each part with <see cref="PartThermalModel"/> (plan 070), which is the one that destroys parts.</para>
/// </remarks>
public static class ThermalModel
{
    /// <summary>Stefan–Boltzmann constant (W·m⁻²·K⁻⁴).</summary>
    public const double StefanBoltzmann = 5.670374419e-8;

    /// <summary>Default convective heating coefficient for tests (design constant).</summary>
    public const double DefaultConvectiveCoefficient = 1e-4;

    /// <summary>Space-floor temperature clamp (K).</summary>
    public const double MinTemperatureKelvin = 3.0;

    /// <summary>
    /// Net heat rates at a state. Density from atmosphere at |r|; vacuum if null or above top.
    /// </summary>
    public static (double ConvectivePower, double RadiativePower, double NetPower) ComputePowers(
        ThermalState thermal,
        ThermalProfile profile,
        Vec3 positionRelativeToBody,
        Vec3 velocityRelativeToBody,
        AtmosphereSource? atmosphere,
        double referenceArea,
        double convectiveCoefficient = DefaultConvectiveCoefficient)
    {
        if (referenceArea < 0)
            throw new ArgumentOutOfRangeException(nameof(referenceArea));
        if (convectiveCoefficient < 0)
            throw new ArgumentOutOfRangeException(nameof(convectiveCoefficient));

        double rho = 0;
        if (atmosphere is AtmosphereSource atm)
            rho = atm.SampleRadialDistance(positionRelativeToBody.Magnitude).Density;

        var speed = velocityRelativeToBody.Magnitude;
        var pConv = convectiveCoefficient * rho * speed * speed * speed * referenceArea;

        var t = thermal.Temperature;
        var t2 = t * t;
        var pRad = -profile.Emissivity * StefanBoltzmann * profile.RadiatingArea * t2 * t2;

        return (pConv, pRad, pConv + pRad);
    }

    /// <summary>
    /// Explicit Euler temperature step. Sticky fail if T exceeds MaxTemperature.
    /// </summary>
    public static ThermalState Step(
        ThermalState thermal,
        ThermalProfile profile,
        Vec3 positionRelativeToBody,
        Vec3 velocityRelativeToBody,
        AtmosphereSource? atmosphere,
        double deltaTime,
        double? referenceArea = null,
        double convectiveCoefficient = DefaultConvectiveCoefficient)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (deltaTime == 0)
            return thermal;

        var aRef = referenceArea ?? profile.RadiatingArea;
        var (_, _, pNet) = ComputePowers(
            thermal, profile, positionRelativeToBody, velocityRelativeToBody,
            atmosphere, aRef, convectiveCoefficient);

        var t = thermal.Temperature + pNet * deltaTime / profile.HeatCapacity;
        if (t < MinTemperatureKelvin)
            t = MinTemperatureKelvin;

        var failed = thermal.IsFailed || t > profile.MaxTemperature;
        return new ThermalState(t, failed);
    }

    /// <summary>Convenience: reference area from aero profile when available.</summary>
    public static ThermalState Step(
        ThermalState thermal,
        ThermalProfile profile,
        Vec3 positionRelativeToBody,
        Vec3 velocityRelativeToBody,
        AtmosphereSource? atmosphere,
        AeroProfile? aeroProfile,
        double deltaTime,
        double convectiveCoefficient = DefaultConvectiveCoefficient)
    {
        var aRef = aeroProfile?.ReferenceArea ?? profile.RadiatingArea;
        return Step(
            thermal, profile, positionRelativeToBody, velocityRelativeToBody,
            atmosphere, deltaTime, aRef, convectiveCoefficient);
    }
}
