// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2127: the space centre's marker over a launch site. Which site is occupied is the reading a launch refusal uses (plan 796); recovering from the marker pays funds and science in a
/// career game and frees the crew; a runway the body cannot give has no vessels of its own.
/// </summary>
public class LaunchSiteVesselsTests
{
    private const string PodCatalogueText = """
        PART
        {
            name = test.pod
            mass = 0.8
            cost = 1000
            CrewCapacity = 1
            category = Pods
        }
        """;

    private static DemoFreePlaySession PodOnThePad(string mode, double funds, out CareerState state)
    {
        var s = EvaSessionTests.CreatePodOnTheGround();
        s.GameMode = mode;
        s.Difficulty = DifficultyPresets.ForMode(mode);
        s.TechParts = PartCatalogue.FromText(PodCatalogueText);
        s.ResourceUnitCosts = new Dictionary<string, double>(StringComparer.Ordinal) { ["LiquidFuel"] = 0.8, ["Oxidizer"] = 0.18 };
        state = new CareerState { Funds = funds };
        if (GameModeRules.HasFunds(mode))
            s.Funds = new FundsAccount(state, () => s.Difficulty);
        Assert.True(s.TryVesselInertialPosition(0, out var inertial));
        var body = s.World.Bodies.First(b => b.Id == s.PadBodyId);
        s.World.BodyPositions.TryGetValue(body.Id, out var centre);
        s.RelocatePad(BodyFixedFrame.FromInertial(inertial - centre, body.RotationAngleAt(s.UniversalTime)));
        return s;
    }

    [Fact]
    public void A_craft_standing_on_the_pad_is_listed_with_its_crew_and_both_actions_offered()
    {
        var s = PodOnThePad(GameModeRules.Sandbox, 0, out _);
        var on = Assert.Single(s.VesselsOnSite(SpawnSite.Pad));
        Assert.Equal(DemoFreePlaySession.PrimaryVesselIndex, on.Index);
        Assert.Equal(1, on.CrewCount);
        Assert.True(on.IsControlled);
        Assert.Null(on.RecoverRefusal);
        Assert.Null(on.FlyRefusal);
    }

    [Fact]
    public void The_marker_reads_what_a_launch_refusal_reads()
    {
        var s = PodOnThePad(GameModeRules.Sandbox, 0, out _);
        Assert.Equal(s.LaunchObstructionsAtSite(SpawnSite.Pad).Count, s.VesselsOnSite(SpawnSite.Pad).Count);
    }

    [Fact]
    public void A_runway_the_body_cannot_give_shows_no_vessels_though_a_launch_there_falls_back_to_the_pad()
    {
        var s = PodOnThePad(GameModeRules.Sandbox, 0, out _);
        Assert.Empty(s.VesselsOnSite(SpawnSite.Runway));
    }

    [Fact]
    public void A_clear_site_lists_nothing_after_the_craft_is_recovered()
    {
        var s = PodOnThePad(GameModeRules.Sandbox, 0, out _);
        Assert.Null(s.RemoveVessel(s.VesselsOnSite(SpawnSite.Pad)[0].Index, VesselRemoval.Recover));
        Assert.Empty(s.VesselsOnSite(SpawnSite.Pad));
        Assert.Equal(0, s.VesselCount);
    }

    [Fact]
    public void Recovering_in_a_career_game_pays_the_funds_and_frees_the_crew()
    {
        var s = PodOnThePad(GameModeRules.Career, 100, out var state);
        var name = s.PrimaryCrew.Values.Single().Single();
        Assert.Equal(CrewStatus.Assigned, s.Roster.Find(name)!.Status);

        Assert.Null(s.RemoveVessel(s.VesselsOnSite(SpawnSite.Pad)[0].Index, VesselRemoval.Recover));

        // One pod costing 1000 at the pad: 0.98 of it.
        Assert.Equal(100.0 + 980.0, state.Funds, 6);
        Assert.Equal(CrewStatus.Available, s.Roster.Find(name)!.Status);
        Assert.Equal(980.0, s.LastRecovery!.Funds!.Total, 6);
    }

    [Fact]
    public void Recovering_in_a_sandbox_game_pays_no_funds_and_still_frees_the_crew()
    {
        var s = PodOnThePad(GameModeRules.Sandbox, 0, out var state);
        var name = s.PrimaryCrew.Values.Single().Single();
        Assert.Null(s.RemoveVessel(s.VesselsOnSite(SpawnSite.Pad)[0].Index, VesselRemoval.Recover));
        Assert.Equal(0.0, state.Funds, 9);
        Assert.Null(s.LastRecovery!.Funds);
        Assert.Equal(CrewStatus.Available, s.Roster.Find(name)!.Status);
    }

    [Fact]
    public void Fly_from_the_marker_keeps_control_with_the_vessel_and_changes_nothing()
    {
        var s = PodOnThePad(GameModeRules.Sandbox, 0, out _);
        var on = s.VesselsOnSite(SpawnSite.Pad)[0];
        Assert.Null(on.FlyRefusal);
        Assert.Equal(1, s.VesselCount);
        Assert.Single(s.VesselsOnSite(SpawnSite.Pad));
    }

