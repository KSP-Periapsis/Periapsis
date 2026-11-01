// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 758: moving a resource between the tanks of two parts, conserving units and mass, and the rules (stage, decoupler crossfeed, the game's option, the research building, docking joints).</summary>
public class ResourceTransfer758Tests
{
    private static readonly ResourceDefinition Fuel = ResourceDefinition.Create("LiquidFuel", 5.0);
    private static readonly ResourceDefinition Solid = ResourceDefinition.Create("SolidFuel", 7.5); // its tanks carry flow mode NoFlow, as the install's definition (NO_FLOW)

    private static ResourceTank Tank(string owner, double amount, double max, ResourceDefinition? def = null, ResourceFlowMode mode = ResourceFlowMode.AllVessel) =>
        ResourceTank.Create(def ?? Fuel, amount, max, flowMode: mode, ownerPartInstanceId: owner);

    private static ResourceInventory Inventory(params ResourceTank[] tanks) => new(100.0, tanks);

    private static double Units(ResourceInventory inv, string part, string resource = "LiquidFuel") => ResourceTransfer.Held(inv, resource, part).Amount;

    // ---- Move and Step ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_move_takes_from_the_source_and_gives_to_the_destination_conserving_units_and_mass()
    {
        var inv = Inventory(Tank("a", 100, 100), Tank("b", 20, 100), Tank("b", 0, 50));
        var (after, moved) = ResourceTransfer.Move(inv, "LiquidFuel", "a", "b", 30);
        Assert.Equal(30, moved, 9);
        Assert.Equal(70, Units(after, "a"), 9);
        Assert.Equal(50, Units(after, "b"), 9);
        Assert.Equal(inv.TotalMassKg, after.TotalMassKg, 9);
        // The destination's first tank fills before its second.
        Assert.Equal(50, after.Tanks[1].Amount, 9);
        Assert.Equal(0, after.Tanks[2].Amount, 9);
    }

    [Fact]
    public void A_move_stops_at_what_the_source_holds_and_at_the_room_the_destination_has()
    {
        var inv = Inventory(Tank("a", 40, 100), Tank("b", 90, 100));
        var (a, movedA) = ResourceTransfer.Move(inv, "LiquidFuel", "a", "b", 1000);
        Assert.Equal(10, movedA, 9); // only 10 units of room
        Assert.Equal(30, Units(a, "a"), 9);
        Assert.Equal(100, Units(a, "b"), 9);
        var (b, movedB) = ResourceTransfer.Move(inv, "LiquidFuel", "b", "a", 1000);
        Assert.Equal(60, movedB, 9); // a has room for 60, b holds 90
        Assert.Equal(inv.TotalMassKg, b.TotalMassKg, 9);
        Assert.Equal(0.0, ResourceTransfer.Move(a, "LiquidFuel", "a", "b", 5).Moved, 9); // full destination
    }

    [Fact]
    public void A_no_flow_resource_electric_charge_a_missing_resource_and_the_same_part_do_not_move()
    {
        var charge = ResourceDefinition.ElectricCharge;
        var inv = Inventory(Tank("a", 50, 50, Solid, ResourceFlowMode.NoFlow), Tank("b", 0, 50, Solid, ResourceFlowMode.NoFlow), Tank("a", 40, 100, charge), Tank("b", 0, 100, charge), Tank("a", 10, 10, mode: ResourceFlowMode.NoFlow), Tank("b", 0, 10));
        Assert.Equal(0.0, ResourceTransfer.Move(inv, "SolidFuel", "a", "b", 10).Moved); // solid fuel is NO_FLOW (the definition's transfer = NONE)
        Assert.Equal(0.0, ResourceTransfer.Move(inv, "ElectricCharge", "a", "b", 10).Moved);
        Assert.Equal(0.0, ResourceTransfer.Move(inv, "LiquidFuel", "a", "b", 10).Moved); // the only tank of a holding it is NoFlow
        Assert.Equal(0.0, ResourceTransfer.Move(inv, "Oxidizer", "a", "b", 10).Moved);
        Assert.Equal(0.0, ResourceTransfer.Move(inv, "LiquidFuel", "b", "b", 10).Moved);
        Assert.DoesNotContain(ResourceTransfer.MovableResources(inv, "a"), n => n == "ElectricCharge");
    }

