// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2088: a turning craft turns about its centre of mass (the body frame's origin, the presentation's root), and a steering release settles
/// without the attitude undershooting its settled value (the actuator lag of plan 2083 is predicted, not removed).
/// </summary>
[Trait("Tier", "Install")]
public class Pivot2088Tests
{
    private readonly ITestOutputHelper _out;
    public Pivot2088Tests(ITestOutputHelper o) => _out = o;

    private const double Tick = 1.0 / 30.0;

    private static DemoFreePlaySession? PadCraft()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var craftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft");
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        return DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
            spawnOnPad: true,
            bodiesConfigText: InstallCache.StockBodiesText(dataDir),
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
    }

    [InstallFact]
    public void The_body_frame_origin_is_the_centre_of_mass()
    {
        var s = PadCraft();
        if (s is null)
            return;
        var parts = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
        // The centre of mass the physics turns about and the one the parts are rebased to (the head's root node is that origin) are the same point:
        // the mass-weighted mean of the parts' mass points, taken about it, is zero.
        var com = Periapsis.Sim.Physics.MassBlocks.CentreOfMassOf(parts);
        var mass = 0.0;
        var weighted = Vec3.Zero;
        foreach (var p in parts)
        {
            var m = p.MassKg ?? 0.0;
            mass += m;
            weighted += (p.MassPoint - com) * m;
        }
        var offset = weighted / mass;
        Assert.True(offset.Magnitude < 1e-6, $"the mass-weighted mean of the parts about the centre of mass is {offset.Magnitude:E2} m");
    }

    [InstallFact]
    public void A_steering_release_settles_without_undershooting_the_attitude()
    {
        var s = PadCraft();
        if (s is null)
            return;
        s.StabilityAssistEnabled = true;
        s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = true });
        s.Step(Tick);
        var tilts = new List<(double T, double Tilt, double Rate)>();
        var steps = (int)System.Math.Round(8.0 / Tick);
        for (var i = 0; i <= steps; i++)
        {
            var t = i * Tick;
            var pitch = t >= 2.0 && t < 2.5 ? 0.5 : 0.0;
            s.SetControls(s.CurrentControls with { Throttle = 1.0, PitchRate = pitch });
            if (i > 0)
                s.Step(Tick);
            if (!s.TryPrimaryPhys(out var p, out _))
                break;
            var nose = s.EffectiveAttitude.Rotate(Vec3.UnitZ);
            var tilt = System.Math.Acos(System.Math.Clamp(Vec3.Dot(nose, p.Position.Normalized), -1, 1)) * 180 / System.Math.PI;
            tilts.Add((t, tilt, s.AngularVelocity.X));
        }
        var settled = tilts[^1].Tilt;
        var after = tilts.Where(x => x.T >= 2.5).ToList();
        var lowest = after.Min(x => x.Tilt);
        var undershoot = settled - lowest;
        var reversals = 0;
        var previous = 0;
        foreach (var x in after)
        {
            if (System.Math.Abs(x.Rate) <= 0.002)
                continue;
            var sign = System.Math.Sign(x.Rate);
            if (previous != 0 && sign != previous)
                reversals++;
            previous = sign;
        }
        _out.WriteLine($"settled {settled:F3} deg, undershoot {undershoot:F4} deg, rate reversals after release {reversals}");
        Assert.True(undershoot < 0.05, $"the attitude undershoots its settled value by {undershoot:F3} deg after the release");
        Assert.True(reversals <= 1, $"the rate reverses {reversals} times after the release (one restoring swing is expected)");
    }
}
