// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 568: "Collect All" on a storage container moves every result the craft's experiments give into it; duplicates are discarded.</summary>
public class Science568Tests
{
    private static DemoFreePlaySession? Pad()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        return FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", "Science Jr.craft"),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session;
    }

    private static string PartOf(DemoFreePlaySession s, string partName) =>
        s.World.Vessels[0].AssemblyParts!.First(p => p.PartName == partName).PartInstanceId;

    [Fact]
    public void Install_collect_all_moves_unique_results_into_the_unit_and_discards_a_duplicate()
    {
        var s = Pad();
        if (s == null)
            return;
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        var pod = PartOf(s, "mk1pod_v2");
        var thermo = PartOf(s, "sensorThermometer");
        var baro = PartOf(s, "sensorBarometer");
        var goo = PartOf(s, "GooExperiment");

        // Nothing to collect yet: the action is listed, disabled with a reason.
        Assert.NotNull(s.CollectAllRefusal(0, pod));
        var before = s.GetAvailableActions(0, pod).First(a => a.ActionId == DemoFreePlaySession.ActionScienceCollectAll);
        Assert.False(before.Enabled);

        Assert.Null(s.RunExperiment(0, thermo, 0));
        Assert.Null(s.RunExperiment(0, baro, 0));
        Assert.Null(s.RunExperiment(0, goo, 0));
        var thermoData = s.ScienceStateOf(0, thermo).Module(0).Data!;
        // The unit already holds the thermometer's subject (a copy kept earlier): that result is a duplicate.
        var podState = s.ScienceStateOf(0, pod);
        var map = new Dictionary<string, string>(s.World.Vessels[0].ScienceStates!) { [pod] = ScienceStateCodec.Format(podState.WithStored(new List<ScienceData> { thermoData })) };
        s.World.SetScienceStates(0, map);

        Assert.Null(s.CollectAllRefusal(0, pod));
        Assert.True(s.GetAvailableActions(0, pod).First(a => a.ActionId == DemoFreePlaySession.ActionScienceCollectAll).Enabled);
        Assert.Null(s.ExecuteAction(0, pod, DemoFreePlaySession.ActionScienceCollectAll));

        Assert.Null(s.ScienceStateOf(0, thermo).Module(0).Data);
        Assert.Null(s.ScienceStateOf(0, baro).Module(0).Data);
        Assert.Null(s.ScienceStateOf(0, goo).Module(0).Data);
        var held = s.ScienceStateOf(0, pod).Stored.Select(d => d.SubjectId).ToList();
        Assert.Equal(3, held.Count);
        Assert.Equal(3, held.Distinct().Count());
        // Nothing left: the button is disabled again.
        Assert.NotNull(s.CollectAllRefusal(0, pod));
    }
}
