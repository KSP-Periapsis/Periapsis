// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 373: the part lights. The switch and the EC (a lamp draws its config's rate, a cabin light none, the pool running dry puts the lamps out and leaves the cabin
/// lights), the colour changer's curves, the light choice and its hysteresis, and a census of the stock install's light parts.
/// </summary>
[Trait("Tier", "Install")]
public class Lights373Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private readonly ITestOutputHelper _out;

    public Lights373Tests(ITestOutputHelper output) => _out = output;

    // ---- the session: lamp and cabin light ---------------------------------------------------------------------------------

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
        }
        PART
        {
            name = demo.tank
            title = Demo Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = ElectricCharge
                amount = 50
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }
        PART
        {
            name = demo.lamp
            title = Demo Lamp
            category = Utility
            mass = 0.001
            MODULE
            {
                name = ModuleLight
                lightName = spotlight
                resourceAmount = 0.5
            }
        }
        PART
        {
            name = demo.free
            title = Demo Free Lamp
            category = Utility
            mass = 0.001
            MODULE
            {
                name = ModuleLight
                lightName = spotlight
            }
        }
        PART
        {
            name = demo.cabin
            title = Demo Cabin
            category = Pods
            mass = 0.5
            MODULE
            {
                name = ModuleColorChanger
                shaderProperty = _EmissiveColor
                animRate = 0.8
                useRate = true
                toggleAction = True
                defaultActionGroup = Light
                redCurve
                {
                    key = 0 0 0 3
                    key = 1 1 0 0
                }
                greenCurve
                {
                    key = 0 0 0 1
                    key = 1 1 1 0
                }
                blueCurve
                {
                    key = 0 0 0 0
                    key = 1 0.7 1.5 0
                }
            }
        }
        PART
        {
            name = demo.shield
            title = Demo Shield
            category = Thermal
            mass = 0.2
            MODULE
            {
                name = ModuleColorChanger
                shaderProperty = _BurnColor
                useRate = False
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

    private static string Craft(params string[] partLines)
    {
        var text = "ship = Lights Test\nversion = periapsis-test\ntype = VAB\n";
        foreach (var p in partLines)
            text += "\nPART\n{\n" + p + "\n}\n";
        return text;
    }

    private static DemoFreePlaySession Session(string craftText)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(ResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-373-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "lights373.craft");
        File.WriteAllText(craftPath, craftText);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 0,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    private static readonly string LampAndCabin = Craft(
        "part = demo.probe_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2\nlink = demo.lamp_3\nlink = demo.cabin_4\nlink = demo.shield_5",
        "part = demo.tank_2\npos = 0,1,0\nrot = 0,0,0,1\nlink = demo.probe_1",
        "part = demo.lamp_3\npos = 0.5,0,0\nrot = 0,0,0,1\nlink = demo.probe_1",
        "part = demo.cabin_4\npos = -0.5,0,0\nrot = 0,0,0,1\nlink = demo.probe_1",
        "part = demo.shield_5\npos = 0,-1,0\nrot = 0,0,0,1\nlink = demo.probe_1");

    private static readonly string CabinOnly = Craft(
        "part = demo.cabin_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2",
        "part = demo.tank_2\npos = 0,1,0\nrot = 0,0,0,1\nlink = demo.cabin_1");

    private static void SetPool(DemoFreePlaySession s, double fraction)
    {
        var inv = s.PrimaryInventory!;
        var tanks = inv.Tanks.Select(t =>
            string.Equals(t.Definition.Name, "ElectricCharge", StringComparison.Ordinal) ? t.WithAmount(t.MaxAmount * fraction) : t).ToList();
        s.World.ReplaceInventory(P, inv.WithTanks(tanks));
    }

    private static void Run(DemoFreePlaySession s, int steps, double dt = 0.02)
    {
        for (var i = 0; i < steps; i++)
            s.Step(dt);
    }

    [InstallFact]
    public void A_cabin_light_is_a_light_and_a_burn_colour_changer_is_not()
    {
        var s = Session(LampAndCabin);
        Assert.Equal(false, s.LightsOn);
        Assert.Null(s.ToggleAllLights());
        Assert.True(s.IsLightOn(P, "demo.lamp_3"));
        Assert.True(s.IsLightOn(P, "demo.cabin_4"));
        Assert.False(s.IsLightOn(P, "demo.shield_5"));
        Assert.Equal(true, s.LightsOn);
        Assert.Null(s.ToggleAllLights());
        Assert.False(s.IsLightOn(P, "demo.cabin_4"));
        Assert.Equal(false, s.LightsOn);
    }

    [InstallFact]
    public void The_lamp_draws_its_config_rate_and_the_cabin_light_draws_nothing()
    {
        var s = Session(LampAndCabin);
        Run(s, 2);
        Assert.Null(s.SetLight(P, "demo.cabin_4", true));
        Run(s, 5);
        Assert.Equal(0.0, s.LastEcDrawRate, 9);
        Assert.Null(s.SetLight(P, "demo.lamp_3", true));
        Run(s, 5);
        // The declared figure of the demo lamp, not a value computed from the code under test.
        Assert.Equal(0.5, s.LastEcDrawRate, 6);
    }

    [InstallFact]
    public void An_empty_pool_puts_the_lamp_out_and_leaves_the_cabin_light_on()
    {
        var s = Session(LampAndCabin);
        Assert.Null(s.ToggleAllLights());
        SetPool(s, 0.0);
        Run(s, 10);
        Assert.False(s.IsLightOn(P, "demo.lamp_3"));
        Assert.True(s.IsLightOn(P, "demo.cabin_4"));
        Assert.Equal("no power", s.SetLight(P, "demo.lamp_3", true));
        Assert.Null(s.SetLight(P, "demo.cabin_4", true));
        var lampAction = s.GetAvailableActions(P, "demo.lamp_3").Single(a => a.ActionId == DemoFreePlaySession.ActionToggleLight);
        Assert.False(lampAction.Enabled);
        var cabinAction = s.GetAvailableActions(P, "demo.cabin_4").Single(a => a.ActionId == DemoFreePlaySession.ActionToggleLight);
        Assert.True(cabinAction.Enabled);
    }

    [InstallFact]
    public void A_craft_with_only_a_cabin_light_switches_it_with_the_light_key()
    {
        var s = Session(CabinOnly);
        Assert.Equal(false, s.LightsOn);
        Assert.Null(s.ToggleAllLights());
        Assert.Equal(true, s.LightsOn);
        Run(s, 20);
        Assert.Equal(true, s.LightsOn);
        Assert.Equal(0.0, s.LastEcDrawRate, 9);
    }

    [InstallFact]
    public void A_lamp_with_no_resource_key_still_switches_and_costs_nothing()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        Assert.True(catalogue.TryGet("demo.free", out var def));
        Assert.True(EcConsumerData.BuildByPartName(new[] { def! }).TryGetValue(def!.JoinKey, out var entry));
        Assert.Equal(0.0, entry.RatePerInstance, 12);
        Assert.Equal(EcConsumerData.ModuleNameLight, entry.ModuleType);
    }

    // ---- the colour changer -------------------------------------------------------------------------------------------------

    [InstallFact]
    public void The_colour_changer_reads_its_curves_from_the_config()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        Assert.True(catalogue.TryGet("demo.cabin", out var cabin));
        var spec = ColorChangerSpec.TryRead(cabin!)!;
        Assert.Equal(0.8, spec.AnimRate, 12);
        Assert.Equal(0.8, spec.PositionSpeed, 12);
        // The keys the config declares: (0 0 0 0) at position 0 and (1, 1, 0.7) at position 1.
        var off = spec.ColourAt(0.0);
        Assert.Equal(0f, off.R, 6);
        Assert.Equal(0f, off.G, 6);
        Assert.Equal(0f, off.B, 6);
        var on = spec.ColourAt(1.0);
        Assert.Equal(1f, on.R, 6);
        Assert.Equal(1f, on.G, 6);
        Assert.Equal(0.7f, on.B, 6);
        // A position outside the curve's domain clamps to its end.
        Assert.Equal(1f, spec.ColourAt(5.0).R, 6);
        Assert.Equal(0f, spec.ColourAt(-1.0).B, 6);

        Assert.True(catalogue.TryGet("demo.shield", out var shield));
        Assert.Null(ColorChangerSpec.TryRead(shield!));
    }

    [InstallFact]
    public void The_lamp_config_keys_are_read()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        Assert.True(catalogue.TryGet("demo.lamp", out var lamp));
        var spec = ModuleLightSpec.TryRead(lamp!)!.Value;
        Assert.Equal("spotlight", spec.LightName);
        Assert.Equal(0.5, spec.EcPerSecond, 12);
        Assert.Equal(ModuleLightSpec.DefaultFadeSpeed, spec.BrightenSpeed, 12);
    }

    [InstallFact]
    public void The_stock_light_parts_census()
    {
        if (KspCorpus.InstallRoot is not { } root)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var lamps = catalogue.Parts.Where(p => ModuleLightSpec.TryRead(p) is not null).ToList();
        var cabins = catalogue.Parts.Where(p => ColorChangerSpec.TryRead(p) is not null).ToList();
        _out.WriteLine($"ModuleLight parts: {lamps.Count} of {catalogue.Parts.Count}; light colour changers: {cabins.Count}");
        var byPart = EcConsumerData.BuildByPartName(catalogue.Parts);
        _out.WriteLine($"consumer entries: {byPart.Count}");
        // Every light part is in the join. Two stock lamps (the ground lights) state no draw, so they cost nothing: before plan 373 the join left them out and they could not be switched.
        var free = new List<string>();
        foreach (var lamp in lamps)
        {
            Assert.True(byPart.TryGetValue(lamp.JoinKey, out var entry), lamp.Name);
            if (entry.RatePerInstance <= 0.0)
                free.Add(lamp.Name);
        }
        _out.WriteLine("lamps that state no EC draw: " + string.Join(", ", free));
        Assert.Equal(new[] { "groundLight1", "groundLight2" }, free.OrderBy(n => n, StringComparer.Ordinal).ToArray());
        foreach (var cabin in cabins)
        {
            Assert.True(byPart.TryGetValue(cabin.JoinKey, out var entry), cabin.Name);
            Assert.Equal(0.0, entry.RatePerInstance, 12);
        }
        Assert.True(lamps.Count >= 14, "the 14 ModuleLight parts of the stock install");
        Assert.True(cabins.Count >= 17, "the cockpits, pods and docking ports");
        // The gear lamp: the diffuser name and the rate the config states (0.01 EC/s).
        Assert.True(catalogue.TryGet("SmallGearBay", out var gear));
        var gearSpec = ModuleLightSpec.TryRead(gear!)!.Value;
        Assert.Equal("Lamp", gearSpec.LightMeshRendererName);
        Assert.Equal(0.01, gearSpec.EcPerSecond, 9);
        // The Mark 1 cockpit's colour changer: 0.8 positions a second, (1, 1, 0.7) lit.
        Assert.True(catalogue.TryGet("Mark1Cockpit", out var cockpit));
        var cockpitSpec = ColorChangerSpec.TryRead(cockpit!)!;
        Assert.Equal(0.8, cockpitSpec.AnimRate, 9);
        Assert.Equal(0.7f, cockpitSpec.ColourAt(1.0).B, 5);
        // A heat shield's colour changer drives _BurnColor and is not a light.
        Assert.True(catalogue.TryGet("HeatShield0", out var shield));
        Assert.Null(ColorChangerSpec.TryRead(shield!));
    }

    // ---- the choice of real lights -----------------------------------------------------------------------------------------

    private static List<LightCandidate> Row(int count, double energy, double range, double spacing, double eyeX)
    {
        var list = new List<LightCandidate>();
        for (var i = 0; i < count; i++)
            list.Add(new LightCandidate(energy, range, System.Math.Abs(i * spacing - eyeX)));
        return list;
    }

    [InstallFact]
    public void Select_keeps_to_the_limit_and_takes_the_nearest_of_equal_lamps()
    {
        var lights = Row(10, 1.0, 20.0, 2.0, eyeX: 0.0);
        var real = new bool[10];
        ActiveLightSelector.Select(lights, 3, real);
        Assert.Equal(3, real.Count(r => r));
        Assert.True(real[0] && real[1] && real[2]);
    }

    [InstallFact]
    public void Select_takes_the_brighter_of_two_lamps_at_the_same_distance()
    {
        var lights = new List<LightCandidate> { new(0.3, 20, 5), new(2.0, 20, 5), new(0.8, 20, 5) };
        var real = new bool[3];
        ActiveLightSelector.Select(lights, 1, real);
        Assert.True(real[1]);
        Assert.Equal(1, real.Count(r => r));
    }

    [InstallFact]
    public void Select_never_chooses_a_lamp_that_is_off()
    {
        var lights = new List<LightCandidate> { new(0.0, 20, 1), new(1.0, 20, 50), new(0.0, 20, 2) };
        var real = new bool[3];
        ActiveLightSelector.Select(lights, 3, real);
        Assert.False(real[0]);
        Assert.True(real[1]);
        Assert.False(real[2]);
    }

    [InstallFact]
    public void Select_with_fewer_lamps_than_the_limit_chooses_them_all()
    {
        var lights = Row(5, 1.0, 20.0, 2.0, 0.0);
        var real = new bool[5];
        Assert.Equal(5, ActiveLightSelector.Select(lights, 32, real));
        Assert.All(real, r => Assert.True(r));
    }

    [InstallFact]
    public void Select_gives_the_same_answer_whatever_the_input_order_ties_included()
    {
        var a = new List<LightCandidate> { new(1, 20, 5), new(1, 20, 5), new(1, 20, 5), new(1, 20, 5) };
        var real = new bool[4];
        ActiveLightSelector.Select(a, 2, real);
        Assert.Equal(new[] { true, true, false, false }, real);
    }

    [InstallFact]
    public void A_camera_walking_along_a_row_changes_each_lamp_twice_at_most()
    {
        // 30 equal lamps one metre apart, six real lights, the eye moving 0.01 m a step along the row.
        const int lamps = 30;
        var real = new bool[lamps];
        var perLamp = new int[lamps];
        for (var step = 0; step <= 2900; step++)
        {
            var before = (bool[])real.Clone();
            ActiveLightSelector.Select(Row(lamps, 1.0, 20.0, 1.0, step * 0.01), 6, real);
            Assert.Equal(6, real.Count(r => r));
            for (var i = 0; i < lamps; i++)
                perLamp[i] += before[i] != real[i] ? 1 : 0;
        }
        // A lamp comes on once as the eye approaches and goes out once as it leaves: never on, off and on again (a lamp the eye passes quickly may never be chosen: the keep factor holds the six already real).
        Assert.All(perLamp, n => Assert.InRange(n, 0, 2));
    }

    [InstallFact]
    public void A_jittering_camera_does_not_flip_two_lamps_of_nearly_equal_score()
    {
        // Two lamps, room for one: the eye sits on the line between them and wobbles by a few centimetres.
        var held = new bool[2];
        var heldFlips = 0;
        var fresh = new bool[2];
        var freshFlips = 0;
        var previous = -1;
        for (var step = 0; step < 1000; step++)
        {
            var wobble = System.Math.Sin(step * 0.9) * 0.04;
            var list = new List<LightCandidate> { new(1.0, 20, 5.0 + wobble), new(1.0, 20, 5.0 - wobble) };
            var changed = ActiveLightSelector.Select(list, 1, held);
            heldFlips += step > 0 && changed > 0 ? 1 : 0;

            Array.Clear(fresh);
            ActiveLightSelector.Select(list, 1, fresh);
            var choice = fresh[0] ? 0 : 1;
            freshFlips += previous >= 0 && choice != previous ? 1 : 0;
            previous = choice;
        }
        // A wobble of 0.8 % of the distance never beats the keep factor of 1.3; without a memory the nearer one wins every time the sign flips.
        Assert.Equal(0, heldFlips);
        Assert.True(freshFlips > 200, $"the fresh choice flipped {freshFlips} times");
    }

    [InstallTheory]
    [InlineData(true, 0.0, 2.5, 0.1, 0.25)]
    [InlineData(true, 0.9, 2.5, 0.1, 1.0)]
    [InlineData(false, 1.0, 2.5, 0.1, 0.75)]
    [InlineData(false, 0.1, 2.5, 0.1, 0.0)]
    public void Fade_moves_at_the_configured_speed_and_stops_at_the_ends(bool on, double level, double speed, double dt, double expected) =>
        Assert.Equal(expected, ActiveLightSelector.Fade(level, on, speed, dt), 9);

    [InstallFact]
    public void Fade_with_an_infinite_speed_jumps()
    {
        Assert.Equal(1.0, ActiveLightSelector.Fade(0.0, true, double.PositiveInfinity, 0.001), 12);
        Assert.Equal(0.0, ActiveLightSelector.Fade(1.0, false, double.PositiveInfinity, 0.001), 12);
    }
}
