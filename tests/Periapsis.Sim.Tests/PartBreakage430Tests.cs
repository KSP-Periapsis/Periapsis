// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using SimWorld = Periapsis.Sim.World.World;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Config;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 430: legs, wheels and solar panels break, the broken state is saved, and engineers repair them on EVA at the levels plan 408 gates. The limits in the fixture
/// config are made up (a leg that survives any stress and breaks above 150 kN at a landing, a wheel with stress 560 and impact 150, a panel); the stock values are in the plan.
/// </summary>
public class PartBreakage430Tests
{
    internal const string BodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    internal const string Parts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
            CrewCapacity = 1
        }
        PART
        {
            name = test.leg
            title = Test Leg
            category = Ground
            mass = 0.05
            MODULE { name = ModuleWheelBase
                wheelType = LEG
                radius = 0.1 }
            MODULE { name = ModuleWheelSuspension
                springRatio = 33
                damperRatio = 2.2
                suspensionDistance = 0.5
                maximumLoad = 0.05 }
            MODULE { name = ModuleWheelDeployment }
            MODULE { name = ModuleWheelDamage
                stressTolerance = 99999999
                impactTolerance = 150
                damagedTransformName = broken }
        }
        PART
        {
            name = test.wheel
            title = Test Wheel
            category = Ground
            mass = 0.05
            MODULE { name = ModuleWheelBase
                wheelType = FREE
                radius = 0.1 }
            MODULE { name = ModuleWheelSuspension
                springRatio = 33
                damperRatio = 2.2
                suspensionDistance = 0.5
                maximumLoad = 0.05 }
            MODULE { name = ModuleWheelDamage
                stressTolerance = 560
                impactTolerance = 150 }
        }
        PART
        {
            name = test.panel
            title = Test Panel
            category = Electrical
            mass = 0.02
            MODULE { name = ModuleDeployableSolarPanel
                animationName = deploy
                retractable = true
                chargeRate = 1.0
                impactResistance = 2 }
        }
        PART
        {
            name = test.antenna
            title = Test Antenna
            category = Utility
            mass = 0.02
            MODULE { name = ModuleDeployableAntenna
                animationName = deploy
                impactResistance = 2 }
            MODULE { name = ModuleDataTransmitter
                antennaType = DIRECT
                packetInterval = 0.2
                packetSize = 2
                packetResourceCost = 12
                antennaPower = 500000 }
        }
        PART
        {
            name = test.radiator
            title = Test Radiator
            category = Utility
            mass = 0.02
            MODULE { name = ModuleDeployableRadiator
                animationName = deploy
                impactResistance = 2 }
            MODULE { name = ModuleActiveRadiator
                RESOURCE { name = ElectricCharge
                    rate = 0.5 } }
        }
        """;

    internal const string Craft = """
        ship = Breakers
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.leg_2
            link = test.wheel_3
            link = test.panel_4
            link = test.antenna_5
            link = test.radiator_6
        }
        PART
        {
            part = test.antenna_5
            pos = 0,-0.4,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.radiator_6
            pos = 0,0,0.4
            rot = 0,0,0,1
        }
        PART
        {
            part = test.leg_2
            pos = 0.4,0,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.wheel_3
            pos = -0.4,0,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.panel_4
            pos = 0,0.4,0
            rot = 0,0,0,1
        }
        """;

    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const string Leg = "test.leg_2", Wheel = "test.wheel_3", Panel = "test.panel_4", Antenna = "test.antenna_5", Radiator = "test.radiator_6";

    private static DemoFreePlaySession CreateSession(string mode = "Sandbox")
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-430-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "breakers.craft");
        File.WriteAllText(craftPath, Craft);
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var position = new Vec3(600_000.0 + 1.5, 0, 0);
        s.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600),
            s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        s.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        s.GameMode = mode;
        var d = DifficultyPresets.ForMode(mode);
        d.EnableKerbalExperience = mode == "Career";
        s.Difficulty = d;
        return s;
    }

    private static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    private static WheelSpec Spec(string name) =>
        PartCatalogue.FromText(Parts).TryGet(name, out var def) && def is not null && WheelPartData.TryParseWheel(def, out var spec) ? spec : throw new System.InvalidOperationException(name);

    // ---- the limits and the rules ----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_config_limits_are_read_and_99999999_means_cannot_break()
    {
        var leg = Spec("test.leg");
        Assert.Null(leg.StressLimitKilonewtons);
        Assert.Equal(150.0, leg.ImpactLimitKilonewtons!.Value, precision: 9);
        Assert.Equal("broken", leg.DamagedTransformName);
        var wheel = Spec("test.wheel");
        Assert.Equal(560.0, wheel.StressLimitKilonewtons!.Value, precision: 9);
        Assert.Equal(150.0, wheel.ImpactLimitKilonewtons!.Value, precision: 9);
    }

    [Fact]
    public void A_load_over_the_stress_limit_breaks_only_after_it_has_lasted()
    {
        var wheel = Spec("test.wheel");
        var held = 0.0;
        Assert.False(PartBreakage.Advance(wheel, 560.0, -1, 0.2, ref held)); // at the limit is not over it
        Assert.Equal(0.0, held);
        Assert.False(PartBreakage.Advance(wheel, 600.0, -1, 0.2, ref held));
        Assert.False(PartBreakage.Advance(wheel, 600.0, -1, 0.2, ref held));
        Assert.True(PartBreakage.Advance(wheel, 600.0, -1, 0.2, ref held)); // 0.6 s over
        held = 0.0;
        PartBreakage.Advance(wheel, 600.0, -1, 0.3, ref held);
        Assert.False(PartBreakage.Advance(wheel, 100.0, -1, 0.3, ref held)); // relief resets the clock
        Assert.Equal(0.0, held);
    }

    [Fact]
    public void A_load_over_the_impact_limit_breaks_at_a_landing_and_not_long_after()
    {
        var leg = Spec("test.leg");
        var held = 0.0;
        Assert.False(PartBreakage.Advance(leg, 150.0, 0.1, 0.02, ref held)); // at the limit is not over it
        Assert.True(PartBreakage.Advance(leg, 151.0, 0.1, 0.02, ref held));
        Assert.False(PartBreakage.Advance(leg, 5000.0, PartBreakage.TouchdownWindowSeconds + 0.5, 0.02, ref held)); // it has been standing for a while
        Assert.False(PartBreakage.Advance(leg, 5000.0, -1, 0.02, ref held)); // not in contact
    }

    [Fact]
    public void A_part_with_no_limits_never_breaks()
    {
        var spec = new WheelSpec("w", 0.1, 28, 2, 0.2, 1, 1, 0, 10, false);
        var held = 0.0;
        Assert.False(PartBreakage.Advance(spec, 1e9, 0.0, 100.0, ref held));
    }

    // ---- breaking in the session and the saved flag ------------------------------------------------------------------------------------

    [Fact]
    public void A_wheel_loaded_over_its_stress_limit_for_half_a_second_breaks_and_stops_being_a_contact_element()
    {
        var s = CreateSession();
        Run(s, 2.0);
        Assert.Contains(s.ContactReadouts, r => r.PartId == Wheel);
        for (var i = 0; i < 24; i++)
            Assert.False(s.ApplyWheelLoad(Wheel, 600.0, true, 0.02));
        Assert.True(s.ApplyWheelLoad(Wheel, 600.0, true, 0.02));
        Assert.True(s.IsPartBroken(P, Wheel));
        Assert.Equal(1, s.PartBreakCount);
        Assert.Contains(s.Messages.NewestFirst(), m => m.Title.Contains("broke"));
        Run(s, 0.1);
        Assert.DoesNotContain(s.ContactReadouts, r => r.PartId == Wheel);
        Assert.False(s.ApplyWheelLoad(Wheel, 900.0, true, 1.0)); // already broken
        Assert.Equal("already broken", s.BreakPart(P, Wheel, "again"));
        Assert.Equal("not a part that breaks", s.BreakPart(P, "test.pod_1", "no"));
    }

    [Fact]
    public void A_leg_survives_a_long_stress_and_breaks_on_a_hard_landing()
    {
        var s = CreateSession();
        Assert.False(s.ApplyWheelLoad(Leg, 100.0, true, 5.0)); // standing for 5 s
        Assert.False(s.ApplyWheelLoad(Leg, 1e6, true, 5.0)); // no stress limit: a long load does nothing, and this is no landing
        Assert.False(s.IsPartBroken(P, Leg));
        Assert.False(s.ApplyWheelLoad(Leg, 100.0, false, 0.02)); // in the air, the touchdown clock restarts
        Assert.False(s.ApplyWheelLoad(Leg, 100.0, true, 0.02));
        Assert.True(s.ApplyWheelLoad(Leg, 400.0, true, 0.02));
        Assert.True(s.IsPartBroken(P, Leg));
    }

    [Fact]
    public void A_loaded_world_hands_the_head_the_same_broken_flags_as_before_saving()
    {
        // Plan 1424: the head draws the broken look from RenderPartSnapshot.Broken, so a load must give the same flags the live world did.
        var s = CreateSession();
        Assert.Null(s.BreakPart(P, Leg, "test"));
        Assert.Null(s.BreakPart(P, Panel, "test"));
        var before = SimPresentationAdapter.Capture(s.World, primaryVesselIndex: P).Vessels[P].Parts!
            .Where(p => p.PartInstanceId is not null).ToDictionary(p => p.PartInstanceId!, p => p.Broken);
        var loaded = SimWorld.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies);
        var after = SimPresentationAdapter.Capture(loaded, primaryVesselIndex: P).Vessels[P].Parts!
            .Where(p => p.PartInstanceId is not null).ToDictionary(p => p.PartInstanceId!, p => p.Broken);
        Assert.True(before[Leg]);
        Assert.True(before[Panel]);
        Assert.Equal(before, after);
    }

    [Fact]
    public void The_broken_state_is_saved_and_loaded_and_a_craft_with_none_writes_nothing()
    {
        var s = CreateSession();
        Assert.DoesNotContain("PERIAPSIS_BROKEN_PARTS", s.World.ToFlightSaveText());
        Assert.Null(s.BreakPart(P, Leg, "test"));
        Assert.Null(s.BreakPart(P, Panel, "test"));
        var text = s.World.ToFlightSaveText();
        Assert.Contains("PERIAPSIS_BROKEN_PARTS", text);
        var loaded = SimWorld.FromFlightSave(text, s.World.Bodies);
        Assert.True(loaded.Vessels[P].BrokenParts![Leg]);
        Assert.True(loaded.Vessels[P].BrokenParts![Panel]);
        Assert.False(loaded.Vessels[P].BrokenParts!.ContainsKey(Wheel));
        s.World.SetBrokenParts(P, null);
        Assert.DoesNotContain("PERIAPSIS_BROKEN_PARTS", s.World.ToFlightSaveText());
    }

    [Fact]
    public void A_broken_panel_is_retracted_cannot_be_deployed_and_is_drawn_broken()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployPanel));
        Run(s, 8.0);
        Assert.True(DeployableBreakage.IsExtended(s.DeployStateOf(s.World.Vessels[P], Panel)));
        Assert.Null(s.BreakPart(P, Panel, "test"));
        Assert.False(DeployableBreakage.IsExtended(s.DeployStateOf(s.World.Vessels[P], Panel)));
        Assert.Equal("broken", s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployPanel));
        var deploy = s.GetAvailableActions(P, Panel).Single(a => a.ActionId == DemoFreePlaySession.ActionDeployPanel);
        Assert.False(deploy.Enabled);
        Assert.Equal("broken", deploy.DisabledReason);
    }

    // ---- plan 433: antennas and radiators break like panels ----------------------------------------------------------------------------

    [Fact]
    public void A_broken_antenna_is_retracted_adds_no_antenna_power_and_cannot_be_deployed()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Antenna, DemoFreePlaySession.ActionDeployAntenna));
        Run(s, 8.0);
        var before = s.AntennaSummaryOf(P).Direct.CombinedMetres;
        Assert.True(before > 0.0, "an extended antenna counts");
        Assert.Null(s.BreakPart(P, Antenna, "test"));
        Assert.True(s.IsPartBroken(P, Antenna));
        Assert.False(DeployableBreakage.IsExtended(s.DeployStateOf(s.World.Vessels[P], Antenna)));
        Assert.Equal(0.0, s.AntennaSummaryOf(P).Direct.CombinedMetres, 6);
        Assert.Equal("broken", s.ExecuteAction(P, Antenna, DemoFreePlaySession.ActionDeployAntenna));
        var deploy = s.GetAvailableActions(P, Antenna).Single(a => a.ActionId == DemoFreePlaySession.ActionDeployAntenna);
        Assert.False(deploy.Enabled);
        Assert.Equal("broken", deploy.DisabledReason);
        Assert.Contains("PERIAPSIS_BROKEN_PARTS", s.World.ToFlightSaveText());
        Assert.True(SimWorld.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies).Vessels[P].BrokenParts![Antenna]);
    }

    [Fact]
    public void A_broken_radiator_is_retracted_and_stops_drawing_charge_and_cannot_be_deployed()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Radiator, DemoFreePlaySession.ActionDeployRadiator));
        Run(s, 8.0);
        Assert.Contains(s.GetPartPowerLines(P, Radiator), l => l.Kind == "Radiator");
        Assert.Null(s.BreakPart(P, Radiator, "test"));
        Assert.False(DeployableBreakage.IsExtended(s.DeployStateOf(s.World.Vessels[P], Radiator)));
        Assert.DoesNotContain(s.GetPartPowerLines(P, Radiator), l => l.Kind == "Radiator");
        Assert.Equal("broken", s.ExecuteAction(P, Radiator, DemoFreePlaySession.ActionDeployRadiator));
    }

    [Fact]
    public void Air_over_the_tolerance_leaves_an_extended_antenna_and_radiator_on_the_craft_broken()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Antenna, DemoFreePlaySession.ActionDeployAntenna));
        Assert.Null(s.ExecuteAction(P, Radiator, DemoFreePlaySession.ActionDeployRadiator));
        Run(s, 8.0);
        Assert.Equal(2, s.BreakExtendedDeployables(2.5));
        var ids = s.World.Vessels[P].AssemblyParts!.Select(p => p.PartInstanceId).ToList();
        Assert.Contains(Antenna, ids);
        Assert.Contains(Radiator, ids);
        Assert.True(s.IsPartBroken(P, Antenna));
        Assert.True(s.IsPartBroken(P, Radiator));
        Assert.Equal(0, s.BreakExtendedDeployables(2.5)); // retracted and broken: nothing more
    }

    // ---- repair on EVA ---------------------------------------------------------------------------------------------------------------

    private static (DemoFreePlaySession S, int Craft) Outside(string role, string extraXp)
    {
        var s = CreateSession("Career");
        var name = s.PrimaryCrew.Values.Single().Single();
        s.World.Roster.Update(name, m => (m with { Role = System.Enum.Parse<CrewRole>(role) }).WithPair("extraXP", extraXp));
        Run(s, 3.0);
        Assert.Null(s.BreakPart(P, Leg, "test"));
        Assert.Null(s.BreakPart(P, Wheel, "test"));
        Assert.Null(s.BreakPart(P, Panel, "test"));
        Assert.Null(s.BreakPart(P, Antenna, "test"));
        Assert.Null(s.BreakPart(P, Radiator, "test"));
        // Plan 1488 refuses a hatch in the ground; this fixture's craft lies with its hatch near the plane it calls ground, so the ground is put far below for the step out.
        s.TryPrimaryPhys(out var before, out var beforeBody);
        var beforeFixed = Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(before.Position, beforeBody.RotationAngleAt(before.UniversalTime));
        s.SetEvaGroundProbeOverride(new PlaneGroundProbe(beforeFixed - beforeFixed.Normalized * 100.0, beforeFixed.Normalized));
        Assert.Null(s.GoEva(name));
        s.SetEvaGroundProbeOverride(null);
        Run(s, 1.0);
        var craft = Enumerable.Range(0, s.World.Vessels.Count).First(i => s.World.Vessels[i].Kind == VesselKind.Craft);
        return (s, craft);
    }

    [Theory]
    [InlineData("Engineer", "0", "needs engineer level 2", "needs engineer level 3", "needs engineer level 4", "needs engineer level 5")]
    [InlineData("Engineer", "8", null, "needs engineer level 3", "needs engineer level 4", "needs engineer level 5")]
    [InlineData("Engineer", "16", null, null, "needs engineer level 4", "needs engineer level 5")]
    [InlineData("Engineer", "32", null, null, null, "needs engineer level 5")]
    [InlineData("Engineer", "64", null, null, null, null)]
    [InlineData("Pilot", "64", "only an engineer can repair", "only an engineer can repair", "only an engineer can repair", "only an engineer can repair")]
    public void Repair_is_gated_by_the_engineer_level_of_each_kind_of_part(string role, string extraXp, string? leg, string? wheel, string? antennaAndRadiator, string? panel)
    {
        var (s, craft) = Outside(role, extraXp);
        var gap = s.EvaGapToPart(craft, Leg);
        Assert.True(gap <= DemoFreePlaySession.DefaultScienceReachMetres, "the person stands beside the craft: gap " + gap);
        Assert.Equal(leg, s.RepairRefusal(craft, Leg));
        Assert.Equal(wheel, s.RepairRefusal(craft, Wheel));
        Assert.Equal(antennaAndRadiator, s.RepairRefusal(craft, Antenna));
        Assert.Equal(antennaAndRadiator, s.RepairRefusal(craft, Radiator));
        Assert.Equal(panel, s.RepairRefusal(craft, Panel));
        var offered = s.GetAvailableActions(craft, Leg).Single(a => a.ActionId == DemoFreePlaySession.ActionRepairPart);
        Assert.Equal(leg is null, offered.Enabled);
        Assert.Equal(leg, offered.DisabledReason);
    }

    [Fact]
    public void Repair_restores_a_leg_and_a_panel_comes_back_retracted_and_works()
    {
        var (s, craft) = Outside("Engineer", "64");
        Assert.Null(s.ExecuteAction(craft, Antenna, DemoFreePlaySession.ActionRepairPart));
        Assert.Null(s.ExecuteAction(craft, Radiator, DemoFreePlaySession.ActionRepairPart));
        Assert.True(s.DeployStateOf(s.World.Vessels[craft], Antenna).IsRetracted);
        Assert.True(s.DeployStateOf(s.World.Vessels[craft], Radiator).IsRetracted);
        Assert.Null(s.ExecuteAction(craft, Leg, DemoFreePlaySession.ActionRepairPart));
        Assert.False(s.IsPartBroken(craft, Leg));
        Assert.True(s.IsPartBroken(craft, Wheel));
        Assert.Equal("not broken", s.RepairRefusal(craft, Leg));
        Assert.DoesNotContain(s.GetAvailableActions(craft, Leg), a => a.ActionId == DemoFreePlaySession.ActionRepairPart);
        Assert.Null(s.ExecuteAction(craft, Panel, DemoFreePlaySession.ActionRepairPart));
        Assert.True(s.DeployStateOf(s.World.Vessels[craft], Panel).IsRetracted);
        Assert.Null(s.ExecuteAction(craft, Wheel, DemoFreePlaySession.ActionRepairPart));
        Assert.Null(s.World.Vessels[craft].BrokenParts); // nothing broken is nothing saved
        Assert.Contains(s.Messages.NewestFirst(), m => m.Title.Contains("repaired"));
    }

    [Fact]
    public void Repair_is_refused_below_the_level_and_out_of_reach()
    {
        var (s, craft) = Outside("Engineer", "8");
        Assert.Equal("needs engineer level 3", s.ExecuteAction(craft, Wheel, DemoFreePlaySession.ActionRepairPart));
        Assert.True(s.IsPartBroken(craft, Wheel));
        // Walk away from the craft: the leg is level 2 work, but too far.
        s.SetEvaInputOverride(new EvaInput(Forward: -1), 250);
        Run(s, 6.0);
        Assert.Equal(ActionText.TooFar, s.RepairRefusal(craft, Leg));
        Assert.Equal(ActionText.TooFar, s.ExecuteAction(craft, Leg, DemoFreePlaySession.ActionRepairPart));
        Assert.True(s.IsPartBroken(craft, Leg));
    }

    [Fact]
    public void Only_a_person_outside_repairs_and_only_what_is_broken()
    {
        var s = CreateSession();
        Assert.Null(s.BreakPart(P, Leg, "test"));
        Assert.Equal("only a person outside can repair", s.RepairRefusal(P, Leg));
        Assert.DoesNotContain(s.GetAvailableActions(P, Leg), a => a.ActionId == DemoFreePlaySession.ActionRepairPart);
    }
}