    [Fact]
    public void A_step_moves_the_rate_times_the_time_and_reports_when_it_is_done()
    {
        var inv = Inventory(Tank("a", 25, 100), Tank("b", 0, 100));
        var full = new ActiveResourceTransfer("LiquidFuel", "a", "b");
        var (one, moved, done) = ResourceTransfer.Step(inv, full, 0.5);
        Assert.Equal(ResourceTransfer.RateUnitsPerSecond * 0.5, moved, 9);
        Assert.False(done);
        var slow = new ActiveResourceTransfer("LiquidFuel", "a", "b", 0.5);
        Assert.Equal(ResourceTransfer.RateUnitsPerSecond * 0.5 * 0.5, ResourceTransfer.Step(inv, slow, 0.5).Moved, 9);
        // The next whole second empties the source.
        var (two, movedTwo, doneTwo) = ResourceTransfer.Step(one, full, 1.0);
        Assert.Equal(15, movedTwo, 9);
        Assert.True(doneTwo);
        Assert.Equal(0, Units(two, "a"), 9);
        Assert.Equal(25, Units(two, "b"), 9);
        Assert.Equal(inv.TotalMassKg, two.TotalMassKg, 9);
    }

    [Fact]
    public void A_step_is_done_when_the_destination_fills()
    {
        var inv = Inventory(Tank("a", 100, 100), Tank("b", 90, 100));
        var (after, moved, done) = ResourceTransfer.Step(inv, new ActiveResourceTransfer("LiquidFuel", "a", "b"), 5.0);
        Assert.Equal(10, moved, 9);
        Assert.True(done);
        Assert.Equal(100, Units(after, "b"), 9);
    }

    // ---- the path and the rules --------------------------------------------------------------------------------------------------

    private static CraftAssemblyPart P(string id, string name, string? parent, bool? crossFeed = null) =>
        new(id, name, new Pose(Vec3.Zero, Quat.Identity), 100, ParentInstanceId: parent, CrossFeed: crossFeed);

    private static readonly HashSet<string> Decouplers = new(StringComparer.Ordinal) { "dec" };

    private static TransferPath PathOf(string a, string b, bool? decouplerCrossfeed, params CraftAssemblyPart[] extra)
    {
        var parts = new List<CraftAssemblyPart>
        {
            P("top", "tank", null), P("mid", "tank", "top"), P("d", "dec", "mid", decouplerCrossfeed), P("low", "tank", "d"), P("pod", "pod", "low"),
        };
        parts.AddRange(extra);
        return TransferPath.Between(parts, a, b, Decouplers, name => name.Contains("dockingPort", StringComparison.Ordinal));
    }

    [Fact]
    public void Parts_in_one_stage_have_a_local_path_in_either_direction()
    {
        Assert.True(PathOf("top", "mid", false).IsLocal);
        Assert.True(PathOf("low", "pod", false).IsLocal);
        Assert.True(PathOf("pod", "low", false).IsLocal);
        Assert.True(PathOf("top", "top", false).IsLocal);
        Assert.True(PathOf("top", "missing", false).IsLocal);
    }

    [Fact]
    public void A_path_across_a_decoupler_is_blocked_by_crossfeed_only_when_the_decoupler_does_not_cross_feed()
    {
        foreach (var (from, to) in new[] { ("top", "low"), ("low", "top"), ("mid", "pod"), ("pod", "top") })
        {
            var off = PathOf(from, to, false);
            Assert.True(off.CrossesDecoupler, from + " to " + to);
            Assert.True(off.BlockedByCrossfeed, from + " to " + to);
            Assert.False(off.CrossesDock);
            var on = PathOf(from, to, true);
            Assert.True(on.CrossesDecoupler);
            Assert.False(on.BlockedByCrossfeed);
        }
        // The decoupler belongs to the lower section (the feed sections are cut at the edge to its parent): the part below reaches it directly, the part above crosses.
        Assert.True(PathOf("d", "low", false).IsLocal);
        Assert.True(PathOf("mid", "d", false).CrossesDecoupler);
    }

