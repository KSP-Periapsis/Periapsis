// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 330: the editor's stage TWR is the sea-level one, so it agrees with the flight readout on the pad at full throttle (it read the vacuum thrust: about 2 against 1.59).</summary>
[Trait("Tier", "Install")]
public class EditorPadTwr330Tests
{
    private readonly ITestOutputHelper _out;
    public EditorPadTwr330Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Editor_twr_matches_the_pad_readout_at_full_throttle()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var craftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft");
        Assert.True(File.Exists(craftPath), "missing in the install: " + craftPath);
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
        var rows = EditorStageAnalysis.Analyse(draft, catalogue.ByName, densities, EditorStaging.HomeBodyMu, EditorStaging.HomeBodyRadiusMetres, decouplers, null);
        var first = rows.Where(r => r.VacuumThrustToWeightRatio > 0).OrderByDescending(r => r.Stage).First();

        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root,
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root),
            CraftPath = craftPath,
            RequestRunway = false,
            SpawnOnPad = true,
        });
        var session = result.Session;
        const double dt = 1.0 / 60.0;
        for (var i = 0; i < 60; i++)
            session.Step(dt);
        for (var i = 0; i < 30; i++)
        {
            session.SetControls(new FlightControls(1.0, session.CurrentControls.Attitude, 0, 0, 0, StageRequested: i == 0));
            session.Step(dt);
        }
        var pad = session.BuildFlightHudSnapshot()!.Value.ThrustToWeightRatio;
        _out.WriteLine($"stage {first.Stage}: editor sea level {first.ThrustToWeightRatio:F3}, editor vacuum {first.VacuumThrustToWeightRatio:F3}, pad full throttle {pad:F3}");
        Assert.InRange(first.ThrustToWeightRatio, pad * 0.97, pad * 1.03);
        Assert.True(first.VacuumThrustToWeightRatio > first.ThrustToWeightRatio * 1.05, "the vacuum value must differ from the sea-level one for this craft");
    }
}
