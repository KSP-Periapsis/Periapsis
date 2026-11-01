// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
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

/// <summary>Plan 890: a lone KV-2 capsule de-orbiting from 80 km circular (periapsis about 30 km), base into the flow, spends its own ablator.</summary>
[Trait("Tier", "Install")]
[Trait("Tier", "Slow")]
public class CapsuleAblator890Tests
{
    private readonly ITestOutputHelper _out;
    public CapsuleAblator890Tests(ITestOutputHelper o) => _out = o;

    private const string CraftText =
        "ship = Pea\nversion = 1.6.0\ntype = VAB\nrot = 0,0,0,1\n"
        + "PART\n{\n\tpart = kv2Pod_100\n\tpartName = Part\n\tpos = 0,15,0\n\tattPos = 0,0,0\n\tattPos0 = 0,15,0\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = 0\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n\tMODULE\n\t{\n\t\tname = ModuleCommand\n\t\tisEnabled = True\n\t}\n}\n";

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        if (axis.SqrMagnitude < 1e-18)
            return Quat.Identity;
        return Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    [InstallFact]
    public void Kv2_deorbit_spends_its_ablator()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var craftPath = Path.Combine(Path.GetTempPath(), "pea890.craft");
        File.WriteAllText(craftPath, CraftText);
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), altitudeAboveSurface: 80_000,
            bodiesConfigText: InstallCache.StockBodiesText(Path.Combine(root, "KSP_x64_Data")), externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        var up = phys.Position.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, up).Normalized;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, phys.Position, east * 2235.0, session.UniversalTime, phys.Mass));
        double peakSkin = 0, peak = 0, limit = 0, minFraction = 1, maxUnits = 0;
        var t = 0.0;
        for (var i = 0; i < 30000 && t < 1500; i++)
        {
            if (session.TryPrimaryPhys(out var p, out var b))
            {
                var vAtm = p.Velocity - BodyFixedFrame.SurfaceVelocity(p.Position, b.RotationPeriod);
                if (vAtm.SqrMagnitude > 1)
                {
                    var noseNow = session.ControlAttitude.Rotate(Vec3.UnitZ);
                    session.SetPrimaryAttitude((FromTo(noseNow, -vAtm) * session.EffectiveAttitude).Normalized);
                }
                if (p.Position.Magnitude - (b.EquatorialRadius ?? 600000) < 1000)
                    break;
            }
            session.Step(0.1);
            t += 0.1;
            if (session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].PartSkinTemperatures is { } skins && skins.Count > 0)
                peakSkin = System.Math.Max(peakSkin, skins.Values.Max());
            foreach (var r in session.ThermalReadouts)
            {
                peak = System.Math.Max(peak, r.Kelvin);
                limit = r.LimitKelvin;
                if (r.HasAblator)
                {
                    maxUnits = r.AblatorMaxUnits;
                    minFraction = System.Math.Min(minFraction, r.AblatorFraction);
                }
            }
        }
        _out.WriteLine($"t {t:F0} s, peak {peak:F0} K of {limit:F0}, peak skin {peakSkin:F0} K, ablator max {maxUnits} units, lowest fraction {minFraction:F3}");
        Assert.Equal(20, maxUnits, 6);
        // Before plan 890 the capsule's 1.5 t interior (375 K at most) never reached the 500 K threshold, so the fraction stayed exactly 1; the skin reaches about 890 K and the
        // loss at that temperature is small (rate 0.1 exp(-7500 / T) of the full load per second), a few hundredths of a percent.
        Assert.True(peakSkin > 700, $"the skin only reached {peakSkin:F0} K");
        Assert.True(minFraction < 1.0 - 1e-4, $"the ablator never dropped (lowest fraction {minFraction:F5}, skin peak {peakSkin:F0} K)");
    }
}