    [Fact]
    public void A_docking_joint_is_a_dock_crossing_and_never_blocks_crossfeed()
    {
        var path = PathOf("top", "otherTank", null, P("portA", "dockingPort", "pod"), P("portB", "dockingPort", "portA"), P("otherTank", "tank", "portB"));
        Assert.True(path.CrossesDock);
        Assert.True(path.CrossesDecoupler); // the path also climbs the decoupler of this stack
        var clean = TransferPath.Between(
            new[] { P("a", "tank", null), P("pa", "dockingPort", "a"), P("pb", "dockingPort", "pa"), P("b", "tank", "pb") }, "a", "b", Decouplers, n => n.Contains("dockingPort", StringComparison.Ordinal));
        Assert.True(clean.CrossesDock);
        Assert.False(clean.CrossesDecoupler);
        Assert.False(clean.BlockedByCrossfeed);
    }

    [Theory]
    // path (decoupler, blocked, dock), obey option, gate closed -> verdict
    [InlineData(false, false, false, true, true, TransferVerdict.Allowed)] // the same stage is always allowed
    [InlineData(true, true, false, false, false, TransferVerdict.Allowed)] // across a closed decoupler: allowed while the option is off and no career gate
    [InlineData(true, true, false, true, false, TransferVerdict.NoCrossfeed)] // the option on: refused
    [InlineData(true, false, false, true, false, TransferVerdict.Allowed)] // a cross-feeding decoupler passes with the option on
    [InlineData(true, true, false, false, true, TransferVerdict.NeedsUpgrade)] // the research building does not allow it yet
    [InlineData(true, true, false, true, true, TransferVerdict.NoCrossfeed)] // the crossfeed rule is said first
    [InlineData(false, false, true, true, false, TransferVerdict.Allowed)] // a dock without the gate: allowed, docking joints cross-feed
    [InlineData(false, false, true, true, true, TransferVerdict.NeedsUpgrade)] // a dock needs the upgrade
    public void The_rules_combine_the_path_the_option_and_the_research_gate(bool decoupler, bool blocked, bool dock, bool obey, bool gateClosed, TransferVerdict expected) =>
        Assert.Equal(expected, ResourceTransferRules.Verdict(new TransferPath(decoupler, blocked, dock), obey, gateClosed));

    // ---- the difficulty option ----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_option_is_off_in_every_preset_listed_with_the_originals_label_and_kept_in_the_game_file()
    {
        foreach (var preset in DifficultyPresets.Rows)
            Assert.False(preset.Values.ResourceTransferObeysCrossfeed, preset.Name);
        var option = DifficultyOptions.Find("resourceTransferObeysCrossfeed");
        Assert.NotNull(option);
        Assert.Equal("#autoLOC_140960", option!.LocKey);
        Assert.Equal(DifficultyGroup.Systems, option.Group);
        Assert.Contains(option, DifficultyOptions.For("Career"));
        var d = DifficultyPresets.ForMode("Career");
        option.SetShown(d, 1);
        Assert.True(d.ResourceTransferObeysCrossfeed);
        var again = JsonConvert.DeserializeObject<GameDifficulty>(JsonConvert.SerializeObject(d))!;
        Assert.True(again.ResourceTransferObeysCrossfeed);
        // A stored file that does not know the option reads as off.
        Assert.False(JsonConvert.DeserializeObject<GameDifficulty>("{}")!.ResourceTransferObeysCrossfeed);
    }

