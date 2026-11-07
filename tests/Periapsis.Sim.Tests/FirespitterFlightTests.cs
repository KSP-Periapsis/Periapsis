// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Mod.Firespitter;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1484: the Firespitter wheel's model (the collider chunk and its place in the object tree) and a biplane of the pack's parts flown in a session on the modded test copy
/// (<c>PERIAPSIS_MOD_CORPUS</c>; skipped without it). The numbers are worked out from the published module rules (<see cref="FirespitterModules"/>), not read back.
/// </summary>
public class FirespitterFlightTests
{
    private readonly ITestOutputHelper _out;

    public FirespitterFlightTests(ITestOutputHelper output) => _out = output;

    private static ObjectNode Node(string name, float[] rotation, IReadOnlyList<ObjectNode>? children = null, IReadOnlyList<RawObjectChunk>? raw = null) =>
        new(name, new float[3], rotation, new float[] { 1, 1, 1 }, Array.Empty<MeshData>(), children ?? Array.Empty<ObjectNode>(), rawChunks: raw);

    [Fact]
    public void The_collider_down_axis_is_its_own_minus_y_carried_through_its_parents()
    {
        // The biplane gear's chain: the hub turned minus 90 degrees about X, the collider a half turn about (1, 0, 1): the collider's Y ends up on the part's Z, so its down is the part's -Z.
        var payload = new byte[FirespitterWheelGeometry.PayloadBytes];
        BitConverter.GetBytes(0.55f).CopyTo(payload, 4);
        BitConverter.GetBytes(0.055f).CopyTo(payload, 8);
        var collider = Node("wheelCollider", new[] { 0.7071068f, 0f, 0.7071068f, 0f }, raw: new[] { new RawObjectChunk(FirespitterWheelGeometry.WheelColliderTag, payload) });
        var rim = Node("Rim", new[] { 0.7071068f, 0f, 0f, -0.7071068f }, new[] { collider });
        var strut = Node("Strut", new[] { 0f, 0f, 0f, 1f }, new[] { rim });
        var root = Node("BiplaneGear", new[] { 0f, 0f, 0f, 1f }, new[] { strut });
        var geometry = FirespitterWheelGeometry.Find(root, "wheelCollider", 1.0);
        Assert.NotNull(geometry);
        Assert.Equal(0.55, geometry!.Radius, 6);
        Assert.Equal(0.055, geometry.SuspensionDistance, 6);
        Assert.Equal(0.0, geometry.DownX, 6);
        Assert.Equal(0.0, geometry.DownY, 6);
        Assert.Equal(-1.0, geometry.DownZ, 6);
        Assert.Null(FirespitterWheelGeometry.Find(root, "nothing", 1.0));
    }

    [Fact]
    public void A_wheel_spec_takes_radius_travel_and_down_from_the_model_geometry()
    {
        const string gear = """
            PART
            {
                name = test.gear
                category = Utility
                MODULE
                {
                    name = FSwheel
                    hasMotor = False
                }
            }
            """;
        var def = PartCatalogue.FromText(gear).ByName["test_gear"];
        Assert.True(WheelPartData.TryParseWheel(def, out var placeholder));
        Assert.Null(placeholder.SuspensionAxisLocal);
        def.SetWheelModelGeometry(new WheelModelGeometry(0.55, 0.055, 0.0, 0.0, -1.0));
        Assert.True(WheelPartData.TryParseWheel(def, out var wheel));
        Assert.Equal(0.55, wheel.RadiusMetres, 9);
        Assert.Equal(0.055, wheel.SuspensionDistanceMetres, 9);
        Assert.Equal((0.0, 0.0, -1.0), wheel.SuspensionAxisLocal!.Value);
    }

