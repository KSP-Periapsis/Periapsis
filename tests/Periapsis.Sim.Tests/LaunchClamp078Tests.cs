// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 078 Block B: launch clamps through the session. A synthetic craft carries a probe with an engine,
/// a fuel tank with EC, a reaction wheel that draws EC, and two clamps. Each clamp generates 1 EC/s as a
/// ground fixture, which is the stock module's rate and a test value here.
/// </summary>
public class LaunchClamp078Tests
{
    // Part masses are stock tonnes. Probe 1.5 kg, tank 4.0 kg, wheel 0.5 kg, each clamp 1.0 kg.
    // Dry mass of the craft without its clamps is 6.0 kg.
    private const double CraftDryMassWithoutClampsKg = 6.0;
    private const double ClampDryMassKg = 1.0;

    // Clamp EC rate (EC/s) from its ModuleGenerator, and the wheel's EC rate at full demand.
    private const double ClampEcRatePerSecond = 1.0;
    private const double WheelEcRatePerSecond = 0.5;

    private const double StepSeconds = 1.0 / 30.0;

    private const string PartsText = """
        PART
        {
            name = demo.probeCore
            title = Demo Probe Core
            category = Pods
            mass = 0.0015
            MODULE
            {
                // Plan 121: an uncrewed craft is steered only through a command part with charge, so the probe
                // core is one. No RESOURCE block: it draws nothing, and the EC accounting below is unchanged.
                name = ModuleCommand
                minimumCrew = 0
            }
            MODULE
            {
                name = demo.engine
                resource = LiquidFuel
                isp = 250
                massFlow = 0.059
            }
        }

        PART
        {
            name = demo.fuelTank
            title = Demo Fuel Tank
            category = FuelTank
            mass = 0.004
            RESOURCE
            {
                name = LiquidFuel
                amount = 30
                maxAmount = 30
                flowMode = ALL_VESSEL
                stage = 0
            }
            RESOURCE
            {
                name = ElectricCharge
                amount = 50
                maxAmount = 100
                flowMode = ALL_VESSEL
                stage = 0
            }
        }

        PART
        {
            name = demo.wheel
            title = Demo Reaction Wheel
            category = Control
            mass = 0.0005
            MODULE
            {
                name = ModuleReactionWheel
                PitchTorque = 0.5
                YawTorque = 0.5
                RollTorque = 0.5
                RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.5
                }
            }
        }

        PART
        {
            name = demo.launchClamp
            title = Demo Launch Clamp
            category = Coupling
            mass = 0.001
            MODULE
            {
                name = LaunchClamp
                anim_decouple_name = decouple
                trf_towerPivot_name = pivot
                trf_towerStretch_name = stretch
                trf_anchor_name = anchor
                trf_animationRoot_name = root
            }
            MODULE
            {
                name = ModuleGenerator
                isAlwaysActive = true
                isGroundFixture = true
                OUTPUT_RESOURCE
                {
                    name = ElectricCharge
                    rate = 1
                }
            }
        }
        """;

    private const string CraftText = """
        ship = Clamp Test
        version = periapsis-demo
        type = VAB
        description = Synthetic craft for plan 078 launch clamp tests (not stock).

        PART
        {
            part = demo.probeCore_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = demo.fuelTank_2
            link = demo.wheel_3
            link = demo.launchClamp_4
            link = demo.launchClamp_5
        }

        PART
        {
            part = demo.fuelTank_2
            pos = 0,2,0
            rot = 0,0,0,1
            attN = node_stack_top,demo.probeCore_1
        }

        PART
        {
            part = demo.wheel_3
            pos = 0,-0.5,0
            rot = 0,0,0,1
            attN = node_wheel,demo.probeCore_1
        }

        PART
        {
            part = demo.launchClamp_4
            pos = 0.5,0,0
            rot = 0,0,0,1
            attN = node_clamp_a,demo.probeCore_1
            istg = 0
        }

        PART
        {
            part = demo.launchClamp_5
            pos = -0.5,0,0
            rot = 0,0,0,1
            attN = node_clamp_b,demo.probeCore_1
            istg = 0
        }
        """;

    private const string NoClampCraftText = """
        ship = Clamp Test Control
        version = periapsis-demo
        type = VAB
        description = Same craft as CraftText without its clamps (plan 078 control).

        PART
        {
            part = demo.probeCore_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = demo.fuelTank_2
            link = demo.wheel_3
        }

        PART
        {
            part = demo.fuelTank_2
            pos = 0,2,0
            rot = 0,0,0,1
            attN = node_stack_top,demo.probeCore_1
        }

        PART
        {
            part = demo.wheel_3
            pos = 0,-0.5,0
            rot = 0,0,0,1
            attN = node_wheel,demo.probeCore_1
        }
        """;

    private sealed record Built(DemoFreePlaySession Session, string CraftPath, PartCatalogue Catalogue, System.Collections.Generic.IReadOnlyDictionary<string, double> Densities);

    private static Built Create(string craftText, bool spawnOnPad = true)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var dir = Path.Combine(Path.GetTempPath(), "periapsis-clamp078-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "clamp-craft.craft");
        File.WriteAllText(craftPath, craftText);

        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: spawnOnPad,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        return new Built(session, craftPath, catalogue, densities);
    }

