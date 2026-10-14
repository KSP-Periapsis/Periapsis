// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Tests;

/// <summary>
/// Textbook gravitational parameters for unit tests only.
/// Not stock game body constants (docs/09 §1.2 / Q1 still open).
/// </summary>
internal static class SyntheticBodies
{
    /// <summary>Earth-like textbook μ (m³/s²).</summary>
    public const double MuEarthLike = 3.986004418e14;
}