    [ModCorpusFact]
    [Trait("Tier", "Slow")]
    public void The_wheel_collider_chunk_closes_its_object_so_the_wheel_is_the_colliders_sibling_in_the_biplane_gear()
    {
        // The chunk is 80 bytes with its tag (it was read as 84, which took the object's own close marker for its last word and made the next object its child).
        var path = Path.Combine(ModCompatibilityDocTests.CorpusRoot()!, "GameData", "Firespitter", "Parts", "Wheel", "FS_BiplaneGear", "model.mu");
        var root = ModelExtractCache.ExtractFile(path).RootObject!;
        ObjectNode Find(ObjectNode n, string name) => n.Name == name ? n : n.Children.Select(c => Find(c, name)).FirstOrDefault(c => c is not null)!;
        var rim = Find(root, "Rim");
        Assert.Equal(new[] { "wheelCollider", "Wheel" }, rim.Children.Select(c => c.Name).ToArray());
        Assert.Empty(Find(root, "wheelCollider").Children);
        Assert.Contains("Bounds", root.Children.Select(c => c.Name)); // the bounds box hangs on the part's root, not under the strut
        var geometry = FirespitterWheelGeometry.Find(root, "wheelCollider", 1.0);
        Assert.NotNull(geometry);
        _out.WriteLine($"biplane gear: radius {geometry!.Radius:F3} m, travel {geometry.SuspensionDistance:F3} m, down ({geometry.DownX:F2}, {geometry.DownY:F2}, {geometry.DownZ:F2})");
        Assert.Equal(0.55, geometry.Radius, 4);
        Assert.Equal(0.055, geometry.SuspensionDistance, 4);
        Assert.Equal(-1.0, geometry.DownZ, 4);
    }

    [InstallFact]
    [Trait("Tier", "Install")]
    public void The_stock_gear_models_have_their_wheel_collider_without_children()
    {
        // GearSmall, GearLarge, GearFree and a rover wheel hung their whole model under the collider before (the same missing close marker).
        var gameData = Path.Combine(KspCorpus.InstallRootRequired, "GameData");
        foreach (var path in Directory.GetFiles(Path.Combine(gameData, "Squad", "Parts", "Wheel"), "*.mu", SearchOption.AllDirectories))
        {
            var root = ModelExtractCache.ExtractFile(path).RootObject!;
            void Walk(ObjectNode n)
            {
                if (n.RawChunks.Any(c => c.Tag == FirespitterWheelGeometry.WheelColliderTag))
                    Assert.True(n.Children.Count == 0, Path.GetFileName(path) + ": " + n.Name + " has children " + string.Join(",", n.Children.Select(c => c.Name)));
                foreach (var c in n.Children)
                    Walk(c);
            }
            Walk(root);
        }
    }

