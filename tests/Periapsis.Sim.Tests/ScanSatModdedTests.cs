// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Mod.SCANsat;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1402 (S3 of plan 1400): the 20 SCANsat parts of the modded copy (<c>KspCorpus.RealInstallRoot</c>; returns early without the SCANsat folder) through the generic module registry: every part's scanner reads, the
/// modules leave the unsupported report, a Seasat radar draws its configured charge, scans a polar orbit within its altitude band and the swath of its fov, and a scan experiment gives science from coverage.
/// </summary>
[Trait("Tier", "Install")]
public class ScanSatModdedTests
{
    private readonly ITestOutputHelper _out;

    public ScanSatModdedTests(ITestOutputHelper output) => _out = output;

    private static string? Root()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && Directory.Exists(Path.Combine(real, "GameData", "SCANsat")) ? real : null;
    }

    private static PartCatalogue Load(string root) => PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;

    [InstallFact]
    public void All_twenty_parts_read_their_scanner_and_leave_the_unsupported_report()
    {
        var root = Root();
        if (root == null)
            return;
        var catalogue = Load(root);
        var carriers = catalogue.Parts.Where(p => ModuleSupport.ModuleNamesOf(p).Contains("SCANsat")).ToList();
        var scanning = carriers.Where(p => ScannerSpecs.Of(p).Count > 0).ToList();
        var names = catalogue.Modules.Unsupported.Select(u => u.Name).ToHashSet();
        _out.WriteLine($"parts with a SCANsat module {carriers.Count}, of which with a scanner {scanning.Count}; distinct sensor sets {scanning.Select(p => ScannerSpecs.Of(p)[0].Spec.TypeBits).Distinct().Count()}");
        Assert.Equal(20, carriers.Count);
        Assert.Equal(19, scanning.Count); // MapTraq senses nothing
        Assert.DoesNotContain("SCANsat", names);
        Assert.DoesNotContain("SCANexperiment", names);
        foreach (var p in scanning)
        {
            var spec = ScannerSpecs.Of(p)[0].Spec;
            Assert.Equal(0, spec.TypeBits & ~ScanTypes.All);
            Assert.True(spec.Fov > 0 && spec.MaxAlt > spec.MinAlt && spec.EcRate > 0, p.Name);
        }
        var experiments = carriers.Count(p => ModuleSupport.ModuleNamesOf(p).Contains("SCANexperiment"));
        Assert.Equal(17, experiments);
        var seasat = ScannerSpecs.Of(catalogue.ByName["scansat-radar-seasat-1"])[0].Spec;
        Assert.Equal(new ScannerSpec(1, 3.5, 50_000, 500_000, 100_000, false, "RADAR", 1.0), seasat);
        var crism = ScannerSpecs.Of(catalogue.ByName["scansat-resources-crism-1"])[0].Spec;
        Assert.Equal(new ScannerSpec(256, 1.0, 20_000, 250_000, 70_000, true, "Resource", 1.75), crism);
    }

    private static DemoFreePlaySession Fly(string root, double altitude, double inclination, out string folder)
    {
        folder = Path.Combine(Path.GetTempPath(), "periapsis-1402-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var craft = Path.Combine(folder, "scansat.craft");
        File.WriteAllText(craft,
            "ship = SCANsat Test\nversion = periapsis-test\ntype = VAB\n"
            + "\nPART\n{\npart = mk1pod.v2_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = scansat-radar-seasat-1_2\n}\n"
            + "\nPART\n{\npart = scansat-radar-seasat-1_2\npos = 0.6,0,0\nrot = 0,0,0,1\nlink = mk1pod.v2_1\n}\n");
        var session = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), CraftPath = craft, RequestRunway = false, SpawnOnPad = false,
            AltitudeMetres = altitude,
        }).Session;
        TryPrimaryRotateTo(session, inclination);
        return session;
    }

    private static void TryPrimaryRotateTo(DemoFreePlaySession s, double inclinationDegrees)
    {
        Assert.True(s.TryPrimaryPhys(out var phys, out var body));
        var r = phys.Position.Magnitude;
        var speed = phys.Velocity.Magnitude;
        var i = inclinationDegrees * System.Math.PI / 180.0;
        s.SetPrimaryPhysics(new PhysicsState(body.Id, new Vec3(r, 0, 0), new Vec3(0, speed * System.Math.Cos(i), speed * System.Math.Sin(i)), s.UniversalTime, phys.Mass));
    }

    private static void Run(DemoFreePlaySession s, double seconds, double rate)
    {
        var dt = rate / 60.0;
        for (var k = 0; k < (int)System.Math.Round(seconds / dt); k++)
            s.Step(dt, rate);
    }

    private static double Pool(DemoFreePlaySession s) => s.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == "ElectricCharge").Sum(t => t.Amount);

    [InstallFact]
    public void A_seasat_radar_draws_its_config_charge_and_scans_the_swath_of_its_fov_inside_its_altitude_band()
    {
        var root = Root();
        if (root == null)
            return;
        var s = Fly(root, 150_000.0, 90.0, out _);
        var id = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName.Contains("seasat", StringComparison.Ordinal)).PartInstanceId;
        var body = s.World.Bodies.First(b => b.Id == s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId);
        var name = body.Name!;

        var window = s.GetModuleStatuses(DemoFreePlaySession.PrimaryVesselIndex, id);
        _out.WriteLine("part window: " + string.Join(" | ", window.SelectMany(m => m.Fields).Select(f => f.Label + ": " + f.Value)) + "; actions " + string.Join(", ", window.SelectMany(m => m.Actions).Select(a => a.Label)));
        Assert.Contains(window.SelectMany(m => m.Fields), f => f.Label == "RADAR" && f.Value == "Scanning");
        Assert.Contains(window.SelectMany(m => m.Actions), a => a.Label == "Stop scan");

        // Charge: seasat 1 EC/s. The difference between a scanning and a stopped scanner over the same time is its draw.
        var before = Pool(s);
        Run(s, 30.0, 1.0);
        var on = before - Pool(s);
        Assert.Null(s.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, "SCANsat", ScanSatModuleDefinition.ActionStop));
        before = Pool(s);
        Run(s, 30.0, 1.0);
        var off = before - Pool(s);
        _out.WriteLine($"EC over 30 s: scanning {on:F2}, stopped {off:F2}, difference {on - off:F2} (config 1 EC/s = 30)");
        Assert.InRange(on - off, 30.0 * 0.95, 30.0 * 1.05);
        Assert.Null(s.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, "SCANsat", ScanSatModuleDefinition.ActionStart));

        // Coverage after 3 orbits at 150 km: the strip of the equator row is 2 x 3 crossings x (7 cells + drift + 1).
        var period = 2.0 * System.Math.PI * System.Math.Sqrt(System.Math.Pow((body.EquatorialRadius ?? 0.0) + 150_000.0, 3) / body.Mu);
        var already = s.ScanPercent(name, ScanTypes.AltimetryLoRes);
        Run(s, 3.0 * period, 100.0);
        var percent = s.ScanPercent(name, ScanTypes.AltimetryLoRes);
        var map = s.ScanMaps.Map(name, ScanTypes.AltimetryLoRes);
        var row = 0;
        for (var x = 0; x < ScanCoverage.Width; x++)
            row += map.IsCovered(x, 90) || map.IsCovered(x, 89) ? 1 : 0;
        _out.WriteLine($"{name}: after 3 orbits (period {period:F0} s) coverage {percent:F2}% (was {already:F2}%), equator row {row} cells");
        Assert.True(percent > 5.0);
        // Seven cells wide at the equator plus the body's turn under the track; three orbits make six crossings at least 20 degrees apart.
        Assert.InRange(row, 6 * 7 * 0.9, 6 * (7 + 4) * 1.1);

        // Above the 500 km ceiling nothing is scanned.
        var high = Fly(root, 700_000.0, 90.0, out _);
        Run(high, 1200.0, 10.0);
        Assert.Equal(0.0, high.ScanPercent(name, ScanTypes.AltimetryLoRes), 9);
        var hid = high.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName.Contains("seasat", StringComparison.Ordinal)).PartInstanceId;
        Assert.Contains(high.GetModuleStatuses(DemoFreePlaySession.PrimaryVesselIndex, hid).SelectMany(m => m.Fields), f => f.Label == "RADAR" && f.Value == "Too high");
    }

    [InstallFact]
    public void A_scan_experiment_gives_science_from_coverage_at_the_published_thresholds()
    {
        var root = Root();
        if (root == null)
            return;
        var s = Fly(root, 150_000.0, 90.0, out _);
        var id = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName.Contains("seasat", StringComparison.Ordinal)).PartInstanceId;
        var body = s.World.Bodies.First(b => b.Id == s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId).Name!;
        Assert.Contains("below 30%", s.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, "SCANexperiment", ScanExperimentModuleDefinition.ActionCollect));

        var map = s.ScanMaps.Map(body, ScanTypes.AltimetryLoRes);
        for (var y = 0; y < ScanCoverage.Height; y++)
            for (var x = 0; x < ScanCoverage.Width * 98 / 100; x++)
                map.Mark(x, y);
        Assert.InRange(s.ScanPercent(body, "AltimetryLoRes"), 97.5, 99.0);
        Assert.Null(s.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, "SCANexperiment", ScanExperimentModuleDefinition.ActionCollect));
        var data = s.ScienceDataOf(DemoFreePlaySession.PrimaryVesselIndex).Single(d => d.Data.ExperimentId == "SCANsatAltimetryLoRes").Data;
        _out.WriteLine($"{data.Title}: {data.Amount} data at {s.ScanPercent(body, "AltimetryLoRes"):F1}% coverage (cap 10 x data scale 2 x share 1 above 97.5%)");
        Assert.Equal(20.0, data.Amount, 6);
        Assert.Contains("already hold", s.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, id, "SCANexperiment", ScanExperimentModuleDefinition.ActionCollect));
    }
}
