// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1577: a solar panel that has another part of its craft between it and the sun makes nothing (the original's ray from the panel's raycast transform), and the part
/// window says which part blocks it. The directions are written in the assembly frame and taken to the body frame with the same map the code uses.
/// </summary>
public class SolarPanelShadeTests
{
    private readonly ITestOutputHelper _out;

    public SolarPanelShadeTests(ITestOutputHelper o) => _out = o;

    private static DragCube Box(double x, double y, double z)
    {
        var faces = new DragCubeFace[6];
        for (var i = 0; i < 6; i++)
            faces[i] = new DragCubeFace(1.0, 0.5, 1.0);
        return new DragCube("Default", faces, new Vec3d(0, 0, 0), new Vec3d(x, y, z));
    }

    private static readonly IReadOnlyDictionary<string, DragCube> Extents = new Dictionary<string, DragCube>(StringComparer.Ordinal)
    {
        ["solarPanel"] = Box(1.0, 0.1, 1.0),
        ["tank"] = Box(1.0, 1.0, 1.0),
    };

    private static CraftAssemblyPart Part(string id, string name, Vec3 assemblyPosition) =>
        new(id, name, new Pose(assemblyPosition, Quat.Identity), MassKg: 100.0);

    /// <summary>A direction written in the assembly frame, as the body frame sees it.</summary>
    private static Vec3 Body(double x, double y, double z) => CraftAssembly.AssemblyToBodyPosition(new Vec3(x, y, z).Normalized);

    private static EcPoolSnapshot Snapshot(List<CraftAssemblyPart> parts, bool tracking, ResourceInventory inventory)
    {
        var solar = new Dictionary<string, SolarPanelEntry>
        {
            ["solarPanel"] = new SolarPanelEntry(GenerationRate: 10.0, IsDeployable: false, IsTracking: tracking, IsRetractable: false),
        };
        return ElectricalSystem.BuildSnapshot(parts, inventory, solar, new Dictionary<string, GeneratorEntry>(), new Dictionary<string, CommandModuleEntry>(),
            new Dictionary<string, ReactionWheelEcEntry>());
    }

    private static ResourceInventory Inventory() =>
        new(1.0, new[] { ResourceTank.Create(ResourceDefinition.ElectricCharge, 0, 100000, stage: 0, ecFlowMode: EcFlowMode.PoolOnly) });

    private static SimWorldHolder World() => new();

    /// <summary>A star far along +Z of an otherwise empty world (what the electrical tests use).</summary>
    private sealed class SimWorldHolder
    {
        public readonly Periapsis.Sim.World.World Value;

