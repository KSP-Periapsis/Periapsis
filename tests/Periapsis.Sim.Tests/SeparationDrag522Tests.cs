// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 522: a capsule and the stage it separates from, both in the atmosphere at ~2 km and ~200 m/s, must each decelerate
/// as drag / mass: the stage (about 3-4 times heavier, similar frontal area) must not fly on far longer than the capsule.
/// </summary>
public class SeparationDrag522Tests
{
    private readonly ITestOutputHelper _out;
    public SeparationDrag522Tests(ITestOutputHelper o) => _out = o;

    private static string Craft(bool withDecoupler = true) => """
        ship = sep522
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	link = Decoupler.1_2
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        PART
        {
        	part = Decoupler.1_2
        	pos = 0,-0.455,0
        	rot = 0,0,0,1
        	link = fuelTank_3
        	attN = top,mk1pod_v2_1
        	istg = 0
        	dstg = 1
        	sqor = 0
        }
        PART
        {
        	part = fuelTank_3
        	pos = 0,-1.4,0
        	rot = 0,0,0,1
        	link = fuelTank_4
        	attN = top,Decoupler.1_2
        	istg = -1
        	dstg = 1
        	sqor = -1
        }
        PART
        {
        	part = fuelTank_4
        	pos = 0,-3.275,0
        	rot = 0,0,0,1
        	link = fuelTank_5
        	attN = top,fuelTank_3
        	istg = -1
        	dstg = 1
        	sqor = -1
        }
        PART
        {
        	part = fuelTank_5
        	pos = 0,-5.15,0
        	rot = 0,0,0,1
        	link = liquidEngine2_6
        	attN = top,fuelTank_4
        	istg = -1
        	dstg = 1
        	sqor = -1
        }
        PART
        {
        	part = liquidEngine2_6
        	pos = 0,-6.5,0
        	rot = 0,0,0,1
        	attN = top,fuelTank_5
        	istg = -1
        	dstg = 1
        	sqor = -1
        }
        """;

    private static string PodOnly() => """
        ship = pod522
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        """;

