// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1534: <c>ModuleMultiJettison</c> (Near Future Electrical reactors) and the generic debris spawn it uses: named model objects leave a part as a debris vessel, their mass off the part, kept by a save.</summary>
public class MultiJettisonTests
{
    private readonly ITestOutputHelper _out;

    public MultiJettisonTests(ITestOutputHelper output) => _out = output;

    private static string? ModRoot()
    {
        var root = Environment.GetEnvironmentVariable("PERIAPSIS_MOD_CORPUS");
        return root is not null && Directory.Exists(Path.Combine(root, "GameData", "NearFutureElectrical")) ? root : null;
    }

    private const string PartText = """
        PART
        {
            name = nf.test
            title = Test
            category = Electrical
            mass = 5
            MODULE
            {
                name = ModuleMultiJettison
                fairingTransformName = AeroshellPanel, Cap
                fairingTotalMass = 0.02
                jettisonDirection = 0, 0, -1
                jettisonForce = 5
            }
        }
        """;

    [Fact]
    public void The_module_reads_its_keys_into_a_spec_and_makes_the_part_a_staging_candidate()
    {
        var part = PartDefinition.Parse(PartText);
        var spec = ModuleBehaviourRegistry.ObjectJettisonOf(part);
        Assert.NotNull(spec);
        Assert.Equal(new[] { "AeroshellPanel", "Cap" }, spec!.ObjectNames);
        Assert.Equal("AeroshellPanel,Cap", spec.JoinedNames);
        Assert.Equal(0.02, spec.MassTonnes, 9);
        Assert.Equal(-1.0, spec.DirectionZ, 9);
        Assert.Equal(2.5, spec.SpeedMetresPerSecond, 9);
        Assert.Equal(0.02, spec.MassTonnesFor(5.0), 9);
        Assert.Equal(0.007, spec.MassTonnesFor(0.014), 9); // a part lighter than its panels gives half
        Assert.True(Periapsis.Sim.Presentation.PartStagingEligibility.IsActionGroupCandidate(part));
        Assert.False(Periapsis.Sim.Presentation.PartStagingEligibility.HasStageAction(part));
        Assert.Empty(ModuleBehaviourRegistry.BehavioursOf(part));
    }

    private static readonly object DataGate = new();
    private static BootstrapData? _modData;

    private static BootstrapData ModData(string root)
    {
        lock (DataGate)
            return _modData ??= BootstrapData.Fresh(root, parallel: false);
    }

