// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 684 (docs/25 §11): the seeded abundance field. The distribution bounds and the zero bodies are the install's (docs/25 §5, §11);
/// the noise, <c>Variance</c> and <c>Dispersal</c> are the owner's design, so these tests pin the properties the design promises
/// (determinism, range, no seams), not particular values.
/// </summary>
public class Abundance684Tests
{
    private static readonly AbundanceDistribution StockOre = new(100, 1, 15, 50, 3);

    private static IEnumerable<(double Lat, double Lon)> Grid(int rows, int cols)
    {
        for (var i = 0; i < rows; i++)
            for (var j = 0; j < cols; j++)
                yield return (-System.Math.PI / 2 + System.Math.PI * (i + 0.5) / rows, -System.Math.PI + 2 * System.Math.PI * (j + 0.5) / cols);
    }

    [Fact]
    public void The_field_is_deterministic_for_seed_body_resource_and_position()
    {
        foreach (var (lat, lon) in Grid(20, 40))
        {
            var a = ResourceAbundanceField.FractionAtLatLon(1234, "Kerbin", "Ore", StockOre, lat, lon);
            var b = ResourceAbundanceField.FractionAtLatLon(1234, "Kerbin", "Ore", StockOre, lat, lon);
            Assert.Equal(a, b);
        }
        // Another seed, body or resource is another field.
        var here = ResourceAbundanceField.FractionAtLatLon(1234, "Kerbin", "Ore", StockOre, 0.3, 1.1);
        var differs = Grid(10, 20).Count(p =>
            System.Math.Abs(ResourceAbundanceField.FractionAtLatLon(1235, "Kerbin", "Ore", StockOre, p.Lat, p.Lon)
                - ResourceAbundanceField.FractionAtLatLon(1234, "Kerbin", "Ore", StockOre, p.Lat, p.Lon)) > 1e-6);
        Assert.True(differs > 150, "a new seed changes the field almost everywhere, changed at " + differs + " of 200");
        Assert.NotEqual(here, ResourceAbundanceField.FractionAtLatLon(1234, "Mun", "Ore", StockOre, 0.3, 1.1));
        Assert.NotEqual(here, ResourceAbundanceField.FractionAtLatLon(1234, "Kerbin", "Gold", StockOre, 0.3, 1.1));
    }

    [Fact]
    public void Every_value_lies_within_min_to_max_percent_and_uses_the_span()
    {
        var values = Grid(60, 120).Select(p => ResourceAbundanceField.FractionAtLatLon(42, "Duna", "Ore", StockOre, p.Lat, p.Lon)).ToList();
        Assert.All(values, v => Assert.InRange(v, 0.01, 0.15));
        Assert.True(values.Min() < 0.03, "low end reached: " + values.Min());
        Assert.True(values.Max() > 0.13, "high end reached: " + values.Max());
        // Several seeds: still inside.
        for (var seed = 0; seed < 20; seed++)
            Assert.All(Grid(10, 20), p => Assert.InRange(ResourceAbundanceField.FractionAtLatLon(seed * 7919, "Eve", "Ore", StockOre, p.Lat, p.Lon), 0.01, 0.15));
    }

    [Fact]
    public void Variance_zero_gives_the_midpoint_and_wider_variance_spreads_more()
    {
        var flat = new AbundanceDistribution(100, 1, 15, 0, 3);
        Assert.All(Grid(10, 20), p => Assert.Equal(0.08, ResourceAbundanceField.FractionAtLatLon(9, "Kerbin", "Ore", flat, p.Lat, p.Lon), 12));
        var narrow = new AbundanceDistribution(100, 1, 15, 15, 3);
        double Spread(AbundanceDistribution d)
        {
            var v = Grid(30, 60).Select(p => ResourceAbundanceField.FractionAtLatLon(9, "Kerbin", "Ore", d, p.Lat, p.Lon)).ToList();
            return v.Max() - v.Min();
        }
        Assert.True(Spread(narrow) < Spread(StockOre));
    }

    [Fact]
    public void A_body_with_no_presence_or_a_zero_maximum_has_none_anywhere()
    {
        var noPresence = new AbundanceDistribution(0, 1, 15, 50, 3);
        var zeroMax = new AbundanceDistribution(100, 0, 0, 0, 0);
        var stockSun = new AbundanceDistribution(0, 0, 0, 0, 0);
        foreach (var d in new[] { noPresence, zeroMax, stockSun })
        {
            Assert.True(d.IsNone);
            Assert.All(Grid(20, 40), p => Assert.Equal(0.0, ResourceAbundanceField.FractionAtLatLon(5, "Jool", "Ore", d, p.Lat, p.Lon)));
        }
    }

    [Fact]
    public void A_presence_chance_under_100_is_one_stable_roll_per_body()
    {
        var half = new AbundanceDistribution(50, 1, 15, 50, 3);
        var bodies = Enumerable.Range(0, 200).Select(i => "Body" + i).ToList();
        var present = bodies.Count(b => ResourceAbundanceField.IsPresent(77, b, "Ore", half));
        Assert.InRange(present, 60, 140); // about half of 200
        Assert.All(bodies, b => Assert.Equal(ResourceAbundanceField.IsPresent(77, b, "Ore", half), ResourceAbundanceField.IsPresent(77, b, "Ore", half)));
        // A body that has it has it everywhere; one that does not has none anywhere.
        var yes = bodies.First(b => ResourceAbundanceField.IsPresent(77, b, "Ore", half));
        var no = bodies.First(b => !ResourceAbundanceField.IsPresent(77, b, "Ore", half));
        Assert.All(Grid(8, 16), p => Assert.True(ResourceAbundanceField.FractionAtLatLon(77, yes, "Ore", half, p.Lat, p.Lon) >= 0.01));
        Assert.All(Grid(8, 16), p => Assert.Equal(0.0, ResourceAbundanceField.FractionAtLatLon(77, no, "Ore", half, p.Lat, p.Lon)));
    }