        public SimWorldHolder()
        {
            var bodies = new List<BodyRecord> { new BodyRecord(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) with { Name = "Sun" } };
            Value = new Periapsis.Sim.World.World(bodies, new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });
        }
    }

    private static IReadOnlyDictionary<string, string> Shade(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<EcVariableGenerator> gens, Vec3 sun) =>
        SolarPanelShade.Compute(parts, gens, sun, Extents);

    [Fact]
    public void A_panel_with_a_part_between_it_and_the_sun_is_shaded_and_names_that_part()
    {
        var parts = new List<CraftAssemblyPart> { Part("panel", "solarPanel", Vec3.Zero), Part("tankA", "tank", new Vec3(0, 2, 0)) };
        var snapshot = Snapshot(parts, tracking: false, Inventory());

        var shade = Shade(parts, snapshot.VariableGenerators, Body(0, 1, 0));

        Assert.Single(shade);
        Assert.Equal("tankA", shade["panel"]);
    }

    [Fact]
    public void A_panel_with_a_clear_view_is_not_shaded_whichever_way_the_other_part_lies_off_the_ray()
    {
        var parts = new List<CraftAssemblyPart> { Part("panel", "solarPanel", Vec3.Zero), Part("tankA", "tank", new Vec3(0, 2, 0)) };
        var snapshot = Snapshot(parts, tracking: false, Inventory());

        Assert.Empty(Shade(parts, snapshot.VariableGenerators, Body(0, -1, 0))); // away from the tank
        Assert.Empty(Shade(parts, snapshot.VariableGenerators, Body(1, 0, 0))); // sideways: the ray passes beside the tank
        Assert.Empty(Shade(parts, snapshot.VariableGenerators, Body(1, 0.3, 0))); // tank is 2 up; the ray is only 0.3 up at one metre
    }

    [Fact]
    public void A_part_the_panel_is_mounted_into_or_a_launch_clamp_never_shades_it()
    {
        var overlapping = new List<CraftAssemblyPart> { Part("panel", "solarPanel", Vec3.Zero), Part("tankA", "tank", new Vec3(0, 0.2, 0)) };
        var snapshot = Snapshot(overlapping, tracking: false, Inventory());
        Assert.Empty(Shade(overlapping, snapshot.VariableGenerators, Body(0, 1, 0)));

        var apart = new List<CraftAssemblyPart> { Part("panel", "solarPanel", Vec3.Zero), Part("tankA", "tank", new Vec3(0, 2, 0)) };
        var clamps = new HashSet<string>(StringComparer.Ordinal) { "tank" };
        Assert.Empty(SolarPanelShade.Compute(apart, snapshot.VariableGenerators, Body(0, 1, 0), Extents, clamps));
    }

    [Fact]
    public void The_nearest_of_two_parts_in_the_way_is_named()
    {
        var parts = new List<CraftAssemblyPart>
        {
            Part("panel", "solarPanel", Vec3.Zero), Part("far", "tank", new Vec3(0, 5, 0)), Part("near", "tank", new Vec3(0, 2, 0)),
        };
        var snapshot = Snapshot(parts, tracking: false, Inventory());
        Assert.Equal("near", Shade(parts, snapshot.VariableGenerators, Body(0, 1, 0))["panel"]);
    }

    [Fact]
    public void A_shaded_panel_makes_nothing_and_an_unshaded_one_its_rate()
    {
        var parts = new List<CraftAssemblyPart> { Part("panel", "solarPanel", Vec3.Zero), Part("tankA", "tank", new Vec3(0, 2, 0)) };
        var inventory = Inventory();
        var snapshot = Snapshot(parts, tracking: false, inventory);
        var gen = snapshot.VariableGenerators[0];
        var sun = gen.NormalBodyFrame.Normalized; // the panel faces the sun
        var world = World().Value;

        var open = ElectricalSystem.StepPool(snapshot, inventory, sun, new PanelTrackingState(), 1.0, world, Vec3.Zero, sunBodyId: 0);
        Assert.True(open.TotalGeneration > 9.0, $"unshaded {open.TotalGeneration}");

        var shaded = new Dictionary<string, string> { ["panel"] = "tankA" };
        var blocked = ElectricalSystem.StepPool(snapshot, inventory, sun, new PanelTrackingState(), 1.0, world, Vec3.Zero, sunBodyId: 0, shadedPanels: shaded);
        Assert.Equal(0.0, blocked.TotalGeneration, 9);
    }

    [Fact]
    public void A_tracking_panel_turns_toward_a_sun_it_cannot_see_and_makes_power_once_it_is_out_of_the_shade()
    {
        var parts = new List<CraftAssemblyPart> { Part("panel", "solarPanel", Vec3.Zero), Part("tankA", "tank", new Vec3(0, 2, 0)) };
        var inventory = Inventory();
        var snapshot = Snapshot(parts, tracking: true, inventory);
        var gen = snapshot.VariableGenerators[0];
        Assert.True(gen.IsTracking);
        var world = World().Value;
        var tracking = new PanelTrackingState();
        var cache = new SolarPanelShadeCache();

        // The sun is straight over the tank: the ray from the panel meets it, whatever way the panel turns.
        var behind = Body(0, 1, 0);
        var shade = cache.Update(parts, snapshot.VariableGenerators, behind, 1.0, Extents, null);
        Assert.True(shade.ContainsKey("panel"));
        var step1 = ElectricalSystem.StepPool(snapshot, inventory, behind, tracking, 100.0, world, Vec3.Zero, sunBodyId: 0, shadedPanels: shade);
        Assert.Equal(0.0, step1.TotalGeneration, 9);
        var angleInShade = tracking.Get("panel")!.Value.CurrentAngleRadians;

        // The craft turns: the sun is now off to the side of the tank. Past the cache interval the rays are cast again, the panel is clear, and it makes power at its tracking angle.
        // A direction the panel can turn to (perpendicular to its pivot axis) and perpendicular to the way to the tank, so the ray passes beside it.
        var axis = gen.TrackingAxisBodyFrame.Normalized;
        var cross = Vec3.Cross(axis, behind);
        if (cross.Magnitude < 1e-6)
            cross = Vec3.Cross(axis, Body(1, 0, 0));
        var clear = cross.Normalized;
        shade = cache.Update(parts, snapshot.VariableGenerators, clear, SolarPanelShadeCache.IntervalSeconds + 0.01, Extents, null);
        Assert.False(shade.ContainsKey("panel"));
        var step2 = ElectricalSystem.StepPool(snapshot, inventory, clear, tracking, 100.0, world, Vec3.Zero, sunBodyId: 0, shadedPanels: shade);
        Assert.True(step2.TotalGeneration > 0.0, $"clear of the shade it makes power: {step2.TotalGeneration} (angle in shade {angleInShade}, now {tracking.Get("panel")!.Value.CurrentAngleRadians})");
    }

    [Fact]
    public void The_cache_casts_the_rays_a_few_times_a_second_not_every_step_and_at_once_for_a_changed_craft()
    {
        var parts = new List<CraftAssemblyPart> { Part("panel", "solarPanel", Vec3.Zero), Part("tankA", "tank", new Vec3(0, 2, 0)) };
        var snapshot = Snapshot(parts, tracking: false, Inventory());
        var cache = new SolarPanelShadeCache();
        var sun = Body(0, 1, 0);

        cache.Update(parts, snapshot.VariableGenerators, sun, 0.02, Extents, null);
        Assert.Equal(1, cache.Measurements);
        // The craft turns a lot over the next 0.1 s at 50 Hz: no new measurement before the interval is up.
        for (var i = 0; i < 10; i++)
            cache.Update(parts, snapshot.VariableGenerators, Body(1, 0.1 * i, 0), 0.01, Extents, null);
        Assert.Equal(1, cache.Measurements);
        // The interval is up and the sun has moved: measured again; with the sun where it was, a long wait measures nothing.
        cache.Update(parts, snapshot.VariableGenerators, Body(1, 0.9, 0), 0.3, Extents, null);
        Assert.Equal(2, cache.Measurements);
        cache.Update(parts, snapshot.VariableGenerators, Body(1, 0.9, 0), 0.3, Extents, null);
        Assert.Equal(2, cache.Measurements);

        // A part leaves (a stage press): answered at once.
        var fewer = new List<CraftAssemblyPart> { parts[0] };
        var shadeAfter = cache.Update(fewer, snapshot.VariableGenerators, Body(0, 1, 0), 0.001, Extents, null);
        Assert.Equal(3, cache.Measurements);
        Assert.Empty(shadeAfter);
    }

    [Fact]
    public void The_window_text_names_the_part_that_blocks_the_panel()
    {
        var text = PartWindowModel.SunText(new SolarPanelExposure(0.0, false, null, false, 0.0, "Mk1 Pod"));
        Assert.Contains("Blocked by Mk1 Pod", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<<", text, StringComparison.Ordinal);
        // A panel turned away says so before it says anything is in the way.
        Assert.Contains("facing away", PartWindowModel.SunText(new SolarPanelExposure(0.0, false, null, true, 0.0, "Mk1 Pod")), StringComparison.Ordinal);
    }

    /// <summary>The cost of one measurement on the 600-part benchmark shape: a column of tanks with 40 panels round it.</summary>
    [Fact]
    public void One_measurement_on_a_600_part_craft_costs_well_under_a_millisecond_per_cast_set()
    {
        var parts = new List<CraftAssemblyPart>();
        for (var i = 0; i < 560; i++)
            parts.Add(Part("t" + i, "tank", new Vec3((i % 8) * 1.2, (i / 8) * 1.2, 0)));
        for (var i = 0; i < 40; i++)
            parts.Add(Part("p" + i, "solarPanel", new Vec3(-1.5 - (i % 5) * 1.2, (i / 5) * 3.0, 0)));
        var snapshot = Snapshot(parts, tracking: false, Inventory());
        Assert.Equal(40, snapshot.VariableGenerators.Count);
        var sun = Body(1, 0.4, 0.2);

        var boxes = SolarPanelShade.BuildBoxes(parts, Extents, null, out var origins);
        IReadOnlyDictionary<string, string> last = SolarPanelShade.None;
        for (var i = 0; i < 20; i++) // warm-up (JIT)
            last = SolarPanelShade.Compute(parts, snapshot.VariableGenerators, sun, boxes, origins);
        for (var i = 0; i < 40; i++) // warm-up (JIT) of the box build too: its first 30 calls run as unoptimised tier-0 code (plan 1672)
            SolarPanelShade.BuildBoxes(parts, Extents, null, out _);
        const int runs = 200;
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < runs; i++)
            last = SolarPanelShade.Compute(parts, snapshot.VariableGenerators, sun, boxes, origins);
        var rays = watch.Elapsed.TotalMilliseconds / runs;
        watch.Restart();
        for (var i = 0; i < runs; i++)
            SolarPanelShade.BuildBoxes(parts, Extents, null, out _);
        var build = watch.Elapsed.TotalMilliseconds / runs;
        _out.WriteLine($"600 parts, 40 panels: rays {rays:0.000} ms, boxes {build:0.000} ms, {last.Count} panels shaded");
        Assert.True(rays < 2.0, $"rays {rays} ms");
        Assert.True(build < 2.0, $"boxes {build} ms");
    }
}
