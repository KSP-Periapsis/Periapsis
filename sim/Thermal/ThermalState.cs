// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Thermal;

/// <summary>
/// Scalar thermal state. <see cref="IsFailed"/> is sticky once temperature exceeds
/// <see cref="ThermalProfile.MaxTemperature"/>.
/// </summary>
public readonly record struct ThermalState(double Temperature, bool IsFailed = false)
{
    public static ThermalState Create(double temperatureKelvin)
    {
        if (temperatureKelvin < 0)
            throw new ArgumentOutOfRangeException(nameof(temperatureKelvin));
        return new ThermalState(temperatureKelvin, IsFailed: false);
    }

    public ThermalState WithTemperature(double temperature) => this with { Temperature = temperature };

    public ThermalState MarkFailed() => this with { IsFailed = true };
}
