// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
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
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 576: a stack (Science Jr., Mk1 pod, service bay, heat shield at the bottom) re-entering retrograde, shield first. The parts in the
/// shield's wake must see little convective heating. Corpus-guarded; prints each part's peak exposed area and temperature fraction.
/// </summary>
public class StackWake576Tests
{
    private readonly ITestOutputHelper _out;
    public StackWake576Tests(ITestOutputHelper o) => _out = o;

    private static string Part(string name, string id, double y, string links) =>
        "PART\n{\n\tpart = " + name + "_" + id + "\n\tpartName = Part\n\tpos = 0," + y.ToString(CultureInfo.InvariantCulture)
        + ",0\n\tattPos = 0,0,0\n\tattPos0 = 0,0,0\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = 0\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n"
        + links + "}\n";

    private static string Craft() =>
        "ship = Stack\nversion = 1.6.0\ntype = VAB\nrot = 0,0,0,1\n"
        + Part("mk1pod_v2", "1", 15.027, "\tlink = science_module_2\n\tlink = ServiceBay_125_v2_3\n\tattN = top,science_module_2|0|0\n\tattN = bottom,ServiceBay_125_v2_3|0|0\n")
        + Part("science_module", "2", 16.079, "\tattN = bottom,mk1pod_v2_1|0|0\n")
        + Part("ServiceBay_125_v2", "3", 14.322, "\tlink = HeatShield1_4\n\tattN = top,mk1pod_v2_1|0|0\n\tattN = bottom,HeatShield1_4|0|0\n")
        + Part("HeatShield1", "4", 14.0, "\tattN = top,ServiceBay_125_v2_3|0|0\n");

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        return axis.SqrMagnitude < 1e-18 ? Quat.Identity
            : Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(10.0)]
    [InlineData(25.0)]
    public void Stack_deorbit_retrograde_peak_fractions(double aoaDeg)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var craftPath = Path.Combine(Path.GetTempPath(), "stack576.craft");
        File.WriteAllText(craftPath, Craft());
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = PartCatalogue.FromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), altitudeAboveSurface: 80_000,
            bodiesConfigText: StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir),
            externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        var east = Vec3.Cross(Vec3.UnitZ, phys.Position.Normalized).Normalized;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, phys.Position, east * 2235.0, session.UniversalTime, phys.Mass));
        var peak = new Dictionary<string, double>();
        var limit = new Dictionary<string, double>();
        var exposedAtPeak = new Dictionary<string, double>();
        var t = 0.0;
        for (var i = 0; i < 30000 && t < 1500; i++)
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
            if (i % 10 != 0) continue;
            foreach (var x in session.ThermalBudget(""))
            {
                if (x.Kelvin > peak.GetValueOrDefault(x.InstanceId))
                {
                    peak[x.InstanceId] = x.Kelvin;
                    exposedAtPeak[x.InstanceId] = x.ExposedArea;
                }
                limit[x.InstanceId] = x.LimitKelvin;
            }
        }
        _out.WriteLine($"stack aoa {aoaDeg}: t {t:F0} s");
        foreach (var k in peak.Keys)
            _out.WriteLine($"  {k}: exposed at peak {exposedAtPeak[k]:F3} m2, peak {peak[k]:F0} K / limit {limit[k]:F0} K = {peak[k] / limit[k]:F3}");
        // Before plan 576: the science module reached 0.88 (axial), 0.91 (10 deg) and 0.99 (25 deg) of its limit; it sits in the shield's wake.
        var science = peak["science_module_2"] / limit["science_module_2"];
        Assert.True(science < (aoaDeg < 20 ? 0.6 : 0.8), $"science module at {aoaDeg} deg: {science:F3}");
    }
}