    private static string CraftText(string part) =>
        "ship = Jettison Test\nversion = periapsis-test\ntype = VAB\n\n"
        + "PART\n{\n\tpart = " + part + "_100\n\tpos = 0,0,0\n\trot = 0,0,0,1\n}\n";

    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_a_staged_jettison_only_part_gets_a_decoupler_like_stage_card_until_it_has_gone()
    {
        if (ModRoot() is not { } root)
            return;
        var catalogue = PartCatalogue.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(root)).Catalogue;
        var byName = catalogue.Parts.ToDictionary(p => p.Name, p => p, StringComparer.Ordinal);
        const string name = "nfe-reactor-25-1";
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-mj-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craft = Path.Combine(dir, "mj.craft");
        File.WriteAllText(craft, CraftText(name));
        var s = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, CraftPath = craft, Data = ModData(root), SpawnOnPad = true }).Session!;
        var part = s.World.Vessels[0].AssemblyParts!.Single() with { Stage = 3 };

        var rows = Periapsis.Sim.Craft.StageStack.BuildStageStack(new[] { part }, null, null, byName, null, null, null, 3);
        var row = Assert.Single(rows);
        Assert.Equal(3, row.Stage);
        var group = Assert.Single(row.IconGroups);
        Assert.Equal(StageIconKind.DecouplerRadial, group.Kind);
        Assert.Equal(1, group.Count);

        // The released piece is not a stage card of its own, and the part that has let go has nothing left to fire.
        var piece = part with { JettisonOnly = "AeroshellPanel" };
        Assert.Empty(Periapsis.Sim.Craft.StageStack.BuildStageStack(new[] { piece }, null, null, byName, null, null, null, 3));
        var gone = part with { JettisonedObjects = "AeroshellPanel" };
        Assert.Empty(Periapsis.Sim.Craft.StageStack.BuildStageStack(new[] { gone }, null, null, byName, null, null, null, 3));
    }

    [InstallFact]
    [Trait("Tier", "Install")]
    public void Install_every_reactor_of_the_modded_copy_has_the_spec_and_one_sheds_its_panels_as_debris_that_a_save_keeps()
    {
        if (ModRoot() is not { } root)
            return;
        var catalogue = PartCatalogue.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(root)).Catalogue;
        var reactors = catalogue.Parts.Where(p => ModuleBehaviourRegistry.ObjectJettisonOf(p) is not null).ToList();
        Assert.Equal(8, reactors.Count);
        Assert.All(reactors, p => Assert.DoesNotContain("ModuleMultiJettison", catalogue.Modules.UnsupportedOf(p)));

        const string name = "nfe-reactor-25-1";
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-mj-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craft = Path.Combine(dir, "mj.craft");
        File.WriteAllText(craft, CraftText(name));
        var s = FlightSessionBootstrap.Create(new FlightSessionRequest { InstallRoot = root, CraftPath = craft, Data = ModData(root), SpawnOnPad = true }).Session!;
        var before = s.World.Vessels[0].AssemblyParts!.Single();
        var dryBefore = s.World.Vessels[0].Inventory!.DryMassKg;
        Assert.Contains(s.GetAvailableActions(0, before.PartInstanceId), a => a.Label == "Jettison panels" && a.Enabled);

        Assert.Null(s.ActivateThisPart(0, before.PartInstanceId));
        s.Step(0.02);

        var after = s.World.Vessels[0].AssemblyParts!.Single();
        var debris = s.World.Vessels.Skip(1).Single(v => v.AssemblyParts!.Any(p => p.JettisonOnly is not null));
        var piece = debris.AssemblyParts!.Single();
        _out.WriteLine($"part {before.MassKg:F2} -> {after.MassKg:F2} kg, dry {dryBefore:F2} -> {s.World.Vessels[0].Inventory!.DryMassKg:F2}, debris {piece.MassKg:F2} kg {piece.JettisonOnly}, type {debris.TypeName}");
        Assert.Equal(20.0, piece.MassKg!.Value, 6);
        Assert.Equal(before.MassKg!.Value - 20.0, after.MassKg!.Value, 6);
        Assert.Equal(dryBefore - 20.0, s.World.Vessels[0].Inventory!.DryMassKg, 6);
        Assert.Equal("AeroshellPanel", after.JettisonedObjects);
        Assert.Equal("AeroshellPanel", piece.JettisonOnly);
        Assert.Equal("Debris", debris.TypeName);
        Assert.Contains(s.GetAvailableActions(0, before.PartInstanceId), a => a.Label == "Jettison panels" && !a.Enabled);
        Assert.NotNull(s.ActivateThisPart(0, before.PartInstanceId)); // already gone: nothing more leaves
        Assert.Equal(2, s.World.Vessels.Count);

        s.PrepareWorldForSave();
        var text = s.World.ToFlightSaveText();
        Assert.Contains("jettisonedObjects = AeroshellPanel", text);
        Assert.Contains("jettisonOnly = AeroshellPanel", text);
        var loaded = SimWorld.FromFlightSave(text, s.World.Bodies, s.World.BodyPositions, s.World.BodyVelocities);
        Assert.Equal("AeroshellPanel", loaded.Vessels.SelectMany(v => v.AssemblyParts!).Single(p => p.JettisonedObjects is not null).JettisonedObjects);
        Assert.Equal("AeroshellPanel", loaded.Vessels.SelectMany(v => v.AssemblyParts!).Single(p => p.JettisonOnly is not null).JettisonOnly);
    }
}
