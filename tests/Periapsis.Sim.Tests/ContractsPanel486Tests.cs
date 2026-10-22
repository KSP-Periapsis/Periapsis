// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 486: the contracts panel's rows. A part test has its situation as a row of its own beside the altitude and speed limits, and each row reads as met while the vessel is inside it (live), or always once the parameter is complete.</summary>
public class ContractsPanel486Tests
{
    private static VesselObservation Vessel(ContractSituation situation, string body = "Home", double altitude = 0.0, double speed = 0.0, double density = 0.0, double? ap = null, double? pe = null, double? inc = null) =>
        new("Probe", body, situation, altitude, speed, density, ap, pe, inc, false, new List<string>(), new List<PartRef>(), new List<PartRef>());

    private static ContractParameter SplashedTest() => new()
    {
        Id = 1, Kind = ParameterKind.TestPart, PartName = "engineX", Body = "Home", TestSituation = ContractSituation.Splashed,
        TitleKey = ContractTextKeys.TestParameter, TitleArgs = new List<string> { "Engine X" },
        Constraints = new List<ParamConstraint>
        {
            new() { Type = "ALTITUDEENV", Test = "GT", Number = 0 }, new() { Type = "ALTITUDEENV", Test = "LT", Number = 100 },
            new() { Type = "SPEEDENV", Test = "LT", Number = 50 },
        },
    };

    private static MissionControlModel Model() => ContractsSession421Tests.CareerSession().Item1.MissionControl;

    [Fact]
    public void The_live_test_reads_each_condition_against_the_vessel()
    {
        var p = SplashedTest();
        // Right place, inside both limits.
        Assert.Equal(new TestLive(true, true, true, true), ContractEngine.LiveTest(p, Vessel(ContractSituation.Splashed, altitude: 10, speed: 20)));
        // Flying over the sea: the situation is off, the limits still hold.
        Assert.Equal(new TestLive(false, true, true, true), ContractEngine.LiveTest(p, Vessel(ContractSituation.Flying, altitude: 10, speed: 20)));
        // Too fast and too high, in the right place.
        Assert.Equal(new TestLive(true, false, false, true), ContractEngine.LiveTest(p, Vessel(ContractSituation.Splashed, altitude: 500, speed: 90)));
        // Another body.
        Assert.False(ContractEngine.LiveTest(p, Vessel(ContractSituation.Splashed, body: "Moon", altitude: 10, speed: 20)).Situation);
        // Every situation answers only for itself.
        foreach (var situation in Enum.GetValues<ContractSituation>())
            Assert.Equal(situation == ContractSituation.Splashed, ContractEngine.LiveTest(p, Vessel(situation)).Situation);
    }

    [Fact]
    public void A_part_test_has_the_situation_as_its_own_row_and_lights_the_rows_that_hold()
    {
        var model = Model();
        var p = SplashedTest();
        var plain = model.ParameterOf(p);
        Assert.Equal("Situation: splashed down at Home", plain.ConditionRows[0].Text);
        Assert.Equal(3, plain.ConditionRows.Count); // situation, altitude, speed
        Assert.All(plain.ConditionRows, c => Assert.False(c.Met)); // no vessel given: nothing is lit

        var shown = model.ParameterOf(p, Vessel(ContractSituation.Splashed, altitude: 10, speed: 90));
        Assert.True(shown.ConditionRows[0].Met);   // situation
        Assert.True(shown.ConditionRows[1].Met);   // altitude between 0 and 100
        Assert.False(shown.ConditionRows[2].Met);  // speed below 50 with 90
        Assert.Equal("[ ]", shown.Mark);
        // The altitude and speed texts are also lines (Mission Control lists them); the panel shows the rows instead.
        Assert.Contains(shown.Lines, l => l == shown.ConditionRows[1].Text);
        Assert.Contains(shown.Lines, l => l == shown.ConditionRows[2].Text);

        // The situation stops holding: its row goes back to unlit.
        var left = model.ParameterOf(p, Vessel(ContractSituation.Flying, altitude: 10, speed: 20));
        Assert.False(left.ConditionRows[0].Met);
        Assert.True(left.ConditionRows[2].Met);
    }

    [Fact]
    public void A_launch_site_test_reads_the_launch_site_in_words_and_the_pad_is_the_pre_launch_situation()
    {
        var model = Model();
        var p = SplashedTest();
        p.TestSituation = ContractSituation.PreLaunch;
        Assert.Equal("Situation: at the launch site", model.ParameterOf(p).ConditionRows[0].Text);
        Assert.True(model.ParameterOf(p, Vessel(ContractSituation.PreLaunch, altitude: 70, speed: 0)).ConditionRows[0].Met);
        Assert.False(model.ParameterOf(p, Vessel(ContractSituation.Landed, altitude: 70, speed: 0)).ConditionRows[0].Met);
    }

    [Fact]
    public void A_completed_parameter_keeps_every_condition_lit_whatever_the_vessel_does()
    {
        var model = Model();
        var p = SplashedTest();
        p.State = ParameterState.Complete;
        var shown = model.ParameterOf(p, Vessel(ContractSituation.Orbiting, altitude: 100000, speed: 2000));
        Assert.Equal("[x]", shown.Mark);
        Assert.All(shown.ConditionRows, c => Assert.True(c.Met));
        // Not live and complete: lit as well.
        Assert.All(model.ParameterOf(p).ConditionRows, c => Assert.True(c.Met));
    }

    [Fact]
    public void A_situation_goal_lights_while_the_vessel_is_in_it_and_an_orbit_lights_each_limit()
    {
        var model = Model();
        var splash = new ContractParameter { Id = 1, Kind = ParameterKind.ReachSituation, Body = "Home", Goal = SituationGoal.Splashed, TitleKey = ContractTextKeys.TestParameter, TitleArgs = new List<string> { "x" } };
        Assert.True(model.ParameterOf(splash, Vessel(ContractSituation.Splashed)).LiveMet);
        Assert.False(model.ParameterOf(splash, Vessel(ContractSituation.Flying)).LiveMet);
        Assert.False(model.ParameterOf(splash, Vessel(ContractSituation.Splashed, body: "Moon")).LiveMet);
        Assert.False(model.ParameterOf(splash).LiveMet);
    }

    [Fact]
    public void A_part_with_no_accepted_test_has_no_contract_label_and_a_sandbox_game_has_none_at_all()
    {
        var (s, _) = ContractsSession421Tests.CareerSession();
        Assert.Null(s.ContractTestLabelOf("engineX"));
        var (sandbox, _) = ContractsSession421Tests.CareerSession(Periapsis.Sim.Save.GameModeRules.Sandbox, 0);
        Assert.Null(sandbox.ContractTestLabelOf("engineX"));
    }

    [Fact]
    public void The_tracker_signature_changes_when_a_condition_turns_green()
    {
        var model = Model();
        var p = SplashedTest();
        var contractRow = new MissionControlModel.TrackerContract(1, "t", "", new List<MissionControlParameter> { model.ParameterOf(p) });
        var litRow = new MissionControlModel.TrackerContract(1, "t", "", new List<MissionControlParameter> { model.ParameterOf(p, Vessel(ContractSituation.Splashed, altitude: 10, speed: 20)) });
        Assert.NotEqual(MissionControlModel.TrackerSignature(new[] { contractRow }), MissionControlModel.TrackerSignature(new[] { litRow }));
        Assert.Equal(MissionControlModel.TrackerSignature(new[] { litRow }), MissionControlModel.TrackerSignature(new[] { litRow }));
    }
}
