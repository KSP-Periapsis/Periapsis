// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 371: a manoeuvre node lives in one place per vessel (the session's plan while the vessel is controlled, the world record while it
/// is not), and a switch of control writes the plan onto the record. Before the fix a switch wrote nothing, so going outside and boarding
/// restored whatever the last save had written: a node burned and removed came back.
/// </summary>
public class ManoeuvreNodeOwnership371Tests
{
    private static DemoFreePlaySession PodInOrbit()
    {
        var s = EvaSessionTests.CreatePodOnTheGround();
        Assert.True(s.DebugSetCircularOrbit(2, 250_000, out var message), message);
        for (var i = 0; i < 5; i++) s.Step(0.02);
        return s;
    }

    private static void OutAndBack(DemoFreePlaySession s)
    {
        var name = s.PrimaryCrew.Values.Single().Single();
        Assert.Null(s.GoEva(name));
        Assert.Equal(0, s.ManoeuvrePlan.Count); // the person has no plan of their own
        for (var i = 0; i < 5; i++) s.Step(0.02);
        Assert.Null(s.Board());
    }

    [Fact]
    public void A_node_survives_going_outside_and_boarding_exactly_once()
    {
        var s = PodInOrbit();
        Assert.True(s.TryAddManoeuvreNode(120, 0, 0, out var reason), reason);
        OutAndBack(s);
        Assert.Equal(1, s.ManoeuvrePlan.Count);
        Assert.InRange(s.ManoeuvrePlan.Nodes[0].DeltaVPrograde, 119.999, 120.001);
    }

    [Fact]
    public void A_node_removed_after_a_save_does_not_come_back_after_boarding()
    {
        var s = PodInOrbit();
        Assert.True(s.TryAddManoeuvreNode(120, 0, 0, out var reason), reason);
        s.PrepareWorldForSave(); // an autosave or quicksave with the node in it
        s.RemoveSelectedManoeuvre();
        OutAndBack(s);
        Assert.Equal(0, s.ManoeuvrePlan.Count);
        Assert.Null(s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].ManoeuvreNodes is { Count: > 0 } n ? n : null);
    }

    [Fact]
    public void An_edit_after_a_save_is_the_node_that_comes_back()
    {
        var s = PodInOrbit();
        Assert.True(s.TryAddManoeuvreNode(120, 0, 0, out var reason), reason);
        s.PrepareWorldForSave();
        s.SetManoeuvreNodeDeltaV(40, 0, 0);
        OutAndBack(s);
        Assert.Equal(1, s.ManoeuvrePlan.Count);
        Assert.InRange(s.ManoeuvrePlan.Nodes[0].DeltaVPrograde, 39.999, 40.001);
    }

    [Fact]
    public void A_node_added_after_a_save_is_kept_and_a_save_reload_round_trip_keeps_one()
    {
        var s = PodInOrbit();
        s.PrepareWorldForSave();
        Assert.True(s.TryAddManoeuvreNode(75, 0, 0, out var reason), reason);
        s.PrepareWorldForSave();
        s.ApplyLoadedVesselState();
        Assert.Equal(1, s.ManoeuvrePlan.Count);
        s.RemoveSelectedManoeuvre();
        s.PrepareWorldForSave();
        s.ApplyLoadedVesselState();
        Assert.Equal(0, s.ManoeuvrePlan.Count);
    }

    // A pod and an engine that carries a few seconds of propellant: the tanks run dry long before a 5 km/s node is flown.
    private const string BurnParts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }

        PART
        {
            name = test.engine
            title = Test Engine
            category = Engine
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 20
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                atmosphereCurve
                {
                    key = 0 300
                }
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 4000
                maxAmount = 4000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    private const string BurnCraft = """
        ship = Short Burn
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.engine_2
        }

        PART
        {
            part = test.engine_2
            pos = 0,-2,0
            rot = 0,0,0,1
            istg = 0
            link = test.pod_1
        }
        """;

    private static DemoFreePlaySession BurnSession()
    {
        var catalogue = Periapsis.Data.Parts.PartCatalogue.FromText(BurnParts);
        var densities = Periapsis.Sim.Craft.CraftResourceBuilder.DensityMap(
            Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-node371-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "burn.craft");
        System.IO.File.WriteAllText(craftPath, BurnCraft);
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 200_000, bodiesConfigText: TestCraftHelper.TestBodiesText, spawnOnPad: false,
            elevationSampler: null, externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
        return s;
    }

    [Fact]
    public void Running_out_of_propellant_mid_burn_keeps_the_node_with_its_remaining_dv()
    {
        var s = BurnSession();
        Assert.True(s.TryAddManoeuvreNode(5000, 0, 0, out var reason), reason);
        var start = s.ManoeuvrePlan.Nodes[0].DeltaVPrograde;
        // Point the craft along the node's burn (the marker's inertial direction): only that thrust counts.
        s.TryPrimaryPhys(out var phys, out _);
        var dir = s.BuildFlightHudSnapshot()!.Value.NavReference.ManoeuvreDirection!.Value;
        s.SetPrimaryAttitude(Periapsis.Sim.Physics.FlightControls.LookRotation(dir, phys.Position));
        var burning = 0;
        for (var i = 0; i < 400; i++)
        {
            s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = i == 0 });
            s.Step(0.05);
            if (s.IsThrusting) burning++;
            Assert.Equal(1, s.ManoeuvrePlan.Count); // at no step, starved or not
        }
        Assert.InRange(burning, 10, 399); // it burned, then the tanks ran dry
        Assert.False(s.IsThrusting);
        var left = s.ManoeuvrePlan.Nodes[0].DeltaVPrograde;
        Assert.InRange(left, 1.0, start - 0.5);
        // A later boarding or save sees the same node: the record holds what the plan holds.
        s.PrepareWorldForSave();
        s.ApplyLoadedVesselState();
        Assert.Equal(1, s.ManoeuvrePlan.Count);
        Assert.InRange(s.ManoeuvrePlan.Nodes[0].DeltaVPrograde, left - 1e-6, left + 1e-6);
    }

    [Fact]
    public void Thrust_across_the_burn_direction_does_not_consume_the_node()
    {
        var s = BurnSession();
        // A purely normal node: the craft points prograde, so its whole burn is across the node's direction.
        Assert.True(s.TryAddManoeuvreNode(0, 5000, 0, out var reason), reason);
        for (var i = 0; i < 400; i++)
        {
            s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = i == 0 });
            s.Step(0.05);
            Assert.Equal(1, s.ManoeuvrePlan.Count);
        }
        var node = s.ManoeuvrePlan.Nodes[0];
        Assert.InRange(node.DeltaVNormal, 4999.0, 5001.0);
        Assert.InRange(node.DeltaVRadial, -1.0, 1.0);
        Assert.InRange(s.BuildFlightHudSnapshot()!.Value.ManoeuvreNodeRemainingDeltaV!.Value, 4999.0, 5001.0);
    }
}
