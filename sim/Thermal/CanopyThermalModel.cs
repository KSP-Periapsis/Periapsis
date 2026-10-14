// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Thermal;

/// <summary>
/// A deployed parachute canopy's own temperature (plan 119). <b>An engineering model, [H]:</b> the three
/// canopy keys are read from <c>ModuleParachute</c> (<see cref="ParachuteEntry"/>), what they mean here is
/// designed. The canopy is one lump that exchanges heat with the flow exactly as a part does
/// (<see cref="PartThermalModel.Step"/>, the same implicit substep scheme), over its exposed area, which is the
/// deployed drag cube's windward area as the drag samples it. It has no conduction link: the part's own
/// temperature only seeds it.
/// </summary>
public static class CanopyThermalModel
{
    /// <summary>Radiative emissivity of the canopy cloth. [H]</summary>
    public const double Emissivity = 0.8;

    /// <summary>Appended to a chute's part instance id to name its canopy line in the thermal readouts.</summary>
    public const string ReadoutSuffix = "#canopy";

    /// <summary>Smallest exposed area the model steps, m^2; below it the canopy holds its temperature.</summary>
    public const double MinAreaMetresSquared = 1e-6;

    /// <summary>Heat capacity, J/K: <c>CanopyThermalMassPerArea</c> (t/m^2) x 1000 x area x the part model's specific heat.</summary>
    public static double HeatCapacity(double areaMetresSquared, double massTonnesPerArea) =>
        System.Math.Max(massTonnesPerArea, 0) * 1000.0 * System.Math.Max(areaMetresSquared, 0)
        * PartThermalModel.SpecificHeatJoulesPerKilogramKelvin;

    /// <summary>
    /// Advance a canopy's temperature by <paramref name="deltaTime"/>: convection toward the flow's recovery
    /// temperature with the convective coefficient times <see cref="ParachuteEntry.MachHeatMultBase"/>, radiation
    /// to ambient, both over <paramref name="exposedAreaMetresSquared"/>.
    /// </summary>
    public static double Step(double kelvin, double exposedAreaMetresSquared, ParachuteEntry module, ThermalFlow flow, double deltaTime)
    {
        if (exposedAreaMetresSquared < MinAreaMetresSquared || deltaTime <= 0)
            return kelvin;
        var scaled = flow with { ConvectiveCoefficient = flow.ConvectiveCoefficient * System.Math.Max(module.MachHeatMultBase, 0) };
        var input = new PartThermalInput("canopy", HeatCapacity(exposedAreaMetresSquared, module.CanopyThermalMassPerArea),
            module.CanopyMaxTempKelvin, Emissivity, exposedAreaMetresSquared, exposedAreaMetresSquared, 0);
        return PartThermalModel.Step(new[] { input }, new[] { kelvin }, null, scaled, deltaTime).Temperatures[0];
    }

    /// <summary>
    /// Fraction of <see cref="ParachuteEntry.CanopyMaxTempKelvin"/> the flow's recovery temperature must stay under for an
    /// armed chute to open by itself (plan 119 §6). [H]
    /// </summary>
    public const double SafeOpenMargin = 0.9;

    /// <summary>
    /// Whether an armed chute may open on its own: the recovery temperature, which bounds what the canopy can reach, is
    /// below <c>CanopyMaxTempKelvin x</c> <see cref="SafeOpenMargin"/>.
    /// </summary>
    public static bool IsSafeToOpen(double recoveryKelvin, ParachuteEntry module) =>
        recoveryKelvin < module.CanopyMaxTempKelvin * SafeOpenMargin;

    /// <summary>True when the canopy is above its limit (exactly at it is not).</summary>
    public static bool IsBurnt(double kelvin, ParachuteEntry module) => kelvin > module.CanopyMaxTempKelvin;
}
