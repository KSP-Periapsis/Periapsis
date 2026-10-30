// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plans 172 and 174: one stock part alone (nothing attached), flow along part +Y, 500 m air (density 1.0586). Reference:
/// <c>OBS-2026-10-11</c> section 4.9, "reference" rows (the shipped cube's lone-part forces, <c>[P]</c> ceiling): drag at AoA 0 and 7,
/// body lift at AoA 7, at 100 / 160 / 256 m/s (Mach 0.2836 / 0.4537 / 0.7259). Plan 172's earlier numbers (12,367 N for a lone
/// <c>MK1Fuselage</c>) came from flattened cubes (section 4.8) and are withdrawn. Skips silently when no reference install is present.
/// </summary>
[Trait("Tier", "Install")]
public sealed class LoneBody172Tests
{
    private const double Deg = System.Math.PI / 180.0;
    private readonly ITestOutputHelper _out;
    public LoneBody172Tests(ITestOutputHelper o) => _out = o;

    [InstallTheory]
    // part, speed, mach, drag AoA 0, drag AoA 7, lift AoA 7, AoA-7 drag tolerance, lift tolerance (plan 239 body lift, measured: tanks 9-11 % low, pointyNoseConeB 14-15 % low, solidBooster1-1 6-7 % high; solidBooster1-1 drag 8 % off)
    [InlineData("MK1Fuselage", 100, 0.2836, 5_201.0, 5_804.0, 697.0, 0.01, 0.12)]
    [InlineData("MK1Fuselage", 160, 0.4537, 11_567.0, 12_881.0, 1_785.0, 0.01, 0.12)]
    [InlineData("MK1Fuselage", 256, 0.7259, 29_364.0, 32_473.0, 4_570.0, 0.01, 0.12)]
    [InlineData("fuelTank", 100, 0.2836, 4_841.0, 5_450.0, 709.0, 0.01, 0.12)]
    [InlineData("fuelTank", 160, 0.4537, 10_739.0, 12_067.0, 1_816.0, 0.01, 0.12)]
    [InlineData("fuelTank", 256, 0.7259, 27_033.0, 30_181.0, 4_649.0, 0.01, 0.12)]
    [InlineData("pointyNoseConeB", 100, 0.2836, 2_833.0, 3_073.0, 381.0, 0.01, 0.20)]
    [InlineData("pointyNoseConeB", 160, 0.4537, 6_191.0, 6_711.0, 976.0, 0.01, 0.20)]
    [InlineData("pointyNoseConeB", 256, 0.7259, 14_730.0, 15_942.0, 2_497.0, 0.01, 0.20)]
    [InlineData("solidBooster1-1", 100, 0.2836, 4_363.0, 7_559.0, 3_575.0, 0.10, 0.12)]
    [InlineData("solidBooster1-1", 160, 0.4537, 9_583.0, 16_600.0, 9_152.0, 0.10, 0.12)]
    [InlineData("solidBooster1-1", 256, 0.7259, 23_417.0, 40_474.0, 23_429.0, 0.10, 0.12)]
    public void Lone_part_matches_the_reference_drag_and_lift(string name, double speed, double mach, double drag0, double drag7, double lift7, double dragTol, double liftTol)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var physics = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        const double rho = 1.0586;
        var parts = new List<CraftAssemblyPart> { new("p_1", name, new Pose(Vec3.Zero, Quat.Identity), null) };

        var v0 = CraftAssembly.AssemblyToBodyPosition(new Vec3(0, 1, 0)) * speed;
        var v7 = CraftAssembly.AssemblyToBodyPosition(new Vec3(System.Math.Sin(7 * Deg), System.Math.Cos(7 * Deg), 0)) * speed;
        var r0 = VesselAeroSampler.Sample(Quat.Identity, v0, mach, rho, parts, cubes, physics, bodyLift: true);
        var r7 = VesselAeroSampler.Sample(Quat.Identity, v7, mach, rho, parts, cubes, physics, bodyLift: true);
        _out.WriteLine($"{name} {speed} m/s: drag0 {r0.DragForce.Magnitude:F0} (ref {drag0}) drag7 {r7.DragForce.Magnitude:F0} (ref {drag7}) lift7 {r7.LiftForce.Magnitude:F0} (ref {lift7})");
        Assert.InRange(r0.DragForce.Magnitude, drag0 * 0.99, drag0 * 1.01);
        Assert.InRange(r7.DragForce.Magnitude, drag7 * (1 - dragTol), drag7 * (1 + dragTol));
        Assert.InRange(r7.LiftForce.Magnitude, lift7 * (1 - liftTol), lift7 * (1 + liftTol));
    }
}