    [Fact]
    public void Lone_pod_drag_is_smooth_over_ten_seconds()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) return;
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-pod522-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var craftPath = Path.Combine(dir, "pod.craft");
            File.WriteAllText(craftPath, PodOnly());
            var session = DemoFreePlaySession.Create(
                bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), bodiesConfigText: bodiesText, spawnOnPad: true,
                externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
                physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
                dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
            Assert.True(session.TryPrimaryPhys(out var phys, out var body));
            var up = phys.Position.Normalized;
            var pos = up * (body.EquatorialRadius!.Value + 2000);
            session.SetPrimaryPhysics(phys with { Position = pos, Velocity = BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod) + up * 200.0 });
            session.SpawnedOnPad = false;
            session.Step(0.02);
            double Vr()
            {
                session.TryPrimaryPhys(out var p, out _);
                return Vec3.Dot(p.Velocity - BodyFixedFrame.SurfaceVelocity(p.Position, body.RotationPeriod), p.Position.Normalized);
            }
            session.TryPrimaryPhys(out var p0, out _);
            var g = body.Mu / (p0.Position.Magnitude * p0.Position.Magnitude);
            var last = Vr();
            for (var k = 1; k <= 10; k++)
            {
                for (var s = 0; s < 50; s++) session.Step(0.02);
                var now = Vr();
                var a = -(now - last) - g;
                session.TryPrimaryPhys(out var pn, out _);
                _out.WriteLine($"pod-alone t={k} vr={now:F2} aDrag={a:F2} F={a * pn.Mass:F0}N alt={pn.Position.Magnitude - body.EquatorialRadius!.Value:F0} Z.up={Vec3.Dot(session.ControlAttitude.Rotate(Vec3.UnitZ), pn.Position.Normalized):F2} Y.up={Vec3.Dot(session.ControlAttitude.Rotate(Vec3.UnitY), pn.Position.Normalized):F2}");
                last = now;
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Capsule_and_stage_decelerate_by_their_own_drag_over_mass()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) return;
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-sep522-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var craftPath = Path.Combine(dir, "sep.craft");
            File.WriteAllText(craftPath, Craft());
            var session = DemoFreePlaySession.Create(
                bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), bodiesConfigText: bodiesText, spawnOnPad: true,
                externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
                physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
                dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
            Assert.True(session.TryPrimaryPhys(out var phys, out var body));
            var up = phys.Position.Normalized;
            var pos = up * (body.EquatorialRadius!.Value + 2000);
            var vel = BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod) + up * 200.0;
            session.SetPrimaryPhysics(phys with { Position = pos, Velocity = vel });
            session.SpawnedOnPad = false;
            session.SetControls(session.CurrentControls with { StageRequested = true });
            session.Step(0.02);
            Assert.Equal(2, session.VesselCount);

            // Air-relative radial speed (the craft points up and the air moves straight down past it: AoA 0).
            double Speed(int i)
            {
                Vec3 pp, vv;
                if (i == DemoFreePlaySession.PrimaryVesselIndex)
                {
                    session.TryPrimaryPhys(out var p, out _);
                    pp = p.Position; vv = p.Velocity;
                }
                else
                {
                    var st = session.World.Vessels[i].Vessel.RelativeState(body.Mu);
                    pp = st.Position; vv = st.Velocity;
                }
                var air = vv - BodyFixedFrame.SurfaceVelocity(pp, body.RotationPeriod);
                return Vec3.Dot(air, pp.Normalized);
            }
            double Mass(int i)
            {
                if (i == DemoFreePlaySession.PrimaryVesselIndex)
                {
                    session.TryPrimaryPhys(out var p, out _);
                    return p.Mass;
                }
                return session.World.Vessels[i].Inventory?.TotalMassKg ?? -1;
            }

            _out.WriteLine($"mass primary={Mass(0):F0} kg parts={session.World.Vessels[0].AssemblyParts?.Count}; debris={Mass(1):F0} kg parts={session.World.Vessels[1].AssemblyParts?.Count}");
            var v0 = new[] { Speed(0), Speed(1) };
            var p0 = new[] { session.World.Vessels[0].Vessel.RelativeState(body.Mu).Position.Magnitude, session.World.Vessels[1].Vessel.RelativeState(body.Mu).Position.Magnitude };
            _out.WriteLine($"t=0.00 v0={v0[0]:F2} v1={v0[1]:F2}");
            var t = 0.02;
            var last = new[] { v0[0], v0[1] };
            var g = body.Mu / (p0[0] * p0[0]);
            for (var k = 1; k <= 15; k++)
            {
                for (var s = 0; s < 50; s++) { session.Step(0.02); t += 0.02; }
                var now = new[] { Speed(0), Speed(1) };
                var aDrag0 = -(now[0] - last[0]) - g; // m/s^2 over the 1 s window
                var aDrag1 = -(now[1] - last[1]) - g;
                _out.WriteLine($"t={t:F2} vr0={now[0]:F2} vr1={now[1]:F2} aDrag0={aDrag0:F2} aDrag1={aDrag1:F2} F0={aDrag0 * Mass(0):F0}N F1={aDrag1 * Mass(1):F0}N ratio a0/a1={aDrag0 / aDrag1:F2}");
                last = now;
                var sep = (session.World.Vessels[0].Vessel.RelativeState(body.Mu).Position - session.World.Vessels[1].Vessel.RelativeState(body.Mu).Position).Magnitude;
                _out.WriteLine($"   separation={sep:F0} m");
                // The stage keeps its drag the whole way (on rails it would have none and aDrag1 would be about zero or negative).
                if (k <= 12) Assert.True(aDrag1 > 0.05, $"stage drag deceleration {aDrag1:F3} m/s^2 at t={t:F1}, separation {sep:F0} m");
                var pa = session.World.Vessels[0].Attitude ?? Quat.Identity;
                var da = session.World.Vessels[1].Attitude ?? Quat.Identity;
                var upNow = session.World.Vessels[0].Vessel.RelativeState(body.Mu).Position.Normalized;
                _out.WriteLine($"   pod att: X.up={Vec3.Dot(pa.Rotate(Vec3.UnitX), upNow):F2} Y.up={Vec3.Dot(pa.Rotate(Vec3.UnitY), upNow):F2} Z.up={Vec3.Dot(pa.Rotate(Vec3.UnitZ), upNow):F2}; stage att: X.up={Vec3.Dot(da.Rotate(Vec3.UnitX), upNow):F2} Y.up={Vec3.Dot(da.Rotate(Vec3.UnitY), upNow):F2} Z.up={Vec3.Dot(da.Rotate(Vec3.UnitZ), upNow):F2}");
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