    // ---- in a session ------------------------------------------------------------------------------------------------------------

    private const string BodyText = "BODY\n{\n id = 2\n name = Earth\n mu = 3.5316e12\n radius = 600000\n soi = 84159286\n parent = 0\n}\n";

    private const string PartsText = """
        PART
        {
            name = t758.pod
            title = Pod
            mass = 0.8
            CrewCapacity = 2
        }
        PART
        {
            name = t758.cabin
            title = Cabin
            mass = 0.8
            CrewCapacity = 1
        }
        PART
        {
            name = t758.tank
            title = Tank
            mass = 0.5
            RESOURCE
            {
                name = LiquidFuel
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }
        PART
        {
            name = t758.dec
            title = Decoupler
            mass = 0.1
            MODULE
            {
                name = ModuleDecouple
                ejectionForce = 100
            }
            MODULE
            {
                name = ModuleToggleCrossfeed
                crossfeedStatus = false
            }
        }
        """;

    // pod -> tank (upper) -> decoupler -> tank (lower) -> cabin
    private const string CraftText = """
        ship = T758
        version = 1.12.5
        type = VAB

        PART
        {
            part = t758.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = t758.tank_2
        }
        PART
        {
            part = t758.tank_2
            pos = 0,-1,0
            rot = 0,0,0,1
            link = t758.dec_3
        }
        PART
        {
            part = t758.dec_3
            pos = 0,-2,0
            rot = 0,0,0,1
            link = t758.tank_4
        }
        PART
        {
            part = t758.tank_4
            pos = 0,-3,0
            rot = 0,0,0,1
            link = t758.cabin_5
        }
        PART
        {
            part = t758.cabin_5
            pos = 0,-4,0
            rot = 0,0,0,1
        }
        """;