    private static void Settle(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    [Fact]
    public void A_person_standing_on_the_pad_is_listed_beside_the_pod_and_can_be_flown_and_recovered()
    {
        var s = PodOnThePad(GameModeRules.Sandbox, 0, out _);
        var name = s.PrimaryCrew.Values.Single().Single();
        Assert.Null(s.GoEva(name));
        Settle(s, 1.0);
        Assert.Equal(VesselKind.Eva, s.PrimaryKind);

        // The person is the controlled vessel and stands on the pad; the pod they left is held beside them.
        var rows = s.VesselsOnSite(SpawnSite.Pad);
        Assert.Equal(2, rows.Count);
        var person = Assert.Single(rows, r => r.IsControlled);
        Assert.Null(person.FlyRefusal);
        Assert.Null(person.RecoverRefusal);
        Assert.Null(Assert.Single(rows, r => !r.IsControlled).FlyRefusal);

        // Control goes to the pod: the person is now a held vessel on the pad, still listed, and Fly is offered.
        Assert.Null(s.SwitchControlTo(1));
        Settle(s, 1.0);
        var held = s.VesselsOnSite(SpawnSite.Pad);
        Assert.Equal(2, held.Count);
        var standing = Assert.Single(held, r => !r.IsControlled);
        Assert.Null(standing.FlyRefusal);
        Assert.Null(standing.RecoverRefusal);
        Assert.Null(s.SwitchControlTo(standing.Index));
        Assert.Equal(VesselKind.Eva, s.PrimaryKind);

        // Recovering the person from the marker takes only them off the pad.
        Assert.Null(s.SwitchControlTo(1));
        Assert.Null(s.RemoveVessel(Assert.Single(s.VesselsOnSite(SpawnSite.Pad), r => !r.IsControlled).Index, VesselRemoval.Recover));
        Assert.Single(s.VesselsOnSite(SpawnSite.Pad));
    }

    [Fact]
    public void Clearing_the_pad_recovers_a_person_standing_there_and_frees_them_instead_of_losing_them()
    {
        var s = PodOnThePad(GameModeRules.Career, 100, out _);
        var name = s.PrimaryCrew.Values.Single().Single();
        Assert.Null(s.GoEva(name));
        Settle(s, 1.0);
        Assert.Null(s.SwitchControlTo(1));
        Settle(s, 1.0);
        Assert.Equal(2, s.VesselsOnSite(SpawnSite.Pad).Count);

        Assert.Null(s.ClearLaunchSite(SpawnSite.Pad));

        Assert.Empty(s.VesselsOnSite(SpawnSite.Pad));
        Assert.Equal(VesselRemoval.Recover, s.LastRemoval!.How);
        Assert.Equal(CrewStatus.Available, s.Roster.Find(name)!.Status);
    }

    [Fact]
    public void Clearing_the_pad_with_the_person_as_the_controlled_vessel_recovers_them_too()
    {
        var s = PodOnThePad(GameModeRules.Career, 100, out _);
        var name = s.PrimaryCrew.Values.Single().Single();
        Assert.Null(s.GoEva(name));
        Settle(s, 1.0);
        Assert.Null(s.ClearLaunchSite(SpawnSite.Pad));
        Assert.Empty(s.VesselsOnSite(SpawnSite.Pad));
        Assert.Equal(CrewStatus.Available, s.Roster.Find(name)!.Status);
        Assert.Equal(VesselRemoval.Recover, s.LastRemoval!.How);
    }

    private static DemoFreePlaySession ResumedWith(DemoFreePlaySession s)
    {
        s.PrepareWorldForSave();
        var saveText = s.World.ToFlightSaveText();
        var resumed = PodOnThePad(GameModeRules.Career, 100, out _);
        var loaded = Periapsis.Sim.World.World.FromFlightSave(saveText, resumed.World.Bodies, resumed.World.BodyPositions, resumed.World.BodyVelocities);
        while (resumed.World.Vessels.Count > 0)
            resumed.World.RemoveVessel(resumed.World.Vessels.Count - 1);
        foreach (var v in loaded.Vessels)
            resumed.World.AddVessel(v);
        resumed.World.SetUniversalTime(loaded.UniversalTime);
        resumed.ApplyLoadedVesselState();
        return resumed;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_person_left_on_the_pad_in_a_saved_game_is_listed_and_cleared_by_recovering_them(bool personControlled)
    {
        var s = PodOnThePad(GameModeRules.Career, 100, out _);
        var name = s.PrimaryCrew.Values.Single().Single();
        Assert.Null(s.GoEva(name));
        Settle(s, 1.0);
        if (!personControlled)
        {
            Assert.Null(s.SwitchControlTo(1));
            Settle(s, 1.0);
        }
        var resumed = ResumedWith(s);
        Assert.Contains(resumed.VesselsOnSite(SpawnSite.Pad), r => r.Name.Contains(name.Split(' ')[0]));

        Assert.Null(resumed.ClearLaunchSite(SpawnSite.Pad));
        Assert.Empty(resumed.VesselsOnSite(SpawnSite.Pad));
        Assert.Equal(CrewStatus.Available, resumed.Roster.Find(name)!.Status);
    }
}
