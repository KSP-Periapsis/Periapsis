// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 468: <see cref="DragOcclusion.Compute"/> reads what it needs from a part definition once per definition (attachment nodes, centre-of-pressure and
/// centre-of-lift offsets, compound link, servo start, cargo bay data); the result must be what reading the definition each time gave. Stock Kerbal X and
/// Aeris 4A from the install (corpus-guarded).
/// </summary>
[Trait("Tier", "Install")]
public class DragOcclusionFacts468Tests
{
    private readonly ITestOutputHelper _out;
    public DragOcclusionFacts468Tests(ITestOutputHelper o) => _out = o;

    private (IReadOnlyList<CraftAssemblyPart> Parts, PartCatalogue Catalogue, IReadOnlyDictionary<string, PartDragCubes> Cubes, IReadOnlyDictionary<string, LiftingSurfaceEntry> Wings, VesselDragOcclusion Occlusion)? Load(string craft, string folder)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return null; }
        var craftPath = Path.Combine(root, "Ships", folder, craft + ".craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase)) { _out.WriteLine("no craft or PartDatabase"); return null; }
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var assembly = CraftAssembly.Build(CraftDocument.Parse(File.ReadAllText(craftPath)), catalogue, densities);
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(partDatabase));
        var wings = LiftingSurfaceData.Build(catalogue.Parts).Entries.ToDictionary(e => e.PartName, System.StringComparer.Ordinal);
        var occlusion = DragOcclusion.Compute(assembly.Parts, catalogue.ByName, cubes, VesselAeroSampler.DefaultDragCubeLabel, wings);
        return (assembly.Parts, catalogue, cubes, wings, occlusion);
    }

    [InstallTheory]
    [InlineData("Kerbal X", "VAB")]
    [InlineData("Aeris 4A", "SPH")]
    public void Corpus_the_offsets_and_compound_parts_are_what_the_definition_says(string craft, string folder)
    {
        if (Load(craft, folder) is not { } s)
            return;
        var checkedOffsets = 0;
        foreach (var part in s.Parts)
        {
            var def = s.Catalogue.ByName[part.PartName];
            var expectedPressure = DragOcclusion.ReadCentreOfPressureOffset(def);
            var actualPressure = s.Occlusion.CentreOfPressureOffsets is { } cop && cop.TryGetValue(part.PartInstanceId, out var p) ? p : (Periapsis.Sim.Math.Vec3?)null;
            Assert.Equal(expectedPressure, actualPressure);
            var expectedLift = DragOcclusion.ReadCentreOfLiftOffset(def);
            var actualLift = s.Occlusion.CentreOfLiftOffsets is { } col && col.TryGetValue(part.PartInstanceId, out var l) ? l : (Periapsis.Sim.Math.Vec3?)null;
            Assert.Equal(expectedLift, actualLift);
            Assert.Equal(PartStagingEligibility.IsCompoundPart(def), s.Occlusion.NoBodyLift?.Contains(part.PartInstanceId) == true);
            if (expectedPressure is not null || expectedLift is not null)
                checkedOffsets++;
        }
        _out.WriteLine($"{craft}: {s.Parts.Count} parts, {checkedOffsets} with an offset");
    }

    [InstallTheory]
    [InlineData("Kerbal X", "VAB")]
    [InlineData("Aeris 4A", "SPH")]
    public void Corpus_a_second_run_and_a_run_on_freshly_read_definitions_give_the_same_occlusion(string craft, string folder)
    {
        if (Load(craft, folder) is not { } first)
            return;
        var again = DragOcclusion.Compute(first.Parts, first.Catalogue.ByName, first.Cubes, VesselAeroSampler.DefaultDragCubeLabel, first.Wings);
        var fresh = Load(craft, folder)!.Value;
        // The fresh catalogue holds other definition instances (so no cached read is shared): its occlusion over the same parts is equal too.
        var onFresh = DragOcclusion.Compute(first.Parts, fresh.Catalogue.ByName, first.Cubes, VesselAeroSampler.DefaultDragCubeLabel, first.Wings);
        foreach (var other in new[] { again, onFresh })
        {
            Assert.Equal(first.Occlusion.CubeLabels.Count, other.CubeLabels.Count);
            foreach (var (id, label) in first.Occlusion.CubeLabels)
                Assert.Equal(label, other.CubeLabels[id]);
            Assert.Equal(first.Occlusion.FaceAreaReductions.Count, other.FaceAreaReductions.Count);
            foreach (var (id, reduction) in first.Occlusion.FaceAreaReductions)
                Assert.Equal(reduction, other.FaceAreaReductions[id]);
            Assert.Equal(first.Occlusion.DisabledLiftingSurfaces?.Count ?? 0, other.DisabledLiftingSurfaces?.Count ?? 0);
            Assert.Equal(first.Occlusion.Bays?.Count ?? 0, other.Bays?.Count ?? 0);
            Assert.Equal(first.Occlusion.Fairings?.Count ?? 0, other.Fairings?.Count ?? 0);
        }
        Assert.True(first.Occlusion.FaceAreaReductions.Count > 5, "a stacked craft has reductions");
    }
}