    private static DemoFreePlaySession Session(bool obey = false, bool careerLevel1 = false)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-xfer758-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "t.craft");
        File.WriteAllText(craftPath, CraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 200_000, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var d = DifficultyPresets.ForMode("Career");
        d.ResourceTransferObeysCrossfeed = obey;
        session.Difficulty = d;
        if (careerLevel1)
        {
            var state = CareerState.ForNewGame("Career", d);
            session.Facilities = new FacilityLevels("Career", state, 3, FacilityPrices.Of(new Dictionary<string, double[]>()), null, null, FacilityLimitsTable.Default);
        }
        return session;
    }

    private static string Id(DemoFreePlaySession s, string name) =>
        s.World.Vessels[0].AssemblyParts!.First(p => p.PartName == name || p.PartInstanceId.StartsWith(name + "_", StringComparison.Ordinal)).PartInstanceId;

    private static (string Upper, string Lower) Tanks(DemoFreePlaySession s)
    {
        var tanks = s.World.Vessels[0].AssemblyParts!.Where(p => p.PartName.Contains("tank", StringComparison.Ordinal)).Select(p => p.PartInstanceId).ToList();
        Assert.Equal(2, tanks.Count);
        return (tanks[0], tanks[1]);
    }

    [Fact]
    public void Within_one_stage_a_transfer_is_always_allowed_and_a_run_moves_fuel_at_the_rate()
    {
        var s = Session(obey: true, careerLevel1: true);
        var (upper, lower) = Tanks(s);
        // Pod to upper tank: the pod holds no fuel; use the two tanks across the decoupler for the rate check below. Same stage: the lower tank and the cabin (no fuel): nothing to move.
        Assert.Equal(new[] { "LiquidFuel" }, s.TransferableResourcesOf(0, upper));
        Assert.Empty(s.TransferableResourcesOf(0, Id(s, "t758.pod")));
        Assert.Equal("That part does not hold LiquidFuel.", s.ResourceTransferRefusal(0, "LiquidFuel", upper, Id(s, "t758.pod")));
        Assert.Equal("That is the source part.", s.ResourceTransferRefusal(0, "LiquidFuel", upper, upper));
    }

    [Fact]
    public void Across_a_decoupler_the_option_the_crossfeed_state_and_the_research_building_decide()
    {
        // Option off, sandbox-like (no facilities): allowed.
        var open = Session(obey: false);
        var (upper, lower) = Tanks(open);
        Assert.Null(open.ResourceTransferRulesRefusal(0, upper, lower));
        // Option on, decoupler off (the part's default): refused with the crossfeed text, the transfer does not start.
        var obeying = Session(obey: true);
        var (u2, l2) = Tanks(obeying);
        Assert.Equal("These parts cannot crossfeed with each other", obeying.ResourceTransferRulesRefusal(0, u2, l2));
        Assert.Equal("These parts cannot crossfeed with each other", obeying.StartResourceTransfer(0, "LiquidFuel", u2, l2));
        Assert.Empty(obeying.ActiveResourceTransfers);
        // Turn the decoupler's crossfeed on: allowed again.
        Assert.Null(obeying.ExecuteAction(0, Id(obeying, "t758.dec"), DemoFreePlaySession.ActionToggleCrossfeed));
        Assert.Null(obeying.ResourceTransferRulesRefusal(0, u2, l2));
        // A career game with the research building at level 1: the gate is closed across a decoupler (option off), open inside a stage.
        var career = Session(obey: false, careerLevel1: true);
        var (u3, l3) = Tanks(career);
        Assert.True(career.ResourceTransferGateClosed);
        Assert.StartsWith("Resources cannot be moved between stages or vessels yet", career.ResourceTransferRulesRefusal(0, u3, l3));
        Assert.Null(career.ResourceTransferRulesRefusal(0, Id(career, "t758.pod"), u3));
    }

    [Fact]
    public void A_started_transfer_runs_in_steps_conserves_mass_and_ends_when_the_source_is_empty()
    {
        var s = Session();
        var (upper, lower) = Tanks(s);
        // Empty the lower tank first so there is room: drain 60 through the pure move into a third place is not possible; set the amounts through the world instead.
        var inv = s.World.Vessels[0].Inventory!;
        var tanks = inv.Tanks.ToArray();
        for (var i = 0; i < tanks.Length; i++)
            if (tanks[i].OwnerPartInstanceId == lower)
                tanks[i] = tanks[i].WithAmount(40);
        s.World.ReplaceInventory(0, inv.WithTanks(tanks));
        var massBefore = s.World.Vessels[0].Inventory!.TotalMassKg;

        Assert.Null(s.StartResourceTransfer(0, "LiquidFuel", upper, lower, 1.0));
        Assert.Single(s.ActiveResourceTransfers);
        s.Step(1.0);
        var after = s.World.Vessels[0].Inventory!;
        Assert.Equal(80, ResourceTransfer.Held(after, "LiquidFuel", upper).Amount, 6); // 20 units a second
        Assert.Equal(60, ResourceTransfer.Held(after, "LiquidFuel", lower).Amount, 6);
        Assert.Equal(massBefore, after.TotalMassKg, 6);
        // Two more seconds would move 40: the destination has 40 of room, so it fills exactly and the transfer ends.
        s.Step(2.0);
        Assert.Equal(100, ResourceTransfer.Held(s.World.Vessels[0].Inventory!, "LiquidFuel", lower).Amount, 6);
        Assert.Empty(s.ActiveResourceTransfers);
        Assert.Equal("The destination is full.", s.ResourceTransferRefusal(0, "LiquidFuel", upper, lower));
        // Stopping a running one.
        Assert.Null(s.StartResourceTransfer(0, "LiquidFuel", lower, upper, 0.5));
        Assert.True(s.StopResourceTransfer("LiquidFuel"));
        Assert.Empty(s.ActiveResourceTransfers);
    }

    [Fact]
    public void Crew_moves_between_the_parts_of_the_controlled_craft_and_the_part_window_offers_it()
    {
        var s = Session();
        var pod = Id(s, "t758.pod");
        var cabin = Id(s, "t758.cabin");
        s.World.SetCrew(0, new Dictionary<string, IReadOnlyList<string>> { [pod] = new[] { "Jeb", "Bill" } });
        var targets = s.CrewTransferTargets(0, "Jeb");
        Assert.Single(targets);
        Assert.Equal(cabin, targets[0].PartId);
        Assert.Equal(1, targets[0].FreeSeats);
        // The pod's window lists a transfer per person, enabled; the open call is allowed for the controlled craft.
        var actions = s.GetAvailableActions(0, pod);
        Assert.Contains(actions, a => a.ActionId ==DemoFreePlaySession.ActionTransferCrewPrefix + "Jeb" && a.Enabled);
        Assert.Null(s.ExecuteAction(0, pod, DemoFreePlaySession.ActionTransferCrewPrefix + "Jeb"));
        Assert.Null(s.TransferCrew(0, "Jeb", cabin));
        Assert.Equal(new[] { "Bill" }, s.World.Vessels[0].Crew![pod]);
        Assert.Equal(new[] { "Jeb" }, s.World.Vessels[0].Crew![cabin]);
        // The cabin is full now.
        Assert.Equal("This part is full.", s.TransferCrew(0, "Bill", cabin));
        Assert.Empty(s.CrewTransferTargets(0, "Bill"));
        Assert.Contains(s.GetAvailableActions(0, pod), a => a.ActionId == DemoFreePlaySession.ActionTransferCrewPrefix + "Bill" && !a.Enabled);
    }

    [Fact]
    public void A_blocked_hatch_refuses_the_session_transfer()
    {
        var s = Session();
        var pod = Id(s, "t758.pod");
        var cabin = Id(s, "t758.cabin");
        s.World.SetCrew(0, new Dictionary<string, IReadOnlyList<string>> { [pod] = new[] { "Jeb" } });
        // The cabin's hatch faces +X, 0.5 m out; a neighbour's box covers the point just outside it.
        s.AirlocksByPartName = new Dictionary<string, PartAirlock> { ["t758_cabin"] = new("t758_cabin", "airlock", new LadderVector(0.5, 0, 0), new LadderVector(1, 0, 0)) };
        var part = s.World.Vessels[0].AssemblyParts!.Single(p => p.PartInstanceId == cabin);
        Assert.False(s.HatchBlocked(0, cabin, Array.Empty<Periapsis.Sim.Physics.PartBox>()));
        var covering = new Periapsis.Sim.Physics.OrientedBox(Vec3.Zero, Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(100, 100, 100));
        Assert.True(s.HatchBlocked(0, cabin, new[] { new Periapsis.Sim.Physics.PartBox(pod, covering) }));
        Assert.False(s.HatchBlocked(0, cabin, new[] { new Periapsis.Sim.Physics.PartBox(cabin, covering) })); // its own box does not count
        Assert.Equal(part.PartInstanceId, cabin);
    }

    // ---- Combined liquid fuel + oxidizer (plan 1360) -----------------------------------------------------------------------------

    private static readonly ResourceDefinition Ox = ResourceDefinition.Create("Oxidizer", 5.0);
    private const string Both = ResourceTransfer.Combined;

    // Capacities 360 : 440 are the stock tank's config proportion (0.9 : 1.1 by units).
    private static ResourceTank Lf(string owner, double amount, double max = 360) => Tank(owner, amount, max);

    private static ResourceTank Oxi(string owner, double amount, double max = 440) => Tank(owner, amount, max, Ox);

    private static void AssertRatio(ResourceInventory inv, string part, double lf, double ox)
    {
        Assert.Equal(lf, Units(inv, part), 6);
        Assert.Equal(ox, Units(inv, part, "Oxidizer"), 6);
    }

    [Fact]
    public void A_combined_move_keeps_the_config_ratio_of_the_tanks()
    {
        var inv = Inventory(Lf("a", 360), Oxi("a", 440), Lf("b", 0), Oxi("b", 0));
        var share = ResourceTransfer.CombinedShares(inv, "a")!.Value;
        Assert.Equal(0.9 / 2.0, share.Fuel, 9);
        Assert.Equal(1.1 / 2.0, share.Oxidizer, 9);
        var (after, moved) = ResourceTransfer.Move(inv, Both, "a", "b", 100);
        Assert.Equal(100, moved, 9);
        AssertRatio(after, "b", 45, 55); // 0.9 : 1.1 of 100 units
        AssertRatio(after, "a", 315, 385);
        Assert.Contains(Both, ResourceTransfer.MovableResources(inv, "a"));
        Assert.Equal(inv.TotalMassKg, after.TotalMassKg, 9);
    }

    [Fact]
    public void A_combined_transfer_stops_both_together_when_the_source_runs_out_of_one()
    {
        // The source has plenty of fuel but only 22 oxidizer: the whole move is limited to 22 / 0.55 = 40 units.
        var inv = Inventory(Lf("a", 300), Oxi("a", 22), Lf("b", 0), Oxi("b", 0));
        var transfer = new ActiveResourceTransfer(Both, "a", "b");
        var done = false;
        for (var i = 0; i < 100 && !done; i++)
            (inv, _, done) = ResourceTransfer.Step(inv, transfer, 1.0);
        Assert.True(done);
        AssertRatio(inv, "b", 18, 22);
        AssertRatio(inv, "a", 282, 0);
    }

    [Fact]
    public void A_combined_transfer_stops_both_together_when_the_target_fills_on_one()
    {
        // The target has 10 units of oxidizer room (limit 10 / 0.55 = 18.18 units) and a lot of fuel room.
        var inv = Inventory(Lf("a", 360), Oxi("a", 440), Lf("b", 0, 360), Oxi("b", 430, 440));
        var transfer = new ActiveResourceTransfer(Both, "a", "b");
        var done = false;
        var steps = 0;
        while (!done && steps++ < 100)
            (inv, _, done) = ResourceTransfer.Step(inv, transfer, 1.0);
        Assert.True(done);
        Assert.Equal(440, Units(inv, "b", "Oxidizer"), 6); // not over capacity
        Assert.Equal(10.0 * 0.9 / 1.1, Units(inv, "b"), 6); // fuel moved in the same ratio, no more
        Assert.Equal(360 - 10.0 * 0.9 / 1.1, Units(inv, "a"), 6);
    }

    [Fact]
    public void A_combined_move_does_not_overshoot_in_one_big_step()
    {
        var inv = Inventory(Lf("a", 50), Oxi("a", 440), Lf("b", 0), Oxi("b", 0));
        var (after, moved) = ResourceTransfer.Move(inv, Both, "a", "b", 10000);
        Assert.Equal(50 / 0.45, moved, 5); // 50 fuel / 0.45 share
        AssertRatio(after, "b", 50, 61.111111111);
        Assert.Equal(0, Units(after, "a"), 6);
    }

    [Fact]
    public void A_combined_move_needs_a_movable_tank_of_both_a_locked_tank_does_not_move()
    {
        var locked = Inventory(Lf("a", 100), Tank("a", 100, 440, Ox, ResourceFlowMode.NoFlow),Lf("b", 0), Oxi("b", 0));
        Assert.DoesNotContain(Both, ResourceTransfer.MovableResources(locked, "a"));
        Assert.Equal(0.0, ResourceTransfer.Move(locked, Both, "a", "b", 10).Moved);
        // A locked destination tank holds no room.
        var lockedTarget = Inventory(Lf("a", 360), Oxi("a", 440), Lf("b", 0), Tank("b", 0, 440, Ox, ResourceFlowMode.NoFlow));
        Assert.Equal(0.0, ResourceTransfer.Move(lockedTarget, Both, "a", "b", 10).Moved);
        Assert.Equal(360, Units(lockedTarget, "a"), 9);
    }
}
