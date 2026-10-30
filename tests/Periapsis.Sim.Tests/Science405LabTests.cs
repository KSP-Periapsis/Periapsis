// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Data.Science;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 405: the lab (<c>[P]</c> rate rule) on a small fixture that carries the real lab's module values (copied from the install's part: container 0, 750 Mits of storage, one crew,
/// converter 0.5 / 0.25 / 7 / 5 / 500 / 5 EC per second), so the rule's answers can be worked out by hand.
/// </summary>
public class Science405LabTests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private const string PartsText = """
        PART
        {
            name = demo.lab
            title = Lab
            category = Science
            mass = 1
            CrewCapacity = 2
            MODULE
            {
                name = ModuleScienceContainer
                evaOnlyStorage = True
                storageRange = 2
                allowRepeatedSubjects = True
            }
            MODULE
            {
                name = ModuleScienceLab
                containerModuleIndex = 0
                dataStorage = 750
                crewsRequired = 1
                RESOURCE_PROCESS
                {
                    name = ElectricCharge
                    amount = 10
                }
            }
            MODULE
            {
                name = ModuleScienceConverter
                dataProcessingMultiplier = 0.5
                scientistBonus = 0.25
                researchTime = 7
                scienceMultiplier = 5
                scienceCap = 500
                powerRequirement = 5
            }
        }
        PART
        {
            name = demo.tank
            title = Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = ElectricCharge
                amount = 20000
                maxAmount = 20000
                flowMode = ALL_VESSEL
            }
        }
        """;

    private const string ResourcesText = """
        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    private static DemoFreePlaySession Session()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(ResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-405-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "lab405.craft");
        File.WriteAllText(craftPath,
            "ship = Lab Test\nversion = periapsis-test\ntype = VAB\n"
            + "\nPART\n{\npart = demo.lab_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2\n}\n"
            + "\nPART\n{\npart = demo.tank_2\npos = 0,1,0\nrot = 0,0,0,1\nlink = demo.lab_1\n}\n");
        var s = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 200_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        s.ScienceExperiments = ExperimentCatalogue.FromText(
            "EXPERIMENT_DEFINITION\n{\n id = probe\n title = Probe\n baseValue = 10\n scienceCap = 13\n dataScale = 1\n situationMask = 63\n biomeMask = 0\n}\n");
        // Plan 686: the lab's rate comes from the scientists' stars, so the crew member is a scientist (a sandbox game: everyone is top level, 5 stars).
        s.World.Roster.Add(new Periapsis.Sim.Crew.CrewMember("Tester", Periapsis.Sim.Crew.CrewRole.Scientist, Periapsis.Sim.Crew.CrewStatus.Available));
        return s;
    }

    private static ScienceData Datum(string subject, double mits) =>
        new(subject, "probe", "Probe", mits, 0.0, 0.3, "", "Body", ScienceSituation.InSpaceLow);

    private static void Put(DemoFreePlaySession s, string part, PartScienceState state) =>
        s.World.SetScienceStates(P, new System.Collections.Generic.Dictionary<string, string> { [part] = ScienceStateCodec.Format(state) });

    [Fact]
    public void A_crewed_powered_lab_works_through_its_data_at_the_rate_rule_and_stores_science()
    {
        var s = Session();
        var lab = s.World.Vessels[P].AssemblyParts!.First(p => p.PartName == "demo_lab").PartInstanceId;
        Put(s, lab, PartScienceState.Empty.WithStored(new[] { Datum("probe@BodyInSpaceLow", 10) }));

        // Nobody aboard: the lab will not start.
        s.World.SetCrew(P, null);
        Assert.Equal("needs 1 crew in the lab", s.ToggleLab(P, lab));
        s.World.SetCrew(P, new System.Collections.Generic.Dictionary<string, System.Collections.Generic.IReadOnlyList<string>> { [lab] = new[] { "Tester" } });
        var ecBefore = s.World.Vessels[P].Inventory!.PoolElectricCharge;
        Assert.Null(s.ToggleLab(P, lab));
        Assert.True(s.ScienceStateOf(P, lab).Lab!.Running);

        // One 5-star scientist (sandbox): 0.5 x (0.25 x 5) / 7 = 0.0893 Mits per second, so 10 Mits take 112 s.
        for (var i = 0; i < 50 * 2; i++)
            s.Step(0.5);
        var half = s.ScienceStateOf(P, lab);
        Assert.True(half.Stored[0].LabBoost > 0.35 && half.Stored[0].LabBoost < 0.55, "after 50 s about 0.446 of the way: " + half.Stored[0].LabBoost);
        Assert.DoesNotContain(s.StubLedger!.Events, e => e.Kind == ScienceEventKind.LabProcessed);
        for (var i = 0; i < 100 * 2; i++)
            s.Step(0.5);
        var done = s.ScienceStateOf(P, lab);
        Assert.Equal(1.0, done.Stored[0].LabBoost, 6);
        Assert.False(done.Lab!.Running); // nothing left to research
        Assert.Equal(50.0, done.Lab.StoredScience, 6); // 10 Mits x scienceMultiplier 5
        var processed = Assert.Single(s.StubLedger.Events, e => e.Kind == ScienceEventKind.LabProcessed);
        Assert.Equal(50.0, processed.ValueEstimate, 6);
        // Charge was paid for the working time: 112 s at 5 EC/s, give or take the chunk.
        var spent = ecBefore - s.World.Vessels[P].Inventory!.PoolElectricCharge;
        Assert.InRange(spent, 540.0, 580.0);
        Assert.Contains("0 to research", s.GetScienceInfoLines(P, lab).First(l => l.Key == "ScienceLab").Value);

        // A researched datum transmits at the full value; a vessel recovered brings the stored science home as well.
        var def = s.ScienceExperiments!.Find("probe")!;
        Assert.Equal(10.0, ScienceValueEstimate.Transmitted(def, null, "Body", ScienceSituation.InSpaceLow, 0.3, done.Stored[0].LabBoost), 9);
    }

    [Fact]
    public void A_lab_stops_when_the_science_cap_is_reached_and_when_it_has_no_charge()
    {
        var s = Session();
        var lab = s.World.Vessels[P].AssemblyParts!.First(p => p.PartName == "demo_lab").PartInstanceId;
        s.World.SetCrew(P, new System.Collections.Generic.Dictionary<string, System.Collections.Generic.IReadOnlyList<string>> { [lab] = new[] { "Tester" } });
        // 120 Mits would give 600 science; the cap is 500, so the lab fills to the cap and stops.
        Put(s, lab, PartScienceState.Empty.WithStored(new[] { Datum("probe@BodyInSpaceLow", 120) }));
        Assert.Null(s.ToggleLab(P, lab));
        for (var i = 0; i < 2 * 1800; i++)
            s.Step(0.5);
        var state = s.ScienceStateOf(P, lab);
        Assert.Equal(500.0, state.Lab!.StoredScience, 6);
        Assert.False(state.Lab.Running);

        // No charge: it refuses to start.
        var empty = Session();
        var lab2 = empty.World.Vessels[P].AssemblyParts!.First(p => p.PartName == "demo_lab").PartInstanceId;
        empty.World.SetCrew(P, new System.Collections.Generic.Dictionary<string, System.Collections.Generic.IReadOnlyList<string>> { [lab2] = new[] { "Tester" } });
        Put(empty, lab2, PartScienceState.Empty.WithStored(new[] { Datum("probe@BodyInSpaceLow", 10) }));
        var inv = empty.World.Vessels[P].Inventory!;
        empty.World.ReplaceInventory(P, inv.WithTanks(inv.Tanks.Select(t => t.Definition.Name == "ElectricCharge" ? t.TryDrain(1e9).Tank : t).ToList()));
        Assert.Equal("no electric charge", empty.ToggleLab(P, lab2));
    }

    [Fact]
    public void A_datum_is_filed_into_the_lab_from_a_dialog_button()
    {
        var s = Session();
        var lab = s.World.Vessels[P].AssemblyParts!.First(p => p.PartName == "demo_lab").PartInstanceId;
        var tank = s.World.Vessels[P].AssemblyParts!.First(p => p.PartName == "demo_tank").PartInstanceId;
        // A result kept in another part's container goes to the lab through the dialog's Lab button, once the lab part is the target.
        Put(s, tank, PartScienceState.Empty.WithStored(new[] { Datum("probe@BodyInSpaceLow", 10) }));
        var request = new ScienceDialogRequest(P, s.World.Vessels[P].Vessel.Name ?? "Vessel", tank, ScienceDialogRequest.ContainerModule, ScienceDialogMode.Review);
        var model = s.BuildScienceDialog(request);
        Assert.NotNull(model);
        Assert.Contains(model!.Entries[0].Buttons, b => b.Id == ScienceDialogButton.Lab && b.Enabled);
        Assert.Null(s.ExecuteScienceDialogAction(request, ScienceDialogRequest.ContainerModule, 0, ScienceDialogButton.Lab));
        Assert.Empty(s.ScienceStateOf(P, tank).Stored);
        Assert.Single(s.ScienceStateOf(P, lab).Stored);
    }
}
