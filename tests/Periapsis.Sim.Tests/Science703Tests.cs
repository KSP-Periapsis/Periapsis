// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 703: crew reports are exempt from plan 418's one-result-per-subject rule (they stack), Collect All takes them, and a transmission draws its charge packet by packet.</summary>
public class Science703Tests
{
    private static string Part(string name, int n, string pos, string links, string attN) =>
        "PART\n{\n\tpart = " + name + "_" + n + "\n\tpartName = Part\n\tpos = " + pos
        + "\n\tattPos = 0,0,0\n\tattPos0 = " + pos
        + "\n\trot = 0,0,0,1\n\tattRot = 0,0,0,1\n\tattRot0 = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tistg = -1\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n"
        + links + attN + "}\n";

    private static DemoFreePlaySession? PodWithBox()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var text = "ship = Pod703\nversion = 1.6.0\ntype = VAB\nsize = 1,1,1\nrot = 0,0,0,1\nvesselType = Ship\n"
            + Part("mk1pod_v2", 100, "0,1,0", "\tlink = ScienceBox_101\n", "\tattN = bottom,ScienceBox_101_0|-0.1|0\n")
            + Part("ScienceBox", 101, "0,0.5,0", "", "\tattN = top,mk1pod_v2_100_0|0.4|0\n");
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-703-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "Pod703.craft");
        File.WriteAllText(path, text);
        var s = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = path,
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session;
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        return s;
    }

    private static string PartOf(DemoFreePlaySession s, string partName) =>
        s.World.Vessels[0].AssemblyParts!.First(p => p.PartName == partName).PartInstanceId;

    [Fact]
    public void Install_crew_reports_stack_in_the_pod_and_collect_all_takes_each_plan_703()
    {
        var s = PodWithBox();
        if (s == null)
            return;
        var pod = PartOf(s, "mk1pod_v2");
        var box = PartOf(s, "ScienceBox");
        for (var round = 1; round <= 3; round++)
        {
            Assert.Null(s.ExperimentRunRefusal(0, pod, 0));
            Assert.Null(s.RunExperiment(0, pod, 0));
            Assert.Null(s.ExecuteAction(0, pod, DemoFreePlaySession.ActionScienceReviewPrefix + "0"));
            Assert.Null(s.ExecuteScienceDialogAction(s.PendingScienceDialog!, 0, 0, "keep"));
            s.DismissScienceDialog();
            Assert.Equal(round, s.ScienceStateOf(0, pod).Stored.Count);
        }
        Assert.Null(s.CollectAllRefusal(0, box));
        Assert.Null(s.ExecuteAction(0, box, DemoFreePlaySession.ActionScienceCollectAll));
        Assert.Equal(3, s.ScienceStateOf(0, box).Stored.Count);
        Assert.Empty(s.ScienceStateOf(0, pod).Stored);
        // Collect All also takes a report still held by the pod's experiment.
        Assert.Null(s.RunExperiment(0, pod, 0));
        Assert.Null(s.ExecuteAction(0, box, DemoFreePlaySession.ActionScienceCollectAll));
        Assert.Equal(4, s.ScienceStateOf(0, box).Stored.Count);
    }

    private static DemoFreePlaySession? JrPad()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var s = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", "Science Jr.craft"),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true,
        }).Session;
        for (var i = 0; i < 50; i++)
            s.Step(0.02);
        return s;
    }

    [Fact]
    public void Install_a_transmission_draws_its_charge_packet_by_packet_not_at_the_end_plan_703()
    {
        var s = JrPad();
        if (s == null)
            return;
        var goo = PartOf(s, "GooExperiment");
        Assert.Null(s.RunExperiment(0, goo, 0));
        var data = s.ScienceStateOf(0, goo).Module(0).Data!;
        var before = s.World.Vessels[0].Inventory!.PoolElectricCharge;
        Assert.Null(s.StartTransmission(0, goo, 0, data));
        for (var i = 0; i < 100; i++) // 2 s: some packets out, the transmission not done
            s.Step(0.02);
        Assert.Equal(1, s.ScienceTransmissionsInProgress);
        var mid = s.World.Vessels[0].Inventory!.PoolElectricCharge;
        Assert.True(before - mid > 1.0, "charge already drawn mid-way: " + (before - mid));
        for (var i = 0; i < 100 * 30; i++)
            s.Step(0.02);
        Assert.Equal(0, s.ScienceTransmissionsInProgress);
        var total = before - s.World.Vessels[0].Inventory!.PoolElectricCharge;
        Assert.True(before - mid < total * 0.6, "not most of the cost yet: " + (before - mid) + " of " + total);
    }

    [Fact]
    public void Install_a_transmission_cancels_when_the_charge_runs_out_and_keeps_the_rest_plan_703()
    {
        var s = JrPad();
        if (s == null)
            return;
        var goo = PartOf(s, "GooExperiment");
        Assert.Null(s.RunExperiment(0, goo, 0));
        var data = s.ScienceStateOf(0, goo).Module(0).Data!;
        Assert.Null(s.StartTransmission(0, goo, 0, data));
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        // Empty the pool part-way.
        var inv = s.World.Vessels[0].Inventory!;
        s.World.ReplaceInventory(0, inv.WithTanks(inv.Tanks.Select(t => t.Definition.Name == "ElectricCharge" ? t.TryDrain(1e9).Tank : t).ToList()));
        for (var i = 0; i < 100 * 20; i++)
            s.Step(0.02);
        Assert.Equal(0, s.ScienceTransmissionsInProgress);
        var kept = s.ScienceStateOf(0, goo).Module(0).Data;
        Assert.NotNull(kept);
        Assert.True(kept!.Amount < data.Amount, "the sent packets left the data: " + kept.Amount + " of " + data.Amount);
        Assert.Contains(s.Messages.NewestFirst(), m => m.Title.StartsWith("Transmission cancelled"));
        Assert.Empty(s.Messages.NewestFirst().Where(m => m.Title.StartsWith("Transmitted")));
    }
}
