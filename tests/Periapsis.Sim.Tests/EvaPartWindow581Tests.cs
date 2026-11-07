// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 581: the part window of another craft's part, opened by a person outside, offers that person's actions (reach-gated), never "not controlled".</summary>
[Trait("Tier", "Install")]
public class EvaPartWindow581Tests
{
    private static (DemoFreePlaySession S, int Craft, string Goo, string Thermo)? Fixture()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var s = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", "Science Jr.craft"),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session!;
        for (var i = 0; i < 100; i++) s.Step(0.02);
        var parts = s.World.Vessels[0].AssemblyParts!;
        var goo = parts.First(p => p.PartName == "GooExperiment").PartInstanceId;
        var thermo = parts.First(p => p.PartName == "sensorThermometer").PartInstanceId;
        var name = s.PrimaryCrew.Values.First().First();
        s.EvaStartsOnLadder = false;
        Assert.Null(s.GoEva(name));
        var craft = Enumerable.Range(0, s.World.Vessels.Count).First(i => s.World.Vessels[i].Kind == Periapsis.Sim.World.VesselKind.Craft);
        return (s, craft, goo, thermo);
    }

    [InstallFact]
    public void Install_WindowOfTheCraftsPartsOffersTheEvaActions_NeverNotControlled()
    {
        if (Fixture() is not { } f)
            return;
        var (s, craft, goo, thermo) = f;
        Assert.Null(s.PlaceEvaNearPart(craft, thermo, 0.4));

        var thermoActions = s.GetAvailableActions(craft, thermo);
        Assert.NotEmpty(thermoActions);
        Assert.DoesNotContain(thermoActions, a => a.DisabledReason == "not controlled");
        var run = thermoActions.First(a => a.ActionId.StartsWith(DemoFreePlaySession.ActionScienceRunPrefix, StringComparison.Ordinal));
        Assert.True(run.Enabled, run.DisabledReason);

        // Take data through the window's own action path: run, then take.
        Assert.Null(s.ExecuteAction(craft, thermo, run.ActionId));
        s.DismissScienceDialog();
        var take = s.GetAvailableActions(craft, thermo).First(a => a.ActionId.StartsWith(DemoFreePlaySession.ActionScienceTakePrefix, StringComparison.Ordinal));
        Assert.True(take.Enabled, take.DisabledReason);
        Assert.Null(s.ExecuteAction(craft, thermo, take.ActionId));

        var gooActions = s.GetAvailableActions(craft, goo);
        Assert.DoesNotContain(gooActions, a => a.DisabledReason == "not controlled");
        Assert.Contains(gooActions, a => a.ActionId.StartsWith(DemoFreePlaySession.ActionScienceRunPrefix, StringComparison.Ordinal));
    }

    [InstallFact]
    public void Install_OutOfReach_GreysTheActionsWithTheReason()
    {
        if (Fixture() is not { } f)
            return;
        var (s, craft, _, thermo) = f;
        Assert.Null(s.PlaceEvaNearPart(craft, thermo, 0.4));
        var far = s.GetAvailableActions(craft, thermo).First(a => a.ActionId.StartsWith(DemoFreePlaySession.ActionScienceRunPrefix, StringComparison.Ordinal));
        Assert.True(far.Enabled);
        // Walk far away: the person is moved a long way off the craft.
        Assert.Null(s.PlaceEvaNearPart(craft, thermo, 60.0));
        var run = s.GetAvailableActions(craft, thermo).First(a => a.ActionId.StartsWith(DemoFreePlaySession.ActionScienceRunPrefix, StringComparison.Ordinal));
        Assert.False(run.Enabled);
        Assert.Equal(ActionText.TooFar, run.DisabledReason);
    }

    [InstallFact]
    public void Install_DeployAndStageActions_AreReachGatedOrSayWhy()
    {
        if (Fixture() is not { } f)
            return;
        var (s, craft, _, _) = f;
        foreach (var part in s.World.Vessels[craft].AssemblyParts!)
        {
            Assert.Null(s.PlaceEvaNearPart(craft, part.PartInstanceId, 0.4));
            foreach (var a in s.GetAvailableActions(craft, part.PartInstanceId))
                Assert.NotEqual("not controlled", a.DisabledReason);
        }
    }
}
