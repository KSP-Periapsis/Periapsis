// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 412: the tech tree search, the Crew window's crew report and the experiment animations, on made-up indexes and on the install's Science Jr. craft.</summary>
public class Ui412Tests
{
    [Fact]
    public void Search_needs_every_word_in_the_node_text_ignoring_case_and_an_empty_query_matches_nothing()
    {
        var index = new Dictionary<string, string>
        {
            ["basicRocketry"] = "basic rocketry basicrocketry flea booster mk1 command pod",
            ["generalRocketry"] = "general rocketry generalrocketry swivel",
            ["survivability"] = "survivability survivability mk16 parachute",
        };
        Assert.Equal(new[] { "basicRocketry", "generalRocketry" }, TechSearchRules.Matches(index, "ROCKETRY"));
        Assert.Equal(new[] { "survivability" }, TechSearchRules.Matches(index, "mk16  chute"));
        Assert.Equal(new[] { "basicRocketry" }, TechSearchRules.Matches(index, "pod rocketry"));
        Assert.Empty(TechSearchRules.Matches(index, ""));
        Assert.Empty(TechSearchRules.Matches(index, "   "));
        Assert.Empty(TechSearchRules.Matches(index, "zzz"));
    }

    private static DemoFreePlaySession? Pad(string craft)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        return FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", craft),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session;
    }

    private static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    private static string PartOf(DemoFreePlaySession s, string partName) =>
        s.World.Vessels[0].AssemblyParts!.First(p => p.PartName == partName).PartInstanceId;

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Install_the_crew_report_runs_for_the_person_in_the_pod_and_a_second_press_reviews_it()
    {
        var s = Pad("Science Jr.craft");
        if (s == null)
            return;
        Run(s, 2);
        var name = s.World.Vessels[0].Crew!.SelectMany(kv => kv.Value).First();
        Assert.True(s.CrewReportAvailable(name));
        Assert.Null(s.CrewReportRefusal(name));
        Assert.Null(s.RunCrewReport(name));
        var pod = PartOf(s, "mk1pod_v2");
        Assert.NotNull(s.ScienceStateOf(0, pod).Module(0).Data);
        Assert.Null(s.PendingScienceDialog); // plan 648: a notification, no dialog
        Assert.Contains(s.Messages.NewestFirst(), m => m.Title.EndsWith("recorded", System.StringComparison.Ordinal));
        // Plan 760: a second press in the same situation is refused; nothing moves.
        Assert.StartsWith("You already have", s.CrewReportRefusal(name));
        Assert.StartsWith("You already have", s.RunCrewReport(name));
        Assert.Empty(s.ScienceStateOf(0, pod).Stored);
        Assert.NotNull(s.ScienceStateOf(0, pod).Module(0).Data);
        Assert.Null(s.PendingScienceDialog);
        Assert.False(s.CrewReportAvailable("nobody aboard"));
        Assert.Equal("no crew report here", s.RunCrewReport("nobody aboard"));
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Install_the_goo_doors_open_for_the_experiment_and_the_data_rule_picks_the_animated_parts()
    {
        var s = Pad("Science Jr.craft");
        if (s == null)
            return;
        Run(s, 2);
        var goo = PartOf(s, "GooExperiment");
        Assert.True(s.ExperimentOpensPart("GooExperiment"));
        Assert.True(s.ExperimentOpensPart("science_module"));
        Assert.True(s.ExperimentOpensPart("Magnetometer"));
        Assert.False(s.ExperimentOpensPart("mk2LanderCabin_v2")); // its doors are a toggle of their own, not the crew report's
        Assert.False(s.ExperimentOpensPart("sensorThermometer")); // an experiment with no animation
        Assert.Equal(DeployPhase.Retracted, s.DeployStateOf(s.World.Vessels[0], goo).Phase);
        Assert.Null(s.RunExperiment(0, goo, 0));
        Assert.Equal(DeployPhase.Extending, s.DeployStateOf(s.World.Vessels[0], goo).Phase);
        Run(s, 1.5);
        var half = s.DeployStateOf(s.World.Vessels[0], goo).Progress;
        Assert.InRange(half, 0.2, 0.8);
        Run(s, 3);
        var open = s.DeployStateOf(s.World.Vessels[0], goo);
        Assert.Equal(DeployPhase.Extended, open.Phase);
        Assert.Equal(1.0, open.Progress, 6);
        // The saved world keeps the pose: the deploy state is the vessel's own.
        Assert.Equal(DeployPhase.Extended, s.World.Vessels[0].DeployStates![goo].Phase);
    }
}
