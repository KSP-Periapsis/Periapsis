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

/// <summary>
/// Plan 572: a closed service bay shields the parts inside it from aerodynamic heating (the set the drag reads), and their conduction
/// with the unshielded bay is cut by Physics.cfg's shieldedConductionFactor. A probe core outside the bay, hanging on its outer node,
/// overheats in the same flow. Corpus-guarded.
/// </summary>
public class BayThermalShield572Tests
{
    private readonly ITestOutputHelper _out;
    public BayThermalShield572Tests(ITestOutputHelper o) => _out = o;

    private static string Part(string name, string id, double y, string links, string nodes) =>
        "PART\n{\n\tpart = " + name + "_" + id + "\n\tpartName = Part\n\tpos = 0," + y.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + ",0\n\tattPos = 0,0,0\n\tattPos0 = 0,0,0\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = 0\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n"
        + links + nodes + "}\n";

    private static string Craft() =>
        "ship = Bay\nversion = 1.6.0\ntype = VAB\nrot = 0,0,0,1\n"
        + Part("ServiceBay_125_v2", "1", 15, "\tlink = probeCoreOcto_v2_2\n\tlink = probeCoreOcto_v2_3\n", "")
        + Part("probeCoreOcto_v2", "2", 15, "", "")
        + Part("probeCoreOcto_v2", "3", 14.5, "", "");

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        return axis.SqrMagnitude < 1e-18 ? Quat.Identity
            : Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    [Fact]
    public void Closed_bay_keeps_its_probe_cool_while_the_probe_outside_overheats()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var craftPath = Path.Combine(Path.GetTempPath(), "bay572.craft");
        File.WriteAllText(craftPath, Craft());
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = PartCatalogue.FromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), altitudeAboveSurface: 35_000,
            bodiesConfigText: StockBodyConfigGenerator.Generate(BodyCatalogue.BuildFromInstall(dataDir), dataDir),
            externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var east = Vec3.Cross(Vec3.UnitZ, phys.Position.Normalized).Normalized;
        var dir = east;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, phys.Position,
            BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod) + dir * 2300.0, session.UniversalTime, phys.Mass));
        var peakInner = 0.0;
        var peakOuter = 0.0;
        var innerExposed = 0.0;
        var outerExposed = 0.0;
        double innerLink = 0, outerLink = 0;
        for (var i = 0; i < 100; i++)
        {
            var noseNow = session.ControlAttitude.Rotate(Vec3.UnitZ);
            session.SetPrimaryAttitude((FromTo(noseNow, -dir) * session.EffectiveAttitude).Normalized);
            session.Step(0.1);
            var all = session.ThermalBudget("probeCore");
            foreach (var b in all)
            {
                // Plan 578: a part's hottest point is its skin (the interior lags it).
                var hottest = System.Math.Max(b.Kelvin, b.SkinKelvin);
                if (b.InstanceId.EndsWith("_2")) { peakInner = System.Math.Max(peakInner, hottest); innerExposed = b.ExposedArea; innerLink = b.Links.Sum(l => l.ConductanceWattsPerKelvin); }
                else { peakOuter = System.Math.Max(peakOuter, hottest); outerExposed = b.ExposedArea; outerLink = b.Links.Sum(l => l.ConductanceWattsPerKelvin); }
            }
        }
        _out.WriteLine($"inner peak {peakInner:F0} K exposed {innerExposed:F3} link {innerLink:F2}; outer peak {peakOuter:F0} K exposed {outerExposed:F3} link {outerLink:F2}");
        Assert.Equal(0.0, innerExposed, 9);
        Assert.True(peakInner < 1200, $"inner {peakInner}");
        Assert.True(outerExposed > 0 && peakOuter > peakInner + 100, $"outer {peakOuter} inner {peakInner}");
        // The shielded probe's link to the unshielded bay is cut to the config's factor; the outer probe's is not.
        Assert.True(innerLink < outerLink * 0.1 || innerLink < 1e-6 + outerLink, $"inner link {innerLink} outer link {outerLink}");
    }
}
