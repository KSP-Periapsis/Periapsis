// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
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
/// Plan 578: the lone capsule (a Mk1 pod with a single chute, 0.94 t) entering from an 80 x 30 km equatorial orbit at apoapsis with the
/// chute end leeward, against <c>OBS-2026-10-23-capsule-reentry</c> (a reconstruction reading: every comparison here is [P] at most).
/// Corpus-guarded; the asserts are the owner's 10 % rule on the targets the data allows.
/// </summary>
[Trait("Tier", "Install")]
public class ReentryHeatingFit578Tests
{
    private readonly ITestOutputHelper _out;
    public ReentryHeatingFit578Tests(ITestOutputHelper o) => _out = o;

    private const string CraftText = """
        ship = Capsule
        version = 1.6.0
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod.v2_100
        	partName = Part
        	pos = 0,15,0
        	attPos = 0,0,0
        	attPos0 = 0,15,0
        	rot = 0,0,0,1
        	attRot = 0,0,0,1
        	attRot0 = 0,0,0,1
        	mir = 1,1,1
        	symMethod = Radial
        	istg = 0
        	resPri = 0
        	dstg = 0
        	sidx = -1
        	sqor = -1
        	sepI = -1
        	attm = 0
        	modCost = 0
        	modMass = 0
        	modSize = 0,0,0
        	link = parachuteSingle_200
        	attN = top,parachuteSingle_200_0|0.0|0
        	MODULE
        	{
        		name = ModuleCommand
        		isEnabled = True
        	}
        }
        PART
        {
        	part = parachuteSingle_200
        	partName = Part
        	pos = 0,15.2,0
        	attPos = 0,0,0
        	attPos0 = 0,0.2,0
        	rot = 0,0,0,1
        	attRot = 0,0,0,1
        	attRot0 = 0,0,0,1
        	mir = 1,1,1
        	symMethod = Radial
        	istg = 1
        	resPri = 0
        	dstg = 0
        	sidx = -1
        	sqor = -1
        	sepI = -1
        	attm = 0
        	modCost = 0
        	modMass = 0
        	modSize = 0,0,0
        	attN = bottom,mk1pod.v2_100_0|0.0|0
        }
        """;

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        if (axis.SqrMagnitude < 1e-18)
            return Quat.Identity;
        return Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }

    private sealed record Sample(double T, double Alt, double Speed, double Mach, double PodSkin, double PodInternal, double PodFluxKw,
        double ChuteSkin, double ChuteInternal, double Shock, double PodExposed = 0, double PodTotal = 0,
        double ChuteExposed = 0, double ChuteTotal = 0, double Hbase = 0);

    private static string? FindObservationCsv()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var p = Path.Combine(dir.FullName, "docs", "observations", "data", "OBS-2026-10-23-capsule-reentry.csv");
            if (File.Exists(p))
                return p;
            dir = dir.Parent;
        }
        return null;
    }

    private static List<Sample> ReadObservation(string path)
    {
        var lines = File.ReadAllLines(path);
        var head = lines[0].Split(',');
        int Col(string name) => Array.FindIndex(head, h => h == name);
        int Pod(string suffix) => Array.FindIndex(head, h => h.StartsWith("mk1pod.v2#", StringComparison.Ordinal) && h.EndsWith(":" + suffix, StringComparison.Ordinal));
        int Chute(string suffix) => Array.FindIndex(head, h => h.StartsWith("parachuteSingle#", StringComparison.Ordinal) && h.EndsWith(":" + suffix, StringComparison.Ordinal));
        int cT = Col("t_s"), cAlt = Col("altitude_m"), cV = Col("srf_speed_ms"), cM = Col("mach"), cExt = Col("external_temp_K"),
            cSkin = Pod("skin_K"), cInt = Pod("temp_K"), cConv = Pod("conv_flux_kW"), cChSkin = Chute("skin_K"), cChInt = Chute("temp_K");
        var list = new List<Sample>(lines.Length);
        double D(string[] f, int c) => double.Parse(f[c], CultureInfo.InvariantCulture);
        for (var i = 1; i < lines.Length; i++)
        {
            var f = lines[i].Split(',');
            if (f.Length < head.Length)
                continue;
            list.Add(new Sample(D(f, cT), D(f, cAlt), D(f, cV), D(f, cM), D(f, cSkin), D(f, cInt), D(f, cConv) * 1000.0, D(f, cChSkin), D(f, cChInt), D(f, cExt)));
        }
        return list;
    }

    private List<Sample> RunOurs()
    {
        var session = MakeSession();
        Assert.True(session.TryPrimaryPhys(out var phys, out _));
        return RunOursFrom(session, phys);
    }

    private static DemoFreePlaySession MakeSession()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot!;
        var craftPath = Path.Combine(Path.GetTempPath(), "capsule578.craft");
        File.WriteAllText(craftPath, CraftText);
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        var physicsCfg = Path.Combine(root, "Physics.cfg");
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = InstallCache.StockBodiesText(dataDir);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        return DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), altitudeAboveSurface: 80_000,
            bodiesConfigText: bodiesText, externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: densities, physicsConfig: PhysicsConfig.ParseFile(physicsCfg),
            dragCubes: DragCubeSet.ParseFile(partDatabase));
    }

    private List<Sample> RunOursFrom(DemoFreePlaySession session, PhysicsState phys)
    {
        var up = phys.Position.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, up).Normalized;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, phys.Position, east * 2235.0, session.UniversalTime, phys.Mass));

        var samples = new List<Sample>();
        var t = 0.0;
        for (var i = 0; i < 40000 && t < 1500; i++)
        {
            if (session.TryPrimaryPhys(out var p, out var b))
            {
                var vAtm = p.Velocity - BodyFixedFrame.SurfaceVelocity(p.Position, b.RotationPeriod);
                if (vAtm.SqrMagnitude > 1)
                {
                    // Retrograde hold: the nose (chute end) points against the flow.
                    var noseNow = session.ControlAttitude.Rotate(Vec3.UnitZ);
                    session.SetPrimaryAttitude((FromTo(noseNow, -vAtm) * session.EffectiveAttitude).Normalized);
                }
                var alt = p.Position.Magnitude - (b.EquatorialRadius ?? 600000);
                if (alt < 1000)
                    break;
                // Coarse in the vacuum, fine once the air starts.
                if (alt > 72000 && i % 5 != 0)
                {
                    session.Step(0.1);
                    t += 0.1;
                    continue;
                }
            }
            session.Step(0.1);
            t += 0.1;
            if (i % 10 != 0)
                continue;
            if (!session.TryPrimaryPhys(out var q, out var qb))
                break;
            var budget = session.ThermalBudget("");
            var pod = budget.FirstOrDefault(x => x.PartName.StartsWith("mk1pod", StringComparison.Ordinal));
            var chute = budget.FirstOrDefault(x => x.PartName.StartsWith("parachuteSingle", StringComparison.Ordinal));
            if (pod is null || chute is null)
                break;
            var vSurf = (q.Velocity - BodyFixedFrame.SurfaceVelocity(q.Position, qb.RotationPeriod)).Magnitude;
            samples.Add(new Sample(t, q.Position.Magnitude - (qb.EquatorialRadius ?? 600000), vSurf, pod.Mach,
                pod.SkinKelvin, pod.Kelvin, pod.ConvectiveWatts, chute.SkinKelvin, chute.Kelvin, pod.RecoveryKelvin,
                pod.ExposedArea, pod.TotalArea, chute.ExposedArea, chute.TotalArea, pod.ConvectiveCoefficient));
        }
        return samples;
    }

    private static Sample Peak(IEnumerable<Sample> s, Func<Sample, double> key) => s.OrderByDescending(key).First();

    private static Sample At(IEnumerable<Sample> s, double altitude) =>
        s.Where(x => x.Alt <= altitude && x.Speed > 100).OrderBy(x => x.T).FirstOrDefault() ?? s.Last();

    [InstallFact]
    public void Mid_reentry_skin_and_interior_survive_a_save_and_resume_and_start_the_next_step_there()
    {
        if (Periapsis.Data.Tests.KspCorpus.InstallRoot == null) { _out.WriteLine("no install"); return; }
        var session = MakeSession();
        var parts = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
        var pod = parts.First(p => p.PartName.StartsWith("mk1pod", StringComparison.Ordinal));
        // Hot skin over a cooler interior, as mid re-entry.
        Assert.True(session.SetPartTemperature(pod.PartInstanceId, 400.0));
        session.World.SetPartSkinTemperatures(DemoFreePlaySession.PrimaryVesselIndex,
            new Dictionary<string, double>(StringComparer.Ordinal) { [pod.PartInstanceId] = 1000.25 });
        var text = session.World.ToFlightSaveText();
        Assert.Contains("tempExt", text);

        var resumed = MakeSession();
        FlightResume.Apply(resumed, text);
        var entry = resumed.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        Assert.Equal(400.0, entry.PartTemperatures![pod.PartInstanceId], 9);
        Assert.Equal(1000.25, entry.PartSkinTemperatures![pod.PartInstanceId], 9);

        // The next step starts from the saved skin (a little radiated away in 0.1 s), not from the interior.
        var pre = resumed.ThermalBudget("").First(x => x.PartName.StartsWith("mk1pod", StringComparison.Ordinal));
        Assert.Equal(1000.25, pre.SkinKelvin, 9);
        Assert.Equal(400.0, pre.Kelvin, 9);
        // A physics step (what a flight mid re-entry runs; the rails path resets the skin to the interior by design).
        Assert.True(resumed.TryPrimaryPhys(out var phys, out _));
        resumed.SetPrimaryPhysics(phys);
        resumed.Step(0.1);
        var row = resumed.ThermalBudget("").First(x => x.PartName.StartsWith("mk1pod", StringComparison.Ordinal));
        Assert.InRange(row.SkinKelvin, 950.0, 1001.0);
        Assert.InRange(row.Kelvin, 399.0, 410.0);
    }

    [InstallFact]
    public void Pod_thermal_keys_split_the_interior_and_skin_limits_and_read_the_conduction_multiplier()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var keys = PartThermal.Read(catalogue.Parts.Single(p => p.Name == "mk1pod_v2"));
        Assert.Equal(1200.0, keys.InternalLimitKelvin, 9);
        Assert.Equal(2200.0, keys.SkinLimitKelvin, 9);
        Assert.Equal(0.625, keys.SkinInternalConductionMult, 9);
        Assert.Equal(1200.0, keys.LimitKelvin, 9); // the lumped limit stays the smaller of the two
        var chute = PartThermal.Read(catalogue.Parts.Single(p => p.Name == "parachuteSingle"));
        Assert.Equal(2500.0, chute.InternalLimitKelvin, 9);
        Assert.Equal(2500.0, chute.SkinLimitKelvin, 9); // no skinMaxTemp: the skin takes the interior's
        Assert.Equal(1.0, chute.SkinInternalConductionMult, 9);
    }

    [InstallFact]
    public void Capsule_entry_matches_the_reading_within_ten_percent()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var csv = FindObservationCsv();
        Assert.NotNull(csv);
        var obs = ReadObservation(csv!);
        // The reading: from the first sample of the atmosphere (the time warp gap ends there).
        obs = obs.Where(x => x.Mach > 0 || x.Alt < 70500).ToList();
        var ours = RunOurs();
        Assert.True(ours.Count > 100, "the run produced samples");

        _out.WriteLine("alt km | ours: speed, shock, skin, internal, flux kW | observed: speed, shock, skin, internal, flux kW");
        foreach (var km in new[] { 69.0, 65, 60, 55, 50, 44.5, 40, 35, 30, 25, 20, 15 })
        {
            var a = At(ours, km * 1000);
            var o = At(obs, km * 1000);
            _out.WriteLine($"{km,5:F1} | {a.Speed,5:F0} {a.Shock,5:F0} {a.PodSkin,6:F0} {a.PodInternal,6:F0} {a.PodFluxKw / 1000,7:F0} | {o.Speed,5:F0} {o.Shock,5:F0} {o.PodSkin,6:F0} {o.PodInternal,6:F0} {o.PodFluxKw / 1000,7:F0}");
        }

        var flux = Peak(ours, s => s.PodFluxKw);
        var skin = Peak(ours, s => s.PodSkin);
        var inner = Peak(ours, s => s.PodInternal);
        var chute = Peak(ours, s => s.ChuteSkin);
        var oFlux = Peak(obs, s => s.PodFluxKw);
        var oSkin = Peak(obs, s => s.PodSkin);
        var oInner = Peak(obs, s => s.PodInternal);
        var oChute = Peak(obs, s => s.ChuteSkin);
        var onset = ours.First(s => s.PodFluxKw > 1000);
        var oOnset = obs.First(s => s.PodFluxKw > 1000);
        _out.WriteLine($"heating starts (flux > 1 kW): ours {onset.Alt / 1000:F1} km {onset.Speed:F0} m/s | observed {oOnset.Alt / 1000:F1} km {oOnset.Speed:F0} m/s");
        _out.WriteLine($"shock K at 60 / 50 km: ours {At(ours, 60000).Shock:F0} / {At(ours, 50000).Shock:F0} | observed {At(obs, 60000).Shock:F0} / {At(obs, 50000).Shock:F0}");
        _out.WriteLine($"peak pod flux kW: ours {flux.PodFluxKw / 1000:F0} at {flux.Alt / 1000:F1} km {flux.Speed:F0} m/s | observed {oFlux.PodFluxKw / 1000:F0} at {oFlux.Alt / 1000:F1} km {oFlux.Speed:F0} m/s");
        _out.WriteLine($"peak pod skin K: ours {skin.PodSkin:F0} ({skin.PodSkin / 2200:P0}) at {skin.Alt / 1000:F1} km | observed {oSkin.PodSkin:F0} ({oSkin.PodSkin / 2200:P0}) at {oSkin.Alt / 1000:F1} km");
        _out.WriteLine($"peak pod internal K: ours {inner.PodInternal:F0} ({inner.PodInternal / 1200:P0}) at {inner.Alt / 1000:F1} km | observed {oInner.PodInternal:F0} ({oInner.PodInternal / 1200:P0}) at {oInner.Alt / 1000:F1} km");
        _out.WriteLine($"skin peak after flux peak s: ours {skin.T - flux.T:F0} | observed {oSkin.T - oFlux.T:F0}; internal peak after skin peak s: ours {inner.T - skin.T:F0} | observed {oInner.T - oSkin.T:F0}");
        _out.WriteLine($"at the flux peak: h {flux.Hbase:F1} W/m2K, pod exposed {flux.PodExposed:F2} / total {flux.PodTotal:F2} m2, chute exposed {flux.ChuteExposed:F3} / total {flux.ChuteTotal:F2} m2");
        _out.WriteLine($"peak chute skin K: ours {chute.ChuteSkin:F0} | observed {oChute.ChuteSkin:F0}");

        static void Within(string what, double ours, double observed, double tol = 0.10) =>
            Assert.True(System.Math.Abs(ours - observed) <= tol * System.Math.Abs(observed), $"{what}: ours {ours:F1} vs observed {observed:F1}");
        Within("peak pod flux W", flux.PodFluxKw, oFlux.PodFluxKw);
        Within("peak pod flux altitude m", flux.Alt, oFlux.Alt);
        Within("peak pod skin K", skin.PodSkin, oSkin.PodSkin);
        Within("peak pod internal K", inner.PodInternal, oInner.PodInternal);
        Within("peak chute skin K", chute.ChuteSkin, oChute.ChuteSkin);
        Within("shock K at 60 km", At(ours, 60000).Shock, At(obs, 60000).Shock);
        Within("shock K at 50 km", At(ours, 50000).Shock, At(obs, 50000).Shock);
    }
}
