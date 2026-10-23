// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using System.Text;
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

/// <summary>Plan 572: a lone Mk1 pod (with and without a heat shield) de-orbiting from 80 km circular, periapsis ~30 km: peak temperature per part as a fraction of its limit. Corpus-guarded measurement.</summary>
public class PodReentry572Tests
{
    private readonly ITestOutputHelper _out;
    public PodReentry572Tests(ITestOutputHelper o) => _out = o;

    private static string CraftText(bool shield)
    {
        var sb = new StringBuilder();
        sb.Append("ship = Pod\nversion = 1.6.0\ntype = VAB\nrot = 0,0,0,1\n");
        sb.Append("PART\n{\n\tpart = mk1pod.v2_100\n\tpartName = Part\n\tpos = 0,15,0\n\tattPos = 0,0,0\n\tattPos0 = 0,15,0\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = 0\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n");
        if (shield) sb.Append("\tlink = HeatShield1_200\n\tattN = bottom,HeatShield1_200_0|-0.4050379|0\n");
        sb.Append("\tMODULE\n\t{\n\t\tname = ModuleCommand\n\t\tisEnabled = True\n\t}\n}\n");
        if (shield)
            sb.Append("PART\n{\n\tpart = HeatShield1_200\n\tpartName = Part\n\tpos = 0,14.595,0\n\tattPos = 0,0,0\n\tattPos0 = 0,-0.405,0\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = 0\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n\tattN = top,mk1pod.v2_100_0|0.022|0\n}\n");
        return sb.ToString();
    }

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        if (axis.SqrMagnitude < 1e-18)
            return Quat.Identity;
        return Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pod_deorbit_from_80km_peak_fractions(bool shield)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var craftPath = Path.Combine(Path.GetTempPath(), "pod572-" + (shield ? "shield" : "bare") + ".craft");
        File.WriteAllText(craftPath, CraftText(shield));
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        var physicsCfg = Path.Combine(root, "Physics.cfg");
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var (catalogue, _) = PartCatalogue.FromDirectory(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), altitudeAboveSurface: 80_000,
            bodiesConfigText: bodiesText, externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: densities, physicsConfig: PhysicsConfig.ParseFile(physicsCfg),
            dragCubes: DragCubeSet.ParseFile(partDatabase));
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var up = phys.Position.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, up).Normalized;
        var velocity = east * 2235.0;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, phys.Position, velocity, session.UniversalTime, phys.Mass));
        var peak = new System.Collections.Generic.Dictionary<string, double>();
        var limit = new System.Collections.Generic.Dictionary<string, double>();
        var t = 0.0;
        for (var i = 0; i < 30000 && t < 1500; i++)
        {
            // Heat shield (bottom, craft -Y = body -Z) into the flow: nose away from the airflow.
            if (session.TryPrimaryPhys(out var p, out var b))
            {
                var vAtm = p.Velocity - BodyFixedFrame.SurfaceVelocity(p.Position, b.RotationPeriod);
                if (vAtm.SqrMagnitude > 1)
                {
                    var noseNow = session.ControlAttitude.Rotate(Vec3.UnitZ);
                    session.SetPrimaryAttitude((FromTo(noseNow, -vAtm) * session.EffectiveAttitude).Normalized);
                }
                if (p.Position.Magnitude - (b.EquatorialRadius ?? 600000) < 1000) break;
            }
            session.Step(0.1);
            t += 0.1;
            if (i % 10 != 0) continue;
            foreach (var x in session.ThermalBudget(""))
            {
                peak[x.PartName] = System.Math.Max(peak.GetValueOrDefault(x.PartName), x.Kelvin);
                limit[x.PartName] = x.LimitKelvin;
            }
        }
        session.TryPrimaryPhys(out var end, out var eb);
        _out.WriteLine($"shield={shield}: t {t:F0} s, end altitude {end.Position.Magnitude - (eb.EquatorialRadius ?? 600000):F0} m");
        foreach (var k in peak.Keys)
            _out.WriteLine($"  {k}: peak {peak[k]:F0} K / limit {limit[k]:F0} K = {peak[k] / limit[k]:F3}");
    }
}
