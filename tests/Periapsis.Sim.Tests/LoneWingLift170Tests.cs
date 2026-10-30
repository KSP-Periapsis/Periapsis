// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 170: one stock <c>deltaWing</c> alone, 160 m/s, AoA 7 deg, 500 m air (density 1.0588, Mach 0.4538), surface force only.
/// Reference (OBS-2026-10-11-wing-lift-reconstruction.md, <c>[P]</c> ceiling): lift 87,479 N, drag 11,852 N.
/// Skips silently when no reference install is present.
/// </summary>
[Trait("Tier", "Install")]
public sealed class LoneWingLift170Tests
{
    private readonly ITestOutputHelper _out;
    public LoneWingLift170Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Lone_delta_wing_matches_the_reference_lift_and_drag()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = Path.Combine(root, "GameData", "Squad", "Parts");
        var physicsPath = Path.Combine(root, "Physics.cfg");
        if (!Directory.Exists(partsPath) || !File.Exists(physicsPath)) { _out.WriteLine("no parts/Physics.cfg"); return; }

        var (catalogue, _) = InstallCache.PartCatalogueFrom(partsPath);
        var entry = LiftingSurfaceData.Build(catalogue.Parts).Entries.First(e => e.PartName == "deltaWing");
        var physics = PhysicsConfig.ParseFile(physicsPath);
        var set = physics.LiftingSurfaceCurves[entry.CurveSetName];

        var s = LiftingSurfaceSampler.Sample(set, 7 * System.Math.PI / 180.0, 160, 0.4538, 1.0588, entry.Area, physics);
        _out.WriteLine($"area {entry.Area} Cl {s.LiftCoefficient} Cd {s.DragCoefficient} q {s.DynamicPressure} lift {s.Lift} drag {s.InducedDrag}");

        // Plan 171: the surface force is a normal force: flow-lift L cos a, drag L sin a + curve drag.
        var v = new Periapsis.Sim.Math.Vec3(1, 0, 0);
        var f = LiftingSurfaceSampler.Force(s, v, new Periapsis.Sim.Math.Vec3(0, 1, 0));
        var lift = f.Y;
        var drag = -f.X;
        _out.WriteLine($"flow lift {lift} flow drag {drag}");
        Assert.InRange(lift, 87_479 * 0.95, 87_479 * 1.05);
        Assert.InRange(drag, 11_852 * 0.95, 11_852 * 1.05);
    }
}
