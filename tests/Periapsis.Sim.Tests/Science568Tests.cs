// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plans 568 and 569: "Collect All" on an experiment storage unit moves every result the craft's experiments give into it; duplicates are discarded.
/// Only the storage unit offers it (not a pod), and it needs no crew.
/// </summary>
[Trait("Tier", "Install")]
public class Science568Tests
{
    private static string Part(string name, int n, string pos, string links, string attN) =>
        "PART\n{\n\tpart = " + name + "_" + n + "\n\tpartName = Part\n\tpos = " + pos + "\n\tattPos = 0,0,0\n\tattPos0 = " + pos
        + "\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = -1\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n"
        + links + attN + "}\n";

    /// <summary>An uncrewed craft: a probe core, an experiment storage unit under it and two instruments on it.</summary>
    private static string WriteProbeCraft(string root)
    {
        var text = "ship = Probe569\nversion = 1.6.0\ntype = VAB\nsize = 1,1,1\nrot = 0,0,0,1\nvesselType = Probe\n"
            + Part("probeStackSmall", 100, "0,1,0", "\tlink = ScienceBox_101\n\tlink = sensorThermometer_102\n\tlink = sensorBarometer_103\n", "\tattN = bottom,ScienceBox_101_0|-0.1|0\n")
            + Part("ScienceBox", 101, "0,0.5,0", "", "\tattN = top,probeStackSmall_100_0|0.4|0\n")
            + Part("sensorThermometer", 102, "0.3,1,0", "", "\tattN = srfAttach,probeStackSmall_100_0|0|0\n")
            + Part("sensorBarometer", 103, "-0.3,1,0", "", "\tattN = srfAttach,probeStackSmall_100_0|0|0\n");
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-569-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "Probe569.craft");
        File.WriteAllText(path, text);
        return path;
    }

    private static DemoFreePlaySession? Pad(string? craftPath = null)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        return FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = craftPath ?? Path.Combine(root, "Ships", "VAB", "Science Jr.craft"),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session;
    }

    private static string PartOf(DemoFreePlaySession s, string partName) =>
        s.World.Vessels[0].AssemblyParts!.First(p => p.PartName == partName).PartInstanceId;

    [InstallFact]
    public void Install_uncrewed_probe_storage_unit_collects_unique_results_and_discards_a_duplicate()
    {
        var s = Pad(WriteProbeCraft(""));
        if (s == null)
            return;
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        var box = PartOf(s, "ScienceBox");
        var thermo = PartOf(s, "sensorThermometer");
        var baro = PartOf(s, "sensorBarometer");

        // Nothing to collect yet: the action is listed, disabled with a reason.
        Assert.NotNull(s.CollectAllRefusal(0, box));
        var before = s.GetAvailableActions(0, box).First(a => a.ActionId == DemoFreePlaySession.ActionScienceCollectAll);
        Assert.False(before.Enabled);

        Assert.Null(s.RunExperiment(0, thermo, 0));
        Assert.Null(s.RunExperiment(0, baro, 0));
        var thermoData = s.ScienceStateOf(0, thermo).Module(0).Data!;
        // The unit already holds the thermometer's subject (a copy kept earlier): that result is a duplicate.
        var boxState = s.ScienceStateOf(0, box);
        var map = new Dictionary<string, string>(s.World.Vessels[0].ScienceStates!) { [box] = ScienceStateCodec.Format(boxState.WithStored(new List<ScienceData> { thermoData })) };
        s.World.SetScienceStates(0, map);

        Assert.Null(s.CollectAllRefusal(0, box));
        Assert.True(s.GetAvailableActions(0, box).First(a => a.ActionId == DemoFreePlaySession.ActionScienceCollectAll).Enabled);
        Assert.Null(s.ExecuteAction(0, box, DemoFreePlaySession.ActionScienceCollectAll));

        Assert.Null(s.ScienceStateOf(0, thermo).Module(0).Data);
        Assert.Null(s.ScienceStateOf(0, baro).Module(0).Data);
        var held = s.ScienceStateOf(0, box).Stored.Select(d => d.SubjectId).ToList();
        Assert.Equal(2, held.Count);
        Assert.Equal(2, held.Distinct().Count());
        // Nothing left: the button is disabled again.
        Assert.NotNull(s.CollectAllRefusal(0, box));
    }

    /// <summary>Plan 598: a crewed craft; the pod (no transfer keys) holds a stored result, and the thermometer carries one.</summary>
    [InstallFact]
    public void Install_collect_all_takes_a_result_stored_in_a_pod_without_transfer_keys()
    {
        var text = "ship = Pod598\nversion = 1.6.0\ntype = VAB\nsize = 1,1,1\nrot = 0,0,0,1\nvesselType = Ship\n"
            + Part("mk1pod_v2", 100, "0,1,0", "\tlink = ScienceBox_101\n\tlink = sensorThermometer_102\n\tlink = sensorBarometer_103\n", "\tattN = bottom,ScienceBox_101_0|-0.1|0\n")
            + Part("ScienceBox", 101, "0,0.5,0", "", "\tattN = top,mk1pod_v2_100_0|0.4|0\n")
            + Part("sensorThermometer", 102, "0.3,1,0", "", "\tattN = srfAttach,mk1pod_v2_100_0|0|0\n")
            + Part("sensorBarometer", 103, "-0.3,1,0", "", "\tattN = srfAttach,mk1pod_v2_100_0|0|0\n");
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-598-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "Pod598.craft");
        File.WriteAllText(path, text);
        var s = Pad(path);
        if (s == null)
            return;
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        var box = PartOf(s, "ScienceBox");
        var pod = PartOf(s, "mk1pod_v2");
        var thermo = PartOf(s, "sensorThermometer");
        var baro = PartOf(s, "sensorBarometer");
        Assert.Null(s.RunExperiment(0, thermo, 0));
        Assert.Null(s.RunExperiment(0, baro, 0));
        // The barometer result stands for an EVA report stored in the pod.
        var stored = s.ScienceStateOf(0, baro).Module(0).Data!;
        var map = new Dictionary<string, string>(s.World.Vessels[0].ScienceStates ?? new Dictionary<string, string>())
        {
            [pod] = ScienceStateCodec.Format(s.ScienceStateOf(0, pod).WithStored(new List<ScienceData> { stored })),
        };
        s.World.SetScienceStates(0, map);
        var thermoSubject = s.ScienceStateOf(0, thermo).Module(0).Data!.SubjectId;
        Assert.Null(s.CollectAllRefusal(0, box));
        Assert.Null(s.ExecuteAction(0, box, DemoFreePlaySession.ActionScienceCollectAll));
        Assert.Empty(s.ScienceStateOf(0, pod).Stored);
        var held = s.ScienceStateOf(0, box).Stored.Select(d => d.SubjectId).ToList();
        Assert.Contains(stored.SubjectId, held);
        Assert.Contains(thermoSubject, held);
    }

    [InstallFact]
    public void Install_an_empty_pod_does_not_offer_collect_all_and_names_the_crew_it_needs()
    {
        var s = Pad();
        if (s == null)
            return;
        for (var i = 0; i < 50; i++)
            s.Step(0.02);
        var pod = PartOf(s, "mk1pod_v2");
        s.World.SetCrew(0, new Dictionary<string, IReadOnlyList<string>>());
        Assert.DoesNotContain(s.GetAvailableActions(0, pod), a => a.ActionId == DemoFreePlaySession.ActionScienceCollectAll);
        Assert.Contains("crew", s.CollectAllRefusal(0, pod));
    }

    /// <summary>Plan 784 (owner design choice): a crewed pod gathers the craft's results; in a career game the Astronaut Complex level that allows EVA gates it.</summary>
    private const string Levels = "AstronautComplex 1 eva no\nAstronautComplex 2 eva yes\n";

    [InstallFact]
    public void Install_a_crewed_pod_collects_all_once_the_astronaut_complex_allows_eva()
    {
        if (Periapsis.Data.Tests.KspCorpus.InstallRoot == null)
            return;
        // A pod craft: a pod with a thermometer on it, crewed.
        var text = "ship = Pod784\nversion = 1.6.0\ntype = VAB\nsize = 1,1,1\nrot = 0,0,0,1\nvesselType = Ship\n"
            + Part("mk1pod_v2", 100, "0,1,0", "\tlink = sensorThermometer_102\n", "")
            + Part("sensorThermometer", 102, "0.3,1,0", "", "\tattN = srfAttach,mk1pod_v2_100_0|0|0\n");
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-784-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "Pod784.craft");
        File.WriteAllText(path, text);
        var s = Pad(path)!;
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        var pod = PartOf(s, "mk1pod_v2");
        var thermo = PartOf(s, "sensorThermometer");
        s.World.SetCrew(0, new Dictionary<string, IReadOnlyList<string>> { [pod] = new List<string> { "Test Kerman" } });
        Assert.Null(s.RunExperiment(0, thermo, 0));

        // Career, Astronaut Complex level 1: listed but greyed, naming the level.
        var state = Periapsis.Sim.Career.CareerState.ForNewGame("Career", Periapsis.Sim.Career.DifficultyPresets.ForMode("Career"));
        state.FacilityLevels![Periapsis.Sim.Career.FacilityBuildings.AstronautComplex] = 1;
        var table = Periapsis.Sim.Career.FacilityLimitsTable.Parse(Levels, "[test fixture]", out _);
        s.Facilities = new Periapsis.Sim.Career.FacilityLevels("Career", state, 3, Periapsis.Sim.Career.FacilityPrices.None, null, null, table);
        var greyed = s.GetAvailableActions(0, pod).First(a => a.ActionId == DemoFreePlaySession.ActionScienceCollectAll);
        Assert.False(greyed.Enabled);
        Assert.Contains("Astronaut Complex level 2", s.CollectAllRefusal(0, pod));

        // Level 2: it works and takes the thermometer's result into the pod.
        state.FacilityLevels![Periapsis.Sim.Career.FacilityBuildings.AstronautComplex] = 2;
        Assert.Null(s.CollectAllRefusal(0, pod));
        Assert.Null(s.ExecuteAction(0, pod, DemoFreePlaySession.ActionScienceCollectAll));
        Assert.Null(s.ScienceStateOf(0, thermo).Module(0).Data);
        Assert.Single(s.ScienceStateOf(0, pod).Stored);
    }
}
