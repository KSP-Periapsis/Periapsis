// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1680: a mod's autopilot reaches our controls. The fixture mod's flight addon joins the controlled vessel's fly-by-wire chain; after a step the
/// provider hands its command to the session, starting from the pilot's controls (a pitch the pilot holds is kept), and nothing when no callback changed them.
/// </summary>
[Collection("NativeWorld")]
public sealed class ModAutopilotTests : IDisposable
{
    public void Dispose() => ExternalModules.Provider = null;

    private static string InstallWithTestMod()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "periapsis-1680-" + Guid.NewGuid().ToString("N"));
        var plugins = Path.Combine(root, "GameData", "TestMod", "Plugins");
        Directory.CreateDirectory(plugins);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Periapsis.ModHost.TestMod.dll"), Path.Combine(plugins, "Periapsis.ModHost.TestMod.dll"));
        return root;
    }

    private static ExternalVesselState View(ExternalAutopilotCommand pilot) =>
        new("Home", true, 70000, VesselSituation.Flying, false, 1000, 0, 0, "", "")
        {
            VesselKey = "v1",
            VesselName = "Test",
            Bodies = new[] { new ExternalBody("Home", null, 600000, 3.5316e12, 21549.425, true, 70000, 0, 0, 0, 0, 0, 0, 0, (0, 0, 0)) { Home = true } },
            BodyRelativePosition = (601000, 0, 0),
            PlayerControls = pilot,
            MainThrottle = pilot.Throttle,
        };

    [Fact]
    public void A_fly_by_wire_callback_commands_the_session_from_the_pilots_controls()
    {
        if (StockInstall.Root is null)
            return;
        var p = new NativeModuleProvider(InstallWithTestMod(), new[] { "TestMod" }) { StockDataInstallRoot = StockInstall.Root };
        p.EnterScene(ExternalScene.Flight);
        var none = new ExternalAutopilotCommand(0, 0, 0, 0, 0, 0, 0);
        p.Step(0.02, new[] { View(none) });
        p.Step(0.02, new[] { View(none) });
        var a = p.AutopilotCommand("v1");
        Assert.NotNull(a);
        Assert.Equal(0.5, a!.Pitch, 6);
        Assert.Equal(0.75, a.Throttle, 6);
        Assert.Equal(0.0, a.Yaw, 6);

        // A pitch the pilot holds is the state the callback starts from (kept); the yaw passes through.
        p.Step(0.02, new[] { View(new ExternalAutopilotCommand(-0.3, 0.2, 0, 0.75, 0, 0, 0)) });
        var b = p.AutopilotCommand("v1");
        Assert.Null(b); // the callback changed nothing: the pilot's controls stand
        p.Step(0.02, new[] { View(new ExternalAutopilotCommand(-0.3, 0.2, 0, 0.1, 0, 0, 0)) });
        var c = p.AutopilotCommand("v1");
        Assert.NotNull(c);
        Assert.Equal(-0.3, c!.Pitch, 5);
        Assert.Equal(0.2, c.Yaw, 5);
        Assert.Equal(0.75, c.Throttle, 6);
    }

    [Fact]
    public void A_mods_next_stage_call_is_one_stage_request_and_the_stage_and_centre_of_mass_reach_the_vessel()
    {
        // Plan 1683: an autopilot's autostage calls the staging stack; the session takes it once.
        if (StockInstall.Root is null)
            return;
        var p = new NativeModuleProvider(InstallWithTestMod(), new[] { "TestMod" }) { StockDataInstallRoot = StockInstall.Root };
        p.EnterScene(ExternalScene.Flight);
        var none = new ExternalAutopilotCommand(0, 0, 0, 0, 0, 0, 0);
        p.Step(0.02, new[] { View(none) with { CurrentStage = 4, CentreOfMassAssembly = (0, 2.5, 0), MomentOfInertia = (30, 2, 30) } });
        Assert.False(p.TakeStageRequest());
        var vessel = global::FlightGlobals.ActiveVessel;
        Assert.NotNull(vessel);
        Assert.Equal(4, vessel!.currentStage);
        Assert.Equal(2.5f, vessel.PeriapsisLocalCoM.y, 5);
        Assert.Equal(2f, vessel.MOI.y, 5);
        KSP.UI.Screens.StageManager.ActivateNextStage();
        Assert.Equal(3, vessel.currentStage); // plan 1686: the call moves the stage at once, as the original's does
        Assert.True(p.TakeStageRequest());
        Assert.False(p.TakeStageRequest());
        Assert.Equal(1, p.StageRequests);
        // Until ours catches up, the mirror keeps the stand-in's stage (a step that still says 4 does not undo it); then ours stands.
        p.Step(0.02, new[] { View(none) with { CurrentStage = 4 } });
        Assert.Equal(3, vessel.currentStage);
        p.Step(0.02, new[] { View(none) with { CurrentStage = 3 } });
        Assert.Equal(3, vessel.currentStage);
    }

    [Fact]
    public void A_fired_stage_is_announced_and_a_landed_vessel_moves_with_the_ground()
    {
        // Plan 1686: the autopilot's autostage waits on the pad for the stage-activate event; a landed vessel's orbital velocity is the ground's.
        if (StockInstall.Root is null)
            return;
        var p = new NativeModuleProvider(InstallWithTestMod(), new[] { "TestMod" }) { StockDataInstallRoot = StockInstall.Root };
        p.EnterScene(ExternalScene.Flight);
        var none = new ExternalAutopilotCommand(0, 0, 0, 0, 0, 0, 0);
        p.Step(0.02, new[] { View(none) with { CurrentStage = 4 } });
        var fired = new List<int>();
        EventData<int>.OnEvent hear = s => fired.Add(s);
        GameEvents.onStageActivate.Add(hear); // after the world is made (a fresh world clears every event's handlers)
        var vessel = global::FlightGlobals.ActiveVessel!;
        Assert.InRange(vessel.obt_speed, 175.0, 176.0); // landed (no body-relative velocity): 2 pi 601 km / 21549.425 s = 175.2 m/s
        // The body's spin carries the ground at the vessel: its surface velocity (orbital less the frame's) is nil.
        var ground = vessel.mainBody.getRFrmVel(new Vector3d(0, 0, 0));
        Assert.True((vessel.obt_velocity - ground).magnitude < 0.5, $"orbital {vessel.obt_velocity} ground {ground}");
        p.Step(0.02, new[] { View(none) with { CurrentStage = 4 } });
        Assert.Empty(fired);
        p.Step(0.02, new[] { View(none) with { CurrentStage = 3 } });
        p.Step(0.02, new[] { View(none) with { CurrentStage = 3 } });
        Assert.Equal(new[] { 3 }, fired);
        GameEvents.onStageActivate.Remove(hear);
    }

    [Fact]
    public void Crossfeed_sets_split_at_a_decoupler_and_follow_a_fuel_line_one_way()
    {
        // Plan 1686: core tank <- decoupler (crossfeed off) <- booster tank, and the core's line draws from the booster.
        var vessel = new UnityEngine.GameObject("v").AddComponent<Vessel>();
        Part Make(string name, Part? parent, bool crossFeed = true)
        {
            var p = new UnityEngine.GameObject(name).AddComponent<Part>();
            p.parent = parent;
            p.fuelCrossFeed = crossFeed;
            parent?.children.Add(p);
            vessel.parts.Add(p);
            return p;
        }
        var core = Make("core", null);
        var engine = Make("engine", core);
        var decoupler = Make("decoupler", core, crossFeed: false);
        var booster = Make("booster", decoupler);
        vessel.PeriapsisRebuildCrossfeed();
        Assert.True(core.crossfeedPartSet.ContainsPart(engine));
        Assert.False(core.crossfeedPartSet.ContainsPart(booster));
        Assert.False(booster.crossfeedPartSet.ContainsPart(core));
        core.fuelLookupTargets.Add(booster);
        vessel.PeriapsisRebuildCrossfeed();
        Assert.True(engine.crossfeedPartSet.ContainsPart(booster)); // the core draws from the booster through the line
        Assert.False(booster.crossfeedPartSet.ContainsPart(core)); // not the other way
    }

    [Fact]
    public void Crossfeed_off_blocks_only_a_part_fuel_passes_through_not_an_end_tank()
    {
        // Plan 1708: stack nodes crossfeed by default. A tank with the flag off at the top of a stack still feeds the engine below it (fuel does not
        // pass through it); a part with the flag off between two parts does block the flow across it.
        var vessel = new UnityEngine.GameObject("v").AddComponent<Vessel>();
        Part Make(string name, Part? parent, bool crossFeed = true)
        {
            var p = new UnityEngine.GameObject(name).AddComponent<Part>();
            p.parent = parent;
            p.fuelCrossFeed = crossFeed;
            parent?.children.Add(p);
            vessel.parts.Add(p);
            return p;
        }
        var topTank = Make("topTank", null, crossFeed: false);
        var engine = Make("engine", topTank);
        var middle = Make("middle", topTank, crossFeed: false);
        var lowerEngine = Make("lowerEngine", middle);
        vessel.PeriapsisRebuildCrossfeed();
        Assert.True(engine.crossfeedPartSet.ContainsPart(topTank)); // the off tank at the top is still a source for its child
        Assert.False(lowerEngine.crossfeedPartSet.ContainsPart(topTank)); // the off part in the middle blocks flow across it
        Assert.False(topTank.crossfeedPartSet.ContainsPart(lowerEngine));
    }

    [Fact]
    public void Craft_link_by_config_node_ids_makes_a_decoupler_explosive_node_the_top_one()
    {
        // Plan 1713: a craft link names the nodes of both parts (tank bottom to decoupler top, decoupler bottom to engine top). The decoupler's
        // explosiveNodeID "top" then finds the node that names the tank above, and the lower side is the node the engine hangs on.
        var link = typeof(NativeModuleProvider).GetMethod("LinkAttachment", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Part Make(string name, params string[] nodeIds)
        {
            var p = new UnityEngine.GameObject(name).AddComponent<Part>();
            foreach (var id in nodeIds)
                p.attachNodes.Add(new AttachNode { id = id, owner = p, nodeType = AttachNode.NodeType.Stack });
            return p;
        }
        var tank = Make("tank", "bottom");
        var decoupler = Make("decoupler", "top", "bottom");
        var engine = Make("engine", "top");
        decoupler.parent = tank;
        tank.children.Add(decoupler);
        link.Invoke(null, new object?[] { tank, decoupler, false, "node_stack_bottom", "node_stack_top" });
        engine.parent = decoupler;
        decoupler.children.Add(engine);
        link.Invoke(null, new object?[] { decoupler, engine, false, "node_stack_bottom", "node_stack_top" });

        var module = new ModuleDecouple { explosiveNodeID = "top", part = decoupler };
        Assert.Same(tank, decoupler.FindAttachNode("top")!.attachedPart);
        Assert.Same(engine, decoupler.FindAttachNode("bottom")!.attachedPart);
        Assert.Same(decoupler, tank.FindAttachNode("bottom")!.attachedPart);
        Assert.Equal("top", module.ExplosiveNode.id);
        Assert.Same(tank, module.ExplosiveNode.attachedPart);
        Assert.DoesNotContain(decoupler.attachNodes, n => n.id.StartsWith("periapsis_", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Targets_and_vessels_answer_through_the_interfaces_a_mod_calls_them_by()
    {
        // Plan 1683: a mod compiled against the original calls these through the interface; a stand-in that did not declare it had no entry point.
        object position = new PositionTarget("spot");
        var target = Assert.IsAssignableFrom<ITargetable>(position);
        Assert.Equal("spot", target.GetName());
        Assert.NotNull(target.GetTransform());
        Assert.Null(target.GetOrbit());
        Assert.Equal(VesselTargetModes.Direction, target.GetTargetingMode());
        var direction = new DirectionTarget("d");
        direction.Update(new Vector3d(0, 0, 1));
        Assert.Equal(1f, ((ITargetable)direction).GetFwdVector().z, 6);
        Assert.IsAssignableFrom<IShipconstruct>(new UnityEngine.GameObject("v").AddComponent<Vessel>());
        Assert.IsAssignableFrom<IShipconstruct>(new ShipConstruct());
    }

    [Fact]
    public void Our_controls_map_to_the_original_convention_and_back()
    {
        var ours = new Periapsis.Sim.Physics.FlightControls(0.4, Periapsis.Sim.Math.Quat.Identity, PitchRate: 0.5, YawRate: -0.25, RollRate: 0.75, TranslateRight: 0.1);
        var theirs = DemoFreePlaySession.ToAutopilotConvention(ours);
        Assert.Equal(-0.5, theirs.Pitch, 9); // nose down in ours is negative pitch in theirs [H, plan 1680]
        var back = DemoFreePlaySession.FromAutopilot(ours with { PitchRate = 0 }, theirs);
        Assert.Equal(0.5, back.PitchRate, 9);
        Assert.Equal(-0.25, back.YawRate, 9);
        Assert.Equal(0.75, back.RollRate, 9);
        Assert.Equal(0.4, back.Throttle, 9);
        Assert.Equal(0.1, back.TranslateRight, 9);
    }
}