    [Fact]
    public void The_field_has_no_seam_at_the_poles_or_the_date_line()
    {
        var east = ResourceAbundanceField.FractionAtLatLon(3, "Kerbin", "Ore", StockOre, 0.4, System.Math.PI - 1e-9);
        var west = ResourceAbundanceField.FractionAtLatLon(3, "Kerbin", "Ore", StockOre, 0.4, -System.Math.PI + 1e-9);
        Assert.Equal(east, west, 9);
        // Every longitude at a pole is the same point.
        var north = Enumerable.Range(0, 12).Select(i => ResourceAbundanceField.FractionAtLatLon(3, "Kerbin", "Ore", StockOre, System.Math.PI / 2, i * 0.5)).ToList();
        Assert.All(north, v => Assert.Equal(north[0], v, 9));
        // Smooth: a step of 1e-5 rad moves the value by a negligible amount everywhere, across the line and over the poles.
        var worst = 0.0;
        foreach (var (lat, lon) in Grid(30, 60).Concat(new[] { (1.5707, 3.14159), (-1.5707, -3.14159), (0.0, 3.1415926) }))
        {
            var a = ResourceAbundanceField.FractionAtLatLon(3, "Kerbin", "Ore", StockOre, lat, lon);
            var b = ResourceAbundanceField.FractionAtLatLon(3, "Kerbin", "Ore", StockOre, lat, lon + 1e-5);
            worst = System.Math.Max(worst, System.Math.Abs(a - b));
        }
        Assert.True(worst < 1e-3, "largest step change " + worst);
    }

    [Fact]
    public void The_table_reads_every_distribution_key_and_the_stock_zero_bodies()
    {
        var table = ResourceAbundanceTable.FromText("""
            GLOBAL_RESOURCE { ResourceName = Ore
              Distribution { PresenceChance = 100
                MinAbundance = 1
                MaxAbundance = 15
                Variance = 50
                Dispersal = 3 } }
            PLANETARY_RESOURCE { ResourceName = Ore
              PlanetName = Jool
              Distribution { PresenceChance = 0
                MinAbundance = 0
                MaxAbundance = 0
                Variance = 0
                Dispersal = 0 } }
            """);
        Assert.True(table.TryGetDistribution("Ore", "Kerbin", out var kerbin));
        Assert.Equal(new AbundanceDistribution(100, 1, 15, 50, 3), kerbin);
        Assert.True(table.TryGetDistribution("Ore", "Jool", out var jool));
        Assert.True(jool.IsNone);
        Assert.False(table.TryGetDistribution("Gold", "Kerbin", out _));
    }

    // ── The seed in the save ──────────────────────────────────────────────────────

    [Fact]
    public void The_scenario_node_reads_the_install_shape_and_keeps_every_key()
    {
        const string text = """
            SCENARIO
            {
              name = ResourceScenario
              scene = 7, 6, 5, 8
              RESOURCE_SETTINGS
              {
                GameSeed = 1709355337
                MaxDeltaTime = 21600
                ROCMissionSeed = 1709355337
              }
            }
            """;
        var node = ConfigParser.Parse(text).File!.Nodes.First();
        Assert.True(ResourceScenarioNode.Is(node));
        Assert.True(ResourceScenarioNode.TryReadSeed(node, out var seed));
        Assert.Equal(1709355337, seed);
        // Written back through the config writer, nothing is lost.
        var again = ConfigParser.Parse(ConfigWriter.WriteToString(new ConfigFile(new[] { node }))).File!.Nodes.First();
        var settings = again.Nodes.First();
        Assert.Equal("21600", settings.GetValues("MaxDeltaTime")[0]);
        Assert.Equal("1709355337", settings.GetValues("ROCMissionSeed")[0]);
        Assert.False(ResourceScenarioNode.TryReadSeed(new ConfigNode("SCENARIO"), out _));
    }

    [Fact]
    public void A_new_game_gets_a_random_seed_and_a_save_carries_it_back()
    {
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 200_000, bodiesConfigText: TestCraftHelper.TestBodiesText,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var seed = s.ResourceSeed;
        Assert.True(seed >= 0);
        Assert.Equal(seed, s.ResourceSeed); // stable once made
        var other = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 200_000, bodiesConfigText: TestCraftHelper.TestBodiesText,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        Assert.NotEqual(seed, other.ResourceSeed); // random per game (a clash is 1 in 2^31)

        s.SetResourceSeed(987654321);
        var text = s.World.ToFlightSaveText();
        Assert.Contains("ResourceScenario", text);
        Assert.Contains("GameSeed = 987654321", text);
        Assert.Contains("MaxDeltaTime = 21600", text);

        var loaded = Periapsis.Sim.World.World.FromFlightSave(text, s.World.Bodies);
        Assert.True(ResourceScenarioNode.TryReadSeed(loaded.ResourceScenario, out var back));
        Assert.Equal(987654321, back);

        // A session resumed from it uses that seed.
        var fresh = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 200_000, bodiesConfigText: TestCraftHelper.TestBodiesText,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        fresh.LoadResourceScenario(loaded.ResourceScenario!);
        Assert.Equal(987654321, fresh.ResourceSeed);
    }
}