    private static DemoFreePlaySession Clamped() => Create(CraftText).Session;

    private static double Radius(DemoFreePlaySession session)
    {
        Assert.True(session.TryGetPrimaryRelativeState(out var rel, out _));
        return rel.Position.Magnitude;
    }

    private static Vec3 Position(DemoFreePlaySession session)
    {
        Assert.True(session.TryGetPrimaryRelativeState(out var rel, out _));
        return rel.Position;
    }

    private static double Amount(DemoFreePlaySession session, string resource)
    {
        var inventory = session.PrimaryInventory;
        Assert.NotNull(inventory);
        return inventory!.Tanks
            .Where(t => string.Equals(t.Definition.Name, resource, StringComparison.Ordinal))
            .Sum(t => t.Amount);
    }

    private static void Run(DemoFreePlaySession session, double seconds)
    {
        var steps = (int)System.Math.Round(seconds / StepSeconds);
        for (var i = 0; i < steps; i++)
            session.Step(StepSeconds);
    }

    private static void Release(DemoFreePlaySession session)
    {
        session.SetControls(session.CurrentControls with { StageRequested = true });
        session.Step(StepSeconds);
    }

    [Fact]
    public void Clamped_craft_is_held_on_the_pad()
    {
        var session = Clamped();
        Assert.True(session.IsClampAttached);
        Assert.True(session.IsClampHeld);
        Assert.True(session.IsLanded);
    }

    [Fact]
    public void Held_craft_does_not_move_at_full_throttle_but_a_free_craft_does()
    {
        // Control first: the same throttle lifts the craft without clamps, so a held craft that stays put
        // is the clamps' doing and not a throttle that was too weak.
        var control = Create(NoClampCraftText).Session;
        var controlStart = Radius(control);
        control.SetControls(control.CurrentControls with { Throttle = 1 });
        Run(control, 8.0);
        Assert.True(Radius(control) > controlStart + 1.0, "control craft did not lift at full throttle");

        var session = Clamped();
        var start = Position(session);
        session.SetControls(session.CurrentControls with { Throttle = 1 });
        var worst = 0.0;
        for (var i = 0; i < 240; i++)
        {
            session.Step(StepSeconds);
            worst = System.Math.Max(worst, (Position(session) - start).Magnitude);
            Assert.True(session.IsLanded, "held craft left the ground");
        }
        Assert.True(worst < 0.01, $"held craft moved {worst:F4} m at full throttle");
    }

    [Fact]
    public void Held_craft_attitude_does_not_change_under_a_pitch_command()
    {
        var session = Clamped();
        var before = session.EffectiveAttitude;
        session.SetControls(session.CurrentControls with { PitchRate = 1.0 });
        Run(session, 3.0);
        var after = session.EffectiveAttitude;
        var dot = System.Math.Abs(before.X * after.X + before.Y * after.Y + before.Z * after.Z + before.W * after.W);
        var angle = 2.0 * System.Math.Acos(System.Math.Min(1.0, dot));
        Assert.True(angle < 1e-6, $"held craft turned {angle:E3} rad under a pitch command");
    }

    [Fact]
    public void Held_craft_burns_no_propellant_and_draws_no_electricity_until_released()
    {
        var session = Clamped();
        var fuel = Amount(session, "LiquidFuel");

        // Full throttle and a pitch command, so the engine and the wheel both have a reason to draw.
        session.SetControls(session.CurrentControls with { Throttle = 1, PitchRate = 1.0 });
        Run(session, 5.0);

        Assert.Equal(fuel, Amount(session, "LiquidFuel"), 9);
        Assert.Equal(0.0, session.LastEcDrawRate, 9);
        Assert.Equal(2 * ClampEcRatePerSecond, session.LastEcGenerationRate, 9);

        // Released: the same commands now burn fuel and draw the wheel's EC.
        Release(session);
        session.SetControls(session.CurrentControls with { Throttle = 1, PitchRate = 1.0 });
        var fuelAtRelease = Amount(session, "LiquidFuel");
        Run(session, 5.0);

        Assert.True(Amount(session, "LiquidFuel") < fuelAtRelease - 1e-9, "released craft burned no propellant");
        Assert.True(session.LastEcDrawRate > 0.0, "released craft drew no electricity from the wheel");
    }

    [Fact]
    public void Clamp_mass_is_not_the_craft_mass_while_held()
    {
        var session = Clamped();
        Assert.Equal(CraftDryMassWithoutClampsKg, session.PrimaryInventory!.DryMassKg, 9);
    }

