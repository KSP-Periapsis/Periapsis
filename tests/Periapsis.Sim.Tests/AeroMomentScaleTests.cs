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
/// The scale of the aerodynamic moment on the player's craft, from the REAL install drag cubes
/// (plan 027 Block 2). Skips silently when no reference install is present.
/// <para>
/// This exists because an ascent log showed the craft behaving as though a <b>7,046 N.m</b>
/// aerodynamic pitch moment were acting at 158 m/s and 9 degrees angle of attack — enough to
/// saturate its entire 6,923 N.m of control authority and tumble it. Sampling the same craft, speed,
/// density and angle of attack directly gives about <b>300 N.m</b>: a factor of twenty-three
/// smaller. So whatever pitches that craft over, <i>it is not this</i>, and pinning the figure here
/// stops the aero sampler being blamed for it again.
/// </para>
/// </summary>
[Trait("Tier", "Install")]
public sealed class AeroMomentScaleTests
{
    private readonly ITestOutputHelper _out;
    public AeroMomentScaleTests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Real_drag_cubes_for_the_players_craft()
    {
        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory;
        string? root = null;
        foreach (var c in new[] { dataDir, Path.GetDirectoryName(dataDir) })
            if (!string.IsNullOrEmpty(c) && File.Exists(Path.Combine(c, "PartDatabase.cfg")))
                { root = c; break; }
        if (root == null) { _out.WriteLine("no install"); return; }

        var cubes = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
        var byName = VesselAeroSampler.ResolveByPartName(cubes);
        var physics = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));

        foreach (var n in new[] { "mk1pod_v2", "fuelTankSmall", "liquidEngine2_v2" })
            _out.WriteLine($"cube for {n}: {(byName.ContainsKey(n) ? "FOUND" : "MISSING")}");

        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "mk1pod_v2", new Pose(new Vec3(0, 0, 0.983), Quat.Identity), MassKg: 800.0),
            new CraftAssemblyPart("tank_1", "fuelTankSmall", new Pose(new Vec3(0, 0, 0.023), Quat.Identity), MassKg: 562.5),
            new CraftAssemblyPart("eng_1", "liquidEngine2_v2", new Pose(new Vec3(0, 0, -0.533), Quat.Identity), MassKg: 1500.0),
        };

        _out.WriteLine("");
        _out.WriteLine($"{"v",6} {"aoa",5} {"drag N",9} {"lift N",9} {"|torque|",9} {"armM",7}  (weight 28081 N)");
        foreach (var v in new[] { 100.0, 158.0 })
        foreach (var aoaDeg in new[] { 1.0, 5.0, 9.0 })
        {
            var a = aoaDeg * System.Math.PI / 180.0;
            var vel = new Vec3(0, v * System.Math.Sin(a), v * System.Math.Cos(a));
            var r = VesselAeroSampler.Sample(Quat.Identity, vel, 0.44, 1.0, parts, byName, physics);
            var arm = r.NetForce.SqrMagnitude > 0
                ? Vec3.Cross(r.NetForce, r.NetTorque).Magnitude / r.NetForce.SqrMagnitude : 0;
            _out.WriteLine($"{v,6:F0} {aoaDeg,5:F0} {r.DragForce.Magnitude,9:F0} {r.LiftForce.Magnitude,9:F0} {r.NetTorque.Magnitude,9:F0} {arm,7:F3}  drag-only torque {r.DragTorque.Magnitude:F0}");

            // The drag moment is still HUNDREDS of N.m (measured 22-463), not thousands: bound 1,500, as before.
            Assert.True(
                r.DragTorque.Magnitude < 1_500,
                $"aero drag moment at {v:F0} m/s and {aoaDeg:F0} deg AoA came out {r.DragTorque.Magnitude:F0} N.m.");

            // Plan 120 split this bound. With body lift on (at x 18), the pod and the engine lifted off the CoM: the
            // net moment was 347-4,306 N.m against 22-463 without. Body lift ships off (VesselAeroSampler.
            // BodyLiftEnabled), so today the net moment equals the drag moment again. The bound that matters is the
            // craft's 6,923 N.m of control authority: a moment above it would make an ascent unflyable.
            Assert.True(
                r.NetTorque.Magnitude < 6_923,
                $"aero pitch moment at {v:F0} m/s and {aoaDeg:F0} deg AoA came out " +
                $"{r.NetTorque.Magnitude:F0} N.m, above the craft's 6,923 N.m of control authority.");

            // And the centre of pressure sits essentially on the centre of mass for this stack.
            Assert.True(
                arm <= AeroFixture.AirframeHalfExtentMetres,
                $"centre of pressure {arm:F3} m from the CoM, outside the airframe.");
        }
    }
}
