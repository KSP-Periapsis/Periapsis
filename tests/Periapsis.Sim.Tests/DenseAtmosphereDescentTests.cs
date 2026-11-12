// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Geometry;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1623 (issue 8): a craft put on the veiled world "floated and never landed". The sim floored contact at the datum on every body with a height map (a sea), while
/// the heads drew water on the home body only, so on the veiled world's sea the craft floated over a drawn sea floor up to 1.5 km below it. One rule now says which bodies
/// have a sea, and the sim and the heads both read it.
/// </summary>
[Trait("Tier", "Install")]
public class DenseAtmosphereDescentTests
{
    private readonly ITestOutputHelper _output;
    public DenseAtmosphereDescentTests(ITestOutputHelper output) => _output = output;

    private static DemoFreePlaySession? PadSession()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        return FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", "Kerbal 1.craft"), Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session;
    }

    private static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds * 30); i++)
            s.StepFrame(1.0 / 30.0, 1);
    }

    /// <summary>Every body whose ground lies more than 2 m under the datum anywhere on a 2-degree grid is drawn with water exactly when the sim treats that ground as sea.</summary>
    [InstallFact]
    public void A_body_has_water_in_the_sim_exactly_when_the_heads_draw_it()
    {
        var s = PadSession();
        if (s == null)
            return;
        var sampler = s.ElevationSampler!;
        foreach (var body in s.DebugBodies())
        {
            if (!sampler.HasTerrain(body.Id))
                continue;
            int below = 0, n = 0;
            for (var la = -89; la <= 89; la += 2)
            {
                for (var lo = -180; lo < 180; lo += 2)
                {
                    n++;
                    if (SurfaceQuery.DrawnGroundRadius(body, sampler, la * System.Math.PI / 180, lo * System.Math.PI / 180) - body.EquatorialRadius!.Value < -2)
                        below++;
                }
            }
            var ocean = TerrainDisplayRule.OceanBodyIds.Contains(body.Id);
            _output.WriteLine($"body {body.Id}: below datum {below}/{n}, sea {ocean}, floors {sampler.FloorsContactAtDatum(body.Id)}");
            Assert.Equal(ocean, sampler.FloorsContactAtDatum(body.Id));
            // A sea the heads draw covers a real share of the body; a body without one has at most a stray basin.
            if (ocean)
                Assert.True(below > n / 10, $"body {body.Id}: {below}/{n} below the datum");
        }
        Assert.Contains(s.DebugBodies(), b => b.Name == "Eve" && TerrainDisplayRule.OceanBodyIds.Contains(b.Id));
    }

    /// <summary>The reported case: put on the veiled world's sea, the craft floats, splashed, at the water plane the head now draws.</summary>
    [InstallFact]
    public void A_craft_put_on_the_veiled_worlds_sea_floats_on_drawn_water()
    {
        var s = PadSession();
        if (s == null)
            return;
        Run(s, 1);
        var body = s.DebugBodies().First(b => b.Name == "Eve");
        Assert.True(s.DebugLandOnSurface(body.Id, 5, 5, out var m), m);
        Run(s, 20);
        var p = s.PrimaryPhysics!.Value;
        var altitude = p.Position.Magnitude - body.EquatorialRadius!.Value;
        _output.WriteLine($"alt={altitude:F2} splashed={s.IsSplashed} landed={s.IsLanded}");
        Assert.True(s.IsSplashed);
        Assert.False(s.IsCrashed);
        Assert.True(TerrainDisplayRule.OceanBodyIds.Contains(body.Id), "the head draws the water the craft floats on");
        Assert.InRange(altitude, -10.0, 5.0);
    }

    /// <summary>Let go at rest 2 km over the veiled world's land, the craft falls at its terminal speed and reaches the ground (it does not hang).</summary>
    [InstallFact]
    public void A_craft_let_go_over_the_veiled_world_comes_down()
    {
        var s = PadSession();
        if (s == null)
            return;
        Run(s, 1);
        var body = s.DebugBodies().First(b => b.Name == "Eve");
        Assert.True(s.DebugLandOnSurface(body.Id, -20, 100, out var m), m);
        var landed = s.PrimaryPhysics!.Value;
        var start = landed.Position + landed.Position.Normalized * 2000.0;
        s.SetPrimaryPhysics(new PhysicsState(body.Id, start, BodyFixedFrame.SurfaceVelocity(start, body.RotationPeriod), s.UniversalTime, landed.Mass));
        var seconds = 0;
        while (seconds < 120 && !s.IsLanded && !s.IsCrashed && !s.IsSplashed)
        {
            Run(s, 1);
            seconds++;
        }
        _output.WriteLine($"down after {seconds} s: landed={s.IsLanded} crashed={s.IsCrashed}");
        Assert.True(s.IsLanded || s.IsCrashed, $"still in the air after {seconds} s");
    }
}
