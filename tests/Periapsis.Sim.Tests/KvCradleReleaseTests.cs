// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1070: the cradle of a KV capsule is a real jettisoned piece. Staging the capsule's own decoupler (it lets go of the tank under it) takes the cradle's mass off the capsule
/// part, makes a debris vessel of it that a save keeps, and a reload does not give the capsule its cradle back.
/// </summary>
[Trait("Tier", "Install")]
public class KvCradleReleaseTests
{
    private readonly ITestOutputHelper _out;
    public KvCradleReleaseTests(ITestOutputHelper o) => _out = o;

    private const string PartTail = "\n\tattPos = 0,0,0\n\trot = 0,0,0,1\n\tmir = 1,1,1\n\tsymMethod = Radial\n\tresPri = 0\n\tdstg = 0\n\tsidx = -1\n\tsqor = -1\n\tsepI = -1\n\tattm = 0\n\tmodCost = 0\n\tmodMass = 0\n\tmodSize = 0,0,0\n";

    private static string CraftText(string pod) =>
        "ship = Pea\nversion = 1.6.0\ntype = VAB\nrot = 0,0,0,1\n"
        + "PART\n{\n\tpart = " + pod + "_100\n\tpos = 0,15,0" + PartTail + "\tistg = 0\n\tlink = fuelTank_101\n\tattN = bottom,fuelTank_101\n\tMODULE\n\t{\n\t\tname = ModuleCommand\n\t\tisEnabled = True\n\t}\n}\n"
        + "PART\n{\n\tpart = fuelTank_101\n\tpos = 0,13,0" + PartTail + "\tistg = -1\n\tattN = top," + pod + "_100\n}\n";

    private static (DemoFreePlaySession Session, PartDefinition Pod) Create(string pod)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var craftPath = Path.Combine(Path.GetTempPath(), "cradle1070-" + pod + ".craft");
        File.WriteAllText(craftPath, CraftText(pod));
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"), altitudeAboveSurface: 80_000,
            bodiesConfigText: InstallCache.StockBodiesText(Path.Combine(root, "KSP_x64_Data")), externalCraftPath: craftPath, externalPartCatalogue: catalogue,
            externalResourceDensities: Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        return (session, catalogue.Parts.First(p => string.Equals(p.Name, pod, StringComparison.Ordinal)));
    }

    private static CraftAssemblyPart PodPart(DemoFreePlaySession s) => s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName.StartsWith("kv", StringComparison.Ordinal));

    [InstallTheory]
    [InlineData("kv1Pod")]
    [InlineData("kv2Pod")]
    [InlineData("kv3Pod")]
    public void Staging_the_capsule_makes_its_cradle_a_debris_vessel_that_a_save_keeps(string pod)
    {
        var (s, def) = Create(pod);
        var cradleKg = Units.MassUnits.TonnesToKg(PartCradle.MassTonnes(def));
        Assert.True(cradleKg > 0);
        var podBefore = PodPart(s);
        var vesselBefore = s.World.Vessels[0].Inventory!.TotalMassKg;
        Assert.Single(s.World.Vessels);

        s.SetControls(new FlightControls(0, s.CurrentControls.Attitude, StageRequested: true));
        s.Step(1.0 / 60);
        s.SetControls(new FlightControls(0, s.CurrentControls.Attitude));
        for (var i = 0; i < 10; i++)
            s.Step(1.0 / 60);

        var podAfter = PodPart(s);
        var debris = s.World.Vessels.Skip(1).Where(v => v.AssemblyParts!.Any(p => p.CradleOnly is true)).ToList();
        _out.WriteLine($"{pod}: part {podBefore.MassKg:F2} -> {podAfter.MassKg:F2} kg, vessel {vesselBefore:F2} -> {s.World.Vessels[0].Inventory!.TotalMassKg:F2} kg, cradle {cradleKg:F2} kg, vessels {s.World.Vessels.Count}");
        Assert.Equal(podBefore.MassKg!.Value - cradleKg, podAfter.MassKg!.Value, 6);
        Assert.True(podAfter.CradleReleased);
        Assert.Single(debris);
        Assert.Equal(cradleKg, debris[0].AssemblyParts![0].MassKg!.Value, 6);
        Assert.Equal(cradleKg, debris[0].Inventory!.TotalMassKg, 6);
        Assert.Equal("Debris", debris[0].TypeName);
        Assert.NotNull(debris[0].Pid);
        // The tank under the capsule left as well, so the capsule is lighter by it and the cradle.
        Assert.True(s.World.Vessels[0].Inventory!.TotalMassKg < vesselBefore - cradleKg);

        s.PrepareWorldForSave();
        var text = s.World.ToFlightSaveText();
        Assert.Contains("cradleOnly = True", text);
        Assert.Contains("cradleReleased = True", text);
        var loaded = SimWorld.FromFlightSave(text, s.World.Bodies, s.World.BodyPositions, s.World.BodyVelocities);
        var capsule = loaded.Vessels.Select(v => v.AssemblyParts!.First()).First(p => p.PartName == pod && p.CradleOnly is not true);
        Assert.True(capsule.CradleReleased);
        Assert.Equal(podAfter.MassKg!.Value, capsule.MassKg!.Value, 3);
        var piece = loaded.Vessels.Single(v => v.AssemblyParts!.Any(p => p.CradleOnly is true));
        Assert.Equal(cradleKg, piece.AssemblyParts![0].MassKg!.Value, 3);
        Assert.Equal(pod, piece.AssemblyParts![0].PartName);
        Assert.NotEqual(debris[0].AssemblyParts![0].PartInstanceId, podAfter.PartInstanceId);
    }
}
