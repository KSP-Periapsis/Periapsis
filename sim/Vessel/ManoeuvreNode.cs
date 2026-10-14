// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Vessel;

/// <summary>
/// Impulsive manoeuvre planned at a future (or current) mission time.
/// Δv components are in the orbital local frame at burn epoch (docs/09 §2.10 sketch).
/// </summary>
/// <param name="UniversalTime">Burn epoch (seconds); same clock as vessel UT.</param>
/// <param name="DeltaVPrograde">m/s along prograde (<c>v̂</c>).</param>
/// <param name="DeltaVNormal">m/s along orbit normal (<c>r̂×v̂</c>).</param>
/// <param name="DeltaVRadial">m/s along radial (completing RH triad; see <c>OrbitalBasis</c>).</param>
public readonly record struct ManoeuvreNode(
    double UniversalTime,
    double DeltaVPrograde,
    double DeltaVNormal,
    double DeltaVRadial);
