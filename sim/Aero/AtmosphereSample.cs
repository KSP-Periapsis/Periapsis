// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Aero;

/// <summary>Synthetic atmosphere sample at an altitude (docs/09 §2.5 shape; not stock tables).</summary>
public readonly record struct AtmosphereSample(double Density, double? Pressure = null, double? Temperature = null);
