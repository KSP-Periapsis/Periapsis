// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 225: a spooling-down engine keeps its thrust but burns no propellant (fuel follows
/// <c>min(output, target)</c>), and an engine without spool keys on the same craft follows the vessel throttle exactly.
/// </summary>
public class JetSpoolFuel225Tests
{
    private const string RocketParts = """
        PART
        {
            name = rocket
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 200
                atmosphereCurve
                {
                    key = 0 320
                    key = 1 250
                }
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                PROPELLANT
                {
                    name = Oxidizer
                    ratio = 1.1
                }
            }
        }
        """;

    private static readonly Dictionary<string, double> PlanDensities = new()
    {
        ["LiquidFuel"] = 5.0,
        ["Oxidizer"] = 5.0,
    };

    private static ResourceInventory RocketInventory() => new(1000, new[]
    {
        ResourceTank.Create(ResourceDefinition.Create("LiquidFuel", 5.0), 360, 360),
        ResourceTank.Create(ResourceDefinition.Create("Oxidizer", 5.0), 440, 440),
    });

    private static ActiveEngines.ThrusterGroup RocketGroup(ResourceInventory inv)
    {
        var parts = new[] { new CraftAssemblyPart("eng", "rocket", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 0) };
        return ActiveEngines.BuildThrusterGroups(
            parts, new HashSet<string>(StringComparer.Ordinal) { "eng" }, PartCatalogue.FromText(RocketParts).ByName,
            null, inv, PlanDensities)[0];
    }

    private static ActiveEngines.ThrusterGroup Stamped(
        ActiveEngines.ThrusterGroup g, double? effective, double? fuel) =>
        new(g.Thruster, g.FeedTankIndices, g.EnginePartIndices) { EffectiveThrottle = effective, FuelThrottle = fuel };

    [Fact]
    public void A_group_with_thrust_but_no_fuel_throttle_pushes_and_drains_nothing()
    {
        var inv = RocketInventory();
        var g = Stamped(RocketGroup(inv), effective: 0.8, fuel: 0.0);
        var state = new PhysicsState(1, new Vec3(600000 + 1e6, 0, 0), Vec3.Zero, 0, inv.TotalMassKg);

        // The session passes the larger of the vessel throttle and the spooled output as the gate.
        var (after, invAfter, _) = PoweredPhysics.Step(state, inv, 0, 0.5, g.Thruster, firing: true, throttle: 0.8,
            thrustDirectionOverride: Vec3.UnitX, thrusterGroups: new[] { g });

        Assert.True(after.Velocity.X > 1.0, $"coasting engine must still push: {after.Velocity.X}");
        Assert.True(System.Math.Abs(invAfter.TotalMassKg - inv.TotalMassKg) < 1e-9);
    }

    [Fact]
    public void Spool_up_flow_follows_the_output_as_before()
    {
        var inv = RocketInventory();
        var g = Stamped(RocketGroup(inv), effective: 0.5, fuel: 0.5);
        var state = new PhysicsState(1, new Vec3(600000 + 1e6, 0, 0), Vec3.Zero, 0, inv.TotalMassKg);

        var (_, invAfter, _) = PoweredPhysics.Step(state, inv, 0, 1.0, g.Thruster, firing: true, throttle: 1.0,
            thrustDirectionOverride: Vec3.UnitX, thrusterGroups: new[] { g });
        var burned = inv.TotalMassKg - invAfter.TotalMassKg;
        Assert.True(System.Math.Abs(burned - 0.5 * 200_000.0 / (320.0 * SimpleThruster.StandardGravity)) < 1e-6);
    }

    // ── Session: a rocket section beside a spooling jet section ────────────────

    private static string EnginePart(string name, string keys) => $@"
PART
{{
    name = {name}
    title = Spool Test Engine
    category = Engine
    mass = 1.5
    MODULE
    {{
        name = ModuleEnginesFX
        maxThrust = 200
        {keys}
        PROPELLANT
        {{
            name = LiquidFuel
            ratio = 1
        }}
        atmosphereCurve
        {{
            key = 0 300
        }}
    }}
    RESOURCE
    {{
        name = LiquidFuel
        amount = 800
        maxAmount = 800
        flowMode = ALL_VESSEL
    }}
}}";

    private static readonly string SessionParts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }
        PART
        {
            name = test.dec
            title = Test Decoupler
            category = Coupling
            mass = 0.05
            fuelCrossFeed = False
            MODULE
            {
                name = ModuleDecouple
                ejectionForce = 200
            }
        }
        """
        + EnginePart("test.fan", "engineAccelerationSpeed = 0.2\n        engineDecelerationSpeed = 0.4")
        + EnginePart("test.plain", "");

    private const string StockResourcesText = """
        RESOURCE_DEFINITION
        {
            name = LiquidFuel
            density = 0.005
        }
        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    private const string CraftText = @"ship = Spool Test
version = periapsis-test
type = VAB

PART
{
    part = test.pod_1
    pos = 0,0,0
    rot = 0,0,0,1
    link = test.fan_2
}
PART
{
    part = test.fan_2
    pos = 0,-2,0
    rot = 0,0,0,1
    link = test.pod_1
    link = test.dec_3
}
PART
{
    part = test.dec_3
    pos = 0,-3,0
    rot = 0,0,0,1
    link = test.fan_2
    link = test.plain_4
}
PART
{
    part = test.plain_4
    pos = 0,-4,0
    rot = 0,0,0,1
    link = test.dec_3
}
";

    [Fact]
    public void A_rocket_group_beside_a_spooling_jet_group_stops_burning_on_the_cut()
    {
        var catalogue = PartCatalogue.FromText(SessionParts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(StockResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-225-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "mixed.craft");
        System.IO.File.WriteAllText(craftPath, CraftText);
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 0, bodiesConfigText: TestCraftHelper.TestBodiesText, spawnOnPad: true,
            elevationSampler: null, externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: densities, physicsConfig: DragCubeSamplerTests.Fixture());
        s.UnlimitedPropellant = false;

        s.SetControls(s.CurrentControls with { Throttle = 1.0 });
        for (var i = 0; i < 1500; i++)
            s.Step(0.02);   // 30 s: the jet is near full output
        Assert.True(s.AppliedThrustNewtons > 300_000.0, $"both engines should burn: {s.AppliedThrustNewtons} N");

        s.SetControls(s.CurrentControls with { Throttle = 0.0 });
        var massBefore = s.PrimaryInventory!.TotalMassKg;
        s.Step(0.02);

        // The rocket (200 kN) is cut at once; the jet coasts on its rotor, so at most its own 200 kN remains.
        Assert.True(s.AppliedThrustNewtons < 200_000.0 * 1.0001,
            $"the rocket kept burning after the cut: {s.AppliedThrustNewtons} N");
        Assert.True(s.AppliedThrustNewtons > 0.5 * 200_000.0, "the spooling jet must still push");
        Assert.True(System.Math.Abs(s.PrimaryInventory!.TotalMassKg - massBefore) < 1e-6,
            "neither the rocket nor the coasting jet may burn propellant after the cut");
    }
}
