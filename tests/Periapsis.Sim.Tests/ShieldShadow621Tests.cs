// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Thermal;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 621: a tiny reaction wheel on top of a pod, heat shield below, re-entering shield first at 2,500 m/s from 40 km, must not glow;
/// the same pod flown sideways does heat. Corpus-guarded.
/// </summary>
public class ShieldShadow621Tests
{
    private readonly ITestOutputHelper _out;
    public ShieldShadow621Tests(ITestOutputHelper o) => _out = o;

    private static string Part(string name, string id, double y, string links) =>
        "PART\n{\n\tpart = " + name + "_" + id + "\n\tpartName = Part\n\tpos = 0," + y.ToString(CultureInfo.InvariantCulture)
        + ",0\n\tattPos = 0,0,0\n\tattPos0 = 0,0,0\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = 0\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n"
        + links + "}\n";

    private static string Craft() =>
        "ship = Wheel\nversion = 1.6.0\ntype = VAB\nrot = 0,0,0,1\n"
        + Part("mk1pod_v2", "1", 14.9, "\tlink = sasModule_2\n\tlink = HeatShield1_3\n\tattN = top,sasModule_2|0|0\n\tattN = bottom,HeatShield1_3|0|0\n")
        + Part("sasModule", "2", 15.5, "\tattN = bottom,mk1pod_v2_1|0|0\n")
        + Part("HeatShield1", "3", 14.0, "\tattN = top,mk1pod_v2_1|0|0\n");

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        return axis.SqrMagnitude < 1e-18 ? Quat.Identity
            : Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    private (double wheelFrac, double podFrac, double wheelArea) Run(double aoaDeg)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot!;
        var craftPath = Path.Combine(Path.GetTempPath(), "wheel621.craft");
        File.WriteAllText(craftPath, Craft());
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = PartCatalogue.FromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), altitudeAboveSurface: 40_000,
            bodiesConfigText: StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir),
            externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        var east = Vec3.Cross(Vec3.UnitZ, phys.Position.Normalized).Normalized;
        var down = phys.Position.Normalized * -1.0;
        // 2,500 m/s, about 20 degrees below the horizon.
        var v0 = (east * System.Math.Cos(0.35) + down * System.Math.Sin(0.35)) * 2500.0;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, phys.Position, v0, session.UniversalTime, phys.Mass));
        double wheelPeak = 0, podPeak = 0, wheelLimit = 1, podLimit = 1, wheelArea = 0;
        var t = 0.0;
        for (var i = 0; i < 4000 && t < 120; i++)
        {
            if (session.TryPrimaryPhys(out var p, out var b))
            {
                var vAtm = p.Velocity - BodyFixedFrame.SurfaceVelocity(p.Position, b.RotationPeriod);
                if (vAtm.SqrMagnitude > 1)
                {
                    var noseNow = session.ControlAttitude.Rotate(Vec3.UnitZ);
                    var want = -vAtm;
                    if (aoaDeg > 0)
                        want = Quat.FromAxisAngle(Vec3.Cross(want, Vec3.UnitZ).Normalized, aoaDeg * System.Math.PI / 180.0).Rotate(want);
                    session.SetPrimaryAttitude((FromTo(noseNow, want) * session.EffectiveAttitude).Normalized);
                }
                if (p.Position.Magnitude - (b.EquatorialRadius ?? 600000) < 1000) break;
            }
            session.Step(0.1);
            t += 0.1;
            if (i % 5 != 0) continue;
            foreach (var x in session.ThermalBudget(""))
            {
                // For a two-node part the skin is what glows; compare the hotter of skin and interior to the skin limit.
                if (x.InstanceId == "sasModule_2")
                {
                    var f = (x.SkinKelvin > 0 ? x.SkinKelvin : x.Kelvin) / (x.SkinKelvin > 0 ? x.SkinLimitKelvin : x.LimitKelvin);
                    if (f > wheelPeak / wheelLimit) { wheelPeak = f; wheelLimit = 1; wheelArea = x.ExposedArea; }
                }
                else if (x.InstanceId == "mk1pod_v2_1")
                {
                    var f = (x.SkinKelvin > 0 ? x.SkinKelvin : x.Kelvin) / (x.SkinKelvin > 0 ? x.SkinLimitKelvin : x.LimitKelvin);
                    if (f > podPeak) podPeak = f;
                }
            }
        }
        _out.WriteLine($"aoa {aoaDeg}: t {t:F0} s, wheel peak skin fraction {wheelPeak:F3} (exposed at peak {wheelArea:F4} m2), pod {podPeak:F3}");
        return (wheelPeak, podPeak, wheelArea);
    }

    [Fact]
    public void Reaction_wheel_behind_the_shield_stays_cool_and_the_same_craft_sideways_heats()
    {
        if (Periapsis.Data.Tests.KspCorpus.InstallRoot == null) { _out.WriteLine("no install"); return; }
        var axial = Run(0.0);
        var side = Run(80.0);
        Assert.True(axial.wheelFrac < 0.5, $"wheel behind the shield {axial.wheelFrac:F3}");
        Assert.True(side.wheelFrac > axial.wheelFrac * 1.5, $"sideways {side.wheelFrac:F3} vs axial {axial.wheelFrac:F3}");
    }
}
