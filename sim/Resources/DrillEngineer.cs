// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Plan 1383 [P]: what the best engineer aboard does to a surface drill. Source: https://wiki.kerbalspaceprogram.com/wiki/%27Drill-O-Matic%27_Mining_Excavator
/// (owner-opened 2026-11-02). Ore rate = B * c * T * m; the charge taken is the config's charge times T * m. The wiki's table: no engineer 5 %,
/// then 25 % at level 0 up to 125 % at level 5 (20 % per level). Only the highest level counts.
/// </summary>
public static class DrillEngineer
{
    /// <summary>The multiplier with no engineer aboard.</summary>
    public const double NoEngineer = 0.05;

    /// <summary>The multiplier of an engineer of <paramref name="level"/> (0 to 5; above 5 takes level 5's), or <see cref="NoEngineer"/> for null.</summary>
    public static double Multiplier(int? level) =>
        level is not { } l ? NoEngineer : 0.25 + 0.20 * System.Math.Clamp(l, 0, 5);
}
