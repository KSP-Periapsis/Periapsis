// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 575: a spent single-use experiment (Mystery Goo) is reset from outside by a scientist of the install's ScienceResetSkill level; a pilot is refused with the level named.</summary>
[Trait("Tier", "Install")]
public class EvaScienceReset575Tests
{
    [InstallFact]
    public void ScienceResetRefusal_NamesTheLevelAndTheTrait()
    {
        Assert.Null(CrewTraits.ScienceResetRefusal(null, CrewRole.Scientist, 1));
        Assert.Equal("Needs a level 1 scientist", CrewTraits.ScienceResetRefusal(null, CrewRole.Scientist, 0));
        Assert.Equal("Needs a level 1 scientist", CrewTraits.ScienceResetRefusal(null, CrewRole.Pilot, 5));
        Assert.Equal("Needs a level 1 scientist", CrewTraits.ScienceResetRefusal(null, CrewRole.Engineer, 5));
    }

    [InstallFact]
    public void Install_ScientistResetsTheGooBesideTheCraft_PilotIsRefused()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var s = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", "Science Jr.craft"),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session!;
        for (var i = 0; i < 100; i++) s.Step(0.02);
        var goo = s.World.Vessels[0].AssemblyParts!.First(p => p.PartName == "GooExperiment").PartInstanceId;
        Assert.Null(s.RunExperiment(0, goo, 0));
        s.DismissScienceDialog();
        var name = s.PrimaryCrew.Values.First().First();
        s.EvaStartsOnLadder = false;
        Assert.Null(s.GoEva(name));
        var craft = Enumerable.Range(0, s.World.Vessels.Count).First(i => s.World.Vessels[i].Kind == Periapsis.Sim.World.VesselKind.Craft);
        Assert.Null(s.PlaceEvaNearPart(craft, goo, 0.4));

        s.World.Roster.Update(name, m => m with { Role = CrewRole.Pilot });
        Assert.Contains("scientist", s.ExperimentResetRefusal(craft, goo, 0));
        Assert.NotNull(s.ResetExperiment(craft, goo, 0));

        s.World.Roster.Update(name, m => m with { Role = CrewRole.Scientist });
        Assert.Null(s.ExperimentResetRefusal(craft, goo, 0));
        Assert.Null(s.ResetExperiment(craft, goo, 0));
        Assert.Null(s.RunExperiment(craft, goo, 0)); // ready again
    }
}