    [Fact]
    public void Release_makes_one_fixture_per_clamp_and_the_craft_then_lifts()
    {
        var session = Clamped();
        var deck = Radius(session);
        Assert.Equal(1, session.VesselCount);

        Release(session);

        Assert.Equal(3, session.VesselCount);
        Assert.Equal(VesselKind.GroundFixture, session.World.Vessels[1].Kind);
        Assert.Equal(VesselKind.GroundFixture, session.World.Vessels[2].Kind);
        Assert.False(session.IsClampAttached);
        Assert.False(session.IsClampHeld);

        // The craft keeps only its own mass; each fixture carries one clamp.
        Assert.Equal(CraftDryMassWithoutClampsKg, session.PrimaryInventory!.DryMassKg, 9);
        Assert.Equal(ClampDryMassKg, session.World.Vessels[1].Inventory!.DryMassKg, 9);
        Assert.Equal(ClampDryMassKg, session.World.Vessels[2].Inventory!.DryMassKg, 9);

        session.SetControls(session.CurrentControls with { Throttle = 1 });
        Run(session, 8.0);
        Assert.True(Radius(session) > deck + 1.0, "released craft did not lift at full throttle");
    }

    [Fact]
    public void Fixtures_are_frozen_on_the_ground_and_are_not_saved()
    {
        var session = Clamped();
        Release(session);
        Assert.True(session.TryGetPrimaryRelativeState(out _, out var body));
        var fixtureRadius = session.World.Vessels[1].Vessel.RelativeState(body.Mu).Position.Magnitude;
        var bodyFixed = session.World.Vessels[1].LandedBodyFixed;
        Assert.NotNull(bodyFixed);

        // Ten seconds of a craft under full thrust: a fixture that were propagated on its orbit would fall
        // by about g * t^2 / 2, roughly 500 m here. A frozen one keeps its radius to the millimetre.
        session.SetControls(session.CurrentControls with { Throttle = 1 });
        Run(session, 10.0);

        Assert.Equal(VesselKind.GroundFixture, session.World.Vessels[1].Kind);
        Assert.Equal(fixtureRadius, session.World.Vessels[1].Vessel.RelativeState(body.Mu).Position.Magnitude, 3);
        Assert.Equal(bodyFixed!.Value.Magnitude, session.World.Vessels[1].LandedBodyFixed!.Value.Magnitude, 9);

        // Saves carry the one craft and no fixture.
        var tree = session.World.ToFlightStateTree();
        var vessels = tree.Nodes.Where(n => string.Equals(n.Name, "VESSEL", StringComparison.Ordinal)).ToList();
        Assert.Single(vessels);
    }

    [Fact]
    public void Fixtures_farther_than_the_removal_distance_are_removed()
    {
        var session = Clamped();
        Release(session);
        Assert.Equal(3, session.VesselCount);

        // Inside the distance a fixture stays.
        var near = session.PrimaryPhysics!.Value;
        session.SetPrimaryPhysics(near with { Position = near.Position + Vec3.UnitX * 100.0 });
        session.Step(StepSeconds);
        Assert.Equal(3, session.VesselCount);

        // Beyond it, both fixtures go.
        var far = session.PrimaryPhysics!.Value;
        session.SetPrimaryPhysics(far with
        {
            Position = far.Position + Vec3.UnitX * (DemoFreePlaySession.ClampFixtureRemoveDistanceMetres + 500.0),
        });
        session.Step(StepSeconds);
        Assert.Equal(1, session.VesselCount);
        Assert.Equal(2500.0, DemoFreePlaySession.ClampFixtureRemoveDistanceMetres, 9);
    }

    [Fact]
    public void Fixtures_cannot_be_targeted_or_taken_control_of()
    {
        var session = Clamped();
        Release(session);

        session.CycleTarget();
        Assert.Null(session.TargetVesselIndex);

        Assert.NotNull(session.SwitchControlTo(1));

        // A docking target is never a fixture. Spawning one can be refused on a sub-orbital state (that is
        // SpawnDockingTarget's own orbit elementisation, unchanged by plan 078), so the claim tested is
        // only that whatever it does select is a craft.
        session.SpawnDockingTarget();
        if (session.TargetVesselIndex is int target)
            Assert.Equal(VesselKind.Craft, session.World.Vessels[target].Kind);
    }

    [Fact]
    public void Reverting_to_the_pad_clears_the_fixtures()
    {
        var built = Create(CraftText);
        Release(built.Session);
        Assert.Equal(3, built.Session.VesselCount);

        Assert.True(built.Session.TrySpawnCraftOnPad(built.CraftPath, built.Catalogue, built.Densities));
        Assert.Equal(1, built.Session.VesselCount);
    }

    [Fact]
    public void Electricity_generation_counts_the_clamps_before_release_and_not_after()
    {
        var session = Clamped();
        var ecStart = Amount(session, "ElectricCharge");

        // Nothing drawn (no throttle, no wheel demand), so the pool shows the clamps' generation alone.
        Run(session, 10.0);
        Assert.Equal(2 * ClampEcRatePerSecond, session.LastEcGenerationRate, 9);
        Assert.Equal(ecStart + 10.0 * 2 * ClampEcRatePerSecond, Amount(session, "ElectricCharge"), 6);

        Release(session);
        var ecAtRelease = Amount(session, "ElectricCharge");
        Run(session, 10.0);
        Assert.Equal(0.0, session.LastEcGenerationRate, 9);
        Assert.Equal(ecAtRelease, Amount(session, "ElectricCharge"), 6);
    }
}
