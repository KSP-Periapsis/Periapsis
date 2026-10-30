// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 592: the editor's stage readout can be for another body and altitude: gravity from the body, Isp and thrust from the pressure there.</summary>
[Trait("Tier", "Install")]
public class EditorBodyChoice592Tests
{
    private readonly ITestOutputHelper _out;
    public EditorBodyChoice592Tests(ITestOutputHelper o) => _out = o;

    private sealed record Fixture(
        EditorAssemblyDraft Draft, PartCatalogue Catalogue, IReadOnlyDictionary<string, double> Densities,
        HashSet<string> Decouplers, IReadOnlyList<EditorBodyChoice> Bodies);

    private static Fixture? Load()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) return null;
        var craftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft");
        if (!File.Exists(craftPath)) return null;
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var load = EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(File.ReadAllText(craftPath)), catalogue);
        if (load is EditorAssemblyDraftCraftLoader.LoadResult.Failure fail) Assert.Fail(string.Join("; ", fail.Problems));
        var draft = ((EditorAssemblyDraftCraftLoader.LoadResult.Success)load).Draft;
        var decouplers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var def in catalogue.Parts)
            if (PartStagingEligibility.IsDecouplerOrClamp(def))
                decouplers.Add(def.Name);
        var data = Path.Combine(root, "KSP_x64_Data");
        var stock = InstallCache.BodiesFromInstall(data);
        var text = Periapsis.Data.Scene.StockBodyConfigGenerator.Generate(stock, data);
        return new Fixture(draft, catalogue, densities, decouplers, EditorBodyChoice.FromConfigText(text));
    }

    private static IReadOnlyList<EditorStageAnalysis.StageAnalysisRow> Rows(Fixture f, EditorBodyChoice body, EditorCondition condition) =>
        EditorStageAnalysis.Analyse(f.Draft, f.Catalogue.ByName, f.Densities, body.Mu, body.RadiusMetres, f.Decouplers, null,
            ambientPressureAtm: body.PressureAtm(condition));

    private static EditorStageAnalysis.StageAnalysisRow First(IReadOnlyList<EditorStageAnalysis.StageAnalysisRow> rows) =>
        rows.Where(r => r.VacuumThrustToWeightRatio > 0).OrderByDescending(r => r.Stage).First();

    [InstallFact]
    public void Home_body_is_first_and_the_list_has_the_install_names()
    {
        var f = Load();
        if (f is null) return;
        Assert.Equal("Kerbin", f.Bodies[0].Name);
        Assert.Contains(f.Bodies, b => b.Name == "Mun");
        Assert.DoesNotContain(f.Bodies, b => b.Name == "Sun");
        var mun = f.Bodies.Single(b => b.Name == "Mun");
        Assert.True(mun.Atmosphere is null || mun.Atmosphere.Value.IsEmpty);
        Assert.True(f.Bodies[0].Atmosphere is { IsEmpty: false });
    }

    [InstallFact]
    public void A_lander_twr_on_the_Mun_is_the_home_value_times_the_gravity_ratio()
    {
        var f = Load();
        if (f is null) return;
        var home = f.Bodies[0];
        var mun = f.Bodies.Single(b => b.Name == "Mun");
        var vacuum = EditorCondition.All.Single(c => c.AltitudeMetres is null);
        var onHome = First(Rows(f, home, vacuum)).ThrustToWeightRatio;
        var onMun = First(Rows(f, mun, vacuum)).ThrustToWeightRatio;
        var expected = onHome * home.SurfaceGravity / mun.SurfaceGravity;
        _out.WriteLine($"TWR home {onHome:F3}, Mun {onMun:F3}, gravity ratio {home.SurfaceGravity / mun.SurfaceGravity:F3}");
        Assert.InRange(onMun, expected * 0.999, expected * 1.001);
        Assert.True(onMun > onHome * 5.0, "the Mun's gravity is about a sixth of the home body's");
    }

    [InstallFact]
    public void An_airless_body_reads_vacuum_isp_whatever_the_altitude_choice()
    {
        var f = Load();
        if (f is null) return;
        var home = f.Bodies[0];
        var mun = f.Bodies.Single(b => b.Name == "Mun");
        var seaLevel = EditorCondition.All[0];
        var vacuum = EditorCondition.All.Single(c => c.AltitudeMetres is null);
        Assert.Equal(0.0, mun.PressureAtm(seaLevel), 12);
        Assert.InRange(home.PressureAtm(seaLevel), 0.99, 1.01);
        var dvMunSea = EditorStageAnalysis.TotalDeltaV(Rows(f, mun, seaLevel));
        var dvMunVac = EditorStageAnalysis.TotalDeltaV(Rows(f, mun, vacuum));
        var dvHomeSea = EditorStageAnalysis.TotalDeltaV(Rows(f, home, seaLevel));
        var dvHomeVac = EditorStageAnalysis.TotalDeltaV(Rows(f, home, vacuum));
        _out.WriteLine($"dV Mun sea {dvMunSea:F1} vac {dvMunVac:F1}; home sea {dvHomeSea:F1} vac {dvHomeVac:F1}");
        Assert.Equal(dvMunVac, dvMunSea, 6);
        Assert.Equal(dvHomeVac, dvMunVac, 6);
        Assert.True(dvHomeSea < dvHomeVac * 0.98, "sea-level Isp gives less delta-v than vacuum Isp");
    }

    [InstallFact]
    public void Staging_choice_changes_the_readout_and_is_reported_by_Sync()
    {
        var f = Load();
        if (f is null) return;
        var staging = new EditorStaging(f.Catalogue) { Bodies = f.Bodies };
        staging.Sync(f.Draft, force: true);
        var munVacuum = EditorCondition.All.Single(c => c.AltitudeMetres is null);
        staging.Choose(f.Bodies[0], EditorCondition.All[0]);
        Assert.True(staging.Sync(f.Draft));
        var home = staging.Analyse(f.Draft, f.Densities);
        Assert.False(staging.Sync(f.Draft));
        staging.Choose(f.Bodies.Single(b => b.Name == "Mun"), munVacuum);
        Assert.True(staging.Sync(f.Draft));
        var mun = staging.Analyse(f.Draft, f.Densities);
        Assert.True(mun.TotalDeltaV > home.TotalDeltaV);
        var firstStage = home.ByStage.Keys.Max();
        Assert.True(mun.ByStage[firstStage].ThrustToWeightRatio > home.ByStage[firstStage].ThrustToWeightRatio * 3.0);
    }
}
