// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 685 (docs/25 §11.9): the resource scanners. The module keys are the install's (docs/25 §11.4: <c>MaxAbundanceAltitude</c> 500000 and 1000, <c>RequiresUnlock</c> true and false,
/// <c>ScanTime</c> 5); the survey band and "polar" are our design [H], so the tests give the numbers they use.
/// </summary>
public class Survey685Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const double Radius = 600_000.0; // TestBodiesText: the body "Earth", mu 3.5316e12

    private const string PartsText = """
        PART
        {
            name = demo.probe
            title = Demo Probe
            category = Pods
            mass = 0.05
            MODULE
            {
                name = ModuleCommand
                minimumCrew = 0
            }
            RESOURCE
            {
                name = ElectricCharge
                amount = 500
                maxAmount = 1000
                flowMode = ALL_VESSEL
            }
        }
        PART
        {
            name = demo.survey
            title = Demo Survey Scanner
            mass = 0.1
            MODULE
            {
                name = ModuleOrbitalSurveyor
                ScanTime = 5
                SciBonus = 10
            }
        }
        PART
        {
            name = demo.narrow
            title = Demo Narrow-Band Scanner
            mass = 0.1
            MODULE
            {
                name = ModuleResourceScanner
                ScannerType = 0
                ResourceName = Ore
                MaxAbundanceAltitude = 500000
                RequiresUnlock = true
            }
        }
        PART
        {
            name = demo.surface
            title = Demo Surface Scanner
            mass = 0.1
            MODULE
            {
                name = ModuleResourceScanner
                ScannerType = 0
                ResourceName = Ore
                MaxAbundanceAltitude = 1000
                RequiresUnlock = false
            }
        }
        """;

    private const string ResourcesText = """
        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    private const string Survey = "demo.survey_2", Narrow = "demo.narrow_3", Surface = "demo.surface_4";

    private const string CraftText =
        "ship = Scan Test\nversion = periapsis-test\ntype = VAB\n"
        + "\nPART\n{\npart = demo.probe_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.survey_2\nlink = demo.narrow_3\nlink = demo.surface_4\n}\n"
        + "\nPART\n{\npart = demo.survey_2\npos = 0.5,0,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n"
        + "\nPART\n{\npart = demo.narrow_3\npos = -0.5,0,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n"
        + "\nPART\n{\npart = demo.surface_4\npos = 0,0,0.5\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n";

    private static DemoFreePlaySession Session(ResourceAbundanceTable? table = null, bool pad = false)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(ResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-685-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "scan685.craft");
        File.WriteAllText(craftPath, CraftText);
        var s = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: pad ? 0 : 200_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: pad,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        s.ResourceAbundance = table ?? ResourceAbundanceTable.Create("Ore", (8, 8));
        s.SetResourceSeed(4242);
        return s;
    }

    /// <summary>A circular orbit at an altitude in the plane of the given inclination (90 = over the poles).</summary>
    private static void SetOrbit(DemoFreePlaySession s, double altitude, double inclinationDegrees)
    {
        var r = Radius + altitude;
        var speed = System.Math.Sqrt(3.5316e12 / r);
        var i = inclinationDegrees * System.Math.PI / 180.0;
        // Position on +X; velocity tilted out of the equatorial plane by the inclination.
        s.SetPrimaryPhysics(new PhysicsState(2, new Vec3(r, 0, 0), new Vec3(0, speed * System.Math.Cos(i), speed * System.Math.Sin(i)), s.UniversalTime, 1000.0));
    }

    private static Periapsis.Data.Parts.PartScanners Read(string partName) =>
        Assert.IsType<PartScanners>(ResourceScannerData.ReadPart(PartCatalogue.FromText(PartsText).ByName[partName]));

    // ── Module keys ───────────────────────────────────────────────────────────────

    [Fact]
    public void The_scanner_module_keys_are_read_as_the_install_states_them()
    {
        var narrow = Assert.Single(Read("demo_narrow").Scanners);
        Assert.Equal(("Ore", 500_000.0, true), (narrow.ResourceName, narrow.MaxAbundanceAltitude, narrow.RequiresUnlock));
        Assert.True(narrow.ReadsFromOrbit);
        var surface = Assert.Single(Read("demo_surface").Scanners);
        Assert.Equal(("Ore", 1000.0, false), (surface.ResourceName, surface.MaxAbundanceAltitude, surface.RequiresUnlock));
        Assert.False(surface.ReadsFromOrbit);
        var survey = Read("demo_survey");
        Assert.Empty(survey.Scanners);
        Assert.Equal((5.0, 10.0), (survey.Surveyor!.ScanTime, survey.Surveyor.SciBonus));
        Assert.Null(ResourceScannerData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_probe"]));
    }

    // ── The orbit a survey needs ──────────────────────────────────────────────────

    [Fact]
    public void A_survey_needs_a_closed_polar_orbit_inside_the_band()
    {
        var (min, max) = OrbitalSurveyRules.Band(0.0, 500_000.0);
        Assert.Equal((10_000.0, 500_000.0), (min, max));
        Assert.Equal(70_000.0, OrbitalSurveyRules.Band(70_000.0, 500_000.0).Min); // an atmosphere raises the floor
        Assert.True(OrbitalSurveyRules.Qualifies(true, 90.0, 100_000, 200_000, min, max));
        Assert.True(OrbitalSurveyRules.Qualifies(true, 81.0, 100_000, 200_000, min, max));
        Assert.True(OrbitalSurveyRules.Qualifies(true, 99.0, 100_000, 200_000, min, max));
        Assert.False(OrbitalSurveyRules.Qualifies(true, 60.0, 100_000, 200_000, min, max)); // not polar
        Assert.False(OrbitalSurveyRules.Qualifies(true, 0.0, 100_000, 200_000, min, max));
        Assert.False(OrbitalSurveyRules.Qualifies(true, 90.0, 5_000, 200_000, min, max)); // periapsis below the band
        Assert.False(OrbitalSurveyRules.Qualifies(true, 90.0, 100_000, 500_001, min, max)); // apoapsis above 500 km
        Assert.False(OrbitalSurveyRules.Qualifies(false, 90.0, 100_000, 200_000, min, max)); // not closed
    }

    [Fact]
    public void The_survey_action_refuses_an_equatorial_orbit_and_a_wrong_altitude_and_accepts_a_polar_one()
    {
        var s = Session();
        Assert.Contains(s.GetAvailableActions(P, Survey), a => a.ActionId == DemoFreePlaySession.ActionSurvey);
        SetOrbit(s, 200_000, 0.0);
        var refusal = s.ExecuteAction(P, Survey, DemoFreePlaySession.ActionSurvey);
        Assert.NotNull(refusal);
        Assert.Contains("polar orbit between 10km and 500km", refusal);
        Assert.False(s.IsSurveyed("Earth", "Ore"));

        SetOrbit(s, 600_000, 90.0); // above the 500 km the scanner reads from
        Assert.NotNull(s.ExecuteAction(P, Survey, DemoFreePlaySession.ActionSurvey));
        SetOrbit(s, 5_000, 90.0); // below the band
        Assert.NotNull(s.ExecuteAction(P, Survey, DemoFreePlaySession.ActionSurvey));
        Assert.False(s.IsSurveyed("Earth", "Ore"));

        SetOrbit(s, 200_000, 90.0);
        Assert.Null(s.ExecuteAction(P, Survey, DemoFreePlaySession.ActionSurvey));
        Assert.True(s.IsSurveyed("Earth", "Ore"));
        Assert.Equal("Earth is already surveyed", s.ExecuteAction(P, Survey, DemoFreePlaySession.ActionSurvey));
    }

    [Fact]
    public void A_body_with_no_ore_has_nothing_to_survey()
    {
        var none = ResourceAbundanceTable.CreateDistributions("Ore", new AbundanceDistribution(100, 1, 15, 50, 3),
            new System.Collections.Generic.Dictionary<string, AbundanceDistribution> { ["Earth"] = new AbundanceDistribution(0, 0, 0, 0, 0) });
        var s = Session(none);
        SetOrbit(s, 200_000, 90.0);
        Assert.Equal("nothing to find on Earth", s.ExecuteAction(P, Survey, DemoFreePlaySession.ActionSurvey));
        Assert.Null(s.GetAbundanceOverlay("Earth", "Ore"));
    }

    /// <summary>Plan 728: the per-vessel cache used to never hit (WorldVessel is a record struct, so the index lookup always failed). It now hits, and a hit is bit-identical to a fresh reading.</summary>
    [Fact]
    public void The_abundance_cache_hits_and_reads_bit_identical_to_the_field()
    {
        var table = ResourceAbundanceTable.CreateDistributions("Ore", new AbundanceDistribution(100, 1, 15, 50, 3));
        var s = Session(table, pad: true);
        var entry = s.World.Vessels[P];
        var body = s.World.Bodies.First(b => b.Id == entry.Vessel.DominantBodyId);
        Assert.True(table.TryGetDistribution("Ore", body.Name!, out var distribution));
        var expected = ResourceAbundanceField.FractionAt(s.ResourceSeed, body.Name!, "Ore", distribution, DemoFreePlaySession.BodyFixedDirectionOf(entry, body))
            * s.ResourceAbundanceMultiplier;

        Assert.Equal(0, s.AbundanceCacheCount);
        var first = s.AbundanceAt(entry, "Ore");   // a miss: computed and stored
        Assert.Equal(1, s.AbundanceCacheCount);
        var second = s.AbundanceAt(entry, "Ore");  // a hit
        Assert.Equal(1, s.AbundanceCacheCount);
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(first));
        Assert.Equal(BitConverter.DoubleToInt64Bits(first), BitConverter.DoubleToInt64Bits(second));
    }

    // ── Saved state ───────────────────────────────────────────────────────────────

    [Fact]
    public void A_survey_is_saved_with_the_game_and_comes_back()
    {
        var s = Session();
        Assert.False(s.IsSurveyed("Earth", "Ore"));
        s.MarkSurveyed("Earth", "Ore");
        s.MarkSurveyed("Earth", "Ore"); // twice is once
        Assert.Equal(new[] { "Earth" }, s.SurveyedBodies("Ore"));
        var text = s.World.ToFlightSaveText();
        Assert.Contains("SURVEY", text);
        Assert.Contains("GameSeed = 4242", text); // the seed and the survey are one scenario node

        var loaded = Periapsis.Sim.World.World.FromFlightSave(text, s.World.Bodies);
        Assert.True(ResourceSurveyNodes.IsSurveyed(loaded.ResourceScenario, "Earth", "Ore"));
        Assert.False(ResourceSurveyNodes.IsSurveyed(loaded.ResourceScenario, "Moon", "Ore"));
        Assert.False(ResourceSurveyNodes.IsSurveyed(loaded.ResourceScenario, "Earth", "Gold"));
        Assert.Single(ResourceSurveyNodes.All(loaded.ResourceScenario));

        var fresh = Session();
        fresh.LoadResourceScenario(loaded.ResourceScenario!);
        Assert.True(fresh.IsSurveyed("Earth", "Ore"));
        Assert.Equal(4242, fresh.ResourceSeed);
    }

    // ── The overlay ───────────────────────────────────────────────────────────────

    [Fact]
    public void The_overlay_exists_only_after_a_survey_and_each_texel_is_the_field_there()
    {
        var table = ResourceAbundanceTable.CreateDistributions("Ore", new AbundanceDistribution(100, 1, 15, 50, 3));
        var s = Session(table);
        Assert.Null(s.GetAbundanceOverlay("Earth", "Ore"));
        s.MarkSurveyed("Earth", "Ore");
        var map = s.GetAbundanceOverlay("Earth", "Ore")!;
        Assert.NotNull(map);
        Assert.Equal((256, 128), (map.Width, map.Height)); // Overlay.cfg MapResolution = 256, 2:1
        Assert.Same(map, s.GetAbundanceOverlay("Earth", "Ore")); // built once, kept

        Assert.True(table.TryGetDistribution("Ore", "Earth", out var distribution));
        var seen = 0;
        double lowest = 1, highest = 0;
        for (var y = 0; y < map.Height; y += 7)
            for (var x = 0; x < map.Width; x += 5)
            {
                var expected = ResourceAbundanceField.FractionAt(4242, "Earth", "Ore", distribution, AbundanceOverlayMap.DirectionOfTexel(x, y, map.Width, map.Height));
                Assert.True(System.Math.Abs(expected - map.At(x, y)) < 1e-7, "texel " + x + "," + y + ": " + map.At(x, y) + " vs field " + expected); // the raster is single precision
                lowest = System.Math.Min(lowest, map.At(x, y));
                highest = System.Math.Max(highest, map.At(x, y));
                seen++;
            }
        Assert.True(seen > 500);
        Assert.InRange(lowest, 0.01 - 1e-7, 0.15 + 1e-7);
        Assert.InRange(highest, 0.01 - 1e-7, 0.15 + 1e-7);
        Assert.True(highest - lowest > 0.05, "the overlay shows variation, span " + (highest - lowest));
    }

    [Fact]
    public void The_overlay_texel_agrees_with_the_value_a_vessel_there_reads()
    {
        // A vessel's body-fixed direction and a texel's direction are the same convention: the texel at the direction (lat, elevation longitude) equals the field value at that direction.
        var table = ResourceAbundanceTable.CreateDistributions("Ore", new AbundanceDistribution(100, 1, 15, 50, 3));
        var s = Session(table);
        s.MarkSurveyed("Earth", "Ore");
        var map = s.GetAbundanceOverlay("Earth", "Ore")!;
        const int x = 70, y = 90;
        var dir = AbundanceOverlayMap.DirectionOfTexel(x, y, map.Width, map.Height);
        var (lat, lon, _) = Periapsis.Sim.Frames.BodyFixedFrame.ToElevationSpherical(dir);
        Assert.Equal((y + 0.5) / map.Height * System.Math.PI - System.Math.PI / 2.0, lat, 9); // row 0 is the south
        Assert.Equal((x + 0.5) / map.Width * 2.0 * System.Math.PI, (lon + 2.0 * System.Math.PI) % (2.0 * System.Math.PI), 9);
        // The south pole row and the north pole row exist and are inside the span (no polar seam).
        Assert.InRange(map.At(0, 0), 0.01 - 1e-7, 0.15 + 1e-7);
        Assert.InRange(map.At(map.Width - 1, map.Height - 1), 0.01 - 1e-7, 0.15 + 1e-7);
    }

    [Fact]
    public void The_overlay_follows_the_difficulty_multiplier_and_the_colours_run_from_the_minimum_to_the_maximum()
    {
        var table = ResourceAbundanceTable.CreateDistributions("Ore", new AbundanceDistribution(100, 1, 15, 50, 3));
        var s = Session(table);
        s.MarkSurveyed("Earth", "Ore");
        var one = s.GetAbundanceOverlay("Earth", "Ore")!;
        s.Difficulty = new Periapsis.Sim.Career.GameDifficulty { ResourceAbundance = 2.0 };
        var two = s.GetAbundanceOverlay("Earth", "Ore")!;
        Assert.NotSame(one, two);
        Assert.True(System.Math.Abs(one.At(10, 20) * 2.0 - two.At(10, 20)) < 1e-7);
        Assert.Equal(0.02, two.LowFraction, 9);
        Assert.Equal(0.30, two.HighFraction, 9);

        // The ramp: the minimum is the blue end, the maximum the red end, the middle between them, always at the overlay's opacity.
        Assert.Equal(0.0, one.RampPosition(0.01), 9);
        Assert.Equal(1.0, one.RampPosition(0.15), 9);
        Assert.Equal(0.5, one.RampPosition(0.08), 9);
        var cold = AbundanceOverlayMap.Colour(0.0);
        var hot = AbundanceOverlayMap.Colour(1.0);
        Assert.True(cold.B > cold.R && hot.R > hot.B);
        Assert.Equal(AbundanceOverlayMap.Alpha, cold.A);
        var rgba = one.ToRgba();
        Assert.Equal(one.Width * one.Height * 4, rgba.Length);
        var texel = AbundanceOverlayMap.Colour(one.RampPosition(one.At(33, 44)));
        var at = (44 * one.Width + 33) * 4;
        Assert.Equal((texel.R, texel.G, texel.B, texel.A), (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]));
    }

    // ── What the scanner parts read ───────────────────────────────────────────────

    [Fact]
    public void The_surface_scanner_reads_the_local_value_in_percent_when_landed()
    {
        var s = Session(pad: true);
        var line = Assert.Single(s.GetScannerLines(P, Surface));
        Assert.Equal(("Surface scan", "Ore 8.0% here"), (line.Label, line.Text)); // a flat 8 % table: min = max
        var window = PartWindowModel.Build(s, s.GetPartInfo(P, Surface)!.Value);
        Assert.Contains(window.Info, r => r.Key == "Surface scan" && r.Text == "Ore 8.0% here");
    }

    [Fact]
    public void The_narrow_band_scanner_needs_a_survey_and_reads_the_spot_below_up_to_its_altitude()
    {
        var s = Session();
        SetOrbit(s, 200_000, 90.0);
        Assert.Equal("needs an orbital survey of Earth", Assert.Single(s.GetScannerLines(P, Narrow)).Text);
        Assert.Equal("Earth: not surveyed, polar orbit 10 to 500 km", Assert.Single(s.GetScannerLines(P, Survey)).Text);

        Assert.Null(s.ExecuteAction(P, Survey, DemoFreePlaySession.ActionSurvey));
        Assert.Equal("Earth: surveyed", Assert.Single(s.GetScannerLines(P, Survey)).Text);
        Assert.Equal("Ore 8.0% below", Assert.Single(s.GetScannerLines(P, Narrow)).Text);

        SetOrbit(s, 600_000, 90.0); // above MaxAbundanceAltitude = 500000
        Assert.Equal("too high: reads below 500 km", Assert.Single(s.GetScannerLines(P, Narrow)).Text);
        // The surface scanner does not read from orbit.
        Assert.Equal("land to read the ground", Assert.Single(s.GetScannerLines(P, Surface)).Text);
    }

    [Fact]
    public void The_narrow_band_value_is_the_field_below_the_craft()
    {
        var table = ResourceAbundanceTable.CreateDistributions("Ore", new AbundanceDistribution(100, 1, 15, 50, 3));
        var s = Session(table);
        SetOrbit(s, 200_000, 90.0);
        s.MarkSurveyed("Earth", "Ore");
        var text = Assert.Single(s.GetScannerLines(P, Narrow)).Text;
        // Craft on +X at body-fixed angle 0 at the start epoch (no rotation period on the test body): the field there.
        Assert.True(table.TryGetDistribution("Ore", "Earth", out var d));
        var expected = ResourceAbundanceField.FractionAt(4242, "Earth", "Ore", d, new Vec3(1, 0, 0)) * 100.0;
        Assert.Equal("Ore " + expected.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "% below", text);
    }
}