    // ---- a biplane of the pack's own parts in a session ------------------------------------------------------------------------

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Periapsis.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray());
    }

    [ModCorpusFact]
    [Trait("Tier", "Slow")]
    public void The_biplane_winds_up_after_the_stage_and_gives_the_published_thrust_and_fuel_flow()
    {
        var root = ModCompatibilityDocTests.CorpusRoot()!;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, ElevationCatalog = Periapsis.Data.Scene.BodyElevationCatalog.Load(root), CraftPath = RepoFile("tools", "bench", "firespitter-biplane.craft"),
            RequestRunway = true, SpawnOnPad = true,
        });
        var s = result.Session;
        var parts = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
        var engine = parts.Single(p => p.PartName == "FS_BiplaneEngine").PartInstanceId;
        const double dt = 1.0 / 50.0;
        // The runway deck is the head's (its surface objects are not in a bare session: a craft left on the terrain there falls onto it and breaks), so the craft flies: put level at 500 m, 60 m/s every tick.
        void Run(double seconds, double throttle, bool stage = false)
        {
            for (var i = 0; i < (int)System.Math.Round(seconds / dt); i++)
            {
                Plane355.Place(s, 500.0, 60.0, 0.0);
                s.SetControls(new FlightControls(throttle, s.CurrentControls.Attitude, 0, 0, 0, StageRequested: stage && i == 0));
                s.Step(dt);
            }
        }

        Run(1.0, 0.0);
        Assert.Equal(5, s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.Count);
        Assert.Null(s.EngineRpm(engine)); // not staged: nothing winds
        Run(dt, 0.0, stage: true);
        Assert.True(s.EngineReadouts().Single(r => r.PartInstanceId == engine).Activated, "the stage activates the engine");

        // Seven seconds later the rotor has risen 40/600 a second: 0.467 (less the tick the stage took). No throttle, no thrust, and the fuel is not touched.
        var fuelBefore = Fuel(s);
        Run(7.0 - dt, 0.0);
        _out.WriteLine($"rotor share after 7 s {s.EngineRpm(engine):F4}");
        Assert.InRange(s.EngineRpm(engine)!.Value, 0.46, 0.475);
        Assert.Equal(0.0, s.EngineOutputFraction(engine) ?? 0.0, 6);
        Assert.Equal(fuelBefore, Fuel(s), 6);
        Run(10.0, 0.0);
        Assert.Equal(1.0, s.EngineRpm(engine)!.Value, 6);

        // Half throttle: the thrust share is the throttle times its curve (the throttle again, 0.25) of the 25 kN, times the air (full at 500 m: the curve is 1 from 0.9 kg/m3) and the speed curve
        // (60 m/s over 340 is Mach 0.18 on the 0,1;300,0.8;450,0 line: 0.96), and the fuel burns by the published rate (0.025 * 25 * 0.066 a second at full thrust, the curve's value at 0.25 of it).
        var burnStart = Fuel(s);
        Run(1.0, 0.5);
        Assert.InRange(s.EngineOutputFraction(engine)!.Value, 0.24, 0.26);
        var expectedThrust = 25000.0 * 0.25 * 0.96;
        _out.WriteLine($"thrust {s.AppliedThrustNewtons:F0} N (about {expectedThrust:F0})");
        Assert.InRange(s.AppliedThrustNewtons, 0.9 * expectedThrust, 1.1 * expectedThrust);
        Run(9.0, 0.5);
        var burned = burnStart - Fuel(s);
        var expected = (0.0001 + (0.025 - 0.0001) * 0.25) * 25.0 * 0.066 * 10.0;
        _out.WriteLine($"fuel burned in 10 s {burned:F4} units (published {expected:F4})");
        Assert.InRange(burned, 0.9 * expected, 1.1 * expected);
    }

    private static double Fuel(DemoFreePlaySession s) =>
        s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Inventory!.Tanks.Where(t => t.Definition.Name == "LiquidFuel").Sum(t => t.Amount);

    [ModCorpusFact]
    [Trait("Tier", "Slow")]
    public void The_pack_leaves_the_unsupported_report_for_the_modules_this_plan_built()
    {
        var root = ModCompatibilityDocTests.CorpusRoot()!;
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;
        var names = catalogue.Modules.Unsupported.Select(u => u.Name).ToHashSet();
        foreach (var name in new[] { "FSengine", "FSplanePropellerSpinner", "FSalternator", "FSwheel", "FSwheelAlignment" })
            Assert.DoesNotContain(name, names);
        var engines = catalogue.Parts.Count(p => ModuleSupport.ModuleNamesOf(p).Contains("FSengine"));
        var wheels = catalogue.Parts.Count(p => ModuleSupport.ModuleNamesOf(p).Contains("FSwheel"));
        var spinners = catalogue.Parts.Count(p => ModuleBehaviourRegistry.PropSpinsOf(p).Any(s => s.FollowsEngineRotor));
        _out.WriteLine($"Firespitter parts with an engine {engines}, a wheel {wheels}, a propeller spinner {spinners}; unsupported module names left in the whole copy: {names.Count}");
        Assert.True(engines >= 5 && wheels >= 8 && spinners >= 10);
        // Every engine of the pack is a stock engine to the sim now (so it stages), and every wheel a wheel.
        foreach (var part in catalogue.Parts.Where(p => ModuleSupport.ModuleNamesOf(p).Contains("FSengine")))
            Assert.True(DemoEngineModule.TryParseStockEngine(part, out var spec) && spec is { Rpm: not null, MaxThrustKiloNewtons: > 0 }, part.Name);
        foreach (var part in catalogue.Parts.Where(p => ModuleSupport.ModuleNamesOf(p).Contains("FSwheel")))
            Assert.True(WheelPartData.TryParseWheel(part, out _), part.Name);
    }
}
